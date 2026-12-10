package ir.khs.dualsound.sync

data class ClockSyncSample(val rttMs: Long, val clockOffsetMs: Long)

object ClockSync {
    fun compute(t1: Long, t2: Long, t3: Long, t4: Long): ClockSyncSample {
        val rtt = ((t4 - t1) - (t3 - t2)).coerceAtLeast(0L)
        val offset = ((t2 - t1) + (t3 - t4)) / 2L
        return ClockSyncSample(rttMs = rtt, clockOffsetMs = offset)
    }
}
