namespace Voxa
{
    public enum HoldEvent { None, Start, Stop, Lock }

    /// <summary>
    /// The HOLD_PS main loop as a pure state machine. Call Step on every change of the key state
    /// and periodically while On (for the cap). Start = begin recording, Stop = finish it (the
    /// loop's Fin), Lock = keep recording hands-free after a double tap.
    /// </summary>
    public sealed class HoldLogic
    {
        public const int TapMs = 300, DoubleTapMs = 700, CapMs = 600000;

        bool prevA, stopNext, hasTap;
        int t0, lastTap;

        /// <summary>A recording started by the key is running.</summary>
        public bool On { get; private set; }
        /// <summary>Hands-free after a double tap.</summary>
        public bool Locked { get; private set; }
        /// <summary>The last key state passed to Step.</summary>
        public bool Active => prevA;

        public HoldEvent Step(bool a, int now, bool lockEnabled)
        {
            var e = HoldEvent.None;
            if (a && !prevA)
            {
                if (Locked) stopNext = true;
                else { On = true; t0 = now; e = HoldEvent.Start; }
            }
            else if (!a && prevA)
            {
                if (Locked) { if (stopNext) e = Fin(); }
                else if (On)
                {
                    int held = unchecked(now - t0);
                    if (lockEnabled && held < TapMs && hasTap && unchecked(now - lastTap) < DoubleTapMs)
                    { Locked = true; hasTap = false; e = HoldEvent.Lock; }
                    else
                    {
                        if (held < TapMs) { lastTap = now; hasTap = true; }
                        e = Fin();
                    }
                }
            }
            if (Locked && !stopNext && unchecked(now - t0) > CapMs) e = Fin();
            prevA = a;
            return e;
        }

        /// <summary>
        /// The recording ended some other way (hotkey, settings, mic failure): forget On, Locked and
        /// stopNext. The key state is kept, so releasing a key that is still held does nothing.
        /// </summary>
        public void Reset() { On = false; Locked = false; stopNext = false; }

        HoldEvent Fin() { On = false; Locked = false; stopNext = false; return HoldEvent.Stop; }
    }
}
