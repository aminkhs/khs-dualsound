package ir.khs.dualsound

import ir.khs.dualsound.model.SyncProtocolConstants
import ir.khs.dualsound.sync.ClockSync
import ir.khs.dualsound.sync.DeviceAliasGenerator
import ir.khs.dualsound.sync.LiveAudioPacket
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class SyncProtocolTest {

    @Test
    fun deviceAliasGenerator_producesConsistentPersianName() {
        val a = DeviceAliasGenerator.generate("device-123")
        val b = DeviceAliasGenerator.generate("device-123")
        assertEquals(a, b)
        assertTrue(a.contains(" "))
    }

    @Test
    fun clockSync_computesAccurateOffsetAndRtt() {
        val sample = ClockSync.compute(t1 = 1000L, t2 = 1510L, t3 = 1512L, t4 = 1022L)
        assertEquals(20L, sample.rttMs)
        assertEquals(500L, sample.clockOffsetMs)
    }

    @Test
    fun liveAudioPacket_roundTripsExactHeaderAndPcm() {
        val pcm = ByteArray(SyncProtocolConstants.LIVE_PAYLOAD_BYTES)
        pcm[0] = 0x12
        pcm[1] = 0x34
        pcm[959] = 0x7F

        val packed = LiveAudioPacket.pack(seq = 99L, serverTimestampMs = 1700000123456L, pcm16Bytes = pcm)
        assertEquals(SyncProtocolConstants.LIVE_PACKET_BYTES, packed.size)

        val unpacked = LiveAudioPacket.unpack(packed)
        assertNotNull(unpacked)
        assertEquals(99L, unpacked!!.seq)
        assertEquals(1700000123456L, unpacked.serverTimestampMs)
        assertEquals(48000, unpacked.sampleRate)
        assertEquals(2, unpacked.channels)
        assertArrayEquals(pcm, unpacked.pcm16Bytes)
    }
}
