package ir.khs.dualsound

import android.Manifest
import android.app.Activity
import android.content.Context
import android.content.pm.PackageManager
import android.media.projection.MediaProjectionManager
import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.core.content.ContextCompat
import ir.khs.dualsound.sync.SyncCoordinator
import ir.khs.dualsound.ui.screens.MainScreen
import ir.khs.dualsound.ui.theme.KhsDualSoundTheme

class MainActivity : ComponentActivity() {
    private lateinit var coordinator: SyncCoordinator

    private val trackPickerLauncher = registerForActivityResult(
        ActivityResultContracts.OpenDocument()
    ) { uri ->
        if (uri != null) {
            coordinator.startTrackHostWithUri(uri)
        }
    }

    private val mediaProjectionLauncher = registerForActivityResult(
        ActivityResultContracts.StartActivityForResult()
    ) { res ->
        if (res.resultCode == Activity.RESULT_OK && res.data != null) {
            val mgr = getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
            val projection = mgr.getMediaProjection(res.resultCode, res.data!!)
            if (projection != null) {
                coordinator.startLiveSystemHost(projection)
            }
        }
    }

    private val permissionLauncher = registerForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions()
    ) { _ ->
        coordinator.refreshRadar()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        coordinator = SyncCoordinator(applicationContext)
        requestMissingRuntimePermissions()

        setContent {
            val uiState by coordinator.state.collectAsState()
            KhsDualSoundTheme(darkTheme = uiState.isDarkTheme) {
                MainScreen(
                    state = uiState,
                    onToggleTheme = { coordinator.toggleTheme() },
                    onSetTransport = { coordinator.setTransport(it) },
                    onRefreshRadar = { coordinator.refreshRadar() },
                    onRenameDevice = { coordinator.renameDevice(it) },
                    onPickTrackAndHost = { trackPickerLauncher.launch(arrayOf("audio/*")) },
                    onRequestLiveSystemHost = { startLiveCaptureFlow() },
                    onStopSession = { coordinator.stopSession() },
                    onPlayOrResume = { coordinator.hostPlayOrResume() },
                    onPause = { coordinator.hostPause() },
                    onSeek = { coordinator.hostSeek(it) },
                    onSyncPulse = { coordinator.triggerSyncPulse() },
                    onJoinPeer = { coordinator.joinPeer(it) },
                    onJoinManualIp = { coordinator.joinManualIp(it) },
                    onSetOffsetMs = { coordinator.setSyncOffsetMs(it) },
                    onSetVolume = { coordinator.setGuestVolume(it) },
                    onToggleMute = { coordinator.setGuestMuted(!uiState.guestMuted) },
                    onDismissStatus = { coordinator.clearStatusMessage() }
                )
            }
        }
    }

    private fun startLiveCaptureFlow() {
        val mgr = getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        mediaProjectionLauncher.launch(mgr.createScreenCaptureIntent())
    }

    private fun requestMissingRuntimePermissions() {
        val needed = mutableListOf<String>()
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
            ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) {
            needed.add(Manifest.permission.POST_NOTIFICATIONS)
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            if (ContextCompat.checkSelfPermission(this, Manifest.permission.BLUETOOTH_CONNECT) != PackageManager.PERMISSION_GRANTED) {
                needed.add(Manifest.permission.BLUETOOTH_CONNECT)
            }
            if (ContextCompat.checkSelfPermission(this, Manifest.permission.BLUETOOTH_SCAN) != PackageManager.PERMISSION_GRANTED) {
                needed.add(Manifest.permission.BLUETOOTH_SCAN)
            }
        }
        if (ContextCompat.checkSelfPermission(this, Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            needed.add(Manifest.permission.RECORD_AUDIO)
        }
        if (needed.isNotEmpty()) {
            permissionLauncher.launch(needed.toTypedArray())
        }
    }

    override fun onDestroy() {
        super.onDestroy()
        if (isFinishing) {
            coordinator.destroy()
        }
    }
}
