package ir.khs.dualsound.sync

import android.annotation.SuppressLint
import android.bluetooth.BluetoothManager
import android.content.Context
import android.net.wifi.WifiManager
import ir.khs.dualsound.model.RadarPeer
import ir.khs.dualsound.model.SyncProtocolConstants
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.Inet4Address
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.NetworkInterface
import java.util.concurrent.ConcurrentHashMap

class RadarDiscovery(
    private val context: Context,
    private val selfDeviceId: String,
    private val beaconProvider: () -> JSONObject,
    private val onPeersChanged: (List<RadarPeer>) -> Unit
) {
    private val peers = ConcurrentHashMap<String, RadarPeer>()
    private var multicastLock: WifiManager.MulticastLock? = null
    private var listenSocket: DatagramSocket? = null
    private var sendSocket: DatagramSocket? = null
    private var listenJob: Job? = null
    private var broadcastJob: Job? = null
    private var btScanJob: Job? = null

    @Volatile
    private var bluetoothScanActive = false

    fun isBluetoothAvailable(): Boolean {
        return try {
            val bm = context.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager
            bm?.adapter != null
        } catch (_: Throwable) {
            false
        }
    }

    fun start(scope: CoroutineScope) {
        if (listenJob != null) return

        try {
            val wifi = context.applicationContext.getSystemService(Context.WIFI_SERVICE) as? WifiManager
            multicastLock = wifi?.createMulticastLock("khs_dualsound_radar")?.apply {
                setReferenceCounted(false)
                acquire()
            }
        } catch (_: Throwable) {
        }

        try {
            listenSocket = DatagramSocket(null).apply {
                reuseAddress = true
                broadcast = true
                bind(InetSocketAddress(SyncProtocolConstants.DISCOVERY_UDP_PORT))
            }
            sendSocket = DatagramSocket().apply { broadcast = true }
        } catch (_: Throwable) {
        }

        listenJob = scope.launch(Dispatchers.IO) {
            val buf = ByteArray(4096)
            val packet = DatagramPacket(buf, buf.size)
            while (isActive && listenSocket != null && !listenSocket!!.isClosed) {
                try {
                    listenSocket!!.receive(packet)
                    val jsonStr = String(packet.data, 0, packet.length, Charsets.UTF_8)
                    val obj = JSONObject(jsonStr)
                    if (obj.optString("proto") != SyncProtocolConstants.PROTOCOL_ID) continue
                    val devId = obj.optString("deviceId")
                    if (devId.isBlank() || devId.equals(selfDeviceId, ignoreCase = true)) continue

                    val remoteIp = packet.address?.hostAddress ?: continue
                    val key = "wifi:$devId"
                    val peer = RadarPeer(
                        deviceId = devId,
                        name = obj.optString("name").ifBlank { remoteIp },
                        platform = obj.optString("platform", "android"),
                        role = obj.optString("role", "idle"),
                        mode = obj.optString("mode", "idle"),
                        transport = "wifi",
                        address = remoteIp,
                        tcpPort = obj.optInt("tcpPort", SyncProtocolConstants.CONTROL_TCP_PORT),
                        httpPort = obj.optInt("httpPort", SyncProtocolConstants.TRACK_HTTP_PORT),
                        udpPort = obj.optInt("udpPort", SyncProtocolConstants.LIVE_UDP_PORT),
                        trackTitle = obj.optString("trackTitle").ifBlank { null },
                        isPlaying = obj.optBoolean("isPlaying", false),
                        lastSeenUtcMs = System.currentTimeMillis()
                    )

                    val prev = peers[key]
                    peers[key] = peer
                    if (prev == null || prev.name != peer.name || prev.role != peer.role ||
                        prev.mode != peer.mode || prev.isPlaying != peer.isPlaying || prev.trackTitle != peer.trackTitle
                    ) {
                        emitSortedPeers()
                    }
                } catch (_: Throwable) {
                    if (!isActive) break
                }
            }
        }

        broadcastJob = scope.launch(Dispatchers.IO) {
            while (isActive) {
                sendBeaconOnce()
                pruneStalePeers()
                delay(1500)
            }
        }

        btScanJob = scope.launch(Dispatchers.IO) {
            while (isActive) {
                if (bluetoothScanActive) {
                    scanPairedBluetooth()
                }
                delay(7000)
            }
        }
    }

    fun setBluetoothScanActive(active: Boolean, scope: CoroutineScope) {
        bluetoothScanActive = active
        if (active) {
            scope.launch(Dispatchers.IO) { scanPairedBluetooth() }
        } else {
            var changed = false
            peers.keys.filter { it.startsWith("bt:") }.forEach {
                if (peers.remove(it) != null) changed = true
            }
            if (changed) emitSortedPeers()
        }
    }

    fun triggerImmediateRefresh(scope: CoroutineScope) {
        scope.launch(Dispatchers.IO) {
            sendBeaconOnce()
            if (bluetoothScanActive) scanPairedBluetooth()
        }
    }

    @SuppressLint("MissingPermission")
    private fun scanPairedBluetooth() {
        try {
            val bm = context.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager
            val adapter = bm?.adapter ?: return
            val bonded = adapter.bondedDevices ?: return
            val now = System.currentTimeMillis()
            var changed = false
            for (d in bonded) {
                val mac = d.address ?: continue
                val key = "bt:$mac"
                val name = d.name ?: mac
                val peer = RadarPeer(
                    deviceId = key,
                    name = name,
                    platform = "android",
                    role = "host",
                    mode = "track",
                    transport = "bluetooth",
                    address = mac,
                    lastSeenUtcMs = now
                )
                if (!peers.containsKey(key)) changed = true
                peers[key] = peer
            }
            if (changed) emitSortedPeers()
        } catch (_: SecurityException) {
        } catch (_: Throwable) {
        }
    }

    private fun sendBeaconOnce() {
        val sock = sendSocket ?: return
        if (sock.isClosed) return
        try {
            val data = beaconProvider().toString().toByteArray(Charsets.UTF_8)
            val targets = HashSet<InetAddress>()
            targets.add(InetAddress.getByName("255.255.255.255"))
            try {
                val interfaces = NetworkInterface.getNetworkInterfaces()
                while (interfaces.hasMoreElements()) {
                    val ni = interfaces.nextElement()
                    if (!ni.isUp || ni.isLoopback) continue
                    for (ia in ni.interfaceAddresses) {
                        val bcast = ia.broadcast
                        if (bcast is Inet4Address) targets.add(bcast)
                    }
                }
            } catch (_: Throwable) {
            }

            for (ip in targets) {
                try {
                    sock.send(DatagramPacket(data, data.size, ip, SyncProtocolConstants.DISCOVERY_UDP_PORT))
                } catch (_: Throwable) {
                }
            }
        } catch (_: Throwable) {
        }
    }

    private fun pruneStalePeers() {
        val now = System.currentTimeMillis()
        var pruned = false
        val it = peers.entries.iterator()
        while (it.hasNext()) {
            val entry = it.next()
            val maxAge = if (entry.value.transport == "bluetooth") 20_000L else 6_500L
            if (now - entry.value.lastSeenUtcMs > maxAge) {
                it.remove()
                pruned = true
            }
        }
        if (pruned) emitSortedPeers()
    }

    fun getCurrentPeers(): List<RadarPeer> {
        return peers.values
            .sortedWith(compareByDescending<RadarPeer> { it.role == "host" }.thenBy { it.name })
    }

    private fun emitSortedPeers() {
        onPeersChanged(getCurrentPeers())
    }

    fun getLocalIpv4Addresses(): List<String> {
        val ips = mutableListOf<String>()
        try {
            val interfaces = NetworkInterface.getNetworkInterfaces()
            while (interfaces.hasMoreElements()) {
                val ni = interfaces.nextElement()
                if (!ni.isUp || ni.isLoopback) continue
                val addrs = ni.inetAddresses
                while (addrs.hasMoreElements()) {
                    val addr = addrs.nextElement()
                    if (addr is Inet4Address && !addr.isLoopbackAddress) {
                        addr.hostAddress?.let { ips.add(it) }
                    }
                }
            }
        } catch (_: Throwable) {
        }
        return ips.distinct()
    }

    fun stop() {
        listenJob?.cancel()
        broadcastJob?.cancel()
        btScanJob?.cancel()
        listenJob = null
        broadcastJob = null
        btScanJob = null
        try { listenSocket?.close() } catch (_: Throwable) {}
        try { sendSocket?.close() } catch (_: Throwable) {}
        try {
            if (multicastLock?.isHeld == true) multicastLock?.release()
        } catch (_: Throwable) {
        }
    }
}
