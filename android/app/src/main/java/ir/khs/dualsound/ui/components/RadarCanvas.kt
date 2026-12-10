package ir.khs.dualsound.ui.components

import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.Laptop
import androidx.compose.material.icons.rounded.Smartphone
import androidx.compose.material3.Icon
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ir.khs.dualsound.model.RadarPeer
import ir.khs.dualsound.ui.theme.KhsColors
import kotlin.math.cos
import kotlin.math.roundToInt
import kotlin.math.sin

@Composable
fun RadarCanvas(
    selfName: String,
    peers: List<RadarPeer>,
    localIp: String?,
    onRenameClick: () -> Unit,
    onPeerClick: (RadarPeer) -> Unit,
    modifier: Modifier = Modifier
) {
    val infiniteTransition = rememberInfiniteTransition(label = "radar_sweep")
    val sweepAngle by infiniteTransition.animateFloat(
        initialValue = 0f,
        targetValue = 360f,
        animationSpec = infiniteRepeatable(
            animation = tween(durationMillis = 4200, easing = LinearEasing),
            repeatMode = RepeatMode.Restart
        ),
        label = "sweep_angle"
    )

    Surface(
        modifier = modifier.fillMaxWidth(),
        shape = RoundedCornerShape(40.dp),
        color = KhsColors.Ink,
        border = BorderStroke(1.dp, Color.White.copy(alpha = 0.08f))
    ) {
        Column(
            modifier = Modifier.padding(20.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            BoxWithConstraints(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(290.dp)
                    .clip(RoundedCornerShape(28.dp))
                    .background(Color(0xFF1A1C18)),
                contentAlignment = Alignment.Center
            ) {
                val density = LocalDensity.current
                val wPx = with(density) { maxWidth.toPx() }
                val hPx = with(density) { maxHeight.toPx() }
                val minSide = minOf(wPx, hPx)

                Canvas(modifier = Modifier.fillMaxSize()) {
                    val center = Offset(size.width / 2f, size.height / 2f)
                    val maxR = (minOf(size.width, size.height) / 2f) * 0.92f
                    val dash = PathEffect.dashPathEffect(floatArrayOf(10f, 10f), 0f)

                    listOf(0.40f, 0.68f, 0.96f).forEach { factor ->
                        drawCircle(
                            color = KhsColors.Lime.copy(alpha = 0.22f),
                            radius = maxR * factor,
                            center = center,
                            style = Stroke(width = 2f, pathEffect = dash)
                        )
                    }

                    rotate(degrees = sweepAngle, pivot = center) {
                        drawArc(
                            brush = Brush.sweepGradient(
                                0.0f to KhsColors.Lime.copy(alpha = 0.0f),
                                0.14f to KhsColors.Lime.copy(alpha = 0.24f),
                                0.20f to KhsColors.Lime.copy(alpha = 0.0f),
                                center = center
                            ),
                            startAngle = 0f,
                            sweepAngle = 72f,
                            useCenter = true,
                            topLeft = Offset(center.x - maxR, center.y - maxR),
                            size = Size(maxR * 2f, maxR * 2f)
                        )
                    }
                }

                // Floating discovered peers positioned around the radar rings
                peers.forEachIndexed { idx, peer ->
                    val total = maxOf(1, peers.size)
                    val angleRad = Math.toRadians((idx * (360.0 / total)) - 65.0)
                    val radiusFactor = if (idx % 2 == 0) 0.34f else 0.43f
                    val dx = (cos(angleRad) * (minSide * radiusFactor)).roundToInt()
                    val dy = (sin(angleRad) * (minSide * radiusFactor)).roundToInt()
                    val isHost = peer.role == "host"

                    Surface(
                        modifier = Modifier
                            .offset { IntOffset(dx, dy) }
                            .clickable { onPeerClick(peer) },
                        shape = RoundedCornerShape(18.dp),
                        color = Color(0xFF22241F).copy(alpha = 0.94f),
                        border = BorderStroke(
                            width = 1.dp,
                            color = if (isHost) KhsColors.Lime else Color.White.copy(alpha = 0.22f)
                        )
                    ) {
                        Column(
                            modifier = Modifier.padding(horizontal = 10.dp, vertical = 7.dp),
                            horizontalAlignment = Alignment.CenterHorizontally
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(30.dp)
                                    .clip(CircleShape)
                                    .background(if (isHost) KhsColors.Mint else KhsColors.Sky),
                                contentAlignment = Alignment.Center
                            ) {
                                Icon(
                                    imageVector = if (peer.platform == "windows") Icons.Rounded.Laptop else Icons.Rounded.Smartphone,
                                    contentDescription = null,
                                    tint = if (isHost) KhsColors.MintInk else KhsColors.SkyInk,
                                    modifier = Modifier.size(17.dp)
                                )
                            }
                            Spacer(Modifier.height(3.dp))
                            Text(
                                text = peer.name,
                                color = Color.White,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.Bold,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Text(
                                text = (if (isHost) "میزبان • اتصال" else "آماده • میزبان نیست") + " • " +
                                    (if (peer.transport == "bluetooth") "BT" else "Wi-Fi"),
                                color = KhsColors.MutedDark,
                                fontSize = 9.sp
                            )
                        }
                    }
                }

                // Center Self Node + LocalSend-Style "تغییر نام" Button Directly Below
                Column(
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Box(
                        modifier = Modifier
                            .size(54.dp)
                            .clip(CircleShape)
                            .background(KhsColors.Lime)
                            .border(4.dp, KhsColors.Lime.copy(alpha = 0.26f), CircleShape),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Smartphone,
                            contentDescription = null,
                            tint = KhsColors.Ink,
                            modifier = Modifier.size(24.dp)
                        )
                    }

                    Text(
                        text = selfName,
                        color = Color.White,
                        fontSize = 14.sp,
                        fontWeight = FontWeight.Bold
                    )

                    Surface(
                        onClick = onRenameClick,
                        shape = RoundedCornerShape(999.dp),
                        color = Color.White.copy(alpha = 0.1f),
                        border = BorderStroke(1.dp, Color.White.copy(alpha = 0.2f))
                    ) {
                        Row(
                            modifier = Modifier.padding(horizontal = 10.dp, vertical = 5.dp),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(4.dp)
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Edit,
                                contentDescription = null,
                                tint = Color.White,
                                modifier = Modifier.size(12.dp)
                            )
                            Text(
                                text = "تغییر نام",
                                color = Color.White,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.SemiBold
                            )
                        }
                    }
                }
            }

            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = if (peers.isEmpty()) "در حال اسکن دستگاه‌های اطراف..." else "${peers.size} دستگاه در رادار — روی میزبان کلیک کنید",
                    color = KhsColors.MutedDark,
                    fontSize = 12.sp,
                    modifier = Modifier.weight(1f)
                )
                if (!localIp.isNullOrBlank()) {
                    Spacer(Modifier.width(8.dp))
                    Surface(
                        shape = RoundedCornerShape(10.dp),
                        color = Color.White.copy(alpha = 0.08f)
                    ) {
                        Text(
                            text = "IP: $localIp",
                            color = KhsColors.Lime,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier.padding(horizontal = 8.dp, vertical = 4.dp)
                        )
                    }
                }
            }
        }
    }
}
