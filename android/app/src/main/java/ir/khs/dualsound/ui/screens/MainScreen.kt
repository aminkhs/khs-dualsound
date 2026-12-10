package ir.khs.dualsound.ui.screens

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Bluetooth
import androidx.compose.material.icons.rounded.DarkMode
import androidx.compose.material.icons.rounded.GraphicEq
import androidx.compose.material.icons.rounded.LightMode
import androidx.compose.material.icons.rounded.MusicNote
import androidx.compose.material.icons.rounded.Pause
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.Stop
import androidx.compose.material.icons.rounded.VolumeOff
import androidx.compose.material.icons.rounded.VolumeUp
import androidx.compose.material.icons.rounded.Wifi
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ir.khs.dualsound.model.RadarPeer
import ir.khs.dualsound.model.SyncContentMode
import ir.khs.dualsound.model.SyncRole
import ir.khs.dualsound.model.SyncTransportMode
import ir.khs.dualsound.model.SyncUiState
import ir.khs.dualsound.ui.components.RadarCanvas
import ir.khs.dualsound.ui.theme.KhsColors

@Composable
fun MainScreen(
    state: SyncUiState,
    onToggleTheme: () -> Unit,
    onSetTransport: (SyncTransportMode) -> Unit,
    onRefreshRadar: () -> Unit,
    onRenameDevice: (String) -> Unit,
    onPickTrackAndHost: () -> Unit,
    onRequestLiveSystemHost: () -> Unit,
    onStopSession: () -> Unit,
    onPlayOrResume: () -> Unit,
    onPause: () -> Unit,
    onSeek: (Long) -> Unit,
    onSyncPulse: () -> Unit,
    onJoinPeer: (RadarPeer) -> Unit,
    onJoinManualIp: (String) -> Unit,
    onSetOffsetMs: (Int) -> Unit,
    onSetVolume: (Int) -> Unit,
    onToggleMute: () -> Unit,
    onDismissStatus: () -> Unit
) {
    val snackbarHostState = remember { SnackbarHostState() }
    var showRenameDialog by remember { mutableStateOf(false) }
    var renameInput by remember { mutableStateOf(state.deviceName) }
    var showManualIpDialog by remember { mutableStateOf(false) }
    var manualIpInput by remember { mutableStateOf("") }

    LaunchedEffect(state.statusMessage) {
        val msg = state.statusMessage
        if (!msg.isNullOrBlank()) {
            snackbarHostState.showSnackbar(msg)
            onDismissStatus()
        }
    }

    Scaffold(
        containerColor = MaterialTheme.colorScheme.background,
        snackbarHost = { SnackbarHost(snackbarHostState) },
        topBar = {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .statusBarsPadding()
                    .padding(horizontal = 16.dp, vertical = 12.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(12.dp))
                            .background(KhsColors.Ink)
                            .padding(horizontal = 12.dp, vertical = 6.dp)
                    ) {
                        Text(
                            text = "khs.",
                            color = KhsColors.Lime,
                            fontWeight = FontWeight.ExtraBold,
                            fontSize = 18.sp
                        )
                    }
                    Column {
                        Text(
                            text = "صدای دوگانه",
                            style = MaterialTheme.typography.titleMedium
                        )
                        Text(
                            text = "همگام‌سازی موبایل و ویندوز",
                            style = MaterialTheme.typography.labelSmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                    }
                }

                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Surface(
                        onClick = onRefreshRadar,
                        shape = RoundedCornerShape(999.dp),
                        color = MaterialTheme.colorScheme.surface,
                        border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Refresh,
                            contentDescription = "اسکن مجدد",
                            modifier = Modifier.padding(10.dp).size(20.dp)
                        )
                    }
                    Surface(
                        onClick = onToggleTheme,
                        shape = RoundedCornerShape(999.dp),
                        color = MaterialTheme.colorScheme.surface,
                        border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline)
                    ) {
                        Icon(
                            imageVector = if (state.isDarkTheme) Icons.Rounded.LightMode else Icons.Rounded.DarkMode,
                            contentDescription = "تغییر تم",
                            modifier = Modifier.padding(10.dp).size(20.dp)
                        )
                    }
                }
            }
        }
    ) { padding ->
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding)
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 16.dp, vertical = 8.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp)
        ) {
            // Transport Switch Pill (Wi-Fi / Hotspot default vs Bluetooth)
            Surface(
                shape = RoundedCornerShape(28.dp),
                color = MaterialTheme.colorScheme.surface,
                border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline)
            ) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(10.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    TransportChip(
                        selected = state.transport == SyncTransportMode.WIFI,
                        label = "وای‌فای / هات‌اسپات",
                        icon = Icons.Rounded.Wifi,
                        onClick = { onSetTransport(SyncTransportMode.WIFI) },
                        modifier = Modifier.weight(1f)
                    )
                    TransportChip(
                        selected = state.transport == SyncTransportMode.BLUETOOTH,
                        label = "بلوتوث",
                        icon = Icons.Rounded.Bluetooth,
                        enabled = state.bluetoothAvailable,
                        onClick = { onSetTransport(SyncTransportMode.BLUETOOTH) },
                        modifier = Modifier.weight(1f)
                    )
                }
            }

            // SHAREit-Style Dark Radar + LocalSend-Style Default Alias + Rename Below
            RadarCanvas(
                selfName = state.deviceName,
                peers = state.radarPeers,
                localIp = state.localIps.firstOrNull(),
                onRenameClick = {
                    renameInput = state.deviceName
                    showRenameDialog = true
                },
                onPeerClick = onJoinPeer
            )

            // Role-Specific Controls
            when (state.role) {
                SyncRole.IDLE -> {
                    Surface(
                        shape = RoundedCornerShape(28.dp),
                        color = KhsColors.Mint
                    ) {
                        Column(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(20.dp),
                            verticalArrangement = Arrangement.spacedBy(12.dp)
                        ) {
                            Text(
                                text = "میزبانی پخش همزمان (Host)",
                                color = KhsColors.MintInk,
                                style = MaterialTheme.typography.titleMedium
                            )
                            Text(
                                text = "یک آهنگ انتخاب کنید یا صدای گوشی را زنده روی گوشی‌های دیگر و ویندوز پخش کنید.",
                                color = KhsColors.MintInk.copy(alpha = 0.85f),
                                style = MaterialTheme.typography.bodyMedium
                            )
                            Button(
                                onClick = onPickTrackAndHost,
                                shape = RoundedCornerShape(999.dp),
                                colors = ButtonDefaults.buttonColors(
                                    containerColor = KhsColors.Ink,
                                    contentColor = KhsColors.Lime
                                ),
                                modifier = Modifier.fillMaxWidth().height(50.dp)
                            ) {
                                Icon(Icons.Rounded.MusicNote, contentDescription = null)
                                Spacer(Modifier.width(8.dp))
                                Text("انتخاب آهنگ و میزبانی")
                            }

                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.spacedBy(8.dp)
                            ) {
                                OutlinedButton(
                                    onClick = onRequestLiveSystemHost,
                                    shape = RoundedCornerShape(999.dp),
                                    border = BorderStroke(1.dp, KhsColors.MintInk.copy(alpha = 0.35f)),
                                    modifier = Modifier.weight(1f).height(48.dp)
                                ) {
                                    Text("صدای زنده گوشی", color = KhsColors.MintInk, fontSize = 13.sp)
                                }
                                OutlinedButton(
                                    onClick = { showManualIpDialog = true },
                                    shape = RoundedCornerShape(999.dp),
                                    border = BorderStroke(1.dp, KhsColors.MintInk.copy(alpha = 0.35f)),
                                    modifier = Modifier.weight(1f).height(48.dp)
                                ) {
                                    Text("اتصال با IP", color = KhsColors.MintInk, fontSize = 13.sp)
                                }
                            }
                        }
                    }
                }

                SyncRole.HOST -> {
                    Surface(
                        shape = RoundedCornerShape(28.dp),
                        color = MaterialTheme.colorScheme.surface,
                        border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline)
                    ) {
                        Column(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(20.dp),
                            verticalArrangement = Arrangement.spacedBy(12.dp)
                        ) {
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.SpaceBetween,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Surface(
                                    shape = RoundedCornerShape(999.dp),
                                    color = KhsColors.Mint
                                ) {
                                    Text(
                                        text = if (state.contentMode == SyncContentMode.LIVE_SYSTEM_AUDIO)
                                            "میزبان زنده گوشی" else "میزبان آهنگ",
                                        color = KhsColors.MintInk,
                                        fontWeight = FontWeight.Bold,
                                        fontSize = 12.sp,
                                        modifier = Modifier.padding(horizontal = 12.dp, vertical = 6.dp)
                                    )
                                }

                                OutlinedButton(
                                    onClick = onStopSession,
                                    shape = RoundedCornerShape(999.dp)
                                ) {
                                    Icon(Icons.Rounded.Stop, contentDescription = null, modifier = Modifier.size(16.dp))
                                    Spacer(Modifier.width(4.dp))
                                    Text("توقف")
                                }
                            }

                            if (state.contentMode == SyncContentMode.TRACK && state.currentTrack != null) {
                                Text(
                                    text = state.currentTrack.title,
                                    style = MaterialTheme.typography.titleMedium
                                )
                                val maxDur = maxOf(1000L, state.currentTrack.durationMs).toFloat()
                                Slider(
                                    value = state.positionMs.toFloat().coerceIn(0f, maxDur),
                                    onValueChange = { onSeek(it.toLong()) },
                                    valueRange = 0f..maxDur,
                                    colors = SliderDefaults.colors(
                                        thumbColor = KhsColors.Ink,
                                        activeTrackColor = KhsColors.Lime
                                    )
                                )
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                                ) {
                                    Button(
                                        onClick = if (state.isPlaying) onPause else onPlayOrResume,
                                        shape = RoundedCornerShape(999.dp),
                                        colors = ButtonDefaults.buttonColors(
                                            containerColor = KhsColors.Lime,
                                            contentColor = KhsColors.Ink
                                        ),
                                        modifier = Modifier.weight(1f).height(48.dp)
                                    ) {
                                        Icon(
                                            imageVector = if (state.isPlaying) Icons.Rounded.Pause else Icons.Rounded.PlayArrow,
                                            contentDescription = null
                                        )
                                        Spacer(Modifier.width(6.dp))
                                        Text(if (state.isPlaying) "توقف موقت" else "پخش همزمان")
                                    }

                                    OutlinedButton(
                                        onClick = onSyncPulse,
                                        shape = RoundedCornerShape(999.dp),
                                        modifier = Modifier.height(48.dp)
                                    ) {
                                        Icon(Icons.Rounded.GraphicEq, contentDescription = null, modifier = Modifier.size(18.dp))
                                        Spacer(Modifier.width(4.dp))
                                        Text("تست بوق")
                                    }
                                }
                            }

                            SyncDelaySection(
                                offsetMs = state.syncOffsetMs,
                                role = SyncRole.HOST,
                                contentMode = state.contentMode,
                                onSetOffsetMs = onSetOffsetMs
                            )

                            Text(
                                text = "دستگاه‌های متصل (${state.guests.size})",
                                style = MaterialTheme.typography.labelLarge
                            )
                            if (state.guests.isEmpty()) {
                                Text(
                                    text = "منتظر اتصال گوشی یا کامپیوتر دیگر از طریق رادار...",
                                    style = MaterialTheme.typography.bodyMedium,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            } else {
                                state.guests.forEach { g ->
                                    Surface(
                                        shape = RoundedCornerShape(16.dp),
                                        color = MaterialTheme.colorScheme.surfaceVariant
                                    ) {
                                        Row(
                                            modifier = Modifier.fillMaxWidth().padding(horizontal = 14.dp, vertical = 10.dp),
                                            horizontalArrangement = Arrangement.SpaceBetween
                                        ) {
                                            Text(
                                                text = "${g.name} (${if (g.platform == "windows") "ویندوز" else "اندروید"})",
                                                fontWeight = FontWeight.SemiBold
                                            )
                                            Text(text = g.transport.uppercase(), fontSize = 12.sp)
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                SyncRole.GUEST -> {
                    Surface(
                        shape = RoundedCornerShape(28.dp),
                        color = MaterialTheme.colorScheme.surface,
                        border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline)
                    ) {
                        Column(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(20.dp),
                            verticalArrangement = Arrangement.spacedBy(12.dp)
                        ) {
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.SpaceBetween,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Surface(shape = RoundedCornerShape(999.dp), color = KhsColors.Sky) {
                                    Text(
                                        text = "متصل به: ${state.connectedHostName ?: "میزبان"}",
                                        color = KhsColors.SkyInk,
                                        fontWeight = FontWeight.Bold,
                                        fontSize = 12.sp,
                                        modifier = Modifier.padding(horizontal = 12.dp, vertical = 6.dp)
                                    )
                                }
                                OutlinedButton(
                                    onClick = onStopSession,
                                    shape = RoundedCornerShape(999.dp)
                                ) {
                                    Text("قطع اتصال")
                                }
                            }

                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.SpaceBetween
                            ) {
                                Text(
                                    text = if (state.contentMode == SyncContentMode.LIVE_SYSTEM_AUDIO)
                                        "دریافت صدای زنده میزبان"
                                    else state.currentTrack?.title ?: "در انتظار انتخاب آهنگ",
                                    style = MaterialTheme.typography.bodyMedium
                                )
                                Text(
                                    text = "Ping: ${state.rttMs} ms",
                                    fontSize = 12.sp,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            }

                            // Volume + Mute
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Text("ولوم: ${if (state.guestMuted) "Mute" else "${state.guestVolumePercent}%"}", fontSize = 13.sp)
                                Spacer(Modifier.weight(1f))
                                IconButton(onClick = onToggleMute) {
                                    Icon(
                                        imageVector = if (state.guestMuted) Icons.Rounded.VolumeOff else Icons.Rounded.VolumeUp,
                                        contentDescription = "Mute"
                                    )
                                }
                            }
                            Slider(
                                value = state.guestVolumePercent.toFloat(),
                                onValueChange = { onSetVolume(it.toInt()) },
                                valueRange = 0f..120f,
                                colors = SliderDefaults.colors(
                                    thumbColor = KhsColors.Ink,
                                    activeTrackColor = KhsColors.Lime
                                )
                            )

                            SyncDelaySection(
                                offsetMs = state.syncOffsetMs,
                                role = SyncRole.GUEST,
                                contentMode = state.contentMode,
                                onSetOffsetMs = onSetOffsetMs
                            )
                        }
                    }
                }
            }

            Spacer(Modifier.height(16.dp))
        }
    }

    if (showRenameDialog) {
        AlertDialog(
            onDismissRequest = { showRenameDialog = false },
            title = { Text("تغییر نام دستگاه") },
            text = {
                OutlinedTextField(
                    value = renameInput,
                    onValueChange = { renameInput = it },
                    singleLine = true,
                    label = { Text("نام نمایشی در رادار") }
                )
            },
            confirmButton = {
                Button(
                    onClick = {
                        onRenameDevice(renameInput)
                        showRenameDialog = false
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = KhsColors.Lime, contentColor = KhsColors.Ink)
                ) { Text("ذخیره") }
            },
            dismissButton = {
                TextButton(onClick = { showRenameDialog = false }) { Text("انصراف") }
            }
        )
    }

    if (showManualIpDialog) {
        AlertDialog(
            onDismissRequest = { showManualIpDialog = false },
            title = { Text("اتصال دستی با آدرس IP") },
            text = {
                OutlinedTextField(
                    value = manualIpInput,
                    onValueChange = { manualIpInput = it },
                    singleLine = true,
                    placeholder = { Text("192.168.1.50") }
                )
            },
            confirmButton = {
                Button(
                    onClick = {
                        onJoinManualIp(manualIpInput)
                        showManualIpDialog = false
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = KhsColors.Lime, contentColor = KhsColors.Ink)
                ) { Text("اتصال") }
            },
            dismissButton = {
                TextButton(onClick = { showManualIpDialog = false }) { Text("انصراف") }
            }
        )
    }
}

