using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Interactive physical throwable yarn ball unified from cat-cursor v1.4 + MyCursorPet:
// - Click & drag to toss across monitors; bounces cleanly off work-area edges with spin & friction
// - Fast pointer swipes bat the ball; right-click puts the ball away immediately
// - Theme-synced yarn color (Warm Gold / Red Yarn / Amber) + bounded playful pet batting (no infinite loop!)
sealed class YarnBall : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public int size, width, height; public short planes, depth; public int format, length, x, y, used, important; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend { public byte op, flags, opacity, alpha; }

    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point at, ref Size size, IntPtr src, ref Point from, uint key, ref Blend b, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    sealed class BallWindow : NativeWindow
    {
        public Action OnGrab, OnDismiss, OnNcDestroy, OnSurfaceReset;
        public BallWindow()
        {
            CreateHandle(new CreateParams
            {
                Caption = "MyCursorPet Yarn Ball",
                Style = unchecked((int)0x80000000),
                ExStyle = 0x80000 | 0x8 | 0x80 | 0x08000000
            });
            DesktopSense.HardenLayeredHwnd(Handle);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0082) // WM_NCDESTROY
            {
                if (OnNcDestroy != null) OnNcDestroy();
            }
            if (m.Msg == 0x201 && OnGrab != null) OnGrab();
            else if (m.Msg == 0x204 && OnDismiss != null) { OnDismiss(); return; }
            if (DesktopSense.HandleLayeredWndProc(ref m, Handle, false, OnSurfaceReset)) return;
            base.WndProc(ref m);
        }
    }

    static readonly Random Rng = new Random();
    BallWindow win;
    IntPtr dc, dib, bits, oldObj;
    Bitmap bmp;
    Graphics bmpG;
    int surfSize, lastTheme = -1;
    double x, y, vx, vy, spin, lx, ly, dpi = 1.0;
    double batCooldown;
    int autoBatsRemaining;
    bool grabbed, gone, captureHidden, tempHidden, visible, affinitySet, appliedCapHide, justShown;
    const double R = 17.0;

    public bool Present { get { return win != null && win.Handle != IntPtr.Zero; } }
    public bool Held { get { return grabbed; } }
    public bool Moving { get { return Present && !tempHidden && (grabbed || Math.Sqrt(vx * vx + vy * vy) > 3.0); } }
    public Point Position { get { return new Point((int)Math.Round(x), (int)Math.Round(y)); } }

    public bool ConsumeJustShown()
    {
        bool v = justShown;
        justShown = false;
        return v;
    }

    public void SetTemporarilyHidden(bool hide)
    {
        if (win == null || win.Handle == IntPtr.Zero || tempHidden == hide) return;
        tempHidden = hide;
        if (hide)
        {
            ShowWindow(win.Handle, 0);
            visible = false;
        }
        else
        {
            if (Paint(lastTheme >= 0 ? lastTheme : 0))
            {
                ShowWindow(win.Handle, 8);
                visible = true;
                justShown = true;
                if (!affinitySet || appliedCapHide != captureHidden)
                    SetCaptureHide(captureHidden);
            }
        }
    }

    public void SetCaptureHide(bool hide)
    {
        captureHidden = hide;
        if (!tempHidden && win != null && win.Handle != IntPtr.Zero)
        {
            appliedCapHide = hide;
            affinitySet = true;
            if (SetWindowDisplayAffinity(win.Handle, hide ? 0x11u : 0x00u))
                Paint(lastTheme >= 0 ? lastTheme : 0);
        }
        else
        {
            affinitySet = false;
        }
    }

    public void Toss(Point cursor, float monDpi, bool hideFromCapture, int theme, bool keepBehindTopMostPanels = false)
    {
        dpi = Math.Max(1f, monDpi);
        gone = false;
        grabbed = false;
        tempHidden = false;
        captureHidden = hideFromCapture;
        autoBatsRemaining = 3;
        batCooldown = 0.35;
        if (win == null || win.Handle == IntPtr.Zero)
        {
            win = new BallWindow
            {
                OnGrab = delegate { grabbed = true; vx = vy = 0; autoBatsRemaining = 3; },
                OnDismiss = delegate { gone = true; },
                OnNcDestroy = delegate { visible = false; affinitySet = false; grabbed = false; tempHidden = false; ReleaseSurface(); },
                OnSurfaceReset = delegate { if (!tempHidden && win != null && win.Handle != IntPtr.Zero) Paint(lastTheme >= 0 ? lastTheme : 0); }
            };
        }
        x = lx = cursor.X;
        y = ly = cursor.Y;
        double dir = Rng.Next(2) == 0 ? 1.0 : -1.0;
        vx = (380.0 + Rng.NextDouble() * 240.0) * dir * dpi;
        vy = (-260.0 + Rng.NextDouble() * 520.0) * dpi;
        lastTheme = theme;
        if (Paint(theme))
        {
            if (keepBehindTopMostPanels)
                SetWindowPos(win.Handle, new IntPtr(-2), 0, 0, 0, 0, 0x041B);
            ShowWindow(win.Handle, 8);
            visible = true;
            justShown = true;
            if (!tempHidden && win != null && win.Handle != IntPtr.Zero)
            {
                appliedCapHide = captureHidden;
                affinitySet = true;
                if (SetWindowDisplayAffinity(win.Handle, captureHidden ? 0x11u : 0x00u))
                    Paint(lastTheme >= 0 ? lastTheme : 0);
            }
        }
        else if (visible && win != null && win.Handle != IntPtr.Zero)
        {
            ShowWindow(win.Handle, 0);
            visible = false;
        }
    }

    // Playful bounded pet batting: bats up to 3 diminishing times after a throw/swipe, then rests cleanly!
    public bool NudgeFromPet(double petX, double petY, double petSpeed)
    {
        if (win == null || grabbed || batCooldown > 0 || autoBatsRemaining <= 0) return false;
        double ox = x - petX, oy = y - petY;
        double d = Math.Sqrt(ox * ox + oy * oy);
        double ballSpd = Math.Sqrt(vx * vx + vy * vy);
        if (d < 46 * dpi && ballSpd < 160 * dpi && (petSpeed > 85.0 || autoBatsRemaining == 3))
        {
            double nx = d > 1 ? ox / d : 1.0;
            double ny = d > 1 ? oy / d : -0.3;
            double power = 0.55 + 0.18 * autoBatsRemaining;
            vx += nx * 320.0 * power * dpi;
            vy += ny * 220.0 * power * dpi;
            autoBatsRemaining--;
            batCooldown = 0.85;
            return true;
        }
        return false;
    }

    public void Remove()
    {
        if (win != null) { if (win.Handle != IntPtr.Zero) win.DestroyHandle(); win = null; }
        ReleaseSurface();
        grabbed = false;
        gone = false;
        visible = false;
        tempHidden = false;
        affinitySet = false;
    }

    public void Step(double dt, Point cursor, bool leftHeld, float monDpi, int theme)
    {
        if (win == null) return;
        if (gone) { Remove(); return; }
        dpi = Math.Max(1f, monDpi);
        double safeDt = Math.Max(0.004, Math.Min(0.05, dt));
        if (batCooldown > 0) batCooldown = Math.Max(0, batCooldown - safeDt);
        double px = (cursor.X - lx) / safeDt, py = (cursor.Y - ly) / safeDt;
        double r = R * dpi;
        lx = cursor.X; ly = cursor.Y;
        bool wasMoving = Moving;

        if (grabbed)
        {
            if (leftHeld)
            {
                vx += (px - vx) * 0.35;
                vy += (py - vy) * 0.35;
                spin += (cursor.X - x) / Math.Max(1.0, r);
                x = cursor.X;
                y = cursor.Y;
                autoBatsRemaining = 3;
            }
            else
            {
                grabbed = false;
                double s = Math.Sqrt(vx * vx + vy * vy), top = 1600.0 * dpi;
                if (s > top) { vx *= top / s; vy *= top / s; }
                batCooldown = 0.35;
            }
        }
        else
        {
            double ox = x - cursor.X, oy = y - cursor.Y;
            double d = Math.Sqrt(ox * ox + oy * oy);
            double sp = Math.Sqrt(px * px + py * py);
            if (!leftHeld && d < r + 5 * dpi && sp > 420.0 * dpi)
            {
                double n = Math.Max(d, 1.0), push = Math.Min(700.0 * dpi, sp * 0.45);
                vx = ox / n * push * 0.4 + px / sp * push;
                vy = oy / n * push * 0.4 + py / sp * push;
                autoBatsRemaining = 3;
                batCooldown = 0.35;
            }
            x += vx * safeDt;
            y += vy * safeDt;
            spin += vx * safeDt / Math.Max(1.0, r);
            double f = Math.Exp(-1.45 * safeDt);
            vx *= f; vy *= f;
            if (Math.Sqrt(vx * vx + vy * vy) < 3.0) vx = vy = 0;

            Rectangle b = Screen.FromPoint(new Point((int)x, (int)y)).WorkingArea;
            if (x < b.Left + r) { x = b.Left + r; vx = Math.Abs(vx) * 0.72; }
            if (x > b.Right - r) { x = b.Right - r; vx = -Math.Abs(vx) * 0.72; }
            if (y < b.Top + r) { y = b.Top + r; vy = Math.Abs(vy) * 0.72; }
            if (y > b.Bottom - r) { y = b.Bottom - r; vy = -Math.Abs(vy) * 0.72; }
        }
        if (Moving || wasMoving || theme != lastTheme)
        {
            lastTheme = theme;
            if (!Paint(theme))
            {
                if (win != null && win.Handle != IntPtr.Zero) ShowWindow(win.Handle, 0);
                visible = false;
            }
            else if (!visible && !tempHidden && win != null && win.Handle != IntPtr.Zero)
            {
                ShowWindow(win.Handle, 8);
                visible = true;
                justShown = true;
            }
        }
    }

    public void Raise()
    {
        if (win != null && win.Handle != IntPtr.Zero && !tempHidden)
            SetWindowPos(win.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
    }

    public void RaiseBehind(IntPtr afterHwnd)
    {
        if (win != null && win.Handle != IntPtr.Zero && !tempHidden && afterHwnd != IntPtr.Zero)
        {
            if (!DesktopSense.IsWindowTopMost(win.Handle))
                SetWindowPos(win.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
            SetWindowPos(win.Handle, afterHwnd, 0, 0, 0, 0, 0x041B);
        }
    }

    public void DemoteBelowTopMost()
    {
        if (win != null && win.Handle != IntPtr.Zero && !tempHidden && DesktopSense.IsWindowTopMost(win.Handle))
            SetWindowPos(win.Handle, new IntPtr(-2), 0, 0, 0, 0, 0x041B);
    }

    void EnsureSurface(int n)
    {
        if (surfSize == n && dc != IntPtr.Zero) return;
        ReleaseSurface();
        dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) return;
        var h = new Header { size = 40, width = n, height = -n, planes = 1, depth = 32 };
        dib = CreateDIBSection(dc, ref h, 0, out bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero)
        {
            DeleteDC(dc);
            dc = IntPtr.Zero;
            bits = IntPtr.Zero;
            return;
        }
        oldObj = SelectObject(dc, dib);
        bmp = new Bitmap(n, n, n * 4, PixelFormat.Format32bppPArgb, bits);
        bmpG = Graphics.FromImage(bmp);
        bmpG.SmoothingMode = SmoothingMode.AntiAlias;
        bmpG.PixelOffsetMode = PixelOffsetMode.HighQuality;
        surfSize = n;
    }

    void ReleaseSurface()
    {
        if (bmpG != null) { bmpG.Dispose(); bmpG = null; }
        if (bmp != null) { bmp.Dispose(); bmp = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, oldObj);
            DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero;
        }
        surfSize = 0;
    }

    bool Paint(int theme)
    {
        int n = Math.Max(48, (int)Math.Ceiling(64 * dpi));
        EnsureSurface(n);
        if (bmp == null || bmpG == null || dc == IntPtr.Zero || win == null || win.Handle == IntPtr.Zero) return false;
        Color mainCol = theme == 1 ? Color.FromArgb(255, 194, 58, 84) : Color.FromArgb(255, 232, 178, 56);
        Color darkCol = theme == 1 ? Color.FromArgb(200, 142, 34, 57) : Color.FromArgb(195, 176, 122, 24);
        Color tailCol = theme == 1 ? Color.FromArgb(245, 194, 58, 84) : Color.FromArgb(245, 224, 152, 48);

        Graphics g = bmpG;
        {
            g.ResetTransform();
            g.ResetClip();
            g.Clear(Color.Transparent);
            float sc = n / 64f;
            g.ScaleTransform(sc, sc);

            const float r = 16f;
            using (var sh = new SolidBrush(Color.FromArgb(42, 32, 24, 24)))
                g.FillEllipse(sh, 18f, 42f, 34f, 11f);
            using (var wPen = new Pen(Color.White, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var tPen = new Pen(tailCol, 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawBezier(wPen, 38, 46, 48, 54, 53, 41, 61, 48);
                g.FillEllipse(Brushes.White, 32 - r - 2.0f, 32 - r - 2.0f, 2 * r + 4.0f, 2 * r + 4.0f);
                g.DrawBezier(tPen, 38, 46, 48, 54, 53, 41, 61, 48);
            }
            using (var ballBr = new SolidBrush(mainCol))
            using (var dark = new Pen(darkCol, 1.25f))
            using (var clip = new GraphicsPath())
            {
                g.FillEllipse(ballBr, 32 - r, 32 - r, 2 * r, 2 * r);
                clip.AddEllipse(32 - r + 0.5f, 32 - r + 0.5f, 2 * r - 1.0f, 2 * r - 1.0f);
                g.SetClip(clip);
                double[] turns = { 0.5, -1.0, 2.2 };
                int[] counts = { 5, 4, 4 };
                for (int set = 0; set < 3; set++)
                {
                    var st = g.Save();
                    g.TranslateTransform(32f, 32f);
                    g.RotateTransform((float)((turns[set] - spin) * 57.29578));
                    for (int i = 0; i < counts[set]; i++)
                    {
                        float q = -10f + i * 4.2f;
                        g.DrawBezier(dark, -r, q - 4, -r / 3f, q + 4, r * 0.25f, q + 4.5f, r * 0.75f, q - 3);
                    }
                    g.Restore(st);
                }
            }
            g.Flush(FlushIntention.Sync);
        }
        DesktopSense.FlushGdi();
        var at = new Point((int)Math.Round(x - n * 0.5), (int)Math.Round(y - n * 0.5));
        var sz = new Size(n, n);
        var zero = Point.Empty;
        var b = new Blend { opacity = 255, alpha = 1 };
        return UpdateLayeredWindow(win.Handle, IntPtr.Zero, ref at, ref sz, dc, ref zero, 0, ref b, 2);
    }

    public void Dispose()
    {
        Remove();
    }
}
