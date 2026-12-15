using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Voxa
{
    public enum OverlayState { Idle, Rec, Busy }

    /// <summary>
    /// The recording pill: a port of Pill in OVERLAY_PS (commit 8feeba3). Per-pixel alpha via
    /// UpdateLayeredWindow, stepped by a 33 ms WinForms timer that only runs while shown or showing.
    /// The level comes from the recorder (already mapped to 0..1) instead of the endpoint meter.
    /// </summary>
    public sealed class Overlay : Form
    {
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref PT pptDst, ref SZ psize, IntPtr hdcSrc, ref PT pptSrc, int crKey, ref BLEND pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte op, flags, alpha, fmt; }

        const int N = 9;
        public readonly float S = 1f;
        readonly int pad, pw, ph;
        float alpha = 0f, lvl = 0f; int t = 0, mode = 0;
        readonly float[] lv = new float[N];
        readonly Timer timer;
        OverlayState want = OverlayState.Idle;

        /// <summary>Recorder level, 0..1. Read on every frame while recording.</summary>
        public float Level { get; set; }
        /// <summary>Optional pull source for Level (called on the UI thread each frame).</summary>
        public Func<float> LevelSource { get; set; }

        public Overlay()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) S = g.DpiX / 96f;
            pw = (int)Math.Round(152 * S); ph = (int)Math.Round(42 * S); pad = (int)Math.Round(2 * S);
            Width = pw + 2 * pad; Height = ph + 2 * pad;
            Place();
            timer = new Timer { Interval = 33 };
            timer.Tick += (s, e) => { try { Step(); } catch (Exception ex) { Log.Write("overlay: " + ex.Message); } };
        }

        /// <summary>Centred 26 px (scaled) above the primary working area. PowerShell's [int] rounds half to even, as Math.Round does.</summary>
        void Place()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Left + (int)Math.Round((wa.Width - Width) / 2.0), wa.Bottom - Height - (int)Math.Round(26 * S));
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x80000 | 0x8; return cp; }
        }

        public void SetState(OverlayState s)
        {
            want = s;
            if (s != OverlayState.Idle || Visible) timer.Start();
        }

        static GraphicsPath Cap(float x, float y, float w, float h)
        {
            var p = new GraphicsPath(); p.AddArc(x, y, h, h, 90, 180); p.AddArc(x + w - h, y, h, h, 270, 180); p.CloseFigure(); return p;
        }

        void Step()
        {
            int w = want == OverlayState.Rec ? 1 : want == OverlayState.Busy ? 2 : 0;
            if (w != 0) mode = w;
            t++;
            float v = 0f;
            if (w == 1)
            {
                if (LevelSource != null) Level = LevelSource();
                float raw01 = Math.Max(0f, Math.Min(1f, Level));
                lvl = Math.Max(raw01, lvl * 0.8f); v = lvl;
            }
            else if (w == 2) { v = 0.14f + 0.1f * (float)Math.Sin(t * 0.3); lvl = 0f; }
            for (int i = 0; i < N - 1; i++) lv[i] = lv[i + 1];
            lv[N - 1] = v;
            if (w != 0) { if (!Visible) { alpha = 0f; Place(); Show(); } alpha = Math.Min(1f, alpha + 0.25f); }
            else if (Visible)
            {
                alpha -= 0.2f;
                if (alpha <= 0f) { alpha = 0f; Hide(); for (int i = 0; i < N; i++) lv[i] = 0f; mode = 0; timer.Stop(); return; }
            }
            else { timer.Stop(); return; }
            Render();
        }

        void Render()
        {
            using (Bitmap b = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.Clear(Color.Transparent);
                    float x0 = pad, y0 = pad, w = pw, h = ph, cy = y0 + h / 2f; bool rec = mode == 1;
                    // flat pill, same as the Android one: #111110, 152x42
                    using (GraphicsPath p = Cap(x0, y0, w, h)) using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, 17, 17, 16))) g.FillPath(bg, p);
                    // pink mic dot: 26 across, centred 25 from the left, five dark lines
                    float cx = x0 + 25f * S, r = 13f * S;
                    Color pink = Color.FromArgb(255, 255, 46, 147);
                    using (SolidBrush db = new SolidBrush(pink)) g.FillEllipse(db, cx - r, cy - r, 2 * r, 2 * r);
                    using (Pen lp = new Pen(Color.FromArgb(255, 17, 17, 16), 2.6f * S))
                    {
                        lp.StartCap = LineCap.Round; lp.EndCap = LineCap.Round;
                        float[] hs = { 4f, 8f, 11f, 7f, 3f };
                        for (int i = 0; i < 5; i++) { float x = x0 + (18f + i * 3.5f) * S, hh = hs[i] * S; g.DrawLine(lp, x, cy - hh, x, cy + hh); }
                    }
                    // nine level bars: pink while recording, grey while working
                    float bw = 5f * S, rr = h / 2f, rc = x0 + w - rr;
                    using (Pen bp = new Pen(rec ? pink : Color.FromArgb(255, 150, 150, 145), bw))
                    {
                        bp.StartCap = LineCap.Round; bp.EndCap = LineCap.Round;
                        for (int i = 0; i < N; i++)
                        {
                            float x = x0 + (58f + i * 10f) * S;
                            float room = rr; if (x > rc) { float dx = x - rc; room = (float)Math.Sqrt(Math.Max(0f, rr * rr - dx * dx)); }
                            float hh = Math.Min((2f + lv[i] * 22f) * S, Math.Min(cy - y0 - 5f * S, room - bw / 2f - 1.5f * S));
                            g.DrawLine(bp, x, cy - hh, x, cy + hh);
                        }
                    }
                }
                IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hb = b.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hb);
                try
                {
                    PT dst = new PT { x = Left, y = Top }; PT src = new PT(); SZ sz = new SZ { cx = Width, cy = Height };
                    BLEND bl = new BLEND { op = 0, flags = 0, alpha = (byte)Math.Round(255 * alpha), fmt = 1 };
                    UpdateLayeredWindow(Handle, screen, ref dst, ref sz, mem, ref src, 0, ref bl, 2);
                }
                finally { SelectObject(mem, old); DeleteObject(hb); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
