using System;
using System.Linq;
using Voxa;
using Xunit;

public class SpeechGateTests
{
    static short[] Sine(int amp, int n = 16000) =>
        Enumerable.Range(0, n).Select(i => (short)(int)(amp * Math.Sin(2 * Math.PI * 440 * i / 16000))).ToArray();

    [Fact]
    public void ZerosAreNotSpeech() => Assert.False(SpeechGate.Analyze(new short[16000]).Speech);

    [Fact]
    public void LoudToneIsSpeech() => Assert.True(SpeechGate.Analyze(Sine(3000)).Speech);

    [Fact]
    public void SingleClickIsNotSpeech()
    {
        var pcm = new short[16000];
        for (int i = 8000; i < 8000 + SpeechGate.Frame; i++) pcm[i] = 20000;
        var s = SpeechGate.Analyze(pcm);
        Assert.True(s.Max >= SpeechGate.PeakMin);
        Assert.False(s.Speech);
    }

    [Fact]
    public void TrimsSilenceKeepingPadding()
    {
        var pcm = new short[16000].Concat(Sine(3000)).Concat(new short[32000]).ToArray();
        var s = SpeechGate.Analyze(pcm);
        Assert.True(s.Speech);
        int n = SpeechGate.Trim(pcm, s).Length;
        Assert.InRange(n, 24000, 26400);
    }

    [Fact]
    public void TrimLeavesSilentInputAlone()
    {
        var pcm = new short[16000];
        Assert.Equal(pcm.Length, SpeechGate.Trim(pcm, SpeechGate.Analyze(pcm)).Length);
    }

    [Fact]
    public void WavRoundTrips()
    {
        var pcm = Sine(3000, 1000);
        var wav = SpeechGate.ToWav(pcm);
        Assert.Equal(44 + 2000, wav.Length);
        Assert.Equal(pcm, SpeechGate.WavPcm(wav));
    }
}
