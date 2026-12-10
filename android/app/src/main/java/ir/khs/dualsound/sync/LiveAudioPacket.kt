package ir.khs.dualsound.sync

import ir.khs.dualsound.model.SyncProtocolConstants
import java.nio.ByteBuffer
import java.nio.ByteOrder

data class UnpackedLivePacket(
    val seq: Long,
    val serverTimestampMs: Long,
    val sampleRate: Int,
    val channels: Int,
    val pcm16Bytes: ByteArray
)

object LiveAudioPacket {
    fun pack(
        seq: Long,
        serverTimestampMs: Long,
        pcm16Bytes: ByteArray,
        sampleRate: Int = SyncProtocolConstants.LIVE_SAMPLE_RATE,
        channels: Int = SyncProtocolConstants.LIVE_CHANNELS
    ): ByteArray {
        val out = ByteArray(SyncProtocolConstants.LIVE_HEADER_BYTES + pcm16Bytes.size)
        val buf = ByteBuffer.wrap(out).order(ByteOrder.LITTLE_ENDIAN)
        out[0] = 'K'.code.toByte()
        out[1] = 'H'.code.toByte()
        out[2] = 'S'.code.toByte()
        out[3] = 'A'.code.toByte()
        buf.position(4)
        buf.putInt(seq.toInt())
        buf.putLong(serverTimestampMs)
        buf.putShort(sampleRate.toShort())
        buf.putShort(channels.toShort())
        System.arraycopy(pcm16Bytes, 0, out, SyncProtocolConstants.LIVE_HEADER_BYTES, pcm16Bytes.size)
        return out
    }

    fun unpack(packet: ByteArray, length: Int = packet.size): UnpackedLivePacket? {
        if (length < SyncProtocolConstants.LIVE_HEADER_BYTES) return null
        if (packet[0] != 'K'.code.toByte() ||
            packet[1] != 'H'.code.toByte() ||
            packet[2] != 'S'.code.toByte() ||
            packet[3] != 'A'.code.toByte()
        ) {
            return null
        }

        val buf = ByteBuffer.wrap(packet, 0, length).order(ByteOrder.LITTLE_ENDIAN)
        buf.position(4)
        val seq = buf.int.toLong() and 0xFFFFFFFFL
        val ts = buf.long
        val rate = buf.short.toInt() and 0xFFFF
        val ch = buf.short.toInt() and 0xFFFF

        val payloadLen = length - SyncProtocolConstants.LIVE_HEADER_BYTES
        if (payloadLen <= 0 || payloadLen % 2 != 0) return null

        val pcm = ByteArray(payloadLen)
        System.arraycopy(packet, SyncProtocolConstants.LIVE_HEADER_BYTES, pcm, 0, payloadLen)
        return UnpackedLivePacket(seq, ts, rate, ch, pcm)
    }
}
