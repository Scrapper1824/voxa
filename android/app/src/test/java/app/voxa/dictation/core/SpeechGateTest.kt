package app.voxa.dictation.core

import kotlin.math.PI
import kotlin.math.sin
import org.junit.Test
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue

class SpeechGateTest {
    private fun sine(amp: Int, samples: Int = 16000) =
        ShortArray(samples) { (amp * sin(2 * PI * 440 * it / 16000)).toInt().toShort() }

    @Test fun allZeroIsNotSpeech() = assertFalse(SpeechGate.hasSpeech(ShortArray(16000)))

    @Test fun tinyNoiseIsNotSpeech() {
        val r = java.util.Random(1)
        // uniform noise +-87 has RMS ~50
        val pcm = ShortArray(16000) { (r.nextInt(175) - 87).toShort() }
        assertFalse(SpeechGate.hasSpeech(pcm))
    }

    @Test fun loudSineIsSpeech() = assertTrue(SpeechGate.hasSpeech(sine(3000)))

    @Test fun singleClickIsNotSpeech() {
        val pcm = ShortArray(16000)
        for (i in 8000 until 8000 + SpeechGate.FRAME_SAMPLES) pcm[i] = 20000
        assertFalse(SpeechGate.hasSpeech(pcm))
    }

    @Test fun statsOverloadThresholds() {
        assertTrue(SpeechGate.hasSpeech(600.0, 8))
        assertFalse(SpeechGate.hasSpeech(599.0, 20))
        assertFalse(SpeechGate.hasSpeech(5000.0, 7))
    }

    @Test fun trimsSilenceKeepingPadding() {
        val pcm = ShortArray(16000) + sine(3000) + ShortArray(32000)
        val n = SpeechGate.trimSilence(pcm).size
        assertTrue("size $n", n in 24000..26400) // ~1.6 s
    }

    @Test fun trimLeavesSilentInputAlone() {
        val pcm = ShortArray(16000)
        assertTrue(SpeechGate.trimSilence(pcm).size == pcm.size)
    }
}
