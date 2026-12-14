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

    const val TRIM_PAD_SAMPLES = 4800        // 300 ms kept on each side when trimming

    private fun frameRms(pcm: ShortArray, start: Int): Double {
        var sum = 0.0
        for (j in start until start + FRAME_SAMPLES) { val s = pcm[j].toDouble(); sum += s * s }
        return sqrt(sum / FRAME_SAMPLES)
    }

    /** Drops leading/trailing frames below [VOICED_RMS_MIN], keeping 300 ms of padding. Silent input is returned as is. */
    fun trimSilence(pcm: ShortArray): ShortArray {
        var first = -1
        var last = -1
        var i = 0
        while (i + FRAME_SAMPLES <= pcm.size) {
            if (frameRms(pcm, i) >= VOICED_RMS_MIN) { if (first < 0) first = i; last = i + FRAME_SAMPLES }
            i += FRAME_SAMPLES
        }
        if (first < 0) return pcm
        val from = maxOf(0, first - TRIM_PAD_SAMPLES)
        val to = minOf(pcm.size, last + TRIM_PAD_SAMPLES)
        return if (from == 0 && to == pcm.size) pcm else pcm.copyOfRange(from, to)
    }

    fun hasSpeech(pcm: ShortArray): Boolean {
        var max = 0.0
        var voiced = 0
        var i = 0
        while (i + FRAME_SAMPLES <= pcm.size) {
            val rms = frameRms(pcm, i)
            if (rms > max) max = rms
            if (rms >= VOICED_RMS_MIN) voiced++
            i += FRAME_SAMPLES
        }
        return hasSpeech(max, voiced)
    }
}
