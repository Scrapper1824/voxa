using System;
using System.Collections.Generic;
using Voxa;
using Xunit;

public class PasterTests
{
    [Fact]
    public void WaitForCopyReturnsOnceTheSequenceChanges()
    {
        uint seq = 7; int sends = 0, slept = 0;
        bool ok = Paster.WaitForCopy(() => seq, () => sends++, ms => { slept += ms; if (slept == 300) seq++; });
        Assert.True(ok);
        Assert.Equal(1, sends);
        Assert.Equal(300, slept); // polled every 20 ms until the change, not a fixed wait
    }

    [Fact]
    public void WaitForCopySendsASecondCopyWhenTheFirstIsLost()
    {
        uint seq = 1; int sends = 0, slept = 0;
        var sentAt = new List<int>();
        bool ok = Paster.WaitForCopy(() => seq, () => { sends++; sentAt.Add(slept); }, ms => { slept += ms; if (sends == 2 && slept == 900) seq++; });
        Assert.True(ok);
        Assert.Equal(new[] { 0, 800 }, sentAt.ToArray()); // the second Ctrl+C after the full 800 ms
        Assert.Equal(900, slept);
    }

    [Fact]
    public void WaitForCopyGivesUpAfterTwoTries()
    {
        int sends = 0, slept = 0;
        Assert.False(Paster.WaitForCopy(() => 5u, () => sends++, ms => slept += ms));
        Assert.Equal(2, sends);
        Assert.Equal(1600, slept);
    }

    [Fact]
    public void WaitKeysUpWaitsForReleaseButIsBounded()
    {
        int slept = 0;
        Assert.True(Paster.WaitKeysUp(() => slept >= 50, ms => slept += ms));
        Assert.Equal(50, slept);
        slept = 0;
        Assert.False(Paster.WaitKeysUp(() => false, ms => slept += ms));
        Assert.Equal(Paster.KeysUpWaitMs, slept);
        slept = 0;
        Assert.True(Paster.WaitKeysUp(() => true, ms => slept += ms));
        Assert.Equal(0, slept);
    }
}
