using Voxa;
using Xunit;

public class HookKeysTests
{
    const int F9 = 0x78, LCtrl = 0xA2, LAlt = 0xA4;

    [Fact]
    public void NormalKeyIsActiveAndSwallowed()
    {
        var k = new HookKeys(); k.Set(new[] { F9 }, _ => false);
        Assert.True(k.Key(F9, true, false));
        Assert.True(k.Active);
        Assert.True(k.Key(F9, false, true));
        Assert.False(k.Active);
    }

    [Fact]
    public void AKeyHeldWhenTheSetChangesMustBeReleasedFirst()
    {
        // The user picked F9 in settings and is still holding it when the hook resumes.
        var k = new HookKeys(); k.Set(new[] { F9 }, vk => vk == F9);
        for (int i = 0; i < 5; i++)
        {
            Assert.True(k.Key(F9, true, false)); // autorepeat: swallowed, never a press
            Assert.False(k.Active);
        }
        Assert.False(k.Key(F9, false, true));    // the release goes through to the app that saw the press
        Assert.False(k.Active);
        Assert.True(k.Key(F9, true, false));     // a real press now works
        Assert.True(k.Active);
    }

    [Fact]
    public void HeldModifiersPassThroughAndDoNotCount()
    {
        var k = new HookKeys(); k.Set(new[] { LCtrl, LAlt }, _ => true);
        Assert.False(k.Key(LCtrl, true, false));
        Assert.False(k.Key(LAlt, true, false));
        Assert.False(k.Active);
        k.Key(LAlt, false, true); k.Key(LCtrl, false, true);
        k.Key(LCtrl, true, false); k.Key(LAlt, true, false);
        Assert.True(k.Active);
    }

    [Fact]
    public void ResetKeepsWaitingForTheRelease()
    {
        var k = new HookKeys(); k.Set(new[] { F9 }, vk => vk == F9);
        k.Reset();
        k.Key(F9, true, false);
        Assert.False(k.Active);
    }

    [Fact]
    public void UnwatchedKeysAndEmptySetAreIgnored()
    {
        var k = new HookKeys(); k.Set(new int[0], _ => true);
        Assert.False(k.Watches(F9));
        Assert.False(k.Key(F9, true, false));
        Assert.False(k.Active);
    }
}

public class TestLogTests
{
    [Fact]
    public void TestsDoNotWriteTheUsersLog()
    {
        Assert.NotEqual(System.IO.Path.Combine(Voxa.Log.DataDir, "native.log"), Voxa.Log.FilePath, System.StringComparer.OrdinalIgnoreCase);
        Assert.StartsWith(System.IO.Path.GetTempPath(), Voxa.Log.FilePath, System.StringComparison.OrdinalIgnoreCase);
    }
}
