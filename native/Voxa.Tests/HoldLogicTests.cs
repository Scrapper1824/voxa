using System.Collections.Generic;
using Xunit;

namespace Voxa.Tests
{
    public class HoldLogicTests
    {
        // Drives the state machine like the HOLD_PS loop: a list of (time, active) changes,
        // with a poll every 3 ms in between, and returns every non-None event with its time.
        static List<(int t, HoldEvent e)> Run(bool lockOn, int end, params (int t, bool a)[] changes)
        {
            var h = new HoldLogic();
            var r = new List<(int, HoldEvent)>();
            bool a = false; int i = 0;
            for (int now = 1000; now <= 1000 + end; now += 3)
            {
                while (i < changes.Length && 1000 + changes[i].t <= now) a = changes[i++].a;
                var e = h.Step(a, now, lockOn);
                if (e != HoldEvent.None) r.Add((now - 1000, e));
            }
            return r;
        }

        [Fact]
        public void HoldGivesStartThenStop()
        {
            var r = Run(true, 2000, (0, true), (1000, false));
            Assert.Equal(2, r.Count);
            Assert.Equal(HoldEvent.Start, r[0].e);
            Assert.Equal(HoldEvent.Stop, r[1].e);
            Assert.InRange(r[1].t, 1000, 1003);
        }

        [Fact]
        public void DoubleTapLocksAndNextPressStops()
        {
            var r = Run(true, 5000, (0, true), (100, false), (300, true), (400, false), (3000, true), (3100, false));
            Assert.Equal(new[] { HoldEvent.Start, HoldEvent.Stop, HoldEvent.Start, HoldEvent.Lock, HoldEvent.Stop },
                r.ConvertAll(x => x.e).ToArray());
            Assert.InRange(r[4].t, 3100, 3103); // stops on the release of the next press
        }

        [Fact]
        public void DoubleTapWithLockDisabledIsTwoShortRecordings()
        {
            var r = Run(false, 2000, (0, true), (100, false), (300, true), (400, false));
            Assert.Equal(new[] { HoldEvent.Start, HoldEvent.Stop, HoldEvent.Start, HoldEvent.Stop },
                r.ConvertAll(x => x.e).ToArray());
        }

        [Fact]
        public void SecondTapTooLateDoesNotLock()
        {
            var r = Run(true, 2000, (0, true), (100, false), (900, true), (1000, false));
            Assert.Equal(new[] { HoldEvent.Start, HoldEvent.Stop, HoldEvent.Start, HoldEvent.Stop },
                r.ConvertAll(x => x.e).ToArray());
        }

        [Fact]
        public void LongSecondPressDoesNotLock()
        {
            var r = Run(true, 2000, (0, true), (100, false), (300, true), (700, false));
            Assert.Equal(new[] { HoldEvent.Start, HoldEvent.Stop, HoldEvent.Start, HoldEvent.Stop },
                r.ConvertAll(x => x.e).ToArray());
        }

        [Fact]
        public void LockedOverCapStops()
        {
            var h = new HoldLogic();
            Assert.Equal(HoldEvent.Start, h.Step(true, 0, true));
            Assert.Equal(HoldEvent.Stop, h.Step(false, 100, true));
            Assert.Equal(HoldEvent.Start, h.Step(true, 300, true));
            Assert.Equal(HoldEvent.Lock, h.Step(false, 400, true));
            Assert.True(h.Locked);
            Assert.Equal(HoldEvent.None, h.Step(false, 300 + 600000, true));
            Assert.Equal(HoldEvent.Stop, h.Step(false, 300 + 600001, true));
            Assert.False(h.Locked);
            Assert.False(h.On);
            // A press after the cap starts a new recording.
            Assert.Equal(HoldEvent.Start, h.Step(true, 700000, true));
        }

        [Fact]
        public void ResetAfterLockLetsTheNextHoldRecord()
        {
            var h = new HoldLogic();
            Assert.Equal(HoldEvent.Start, h.Step(true, 0, true));
            Assert.Equal(HoldEvent.Stop, h.Step(false, 100, true));
            Assert.Equal(HoldEvent.Start, h.Step(true, 300, true));
            Assert.Equal(HoldEvent.Lock, h.Step(false, 400, true));
            h.Reset(); // stopped by the hotkey, not the talk key
            Assert.False(h.Locked); Assert.False(h.On);
            Assert.Equal(HoldEvent.Start, h.Step(true, 5000, true));
            Assert.Equal(HoldEvent.Stop, h.Step(false, 6000, true));
        }

        [Fact]
        public void ResetWhileHeldIgnoresTheRelease()
        {
            var h = new HoldLogic();
            Assert.Equal(HoldEvent.Start, h.Step(true, 0, true));
            h.Reset(); // e.g. the microphone failed to open
            Assert.Equal(HoldEvent.None, h.Step(false, 1000, true));
            Assert.Equal(HoldEvent.Start, h.Step(true, 2000, true));
        }

        [Fact]
        public void HoldIsNotCapped()
        {
            var h = new HoldLogic();
            Assert.Equal(HoldEvent.Start, h.Step(true, 0, true));
            Assert.Equal(HoldEvent.None, h.Step(true, 700000, true));
            Assert.Equal(HoldEvent.Stop, h.Step(false, 700001, true));
        }

        [Fact]
        public void TickCountWrapIsHandled()
        {
            var h = new HoldLogic();
            Assert.Equal(HoldEvent.Start, h.Step(true, int.MaxValue - 50, true));
            Assert.Equal(HoldEvent.Stop, h.Step(false, unchecked(int.MaxValue + 50), true));
            Assert.Equal(HoldEvent.Start, h.Step(true, unchecked(int.MaxValue + 200), true));
            Assert.Equal(HoldEvent.Lock, h.Step(false, unchecked(int.MaxValue + 300), true));
        }
    }
}
