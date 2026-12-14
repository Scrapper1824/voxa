package app.voxa.dictation

import android.annotation.SuppressLint
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaRecorder
import android.util.Log
import app.voxa.dictation.core.Wav
import kotlin.math.abs
import kotlin.math.min
import kotlin.math.sqrt

class MicUnavailableException : Exception("Microphone unavailable")

/**
 * 16 kHz mono 16-bit capture into memory on a background thread. [start] throws
 * [MicUnavailableException] if the mic can't be opened; the AudioRecord is always released.
 */
class Recorder {
    private var rec: AudioRecord? = null
    private var thread: Thread? = null
    @Volatile private var running = false
    private val chunks = ArrayList<ShortArray>()
    private var total = 0

    val isActive: Boolean get() = rec != null

    @SuppressLint("MissingPermission")
    fun start(onLevel: (Float) -> Unit) {
        cancel()
        val minBuf = AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT)
        if (minBuf <= 0) throw MicUnavailableException()
        val r = try {
            AudioRecord(
                MediaRecorder.AudioSource.MIC, RATE, AudioFormat.CHANNEL_IN_MONO,
                AudioFormat.ENCODING_PCM_16BIT, maxOf(minBuf, RATE) /* 0.5 s */,
            )
        } catch (e: Exception) {
            Log.w("Voxa", "AudioRecord create failed", e)
            throw MicUnavailableException()
        }
        if (r.state != AudioRecord.STATE_INITIALIZED) { r.release(); throw MicUnavailableException() }
        try {
            r.startRecording()
        } catch (e: Exception) {
            Log.w("Voxa", "startRecording failed", e)
        }
        if (r.recordingState != AudioRecord.RECORDSTATE_RECORDING) { r.release(); throw MicUnavailableException() }
        synchronized(chunks) { chunks.clear(); total = 0 }
        rec = r
        running = true
        thread = Thread({ loop(r, onLevel) }, "voxa-rec").also { it.start() }
    }

    private fun loop(r: AudioRecord, onLevel: (Float) -> Unit) {
        val buf = ShortArray(CHUNK)
        while (running) {
            val n = r.read(buf, 0, buf.size)
            if (n < 0) { Log.w("Voxa", "AudioRecord.read error $n"); break }
            if (n == 0) continue
            var peak = 0
            for (i in 0 until n) { val a = abs(buf[i].toInt()); if (a > peak) peak = a }
            synchronized(chunks) { chunks.add(buf.copyOf(n)); total += n }
            // same curve as the desktop overlay: min(1, sqrt(peak) * 1.5)
            onLevel(min(1f, sqrt(peak / 32768f) * 1.5f))
        }
    }

    /** Stops and returns the WAV, or null if shorter than 0.4 s (or nothing was recording). */
    fun stop(): ByteArray? {
        if (rec == null) return null
        halt()
        val pcm = synchronized(chunks) {
            val out = ShortArray(total)
            var o = 0
            for (c in chunks) { c.copyInto(out, o); o += c.size }
            chunks.clear(); total = 0
            out
        }
        if (pcm.size < MIN_SAMPLES) return null
        return Wav.encode(pcm, RATE)
    }

    fun cancel() {
        if (rec == null) return
        halt()
        synchronized(chunks) { chunks.clear(); total = 0 }
    }

    private fun halt() {
        running = false
        val r = rec
        rec = null
        try { r?.stop() } catch (e: Exception) { Log.w("Voxa", "AudioRecord.stop failed", e) }
        try { thread?.join(1000) } catch (e: InterruptedException) { Thread.currentThread().interrupt() }
        thread = null
        r?.release()
    }

    companion object {
        const val RATE = 16000
        private const val CHUNK = 800 // 50 ms
        private const val MIN_SAMPLES = (RATE * 0.4).toInt()
    }
}
