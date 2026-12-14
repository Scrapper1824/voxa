package app.voxa.dictation.core

import kotlin.math.sqrt

/** Decides whether a recording contains speech, so silence never reaches Whisper (it hallucinates on it). */
object SpeechGate {
    const val FRAME_SAMPLES = 480            // 30 ms at 16 kHz
    const val PEAK_RMS_MIN = 600.0           // loudest frame, about -35 dBFS
    const val VOICED_RMS_MIN = 400.0         // a frame counts as voiced at or above this
    const val VOICED_FRAMES_MIN = 8          // about 240 ms

    fun hasSpeech(frameRmsMax: Double, voicedFrames: Int): Boolean =
        frameRmsMax >= PEAK_RMS_MIN && voicedFrames >= VOICED_FRAMES_MIN

    fun hasSpeech(pcm: ShortArray): Boolean {
        var max = 0.0
        var voiced = 0
        var i = 0
        while (i + FRAME_SAMPLES <= pcm.size) {
            var sum = 0.0
            for (j in i until i + FRAME_SAMPLES) { val s = pcm[j].toDouble(); sum += s * s }
            val rms = sqrt(sum / FRAME_SAMPLES)
            if (rms > max) max = rms
            if (rms >= VOICED_RMS_MIN) voiced++
            i += FRAME_SAMPLES
        }
        return hasSpeech(max, voiced)
    }
}
