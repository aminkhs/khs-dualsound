package ir.khs.dualsound.model

enum class SyncRole { IDLE, HOST, GUEST }
enum class SyncContentMode { TRACK, LIVE_SYSTEM_AUDIO }
enum class SyncTransportMode { WIFI, BLUETOOTH }

data class RadarPeer(
    val deviceId: String,
    val name: String,
    val platform: String,     // "android" | "windows"
    val role: String,         // "host" | "guest" | "idle"
    val mode: String,         // "track" | "live" | "idle"
    val transport: String,    // "wifi" | "bluetooth"
    val address: String,      // IP or Bluetooth MAC
    val tcpPort: Int = 48621,
    val httpPort: Int = 48622,
    val udpPort: Int = 48623,
    val trackTitle: String? = null,
    val isPlaying: Boolean = false,
    val lastSeenUtcMs: Long = System.currentTimeMillis()
)

data class ConnectedGuestInfo(
    val deviceId: String,
    val name: String,
    val platform: String,
    val transport: String,
    val rttMs: Int = 0
)

data class SyncTrackInfo(
    val id: String,
    val title: String,
    val durationMs: Long,
    val sizeBytes: Long,
    val mime: String,
    val httpPath: String = "/track"
)

data class SyncUiState(
    val deviceId: String = "",
    val deviceName: String = "",
    val isDarkTheme: Boolean = false,
    val transport: SyncTransportMode = SyncTransportMode.WIFI,
    val role: SyncRole = SyncRole.IDLE,
    val contentMode: SyncContentMode = SyncContentMode.TRACK,
    val isPlaying: Boolean = false,
    val positionMs: Long = 0L,
    val syncOffsetMs: Int = 0,
    val guestVolumePercent: Int = 100,
    val guestMuted: Boolean = false,
    val rttMs: Int = 0,
    val clockOffsetMs: Long = 0L,
    val bluetoothAvailable: Boolean = false,
    val localIps: List<String> = emptyList(),
    val currentTrack: SyncTrackInfo? = null,
    val connectedHostName: String? = null,
    val connectedHostPlatform: String? = null,
    val connectedHostTransport: String? = null,
    val radarPeers: List<RadarPeer> = emptyList(),
    val guests: List<ConnectedGuestInfo> = emptyList(),
    val statusMessage: String? = null
)

object SyncProtocolConstants {
    const val PROTOCOL_ID = "khs-sync-v1"
    const val DISCOVERY_UDP_PORT = 48620
    const val CONTROL_TCP_PORT = 48621
    const val TRACK_HTTP_PORT = 48622
    const val LIVE_UDP_PORT = 48623
    const val BLUETOOTH_SERVICE_UUID = "7D9E4A21-3C45-4C91-9B42-8872E5A9E412"
    const val BLUETOOTH_SERVICE_NAME = "KHS DualSound Sync"

    const val LIVE_SAMPLE_RATE = 48000
    const val LIVE_CHANNELS = 2
    const val LIVE_FRAME_MS = 5
    const val LIVE_FRAMES_PER_PACKET = 240
    const val LIVE_HEADER_BYTES = 20
    const val LIVE_PAYLOAD_BYTES = LIVE_FRAMES_PER_PACKET * LIVE_CHANNELS * 2
    const val LIVE_PACKET_BYTES = LIVE_HEADER_BYTES + LIVE_PAYLOAD_BYTES
}