@Composable
private fun SyncDelaySection(
    offsetMs: Int,
    role: SyncRole,
    contentMode: SyncContentMode,
    onSetOffsetMs: (Int) -> Unit
) {
    val labelValue = if (offsetMs > 0) "+$offsetMs ms" else "$offsetMs ms"
    val guideText = when {
        contentMode == SyncContentMode.TRACK ->
            "اگر صدای این دستگاه جلوتر است مقدار را مثبت (+) و اگر عقب‌تر است منفی (−) کنید (اعمال لحظه‌ای)."
        role == SyncRole.HOST ->
            "در صدای زنده، مقدار مثبت به ارسال استریم تأخیر اضافه می‌کند (برای کنترل مستقیم خروجی از حالت آهنگ استفاده کنید)."
        else ->
            "مقدار مثبت روی این دستگاه تأخیر ایجاد می‌کند؛ برای کمترین تأخیر روی ۰ بگذارید."
    }

    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(
                text = "تنظیم تأخیر همگام‌سازی (Delay)",
                fontSize = 13.sp,
                fontWeight = FontWeight.SemiBold
            )
            Text(
                text = labelValue,
                fontSize = 13.sp,
                fontWeight = FontWeight.Bold,
                color = MaterialTheme.colorScheme.primary
            )
        }
        Slider(
            value = offsetMs.toFloat(),
            onValueChange = { onSetOffsetMs(((it / 5f).toInt() * 5).coerceIn(-1000, 1000)) },
            valueRange = -1000f..1000f,
            colors = SliderDefaults.colors(
                thumbColor = KhsColors.Ink,
                activeTrackColor = KhsColors.Lime
            )
        )
        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            OutlinedButton(onClick = { onSetOffsetMs(offsetMs - 50) }, modifier = Modifier.weight(1f)) {
                Text("-50", fontSize = 12.sp)
            }
            OutlinedButton(onClick = { onSetOffsetMs(offsetMs - 10) }, modifier = Modifier.weight(1f)) {
                Text("-10", fontSize = 12.sp)
            }
            OutlinedButton(onClick = { onSetOffsetMs(0) }, modifier = Modifier.weight(1f)) {
                Text("۰", fontSize = 12.sp)
            }
            OutlinedButton(onClick = { onSetOffsetMs(offsetMs + 10) }, modifier = Modifier.weight(1f)) {
                Text("+10", fontSize = 12.sp)
            }
            OutlinedButton(onClick = { onSetOffsetMs(offsetMs + 50) }, modifier = Modifier.weight(1f)) {
                Text("+50", fontSize = 12.sp)
            }
        }
        Text(
            text = guideText,
            fontSize = 11.sp,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            lineHeight = 16.sp
        )
    }
}

@Composable
private fun TransportChip(
    selected: Boolean,
    label: String,
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    enabled: Boolean = true,
    onClick: () -> Unit,
    modifier: Modifier = Modifier
) {
    Surface(
        onClick = { if (enabled) onClick() },
        shape = RoundedCornerShape(999.dp),
        color = if (selected) KhsColors.Lime else Color.Transparent,
        modifier = modifier
    ) {
        Row(
            modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
            horizontalArrangement = Arrangement.Center,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Icon(
                imageVector = icon,
                contentDescription = null,
                tint = if (selected) KhsColors.Ink else MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.size(16.dp)
            )
            Spacer(Modifier.width(6.dp))
            Text(
                text = label,
                color = if (selected) KhsColors.Ink else MaterialTheme.colorScheme.onSurfaceVariant,
                fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
                fontSize = 13.sp
            )
        }
    }
}
