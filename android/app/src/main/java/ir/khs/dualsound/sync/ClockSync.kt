package ir.khs.dualsound.sync

import ir.khs.dualsound.model.SyncProtocolConstants

data class ClockSyncSample(val rttMs: Long, val clockOffsetMs: Long)

object ClockSync {
    fun compute(t1: Long, t2: Long, t3: Long, t4: Long): ClockSyncSample {
        val rtt = ((t4 - t1) - (t3 - t2)).coerceAtLeast(0L)
        val offset = ((t2 - t1) + (t3 - t4)) / 2L
        return ClockSyncSample(rttMs = rtt, clockOffsetMs = offset)
    }
}

class ClockSyncTracker(private val windowSize: Int = 8) {
    private val window = ArrayDeque<ClockSyncSample>()

    @Synchronized
    fun addSample(sample: ClockSyncSample): Long {
        window.addLast(ClockSyncSample(sample.rttMs.coerceAtLeast(0L), sample.clockOffsetMs))
        while (window.size > windowSize) {
            window.removeFirst()
        }
        var bestRtt = Long.MAX_VALUE
        var bestOffset = sample.clockOffsetMs
        for (entry in window) {
            if (entry.rttMs <= bestRtt) {
                bestRtt = entry.rttMs
                bestOffset = entry.clockOffsetMs
            }
        }
        return bestOffset
    }

    @Synchronized
    fun reset() {
        window.clear()
    }
}

class PacketDelayLine(
    private val frameMs: Int = SyncProtocolConstants.LIVE_FRAME_MS,
    private val maxDelayMs: Int = 1000
) {
    private val queue = ArrayDeque<ByteArray>()

    @Volatile
    private var delayMs: Int = 0

    @Synchronized
    fun setDelayMs(ms: Int) {
        val clamped = ms.coerceIn(0, maxDelayMs)
        delayMs = clamped
        val targetPackets = clamped / frameMs
        if (targetPackets == 0) {
            queue.clear()
        } else {
            while (queue.size > targetPackets + 1) {
                queue.removeFirst()
            }
        }
    }

    fun getDelayMs(): Int = delayMs

    @Synchronized
    fun pushAndPop(packet: ByteArray): ByteArray? {
        val targetPackets = delayMs / frameMs
        if (targetPackets <= 0) {
            if (queue.isNotEmpty()) queue.clear()
            return packet
        }
        queue.addLast(packet)
        while (queue.size > targetPackets + 1) {
            queue.removeFirst()
        }
        return if (queue.size > targetPackets) queue.removeFirst() else null
    }

    @Synchronized
    fun clear() {
        queue.clear()
    }
}
