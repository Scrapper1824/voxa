package app.voxa.dictation

import android.Manifest
import android.accessibilityservice.AccessibilityService
import android.content.pm.PackageManager
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.util.Log
import app.voxa.dictation.core.GestureEvent
import app.voxa.dictation.core.GroqException
import app.voxa.dictation.core.Hallucination
import app.voxa.dictation.core.LockTimer
import app.voxa.dictation.core.SpeechGate
import app.voxa.dictation.core.TextPipeline
import app.voxa.dictation.core.TranscriptionHint
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors

/**
 * Recording → Groq → insertion. [onGesture] and all state live on the main thread; Groq calls
 * run on a single background executor and post their results back.
 */
class DictationController(
    private val service: AccessibilityService,
    private val settings: Settings,
    private val pill: PillView,
    private val recorder: Recorder,
    private val inserter: Inserter,
    private val buzz: () -> Unit = {},
) {
    private enum class State { IDLE, RECORDING, LOCKED, WORKING }

    private var state = State.IDLE
    private var dead = false
    private var startedAt = 0L
    private val main = Handler(Looper.getMainLooper())
    private val executor: ExecutorService = Executors.newSingleThreadExecutor { r -> Thread(r, "voxa-groq") }
    private val autoStop = Runnable { if (state == State.LOCKED) stop() }

    init {
        pill.onStopTap = { if (state == State.LOCKED) stop() }
    }

    fun onGesture(e: GestureEvent) {
        if (dead) return
        when (e) {
            GestureEvent.StartRecording -> start()
            GestureEvent.Cancel -> if (state == State.RECORDING || state == State.LOCKED) cancel()
            GestureEvent.Lock -> if (state == State.RECORDING) {
                state = State.LOCKED
                pill.show(PillState.LOCKED)
                // 600 s from recording start, like the desktop (index.html:470/479)
                main.postDelayed(autoStop, LockTimer.remainingMs(startedAt, SystemClock.elapsedRealtime()))
            }
            GestureEvent.Stop -> if (state == State.RECORDING || state == State.LOCKED) stop()
            GestureEvent.Reposition -> {}
        }
    }

    private fun start() {
        if (state != State.IDLE) return // one dictation at a time
        if (!settings.keyValid()) { error("Add your Groq key in Voxa"); return }
        if (service.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            error("Allow the microphone in Voxa"); return
        }
        inserter.capture()
        try {
            recorder.start { v -> pill.level(v) }
        } catch (ex: Exception) {
            Log.w("Voxa", "recorder start failed", ex)
            inserter.release()
            error("Microphone unavailable")
            return
        }
        startedAt = SystemClock.elapsedRealtime()
        state = State.RECORDING
        pill.show(PillState.RECORDING)
        buzz()
    }

    private fun cancel() {
        main.removeCallbacks(autoStop)
        recorder.cancel()
        inserter.release()
        pill.hide()
        state = State.IDLE
    }

    private fun stop() {
        main.removeCallbacks(autoStop)
        val pcm = recorder.stop()
        if (pcm == null) {
            inserter.release()
            pill.hide()
            state = State.IDLE
            return
        }
        state = State.WORKING
        pill.show(PillState.WORKING)
        val key = settings.groqKey
        val lang = settings.lang
        val hint = TranscriptionHint.from(settings.dict)
        val hintTerms = settings.dict.map { it.to }
        val cfg = settings.pipelineConfig()
        try {
            executor.execute {
                try {
                    var samples: ShortArray? = Recorder.join(pcm) // joining + encoding up to ~19 MB stays off the main thread
                    pcm.clear() // the joined array is now the only copy of the audio
                    if (!SpeechGate.hasSpeech(samples!!)) { post { error("Heard nothing") }; return@execute }
                    val client = GroqClient(key)
                    val wav = Recorder.toWav(SpeechGate.trimSilence(samples))
                    samples = null
                    val raw = Hallucination.stripTrailingEcho(client.transcribe(wav, lang, hint), hintTerms)
                    if (raw.isBlank() || Hallucination.isJunk(raw, hintTerms)) { post { error("Heard nothing") }; return@execute }
                    val res = TextPipeline.process(raw, cfg) { p, big -> client.chat(p, big) }
                    post {
                        if (res.text.isEmpty() && !res.pressEnter) { error("Heard nothing"); return@post }
                        inserter.insert(res.text, res.pressEnter) { ok ->
                            if (dead) return@insert
                            if (ok) { pill.hide(); state = State.IDLE } else error("Copied — paste it")
                        }
                    }
                } catch (ex: GroqException) {
                    post { error(ex.message ?: "Groq error") }
                } catch (ex: Throwable) { // incl. OutOfMemoryError: must not escape the executor thread
                    Log.w("Voxa", "dictation failed", ex)
                    post { error("Something went wrong") }
                }
            }
        } catch (ex: Exception) { // executor shut down
            error("Something went wrong")
        }
    }

    private fun post(f: () -> Unit) {
        main.post { if (!dead) try { f() } catch (ex: Exception) { Log.w("Voxa", "ui update failed", ex) } }
    }

    /** Shows the error pill (auto-hides after 2.5 s) and returns to idle. Main thread. */
    private fun error(msg: String) {
        inserter.release()
        state = State.IDLE
        pill.show(PillState.ERROR, msg)
    }

    fun shutdown() {
        dead = true
        main.removeCallbacks(autoStop)
        executor.shutdownNow()
        recorder.cancel()
        inserter.release()
        pill.hide()
        state = State.IDLE
    }
}
