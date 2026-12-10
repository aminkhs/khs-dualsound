package ir.khs.dualsound.sync

import android.annotation.SuppressLint
import android.content.Context
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioPlaybackCaptureConfiguration
import android.media.AudioRecord
import android.media.AudioTrack
import android.media.MediaMetadataRetriever
import android.media.MediaPlayer
import android.media.projection.MediaProjection
import android.net.Uri
import android.os.Build
import ir.khs.dualsound.model.SyncProtocolConstants
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import java.io.File
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.roundToInt
import kotlin.math.sin

class SyncAudioEngine(private val context: Context) {
    private var mediaPlayer: MediaPlayer? = null
    private var liveTrack: AudioTrack? = null
    private var captureRecord: AudioRecord? = null
    private var captureJob: Job? = null
    private var mediaProjection: MediaProjection? = null
    private var scheduledPlayJob: Job? = null
    private val guestLiveDelayLine = PacketDelayLine()

    @Volatile
    private var volumeGain: Float = 1.0f

    @Volatile
    private var muted: Boolean = false

    fun setVolume(percent: Int, isMuted: Boolean) {
        muted = isMuted
        volumeGain = if (isMuted) 0f else (percent.coerceIn(0, 120) / 100f)
        try {
            val hwVol = volumeGain.coerceIn(0f, 1f)
            mediaPlayer?.setVolume(hwVol, hwVol)
            liveTrack?.setVolume(hwVol)
        } catch (_: Throwable) {
        }
    }

