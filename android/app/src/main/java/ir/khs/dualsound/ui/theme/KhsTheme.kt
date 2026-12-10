package ir.khs.dualsound.ui.theme

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.sp
import ir.khs.dualsound.R

object KhsColors {
    val Lime = Color(0xFFD4FA56)
    val LimeHover = Color(0xFFBDE73F)
    val Ink = Color(0xFF161715)
    val CanvasLight = Color(0xFFF5F5F2)
    val SurfaceLight = Color(0xFFFFFFFF)
    val SurfaceAltLight = Color(0xFFE8E9E4)
    val BorderLight = Color(0xFFD9DCD5)
    val MutedLight = Color(0xFF555A51)

    val CanvasDark = Color(0xFF10110F)
    val SurfaceDark = Color(0xFF1C1E1A)
    val SurfaceAltDark = Color(0xFF2A2D27)
    val BorderDark = Color(0xFF3F453A)
    val InkDark = Color(0xFFF7F8F5)
    val MutedDark = Color(0xFFBAC0B5)

    val Mint = Color(0xFFC9EDCF)
    val MintInk = Color(0xFF163C26)
    val Butter = Color(0xFFF8E58D)
    val ButterInk = Color(0xFF514116)
    val Sky = Color(0xFFB9DDF5)
    val SkyInk = Color(0xFF173C57)

    val Success = Color(0xFF216B43)
    val Warning = Color(0xFF885300)
    val Error = Color(0xFFB42318)
    val Focus = Color(0xFF2A5AC8)
}

val EstedadFont = FontFamily(
    Font(R.font.estedad, FontWeight.Normal),
    Font(R.font.estedad, FontWeight.Medium),
    Font(R.font.estedad, FontWeight.SemiBold),
    Font(R.font.estedad, FontWeight.Bold),
    Font(R.font.estedad, FontWeight.ExtraBold)
)

private val KhsLightScheme = lightColorScheme(
    primary = KhsColors.Lime,
    onPrimary = KhsColors.Ink,
    secondary = KhsColors.Ink,
    onSecondary = Color.White,
    background = KhsColors.CanvasLight,
    onBackground = KhsColors.Ink,
    surface = KhsColors.SurfaceLight,
    onSurface = KhsColors.Ink,
    surfaceVariant = KhsColors.SurfaceAltLight,
    onSurfaceVariant = KhsColors.MutedLight,
    outline = KhsColors.BorderLight,
    error = KhsColors.Error
)

private val KhsDarkScheme = darkColorScheme(
    primary = KhsColors.Lime,
    onPrimary = KhsColors.Ink,
    secondary = KhsColors.InkDark,
    onSecondary = KhsColors.Ink,
    background = KhsColors.CanvasDark,
    onBackground = KhsColors.InkDark,
    surface = KhsColors.SurfaceDark,
    onSurface = KhsColors.InkDark,
    surfaceVariant = KhsColors.SurfaceAltDark,
    onSurfaceVariant = KhsColors.MutedDark,
    outline = KhsColors.BorderDark,
    error = KhsColors.Error
)

private val KhsTypography = Typography(
    headlineSmall = TextStyle(fontFamily = EstedadFont, fontWeight = FontWeight.Bold, fontSize = 22.sp, lineHeight = 30.sp),
    titleMedium = TextStyle(fontFamily = EstedadFont, fontWeight = FontWeight.Bold, fontSize = 17.sp, lineHeight = 24.sp),
    bodyMedium = TextStyle(fontFamily = EstedadFont, fontWeight = FontWeight.Normal, fontSize = 14.sp, lineHeight = 22.sp),
    labelLarge = TextStyle(fontFamily = EstedadFont, fontWeight = FontWeight.SemiBold, fontSize = 14.sp, lineHeight = 20.sp),
    labelSmall = TextStyle(fontFamily = EstedadFont, fontWeight = FontWeight.Medium, fontSize = 11.sp, lineHeight = 16.sp)
)

@Composable
fun KhsDualSoundTheme(
    darkTheme: Boolean,
    content: @Composable () -> Unit
) {
    CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Rtl) {
        MaterialTheme(
            colorScheme = if (darkTheme) KhsDarkScheme else KhsLightScheme,
            typography = KhsTypography,
            content = content
        )
    }
}
