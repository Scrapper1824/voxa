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
 * [MicUnavailableException] if the mic can't be opened. Once started, the capture thread owns the
 * AudioRecord: it alone calls read/stop/release, so the record is never released mid-read.
 */
class Recorder {
    /** One recording. Its thread fills [chunks] and releases [rec] when [running] goes false. */
    private class Session(val rec: AudioRecord) {
        @Volatile var running = true
        val chunks = ArrayList<ShortArray>()
        var total = 0
        var thread: Thread? = null
    }

    private var session: Session? = null

    val isActive: Boolean get() = session != null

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
        val s = Session(r)
        s.thread = Thread({ loop(s, onLevel) }, "voxa-rec").also { it.start() }
        session = s
    }

    private fun loop(s: Session, onLevel: (Float) -> Unit) {
        val buf = ShortArray(CHUNK)
        try {
            while (s.running) {
                val n = s.rec.read(buf, 0, buf.size)
                if (n < 0) { Log.w("Voxa", "AudioRecord.read error $n"); break }
                if (n == 0) continue
                var peak = 0
                for (i in 0 until n) { val a = abs(buf[i].toInt()); if (a > peak) peak = a }
                synchronized(s) { s.chunks.add(buf.copyOf(n)); s.total += n }
                // same curve as the desktop overlay: min(1, sqrt(peak) * 1.5)
                onLevel(min(1f, sqrt(peak / 32768f) * 1.5f))
            }
        } catch (e: Exception) {
            Log.w("Voxa", "capture loop failed", e)
        } finally {
            try { s.rec.stop() } catch (e: Exception) { Log.w("Voxa", "AudioRecord.stop failed", e) }
            s.rec.release()
        }
    }

    /**
     * Stops and returns the raw PCM chunks (cheap: no copying), or null if shorter than 0.4 s or
     * nothing was recording. Join them with [join] and encode the WAV with [toWav], both off the main thread.
     */
    fun stop(): MutableList<ShortArray>? {
        val s = halt() ?: return null
        val (chunks, total) = synchronized(s) { ArrayList(s.chunks) to s.total }
        if (total < MIN_SAMPLES) return null
        return chunks
    }

    fun cancel() {
        halt()
    }

    /** Signals the thread to stop and waits briefly; the thread releases the AudioRecord itself. */
    private fun halt(): Session? {
        val s = session ?: return null
        session = null
        s.running = false
        try { s.thread?.join(1000) } catch (e: InterruptedException) { Thread.currentThread().interrupt() }
        if (s.thread?.isAlive == true) Log.w("Voxa", "capture thread still running; it will release the mic when read returns")
        return s
    }

    companion object {
        const val RATE = 16000
        private const val CHUNK = 800 // 50 ms
        private const val MIN_SAMPLES = (RATE * 0.4).toInt()

        /** Encodes PCM from [join] as a WAV. Call off the main thread. */
        fun toWav(pcm: ShortArray): ByteArray = Wav.encode(pcm, RATE)

        /** Joins the chunks from [stop] into one buffer. Call off the main thread. */
        fun join(chunks: List<ShortArray>): ShortArray {
            val pcm = ShortArray(chunks.sumOf { it.size })
            var o = 0
            for (c in chunks) { c.copyInto(pcm, o); o += c.size }
            return pcm
        }
    }
}