    fun probeTrackDurationMs(uri: Uri): Pair<String, Long> {
        var title = "آهنگ انتخابی"
        var duration = 0L
        try {
            context.contentResolver.query(uri, null, null, null, null)?.use { cursor ->
                val idx = cursor.getColumnIndex(android.provider.OpenableColumns.DISPLAY_NAME)
                if (idx >= 0 && cursor.moveToFirst()) {
                    title = cursor.getString(idx).substringBeforeLast('.')
                }
            }
        } catch (_: Throwable) {
        }

        try {
            val mmr = MediaMetadataRetriever()
            mmr.setDataSource(context, uri)
            val d = mmr.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)?.toLongOrNull()
            if (d != null) duration = d
            val t = mmr.extractMetadata(MediaMetadataRetriever.METADATA_KEY_TITLE)
            if (!t.isNullOrBlank()) title = t
            mmr.release()
        } catch (_: Throwable) {
        }
        return title to duration
    }

    fun scheduleTrackPlayFile(
        scope: CoroutineScope,
        file: File,
        positionMs: Long,
        localTargetUnixMs: Long
    ) {
        scheduledPlayJob?.cancel()
        scheduledPlayJob = scope.launch(Dispatchers.Main) {
            prepareMediaPlayer(Uri.fromFile(file), positionMs)
            val waitMs = localTargetUnixMs - System.currentTimeMillis()
            if (waitMs > 4) delay(waitMs)
            try {
                val mp = mediaPlayer ?: return@launch
                val lateMs = System.currentTimeMillis() - localTargetUnixMs
                if (lateMs > 12) {
                    val dur = mp.duration.toLong().coerceAtLeast(0L)
                    val target = (positionMs + lateMs).coerceIn(0L, dur)
                    mp.seekTo(target, MediaPlayer.SEEK_CLOSEST)
                }
                mp.start()
            } catch (_: Throwable) {
            }
        }
    }

    fun realignTrackPosition(scope: CoroutineScope, targetPosMs: Long) {
        scope.launch(Dispatchers.Main) {
            try {
                val mp = mediaPlayer ?: return@launch
                if (!mp.isPlaying) return@launch
                val dur = mp.duration.toLong().coerceAtLeast(0L)
                val clamped = targetPosMs.coerceIn(0L, dur)
                mp.seekTo(clamped, MediaPlayer.SEEK_CLOSEST)
            } catch (_: Throwable) {
            }
        }
    }

    fun scheduleTrackPlayUri(
        scope: CoroutineScope,
        uri: Uri,
        positionMs: Long,
        localTargetUnixMs: Long
    ) {
        scheduledPlayJob?.cancel()
        scheduledPlayJob = scope.launch(Dispatchers.Main) {
            prepareMediaPlayer(uri, positionMs)
            val waitMs = localTargetUnixMs - System.currentTimeMillis()
            if (waitMs > 4) delay(waitMs)
            try {
                mediaPlayer?.start()
            } catch (_: Throwable) {
            }
        }
    }

    private fun prepareMediaPlayer(uri: Uri, positionMs: Long) {
        stopTrackPlayer()
        try {
            val mp = MediaPlayer().apply {
                setAudioAttributes(
                    AudioAttributes.Builder()
                        .setUsage(AudioAttributes.USAGE_MEDIA)
                        .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                        .build()
                )
                setDataSource(context, uri)
                prepare()
                if (positionMs > 0) {
                    seekTo(positionMs, MediaPlayer.SEEK_CLOSEST)
                }
                val hwVol = volumeGain.coerceIn(0f, 1f)
                setVolume(hwVol, hwVol)
            }
            mediaPlayer = mp
        } catch (_: Throwable) {
        }
    }

    fun getCurrentTrackPositionMs(): Long {
        return try {
            mediaPlayer?.currentPosition?.toLong() ?: 0L
        } catch (_: Throwable) {
            0L
        }
    }

    fun stopTrackPlayer() {
        scheduledPlayJob?.cancel()
        scheduledPlayJob = null
        try {
            mediaPlayer?.stop()
        } catch (_: Throwable) {
        }
        try {
            mediaPlayer?.release()
        } catch (_: Throwable) {
        }
        mediaPlayer = null
    }

    fun startLiveReceiver() {
        stopLiveReceiver()
        val minBuf = AudioTrack.getMinBufferSize(
            SyncProtocolConstants.LIVE_SAMPLE_RATE,
            AudioFormat.CHANNEL_OUT_STEREO,
            AudioFormat.ENCODING_PCM_16BIT
        ).coerceAtLeast(SyncProtocolConstants.LIVE_PAYLOAD_BYTES * 4)

        val builder = AudioTrack.Builder()
            .setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                    .build()
            )
            .setAudioFormat(
                AudioFormat.Builder()
                    .setSampleRate(SyncProtocolConstants.LIVE_SAMPLE_RATE)
                    .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                    .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
                    .build()
            )
            .setTransferMode(AudioTrack.MODE_STREAM)
            .setBufferSizeInBytes(minBuf)

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            builder.setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
        }

        val track = builder.build()
        track.setVolume(volumeGain.coerceIn(0f, 1f))
        track.play()
        liveTrack = track
    }

    fun setGuestLiveDelayMs(ms: Int) {
        val nonNeg = ms.coerceAtLeast(0)
        guestLiveDelayLine.setDelayMs(nonNeg)
        if (nonNeg == 0) {
            try {
                liveTrack?.let { tr ->
                    if (tr.playState == AudioTrack.PLAYSTATE_PLAYING) {
                        tr.pause()
                        tr.flush()
                        tr.play()
                    }
                }
            } catch (_: Throwable) {
            }
        }
    }

    fun writeLivePcm(pcm16Bytes: ByteArray) {
        val delayed = guestLiveDelayLine.pushAndPop(pcm16Bytes) ?: return
        try {
            liveTrack?.write(delayed, 0, delayed.size)
        } catch (_: Throwable) {
        }
    }

    fun stopLiveReceiver() {
        guestLiveDelayLine.clear()
        try {
            liveTrack?.stop()
        } catch (_: Throwable) {
        }
        try {
            liveTrack?.release()
        } catch (_: Throwable) {
        }
        liveTrack = null
    }

    @SuppressLint("MissingPermission")
    fun startSystemPlaybackCapture(
        scope: CoroutineScope,
        projection: MediaProjection,
        onPcmChunk: (ByteArray) -> Unit
    ) {
        stopSystemPlaybackCapture()
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) return

        mediaProjection = projection
        val config = AudioPlaybackCaptureConfiguration.Builder(projection)
            .addMatchingUsage(AudioAttributes.USAGE_MEDIA)
            .addMatchingUsage(AudioAttributes.USAGE_GAME)
            .addMatchingUsage(AudioAttributes.USAGE_UNKNOWN)
            .build()

        val format = AudioFormat.Builder()
            .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
            .setSampleRate(SyncProtocolConstants.LIVE_SAMPLE_RATE)
            .setChannelMask(AudioFormat.CHANNEL_IN_STEREO)
            .build()

        val minBuf = AudioRecord.getMinBufferSize(
            SyncProtocolConstants.LIVE_SAMPLE_RATE,
            AudioFormat.CHANNEL_IN_STEREO,
            AudioFormat.ENCODING_PCM_16BIT
        ).coerceAtLeast(SyncProtocolConstants.LIVE_PAYLOAD_BYTES * 4)

        val record = AudioRecord.Builder()
            .setAudioFormat(format)
            .setBufferSizeInBytes(minBuf)
            .setAudioPlaybackCaptureConfig(config)
            .build()

        captureRecord = record
        record.startRecording()

        captureJob = scope.launch(Dispatchers.IO) {
            val chunk = ByteArray(SyncProtocolConstants.LIVE_PAYLOAD_BYTES)
            while (isActive && captureRecord?.recordingState == AudioRecord.RECORDSTATE_RECORDING) {
                var filled = 0
                while (filled < chunk.size && isActive) {
                    val read = record.read(chunk, filled, chunk.size - filled)
                    if (read <= 0) break
                    filled += read
                }
                if (filled == chunk.size) {
                    onPcmChunk(chunk.copyOf())
                }
            }
        }
    }

    fun stopSystemPlaybackCapture() {
        captureJob?.cancel()
        captureJob = null
        try {
            captureRecord?.stop()
        } catch (_: Throwable) {
        }
        try {
            captureRecord?.release()
        } catch (_: Throwable) {
        }
        captureRecord = null
        try {
            mediaProjection?.stop()
        } catch (_: Throwable) {
        }
        mediaProjection = null
    }

    fun scheduleSyncPulse(scope: CoroutineScope, localTargetUnixMs: Long) {
        scope.launch(Dispatchers.Default) {
            val waitMs = localTargetUnixMs - System.currentTimeMillis()
            if (waitMs > 4) delay(waitMs)
            playSyncBeepNow()
        }
    }

    private fun playSyncBeepNow() {
        try {
            val sr = 48000
            val totalFrames = (sr * 0.025).toInt()
            val samples = ShortArray(totalFrames * 2)
            for (i in 0 until totalFrames) {
                val window = 0.5 * (1.0 - cos(2.0 * PI * i / (totalFrames - 1).coerceAtLeast(1)))
                val tone = sin(2.0 * PI * 1000.0 * (i.toDouble() / sr))
                val s = (0.35 * window * tone * 32767.0).roundToInt().coerceIn(-32768, 32767).toShort()
                samples[i * 2] = s
                samples[i * 2 + 1] = s
            }

            val track = AudioTrack.Builder()
                .setAudioAttributes(
                    AudioAttributes.Builder()
                        .setUsage(AudioAttributes.USAGE_MEDIA)
                        .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                        .build()
                )
                .setAudioFormat(
                    AudioFormat.Builder()
                        .setSampleRate(sr)
                        .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                        .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
                        .build()
                )
                .setTransferMode(AudioTrack.MODE_STATIC)
                .setBufferSizeInBytes(samples.size * 2)
                .build()

            track.write(samples, 0, samples.size)
            track.play()
            Thread.sleep(160)
            track.stop()
            track.release()
        } catch (_: Throwable) {
        }
    }

    fun stopAll() {
        stopTrackPlayer()
        stopLiveReceiver()
        stopSystemPlaybackCapture()
    }
}
