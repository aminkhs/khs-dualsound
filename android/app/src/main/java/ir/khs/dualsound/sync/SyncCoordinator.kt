package ir.khs.dualsound.sync

import android.annotation.SuppressLint
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothServerSocket
import android.bluetooth.BluetoothSocket
import android.content.Context
import android.media.projection.MediaProjection
import android.net.Uri
import android.util.Base64
import ir.khs.dualsound.model.ConnectedGuestInfo
import ir.khs.dualsound.model.RadarPeer
import ir.khs.dualsound.model.SyncContentMode
import ir.khs.dualsound.model.SyncProtocolConstants
import ir.khs.dualsound.model.SyncRole
import ir.khs.dualsound.model.SyncTrackInfo
import ir.khs.dualsound.model.SyncTransportMode
import ir.khs.dualsound.model.SyncUiState
import ir.khs.dualsound.service.SyncForegroundService
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import org.json.JSONObject
import java.io.BufferedReader
import java.io.BufferedWriter
import java.io.File
import java.io.FileOutputStream
import java.io.InputStreamReader
import java.io.OutputStreamWriter
import java.net.ConnectException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.HttpURLConnection
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.SocketTimeoutException
import java.net.URL
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicLong

class SyncCoordinator(private val context: Context) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val aliasStore = DeviceAliasStore(context)
    private val audioEngine = SyncAudioEngine(context)

    private val deviceId = aliasStore.getOrCreateDeviceId()
    private val _state = MutableStateFlow(
        SyncUiState(
            deviceId = deviceId,
            deviceName = aliasStore.getOrCreateDeviceName(),
            isDarkTheme = aliasStore.isDarkTheme(),
            syncOffsetMs = aliasStore.getSyncOffsetMs(),
            transport = SyncTransportMode.WIFI
        )
    )
    val state: StateFlow<SyncUiState> = _state.asStateFlow()

    private val radar: RadarDiscovery = RadarDiscovery(
        context = context,
        selfDeviceId = deviceId,
        beaconProvider = { buildSelfBeacon() },
        onPeersChanged = { peers -> _state.update { it.copy(radarPeers = peers) } }
    )

    // Host state
    private var hostControlServer: ServerSocket? = null
    private var hostHttpServer: ServerSocket? = null
    private var hostBtServer: BluetoothServerSocket? = null
    private var hostUdpSender: DatagramSocket? = null
    private var hostTrackFile: File? = null
    private var hostTrackUri: Uri? = null
    private val guests = ConcurrentHashMap<String, HostGuestConn>()
    private var anchorPositionMs = 0L
    private var anchorServerTimeMs = 0L
    private val liveSeq = AtomicLong(0L)
    private var hostProgressJob: Job? = null
    private val hostLiveDelayLine = PacketDelayLine()

    // Guest state
    private var guestTcpSocket: Socket? = null
    private var guestBtSocket: BluetoothSocket? = null
    private var guestWriter: BufferedWriter? = null
    private var guestUdpSocket: DatagramSocket? = null
    private var guestJob: Job? = null
    private var guestPingJob: Job? = null
    private var guestUdpJob: Job? = null
    private val clockSyncTracker = ClockSyncTracker()
    private var clockOffsetMs = 0L
    private var guestAnchorPosMs = 0L
    private var guestAnchorServerMs = 0L
    private val pingSeq = AtomicInteger(0)
    private var guestTrackFile: File? = null
    private var btTrackStream: FileOutputStream? = null
    private var btTrackId: String? = null

    init {
        _state.update {
            it.copy(
                bluetoothAvailable = radar.isBluetoothAvailable(),
                localIps = radar.getLocalIpv4Addresses()
            )
        }
        radar.start(scope)
    }

    fun toggleTheme() {
        val next = !_state.value.isDarkTheme
        aliasStore.setDarkTheme(next)
        _state.update { it.copy(isDarkTheme = next) }
    }

    fun refreshRadar() {
        _state.update {
            it.copy(
                bluetoothAvailable = radar.isBluetoothAvailable(),
                localIps = radar.getLocalIpv4Addresses()
            )
        }
        radar.triggerImmediateRefresh(scope)
    }

    fun renameDevice(newName: String) {
        val trimmed = newName.trim().take(36)
        if (trimmed.isEmpty()) return
        aliasStore.setDeviceName(trimmed)
        _state.update { it.copy(deviceName = trimmed) }

        val msg = JSONObject()
            .put("type", "rename")
            .put("deviceId", deviceId)
            .put("name", trimmed)

        when (_state.value.role) {
            SyncRole.GUEST -> sendToHost(msg)
            SyncRole.HOST -> broadcastToGuests(msg)
            SyncRole.IDLE -> Unit
        }
        radar.triggerImmediateRefresh(scope)
    }

    fun setTransport(mode: SyncTransportMode) {
        _state.update { it.copy(transport = mode) }
        radar.setBluetoothScanActive(mode == SyncTransportMode.BLUETOOTH, scope)
    }

    fun clearStatusMessage() {
        _state.update { it.copy(statusMessage = null) }
    }

    // ── Host Operations ─────────────────────────────────────────────────────

    fun startTrackHostWithUri(uri: Uri) {
        val (title, durationMs) = audioEngine.probeTrackDurationMs(uri)
        val cachedFile = copyUriToTempTrackFile(uri)
        if (cachedFile == null) {
            _state.update { it.copy(statusMessage = "خطا در خواندن فایل انتخاب‌شده") }
            return
        }

        val trackInfo = SyncTrackInfo(
            id = UUID.randomUUID().toString().replace("-", "").take(12),
            title = title,
            durationMs = durationMs,
            sizeBytes = cachedFile.length(),
            mime = context.contentResolver.getType(uri) ?: "audio/mpeg",
            httpPath = "/track"
        )

        val alreadyHosting = _state.value.role == SyncRole.HOST &&
            hostControlServer?.isClosed == false &&
            hostHttpServer?.isClosed == false

        if (alreadyHosting) {
            audioEngine.stopAll()
        hostLiveDelayLine.clear()
        clockSyncTracker.reset()
        guestAnchorPosMs = 0L
        guestAnchorServerMs = 0L
            hostTrackUri = uri
            hostTrackFile = cachedFile
            anchorPositionMs = 0L
            anchorServerTimeMs = 0L
            _state.update {
                it.copy(
                    contentMode = SyncContentMode.TRACK,
                    currentTrack = trackInfo,
                    isPlaying = false,
                    positionMs = 0L,
                    statusMessage = "فایل آماده پخش همزمان است: $title"
                )
            }
            val metaMsg = JSONObject()
                .put("type", "track_meta")
                .put(
                    "track",
                    JSONObject()
                        .put("id", trackInfo.id)
                        .put("title", trackInfo.title)
                        .put("durationMs", trackInfo.durationMs)
                        .put("sizeBytes", trackInfo.sizeBytes)
                        .put("mime", trackInfo.mime)
                        .put("httpPath", trackInfo.httpPath)
                )
            broadcastToGuests(metaMsg)
            guests.values.filter { it.transport == "bluetooth" }.forEach { conn ->
                streamFileChunksBluetooth(conn, trackInfo.id, cachedFile)
            }
            radar.triggerImmediateRefresh(scope)
        } else {
            stopSessionInternal()
            hostTrackUri = uri
            hostTrackFile = cachedFile
            startHostServers(SyncContentMode.TRACK, trackInfo, useMediaProjection = false)
            _state.update { it.copy(statusMessage = "فایل آماده پخش همزمان است: $title") }
        }
    }

    fun startLiveSystemHost(projection: MediaProjection) {
        stopSessionInternal()
        startHostServers(SyncContentMode.LIVE_SYSTEM_AUDIO, null, useMediaProjection = true)

        audioEngine.startSystemPlaybackCapture(scope, projection) { pcmBytes ->
            val ts = System.currentTimeMillis()
            val seq = liveSeq.incrementAndGet()
            val packet = LiveAudioPacket.pack(seq, ts, pcmBytes)
            val toSend = hostLiveDelayLine.pushAndPop(packet) ?: return@startSystemPlaybackCapture
            val sender = hostUdpSender ?: return@startSystemPlaybackCapture
            for (g in guests.values) {
                if (g.transport == "wifi" && g.remoteAddress != null) {
                    try {
                        sender.send(DatagramPacket(toSend, toSend.size, g.remoteAddress, g.udpPort))
                    } catch (_: Throwable) {
                    }
                }
            }
        }
        _state.update { it.copy(statusMessage = "پخش زنده صدای گوشی فعال شد") }
    }

    @SuppressLint("MissingPermission")
    private fun startHostServers(
        contentMode: SyncContentMode,
        trackInfo: SyncTrackInfo?,
        useMediaProjection: Boolean
    ) {
        hostLiveDelayLine.clear()
        hostLiveDelayLine.setDelayMs(_state.value.syncOffsetMs.coerceAtLeast(0))

        try {
            hostUdpSender = DatagramSocket()
            hostControlServer = ServerSocket().apply {
                reuseAddress = true
                bind(InetSocketAddress(SyncProtocolConstants.CONTROL_TCP_PORT))
            }
            hostHttpServer = ServerSocket().apply {
                reuseAddress = true
                bind(InetSocketAddress(SyncProtocolConstants.TRACK_HTTP_PORT))
            }
        } catch (e: Throwable) {
            _state.update { it.copy(statusMessage = "خطا در باز کردن پورت شبکه: ${e.message}") }
            stopSession()
            return
        }

        _state.update {
            it.copy(
                role = SyncRole.HOST,
                contentMode = contentMode,
                currentTrack = trackInfo,
                isPlaying = false,
                positionMs = 0L,
                localIps = radar.getLocalIpv4Addresses(),
                guests = emptyList()
            )
        }
        SyncForegroundService.start(context, "میزبانی در KHS DualSound", useMediaProjection)

        scope.launch(Dispatchers.IO) { acceptTcpGuestsLoop() }
        scope.launch(Dispatchers.IO) { acceptHttpTrackLoop() }

        if (radar.isBluetoothAvailable()) {
            scope.launch(Dispatchers.IO) {
                try {
                    val bm = context.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager
                    val adapter: BluetoothAdapter? = bm?.adapter
                    hostBtServer = adapter?.listenUsingRfcommWithServiceRecord(
                        SyncProtocolConstants.BLUETOOTH_SERVICE_NAME,
                        UUID.fromString(SyncProtocolConstants.BLUETOOTH_SERVICE_UUID)
                    )
                    acceptBluetoothGuestsLoop()
                } catch (_: Throwable) {
                }
            }
        }

        hostProgressJob?.cancel()
        hostProgressJob = scope.launch {
            while (isActive && _state.value.role == SyncRole.HOST) {
                if (_state.value.isPlaying && _state.value.contentMode == SyncContentMode.TRACK) {
                    val pos = audioEngine.getCurrentTrackPositionMs()
                    _state.update { it.copy(positionMs = pos) }
                }
                delay(400)
            }
        }
        radar.triggerImmediateRefresh(scope)
    }

    fun hostPlayOrResume() {
        val st = _state.value
        val file = hostTrackFile ?: return
        if (st.role != SyncRole.HOST) return

        val posMs = st.positionMs
        val targetServerMs = System.currentTimeMillis() + 600L
        anchorPositionMs = posMs
        anchorServerTimeMs = targetServerMs
        _state.update { it.copy(isPlaying = true) }

        broadcastToGuests(
            JSONObject()
                .put("type", "play_at")
                .put("positionMs", posMs)
                .put("serverTimeMs", targetServerMs)
        )
        audioEngine.scheduleTrackPlayFile(scope, file, posMs, targetServerMs + st.syncOffsetMs)
        radar.triggerImmediateRefresh(scope)
    }

    fun hostPause() {
        if (_state.value.role != SyncRole.HOST || !_state.value.isPlaying) return
        val pos = audioEngine.getCurrentTrackPositionMs().coerceAtLeast(_state.value.positionMs)
        anchorPositionMs = pos
        audioEngine.stopTrackPlayer()
        _state.update { it.copy(isPlaying = false, positionMs = pos) }

        broadcastToGuests(
            JSONObject()
                .put("type", "pause")
                .put("positionMs", pos)
        )
        radar.triggerImmediateRefresh(scope)
    }

    fun hostSeek(posMs: Long) {
        val st = _state.value
        val file = hostTrackFile ?: return
        val maxDur = st.currentTrack?.durationMs ?: 0L
        val clamped = posMs.coerceIn(0L, maxDur.coerceAtLeast(0L))
        anchorPositionMs = clamped
        _state.update { it.copy(positionMs = clamped) }

        if (st.isPlaying) {
            val targetMs = System.currentTimeMillis() + 450L
            anchorServerTimeMs = targetMs
            broadcastToGuests(
                JSONObject()
                    .put("type", "seek_at")
                    .put("positionMs", clamped)
                    .put("serverTimeMs", targetMs)
            )
            audioEngine.scheduleTrackPlayFile(scope, file, clamped, targetMs + st.syncOffsetMs)
        } else {
            broadcastToGuests(
                JSONObject()
                    .put("type", "pause")
                    .put("positionMs", clamped)
            )
        }
    }

    fun triggerSyncPulse() {
        val st = _state.value
        if (st.role != SyncRole.HOST) return
        val targetMs = System.currentTimeMillis() + 450L
        broadcastToGuests(
            JSONObject()
                .put("type", "sync_pulse")
                .put("serverTimeMs", targetMs)
        )
        audioEngine.scheduleSyncPulse(scope, targetMs + st.syncOffsetMs)
        _state.update { it.copy(statusMessage = "پالس همگام‌سازی ارسال شد") }
    }

    private suspend fun acceptTcpGuestsLoop() {
        val srv = hostControlServer ?: return
        while (!srv.isClosed) {
            try {
                val sock = srv.accept()
                sock.tcpNoDelay = true
                scope.launch(Dispatchers.IO) {
                    handleHostGuestSocket(
                        reader = BufferedReader(InputStreamReader(sock.getInputStream(), Charsets.UTF_8)),
                        writer = BufferedWriter(OutputStreamWriter(sock.getOutputStream(), Charsets.UTF_8)),
                        remoteAddr = sock.inetAddress,
                        transport = "wifi",
                        closeable = { try { sock.close() } catch (_: Throwable) {} }
                    )
                }
            } catch (_: Throwable) {
                if (srv.isClosed) break
            }
        }
    }

    private suspend fun acceptBluetoothGuestsLoop() {
        val srv = hostBtServer ?: return
        while (_state.value.role == SyncRole.HOST) {
            try {
                val sock = srv.accept()
                scope.launch(Dispatchers.IO) {
                    handleHostGuestSocket(
                        reader = BufferedReader(InputStreamReader(sock.inputStream, Charsets.UTF_8)),
                        writer = BufferedWriter(OutputStreamWriter(sock.outputStream, Charsets.UTF_8)),
                        remoteAddr = null,
                        transport = "bluetooth",
                        closeable = { try { sock.close() } catch (_: Throwable) {} }
                    )
                }
            } catch (_: Throwable) {
                break
            }
        }
    }

    private suspend fun handleHostGuestSocket(
        reader: BufferedReader,
        writer: BufferedWriter,
        remoteAddr: InetAddress?,
        transport: String,
        closeable: () -> Unit
    ) {
        val key = UUID.randomUUID().toString()
        val conn = HostGuestConn(key, writer, remoteAddr, transport, closeable)
        try {
            while (true) {
                val line = reader.readLine() ?: break
                if (line.isBlank()) continue
                val obj = JSONObject(line)
                when (obj.optString("type")) {
                    "hello" -> {
                        conn.deviceId = obj.optString("deviceId").ifBlank { key }
                        conn.name = obj.optString("name").ifBlank { "مهمان" }
                        conn.platform = obj.optString("platform", "android")
                        conn.udpPort = obj.optInt("udpListenPort", SyncProtocolConstants.LIVE_UDP_PORT)
                        guests[key] = conn
                        publishGuestsList()

                        val st = _state.value
                        val welcome = JSONObject()
                            .put("type", "welcome")
                            .put("hostId", deviceId)
                            .put("hostName", st.deviceName)
                            .put("hostPlatform", "android")
                            .put("httpPort", SyncProtocolConstants.TRACK_HTTP_PORT)
                            .put("mode", if (st.contentMode == SyncContentMode.LIVE_SYSTEM_AUDIO) "live" else "track")
                            .put("state", JSONObject()
                                .put("isPlaying", st.isPlaying)
                                .put("positionMs", st.positionMs)
                                .put("serverTimeMs", System.currentTimeMillis())
                            )
                        st.currentTrack?.let { t ->
                            welcome.put("track", JSONObject()
                                .put("id", t.id)
                                .put("title", t.title)
                                .put("durationMs", t.durationMs)
                                .put("sizeBytes", t.sizeBytes)
                                .put("mime", t.mime)
                                .put("httpPath", t.httpPath)
                            )
                        }
                        conn.send(welcome)

                        if (st.contentMode == SyncContentMode.LIVE_SYSTEM_AUDIO) {
                            conn.send(JSONObject()
                                .put("type", "live_config")
                                .put("sampleRate", SyncProtocolConstants.LIVE_SAMPLE_RATE)
                                .put("channels", SyncProtocolConstants.LIVE_CHANNELS)
                                .put("frameMs", SyncProtocolConstants.LIVE_FRAME_MS)
                            )
                        } else if (transport == "bluetooth" && st.currentTrack != null && hostTrackFile != null) {
                            streamFileChunksBluetooth(conn, st.currentTrack.id, hostTrackFile!!)
                        }
                    }

                    "ping" -> {
                        val t2 = System.currentTimeMillis()
                        conn.send(
                            JSONObject()
                                .put("type", "pong")
                                .put("seq", obj.optInt("seq"))
                                .put("t1", obj.optLong("t1"))
                                .put("t2", t2)
                                .put("t3", System.currentTimeMillis())
                        )
                    }

                    "rename" -> {
                        val n = obj.optString("name").trim()
                        if (n.isNotEmpty()) {
                            conn.name = n
                            publishGuestsList()
                        }
                    }
                }
            }
        } catch (_: Throwable) {
        } finally {
            guests.remove(key)
            conn.close()
            publishGuestsList()
        }
    }

    private fun streamFileChunksBluetooth(conn: HostGuestConn, trackId: String, file: File) {
        scope.launch(Dispatchers.IO) {
            try {
                val buf = ByteArray(12288)
                file.inputStream().use { input ->
                    var offset = 0L
                    while (true) {
                        val read = input.read(buf)
                        val eof = read < buf.size || read <= 0
                        val b64 = if (read > 0) Base64.encodeToString(buf, 0, read, Base64.NO_WRAP) else ""
                        conn.send(
                            JSONObject()
                                .put("type", "track_chunk")
                                .put("trackId", trackId)
                                .put("offset", offset)
                                .put("eof", eof)
                                .put("data", b64)
                        )
                        if (read > 0) offset += read
                        if (eof) break
                        delay(12)
                    }
                }
            } catch (_: Throwable) {
            }
        }
    }

    private suspend fun acceptHttpTrackLoop() {
        val srv = hostHttpServer ?: return
        while (!srv.isClosed) {
            try {
                val sock = srv.accept()
                scope.launch(Dispatchers.IO) { handleHttpTrackRequest(sock) }
            } catch (_: Throwable) {
                if (srv.isClosed) break
            }
        }
    }

    private fun handleHttpTrackRequest(sock: Socket) {
        sock.use { s ->
            try {
                val reader = BufferedReader(InputStreamReader(s.getInputStream(), Charsets.US_ASCII))
                reader.readLine() ?: return
                var rangeHeader: String? = null
                while (true) {
                    val line = reader.readLine() ?: break
                    if (line.isEmpty()) break
                    if (line.startsWith("Range:", ignoreCase = true)) {
                        rangeHeader = line.substringAfter(':').trim()
                    }
                }

                val file = hostTrackFile
                val out = s.getOutputStream()
                if (file == null || !file.exists()) {
                    out.write("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".toByteArray())
                    return
                }

                val total = file.length()
                var start = 0L
                var end = total - 1
                var partial = false
                if (!rangeHeader.isNullOrBlank() && rangeHeader.startsWith("bytes=")) {
                    val parts = rangeHeader.removePrefix("bytes=").split("-")
                    start = parts[0].toLongOrNull()?.coerceIn(0, total - 1) ?: 0L
                    if (parts.size > 1 && parts[1].isNotBlank()) {
                        end = parts[1].toLongOrNull()?.coerceIn(start, total - 1) ?: (total - 1)
                    }
                    partial = true
                }

                val len = end - start + 1
                val mime = _state.value.currentTrack?.mime ?: "audio/mpeg"
                val hdr = buildString {
                    append(if (partial) "HTTP/1.1 206 Partial Content\r\n" else "HTTP/1.1 200 OK\r\n")
                    append("Content-Type: $mime\r\n")
                    append("Accept-Ranges: bytes\r\n")
                    if (partial) append("Content-Range: bytes $start-$end/$total\r\n")
                    append("Content-Length: $len\r\n")
                    append("Connection: close\r\n\r\n")
                }
                out.write(hdr.toByteArray(Charsets.US_ASCII))

                file.inputStream().use { fs ->
                    if (start > 0) fs.skip(start)
                    val buf = ByteArray(65536)
                    var remaining = len
                    while (remaining > 0) {
                        val toRead = minOf(buf.size.toLong(), remaining).toInt()
                        val read = fs.read(buf, 0, toRead)
                        if (read <= 0) break
                        out.write(buf, 0, read)
                        remaining -= read
                    }
                }
                out.flush()
            } catch (_: Throwable) {
            }
        }
    }

    // ── Guest Operations ────────────────────────────────────────────────────

    fun joinPeer(peer: RadarPeer) {
        if (peer.transport == "bluetooth") {
            joinBluetooth(peer.address, peer.name)
        } else {
            if (!peer.role.equals("host", ignoreCase = true)) {
                _state.update {
                    it.copy(statusMessage = "«${peer.name}» هنوز حالت میزبانی را فعال نکرده است — ابتدا روی آن دستگاه میزبانی را شروع کنید.")
                }
                return
            }
            joinWifi(peer.address, peer.tcpPort)
        }
    }

    fun joinManualIp(ip: String) {
        val clean = ip.trim()
        if (clean.isEmpty()) return
        joinWifi(clean, SyncProtocolConstants.CONTROL_TCP_PORT)
    }

    private fun joinWifi(ip: String, port: Int) {
        stopSessionInternal()
        audioEngine.setGuestLiveDelayMs(_state.value.syncOffsetMs.coerceAtLeast(0))
        clockSyncTracker.reset()
        clockOffsetMs = 0L

        _state.update {
            it.copy(
                role = SyncRole.GUEST,
                connectedHostName = ip,
                connectedHostTransport = "wifi",
                statusMessage = "در حال اتصال به $ip..."
            )
        }
        SyncForegroundService.start(context, "متصل به $ip", useMediaProjection = false)

        guestJob = scope.launch(Dispatchers.IO) {
            var connectedSock: Socket? = null
            var lastError: Throwable? = null
            for (attempt in 1..3) {
                if (!isActive) break
                val candidate = Socket()
                try {
                    candidate.tcpNoDelay = true
                    candidate.connect(InetSocketAddress(ip, port), 3500)
                    connectedSock = candidate
                    break
                } catch (e: Throwable) {
                    try { candidate.close() } catch (_: Throwable) {}
                    lastError = e
                    if (attempt < 3 && (e is ConnectException || e is SocketTimeoutException)) {
                        delay(350)
                        continue
                    }
                    break
                }
            }

            if (connectedSock == null) {
                if (isActive) {
                    val friendly = when (lastError) {
                        is ConnectException -> "اتصال به $ip:$port رد شد — مطمئن شوید روی میزبان حالت میزبانی فعال است و فایروال آن را مسدود نکرده."
                        is SocketTimeoutException -> "پاسخی از $ip:$port دریافت نشد — هر دو دستگاه باید روی یک شبکه وای‌فای یا هات‌اسپات باشند."
                        else -> "اتصال ناموفق بود: ${lastError?.message}"
                    }
                    _state.update { it.copy(statusMessage = friendly) }
                    stopSession()
                }
                return@launch
            }

            try {
                val sock = connectedSock
                val udp = DatagramSocket(0)
                val udpPort = udp.localPort
                val reader = BufferedReader(InputStreamReader(sock.getInputStream(), Charsets.UTF_8))
                val writer = BufferedWriter(OutputStreamWriter(sock.getOutputStream(), Charsets.UTF_8))

                guestTcpSocket = sock
                guestUdpSocket = udp
                guestWriter = writer
                clockSyncTracker.reset()
                clockOffsetMs = 0L

                sendToHost(
                    JSONObject()
                        .put("type", "hello")
                        .put("deviceId", deviceId)
                        .put("name", _state.value.deviceName)
                        .put("platform", "android")
                        .put("transport", "wifi")
                        .put("udpListenPort", udpPort)
                )

                startGuestPingLoop()
                startGuestUdpLoop(udp)
                readGuestControlLoop(reader, ip, "wifi")
            } catch (e: Throwable) {
                if (isActive) {
                    _state.update { it.copy(statusMessage = "اتصال ناموفق بود: ${e.message}") }
                    stopSession()
                }
            }
        }
    }

    @SuppressLint("MissingPermission")
    private fun joinBluetooth(mac: String, displayName: String) {
        stopSessionInternal()
        _state.update {
            it.copy(
                role = SyncRole.GUEST,
                connectedHostName = displayName,
                connectedHostTransport = "bluetooth",
                statusMessage = "در حال اتصال بلوتوث به $displayName..."
            )
        }
        SyncForegroundService.start(context, "اتصال بلوتوث به $displayName", useMediaProjection = false)

        guestJob = scope.launch(Dispatchers.IO) {
            try {
                val bm = context.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager
                val adapter = bm?.adapter ?: throw IllegalStateException("بلوتوث در دسترس نیست")
                val dev = adapter.getRemoteDevice(mac)
                val sock = dev.createRfcommSocketToServiceRecord(
                    UUID.fromString(SyncProtocolConstants.BLUETOOTH_SERVICE_UUID)
                )
                sock.connect()

                val reader = BufferedReader(InputStreamReader(sock.inputStream, Charsets.UTF_8))
                val writer = BufferedWriter(OutputStreamWriter(sock.outputStream, Charsets.UTF_8))
                guestBtSocket = sock
                guestWriter = writer
                clockSyncTracker.reset()
                clockOffsetMs = 0L

                sendToHost(
                    JSONObject()
                        .put("type", "hello")
                        .put("deviceId", deviceId)
                        .put("name", _state.value.deviceName)
                        .put("platform", "android")
                        .put("transport", "bluetooth")
                )

                startGuestPingLoop()
                readGuestControlLoop(reader, mac, "bluetooth")
            } catch (e: Throwable) {
                if (isActive) {
                    _state.update { it.copy(statusMessage = "اتصال بلوتوث برقرار نشد: ${e.message}") }
                    stopSession()
                }
            }
        }
    }

    private fun startGuestPingLoop() {
        guestPingJob?.cancel()
        guestPingJob = scope.launch(Dispatchers.IO) {
            repeat(5) {
                if (!isActive) return@launch
                sendGuestPing()
                delay(120)
            }
            while (isActive) {
                delay(4000)
                sendGuestPing()
            }
        }
    }

    private fun sendGuestPing() {
        val seq = pingSeq.incrementAndGet()
        sendToHost(
            JSONObject()
                .put("type", "ping")
                .put("seq", seq)
                .put("t1", System.currentTimeMillis())
        )
    }

    private fun startGuestUdpLoop(udp: DatagramSocket) {
        guestUdpJob?.cancel()
        guestUdpJob = scope.launch(Dispatchers.IO) {
            val buf = ByteArray(2048)
            val pkt = DatagramPacket(buf, buf.size)
            while (isActive && !udp.isClosed) {
                try {
                    udp.receive(pkt)
                    val unpacked = LiveAudioPacket.unpack(pkt.data, pkt.length) ?: continue
                    audioEngine.writeLivePcm(unpacked.pcm16Bytes)
                } catch (_: Throwable) {
                    if (udp.isClosed) break
                }
            }
        }
    }

    private suspend fun readGuestControlLoop(reader: BufferedReader, hostAddr: String, transport: String) {
        try {
            while (true) {
                val line = reader.readLine() ?: break
                if (line.isBlank()) continue
                val obj = JSONObject(line)
                when (obj.optString("type")) {
                    "welcome" -> {
                        val modeStr = obj.optString("mode", "track")
                        val cMode = if (modeStr == "live") SyncContentMode.LIVE_SYSTEM_AUDIO else SyncContentMode.TRACK
                        val trackObj = obj.optJSONObject("track")
                        val trackInfo = trackObj?.let { parseTrackInfo(it) }
                        val stateObj = obj.optJSONObject("state")
                        val httpPort = obj.optInt("httpPort", SyncProtocolConstants.TRACK_HTTP_PORT)

                        _state.update {
                            it.copy(
                                connectedHostName = obj.optString("hostName").ifBlank { hostAddr },
                                connectedHostPlatform = obj.optString("hostPlatform", "windows"),
                                contentMode = cMode,
                                currentTrack = trackInfo,
                                statusMessage = "متصل شد و همگام است"
                            )
                        }

                        if (cMode == SyncContentMode.LIVE_SYSTEM_AUDIO) {
                            audioEngine.startLiveReceiver()
                        } else if (trackInfo != null && transport == "wifi") {
                            downloadGuestTrack(hostAddr, httpPort, trackInfo, stateObj)
                        }
                    }

                    "pong" -> {
                        val t4 = System.currentTimeMillis()
                        val sample = ClockSync.compute(
                            t1 = obj.optLong("t1"),
                            t2 = obj.optLong("t2"),
                            t3 = obj.optLong("t3"),
                            t4 = t4
                        )
                        clockOffsetMs = clockSyncTracker.addSample(sample)
                        _state.update { it.copy(rttMs = sample.rttMs.toInt(), clockOffsetMs = clockOffsetMs) }
                    }

                    "track_meta" -> {
                        val t = obj.optJSONObject("track")?.let { parseTrackInfo(it) } ?: continue
                        _state.update { it.copy(contentMode = SyncContentMode.TRACK, currentTrack = t, isPlaying = false) }
                        if (transport == "wifi") {
                            downloadGuestTrack(hostAddr, SyncProtocolConstants.TRACK_HTTP_PORT, t, null)
                        }
                    }

                    "track_chunk" -> handleBluetoothTrackChunk(obj)

                    "live_config" -> {
                        _state.update { it.copy(contentMode = SyncContentMode.LIVE_SYSTEM_AUDIO) }
                        audioEngine.startLiveReceiver()
                    }

                    "play_at", "seek_at" -> {
                        val pos = obj.optLong("positionMs", 0L)
                        val serverMs = obj.optLong("serverTimeMs", System.currentTimeMillis())
                        guestAnchorPosMs = pos
                        guestAnchorServerMs = serverMs
                        val localTarget = serverMs - clockOffsetMs + _state.value.syncOffsetMs
                        _state.update { it.copy(isPlaying = true, positionMs = pos) }
                        guestTrackFile?.let { file ->
                            audioEngine.scheduleTrackPlayFile(scope, file, pos, localTarget)
                        }
                    }

                    "pause" -> {
                        val pos = obj.optLong("positionMs", 0L)
                        guestAnchorPosMs = pos
                        audioEngine.stopTrackPlayer()
                        _state.update { it.copy(isPlaying = false, positionMs = pos) }
                    }

                    "sync_pulse" -> {
                        val serverMs = obj.optLong("serverTimeMs", System.currentTimeMillis())
                        val localTarget = serverMs - clockOffsetMs + _state.value.syncOffsetMs
                        audioEngine.scheduleSyncPulse(scope, localTarget)
                    }
                }
            }
        } catch (_: Throwable) {
        } finally {
            if (_state.value.role == SyncRole.GUEST) {
                _state.update { it.copy(statusMessage = "ارتباط با میزبان قطع شد") }
                stopSession()
            }
        }
    }

    private fun downloadGuestTrack(ip: String, httpPort: Int, track: SyncTrackInfo, stateObj: JSONObject?) {
        scope.launch(Dispatchers.IO) {
            try {
                val outFile = File(context.cacheDir, "guest_${track.id}.mp3")
                val conn = (URL("http://$ip:$httpPort${track.httpPath}").openConnection() as HttpURLConnection).apply {
                    connectTimeout = 8000
                    readTimeout = 30000
                }
                conn.inputStream.use { inp ->
                    FileOutputStream(outFile).use { out -> inp.copyTo(out) }
                }
                guestTrackFile = outFile

                // Refresh NTP pings on idle link after HTTP transfer finishes
                repeat(3) {
                    sendGuestPing()
                    delay(80)
                }

                if (stateObj != null && stateObj.optBoolean("isPlaying", false)) {
                    val serverElapsed = ((System.currentTimeMillis() + clockOffsetMs) - stateObj.optLong("serverTimeMs")).coerceAtLeast(0L)
                    val targetPos = stateObj.optLong("positionMs", 0L) + serverElapsed + 400L
                    val localTarget = System.currentTimeMillis() + 400L + _state.value.syncOffsetMs
                    guestAnchorPosMs = targetPos
                    guestAnchorServerMs = System.currentTimeMillis() + clockOffsetMs + 400L
                    _state.update { it.copy(isPlaying = true, positionMs = targetPos) }
                    audioEngine.scheduleTrackPlayFile(scope, outFile, targetPos, localTarget)
                }
            } catch (e: Throwable) {
                _state.update { it.copy(statusMessage = "خطا در دریافت آهنگ: ${e.message}") }
            }
        }
    }

    private fun handleBluetoothTrackChunk(obj: JSONObject) {
        val tid = obj.optString("trackId")
        if (tid.isBlank()) return
        try {
            val file = File(context.cacheDir, "guest_bt_$tid.mp3")
            if (btTrackId != tid) {
                btTrackStream?.close()
                btTrackStream = FileOutputStream(file)
                btTrackId = tid
            }
            val b64 = obj.optString("data")
            if (b64.isNotEmpty()) {
                val bytes = Base64.decode(b64, Base64.DEFAULT)
                btTrackStream?.write(bytes)
            }
            if (obj.optBoolean("eof", false)) {
                btTrackStream?.close()
                btTrackStream = null
                guestTrackFile = file
            }
        } catch (_: Throwable) {
        }
    }

    fun setSyncOffsetMs(offsetMs: Int) {
        val clamped = offsetMs.coerceIn(-1000, 1000)
        aliasStore.setSyncOffsetMs(clamped)
        _state.update { it.copy(syncOffsetMs = clamped) }

        val nonNeg = clamped.coerceAtLeast(0)
        hostLiveDelayLine.setDelayMs(nonNeg)
        audioEngine.setGuestLiveDelayMs(nonNeg)

        val st = _state.value
        if (st.contentMode == SyncContentMode.TRACK && st.isPlaying) {
            if (st.role == SyncRole.HOST) {
                val refPosMs = anchorPositionMs + (System.currentTimeMillis() - anchorServerTimeMs).coerceAtLeast(0L)
                val desiredMs = (refPosMs - clamped).coerceAtLeast(0L)
                audioEngine.realignTrackPosition(scope, desiredMs)
            } else if (st.role == SyncRole.GUEST) {
                val nowServerMs = System.currentTimeMillis() + clockOffsetMs
                val refPosMs = guestAnchorPosMs + (nowServerMs - guestAnchorServerMs).coerceAtLeast(0L)
                val desiredMs = (refPosMs - clamped).coerceAtLeast(0L)
                audioEngine.realignTrackPosition(scope, desiredMs)
            }
        }
    }

    fun setGuestVolume(percent: Int) {
        val clamped = percent.coerceIn(0, 120)
        _state.update { it.copy(guestVolumePercent = clamped) }
        audioEngine.setVolume(clamped, _state.value.guestMuted)
    }

    fun setGuestMuted(muted: Boolean) {
        _state.update { it.copy(guestMuted = muted) }
        audioEngine.setVolume(_state.value.guestVolumePercent, muted)
    }

    fun stopSession() {
        stopSessionInternal()
        SyncForegroundService.stop(context)
        radar.triggerImmediateRefresh(scope)
    }

    private fun stopSessionInternal() {
        hostProgressJob?.cancel()
        hostProgressJob = null
        guestJob?.cancel()
        guestPingJob?.cancel()
        guestUdpJob?.cancel()
        guestJob = null
        guestPingJob = null
        guestUdpJob = null

        audioEngine.stopAll()
        hostLiveDelayLine.clear()
        clockSyncTracker.reset()
        guestAnchorPosMs = 0L
        guestAnchorServerMs = 0L

        try { hostControlServer?.close() } catch (_: Throwable) {}
        try { hostHttpServer?.close() } catch (_: Throwable) {}
        try { hostBtServer?.close() } catch (_: Throwable) {}
        try { hostUdpSender?.close() } catch (_: Throwable) {}
        hostControlServer = null
        hostHttpServer = null
        hostBtServer = null
        hostUdpSender = null

        guests.values.forEach { it.close() }
        guests.clear()

        try { guestWriter?.close() } catch (_: Throwable) {}
        try { guestTcpSocket?.close() } catch (_: Throwable) {}
        try { guestBtSocket?.close() } catch (_: Throwable) {}
        try { guestUdpSocket?.close() } catch (_: Throwable) {}
        try { btTrackStream?.close() } catch (_: Throwable) {}
        guestWriter = null
        guestTcpSocket = null
        guestBtSocket = null
        guestUdpSocket = null
        btTrackStream = null

        _state.update {
            it.copy(
                role = SyncRole.IDLE,
                isPlaying = false,
                positionMs = 0L,
                currentTrack = null,
                connectedHostName = null,
                connectedHostPlatform = null,
                connectedHostTransport = null,
                rttMs = 0,
                guests = emptyList()
            )
        }
    }

    private fun copyUriToTempTrackFile(uri: Uri): File? {
        return try {
            val out = File(context.cacheDir, "host_track_${System.currentTimeMillis()}.audio")
            context.contentResolver.openInputStream(uri)?.use { inp ->
                FileOutputStream(out).use { fos -> inp.copyTo(fos) }
            } ?: return null
            out
        } catch (_: Throwable) {
            null
        }
    }

    private fun parseTrackInfo(obj: JSONObject): SyncTrackInfo {
        return SyncTrackInfo(
            id = obj.optString("id"),
            title = obj.optString("title", "آهنگ"),
            durationMs = obj.optLong("durationMs", 0L),
            sizeBytes = obj.optLong("sizeBytes", 0L),
            mime = obj.optString("mime", "audio/mpeg"),
            httpPath = obj.optString("httpPath", "/track")
        )
    }

    private fun buildSelfBeacon(): JSONObject {
        val st = _state.value
        val roleStr = when (st.role) {
            SyncRole.HOST -> "host"
            SyncRole.GUEST -> "guest"
            SyncRole.IDLE -> "idle"
        }
        val modeStr = if (st.role == SyncRole.HOST) {
            if (st.contentMode == SyncContentMode.LIVE_SYSTEM_AUDIO) "live" else "track"
        } else "idle"

        return JSONObject()
            .put("proto", SyncProtocolConstants.PROTOCOL_ID)
            .put("deviceId", deviceId)
            .put("name", st.deviceName)
            .put("platform", "android")
            .put("role", roleStr)
            .put("mode", modeStr)
            .put("tcpPort", SyncProtocolConstants.CONTROL_TCP_PORT)
            .put("httpPort", SyncProtocolConstants.TRACK_HTTP_PORT)
            .put("udpPort", SyncProtocolConstants.LIVE_UDP_PORT)
            .put("trackTitle", st.currentTrack?.title ?: "")
            .put("isPlaying", st.isPlaying)
    }

    private fun publishGuestsList() {
        val list = guests.values.map {
            ConnectedGuestInfo(it.deviceId, it.name, it.platform, it.transport, it.rttMs)
        }
        _state.update { it.copy(guests = list) }
    }

    private fun broadcastToGuests(msg: JSONObject) {
        guests.values.forEach { it.send(msg) }
    }

    private fun sendToHost(msg: JSONObject) {
        scope.launch(Dispatchers.IO) {
            try {
                guestWriter?.apply {
                    write(msg.toString())
                    write("\n")
                    flush()
                }
            } catch (_: Throwable) {
            }
        }
    }

    fun destroy() {
        stopSessionInternal()
        radar.stop()
    }

    private class HostGuestConn(
        val key: String,
        private val writer: BufferedWriter,
        val remoteAddress: InetAddress?,
        val transport: String,
        private val closeFn: () -> Unit
    ) {
        var deviceId: String = ""
        var name: String = ""
        var platform: String = "android"
        var udpPort: Int = SyncProtocolConstants.LIVE_UDP_PORT
        var rttMs: Int = 0

        @Synchronized
        fun send(obj: JSONObject) {
            try {
                writer.write(obj.toString())
                writer.write("\n")
                writer.flush()
            } catch (_: Throwable) {
            }
        }

        fun close() {
            try { writer.close() } catch (_: Throwable) {}
            closeFn()
        }
    }
}
