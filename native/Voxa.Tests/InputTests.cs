using Xunit;

namespace Voxa.Tests
{
    public class InputTests
    {
        [Theory]
        [InlineData("CmdOrCtrl+Shift+Space", Hotkey.MOD_CONTROL | Hotkey.MOD_SHIFT, 0x20)]
        [InlineData("Alt+F9", Hotkey.MOD_ALT, 0x78)]
        [InlineData("Ctrl+Alt+k", Hotkey.MOD_CONTROL | Hotkey.MOD_ALT, 'K')]
        [InlineData("Super+1", Hotkey.MOD_WIN, '1')]
        [InlineData("Ctrl++", Hotkey.MOD_CONTROL, 0xBB)]
        public void HotkeyParses(string accel, uint mods, int vk)
        {
            Assert.True(Hotkey.TryParse(accel, out var m, out var v));
            Assert.Equal(mods, m);
            Assert.Equal((uint)vk, v);
        }

        [Theory]
        [InlineData("")]
        [InlineData("Ctrl+Shift")]
        [InlineData("Ctrl+A+B")]
        [InlineData("Ctrl+Bogus")]
        [InlineData("F25")]
        public void HotkeyRejects(string accel) => Assert.False(Hotkey.TryParse(accel, out _, out _));

        [Theory]
        [InlineData("ControlLeft", 0xA2)]
        [InlineData("AltLeft", 0xA4)]
        [InlineData("F13", 0x7C)]
        [InlineData("KeyQ", 'Q')]
        [InlineData("Digit7", 0x37)]
        [InlineData("Numpad3", 0x63)]
        [InlineData("Nonsense", 0)]
        public void VkOfMatchesJs(string code, int vk) => Assert.Equal(vk, KeyHook.VkOf(code));

        [Fact]
        public void MicPickExactThenPrefixThenDefault()
        {
            var devs = new[] { "Microphone (Realtek(R) Audio)", "Headset Microphone (Jabra Evol" };
            Assert.Equal(1u, Recorder.Pick(devs, "Headset Microphone (Jabra Evol", out var miss)); Assert.False(miss);
            // A saved full name longer than the 31-character waveIn name still matches.
            Assert.Equal(1u, Recorder.Pick(devs, "Headset Microphone (Jabra Evolve2 65)", out miss)); Assert.False(miss);
            Assert.Equal(uint.MaxValue, Recorder.Pick(devs, "USB Mic", out miss)); Assert.True(miss);
            Assert.Equal(uint.MaxValue, Recorder.Pick(devs, "", out miss)); Assert.False(miss);
            Assert.Equal(uint.MaxValue, Recorder.Pick(devs, "default", out miss)); Assert.False(miss);
        }

        [Fact]
        public void LevelUsesOverlayMeterMapping()
        {
            Assert.Equal(0f, Recorder.LevelOf(0));
            Assert.Equal(0f, Recorder.LevelOf(400)); // sqrt(0.0122) = 0.11 < 0.12
            Assert.Equal(1f, Recorder.LevelOf(32767));
            Assert.Equal((float)((System.Math.Sqrt(0.25) - 0.12) / 0.6), Recorder.LevelOf(8192), 5);
        }
    }
}
