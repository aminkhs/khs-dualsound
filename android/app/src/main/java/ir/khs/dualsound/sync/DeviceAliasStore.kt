package ir.khs.dualsound.sync

import android.content.Context
import java.util.UUID
import kotlin.math.abs

object DeviceAliasGenerator {
    private val nouns = listOf(
        "موج", "آوا", "طنین", "ریتم", "نسیم",
        "پژواک", "نغمه", "بیت", "صدا", "ملودی"
    )
    private val adjectives = listOf(
        "لیمویی", "آبی", "روشن", "نقره‌ای", "طلایی",
        "سبز", "آرام", "خورشید", "ابری", "تازه"
    )

    fun generate(seed: String): String {
        val hash = abs(seed.hashCode())
        val noun = nouns[hash % nouns.size]
        val adj = adjectives[(hash / nouns.size) % adjectives.size]
        return "$noun $adj"
    }
}

class DeviceAliasStore(context: Context) {
    private val prefs = context.getSharedPreferences("khs_dualsound_prefs", Context.MODE_PRIVATE)

    fun getOrCreateDeviceId(): String {
        val existing = prefs.getString("device_id", null)
        if (!existing.isNullOrBlank()) return existing
        val created = UUID.randomUUID().toString().replace("-", "")
        prefs.edit().putString("device_id", created).apply()
        return created
    }

    fun getOrCreateDeviceName(): String {
        val existing = prefs.getString("device_name", null)
        if (!existing.isNullOrBlank()) return existing
        val generated = DeviceAliasGenerator.generate(getOrCreateDeviceId())
        prefs.edit().putString("device_name", generated).apply()
        return generated
    }

    fun setDeviceName(name: String) {
        prefs.edit().putString("device_name", name.trim().take(36)).apply()
    }

    fun getSyncOffsetMs(): Int = prefs.getInt("sync_offset_ms", 0).coerceIn(-1000, 1000)

    fun setSyncOffsetMs(offsetMs: Int) {
        prefs.edit().putInt("sync_offset_ms", offsetMs.coerceIn(-1000, 1000)).apply()
    }

    fun isDarkTheme(): Boolean = prefs.getBoolean("dark_theme", false)

    fun setDarkTheme(dark: Boolean) {
        prefs.edit().putBoolean("dark_theme", dark).apply()
    }
}
