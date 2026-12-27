using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Stage 3 (Item 18): Multi-Pet Squad (up to 3 simultaneous 3D pets on desktop with playful follow & banter!)
// Hosted cleanly on DesktopCat's existing VSync render thread — zero extra threads, zero handle leaks, full WM_NCDESTROY recovery.
sealed class SquadMemberOverlay : NativeWindow, IDisposable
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
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    const int WM_NCDESTROY = 0x0082;
    const int WM_NCHITTEST = 0x0084;
    const uint WM_CLOSE = 0x0010;

    PetStageRenderer stage;
    readonly DesktopCat.Input localInput = new DesktopCat.Input();
    readonly int slotIndex; // 1 or 2

    IntPtr dc, dib, bits, prevObj;
    Bitmap bitmap;
    Graphics bmpGraphics;
    int side;
    int ownerThreadId;
    Rectangle prevDirty = Rectangle.Empty;
    bool visible, ready, lastCapHide, affinityApplied;
    volatile bool disposed;
    double orbitPhase;
    double nextBanterAt = 12.0;

    public SquadMemberOverlay(int slot)
    {
        slotIndex = slot;
        orbitPhase = slot == 1 ? 2.3 : -2.1;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST) { m.Result = new IntPtr(-1); return; }
        if (m.Msg == WM_NCDESTROY)
        {
            visible = false;
            affinityApplied = false;
            ReleaseSurface();
        }
        base.WndProc(ref m);
    }

    void EnsureWindow()
    {
        if (Handle != IntPtr.Zero) return;
        ownerThreadId = Thread.CurrentThread.ManagedThreadId;
        affinityApplied = false;
        visible = false;
        CreateHandle(new CreateParams
        {
            Caption = "MyCursorPet Squad " + slotIndex,
            Style = unchecked((int)0x80000000),
            ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
        });
    }

    bool EnsureSurface(int wantSide)
    {
        if (wantSide <= 0) return false;
        if (wantSide == side && dc != IntPtr.Zero && bits != IntPtr.Zero && bmpGraphics != null) return true;
        ReleaseSurface();
        IntPtr newDc = CreateCompatibleDC(IntPtr.Zero);
        if (newDc == IntPtr.Zero) return false;
        var hdr = new Header { size = 40, width = wantSide, height = -wantSide, planes = 1, depth = 32 };
        IntPtr newBits;
        IntPtr newDib = CreateDIBSection(newDc, ref hdr, 0, out newBits, IntPtr.Zero, 0);
        if (newDib == IntPtr.Zero || newBits == IntPtr.Zero)
        {
            if (newDib != IntPtr.Zero) DeleteObject(newDib);
            DeleteDC(newDc);
            return false;
        }
        IntPtr old = SelectObject(newDc, newDib);
        try
        {
            bitmap = new Bitmap(wantSide, wantSide, wantSide * 4, PixelFormat.Format32bppPArgb, newBits);
            bmpGraphics = Graphics.FromImage(bitmap);
            bmpGraphics.SmoothingMode = SmoothingMode.AntiAlias;
            bmpGraphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            bmpGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            dc = newDc; dib = newDib; bits = newBits; prevObj = old; side = wantSide;
            prevDirty = Rectangle.Empty;
            return true;
        }
        catch (Exception)
        {
            if (bmpGraphics != null) { bmpGraphics.Dispose(); bmpGraphics = null; }
            if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
            SelectObject(newDc, old);
            DeleteObject(newDib);
            DeleteDC(newDc);
            return false;
        }
    }

    static unsafe void ClearRect(IntPtr pxBits, int s, Rectangle dirty)
    {
        if (pxBits == IntPtr.Zero || s <= 0 || dirty.IsEmpty) return;
        int x0 = Math.Max(0, dirty.Left), y0 = Math.Max(0, dirty.Top);
        int x1 = Math.Min(s - 1, dirty.Right - 1), y1 = Math.Min(s - 1, dirty.Bottom - 1);
        if (x0 > x1 || y0 > y1) return;
        int span = x1 - x0 + 1;
        int* basePtr = (int*)pxBits;
        for (int y = y0; y <= y1; y++)
        {
            int* p = basePtr + y * s + x0;
            int n = span;
            while (n-- > 0) *p++ = 0;
        }
    }

    void ReleaseSurface()
    {
        if (bmpGraphics != null) { bmpGraphics.Dispose(); bmpGraphics = null; }
        if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
        if (dc != IntPtr.Zero)
        {
            SelectObject(dc, prevObj);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(dc);
            dc = IntPtr.Zero; dib = IntPtr.Zero; bits = IntPtr.Zero; prevObj = IntPtr.Zero;
        }
        side = 0;
        prevDirty = Rectangle.Empty;
    }

    public void HideOverlay()
    {
        if (visible && Handle != IntPtr.Zero) { ShowWindow(Handle, 0); visible = false; }
    }

    public void SetCaptureHide(bool hide)
    {
        if (Handle != IntPtr.Zero && (!affinityApplied || hide != lastCapHide))
        {
            lastCapHide = hide;
            affinityApplied = true;
            try { SetWindowDisplayAffinity(Handle, hide ? 0x11u : 0x00u); } catch (Exception) { }
        }
    }

    // Full deactivation when user switches squadCount back down (releases DIB + 3D Cat buffers cleanly!)
    public void Deactivate()
    {
        HideOverlay();
        ReleaseSurface();
        if (stage != null) { stage.Dispose(); stage = null; }
        ready = false;
    }

    public void RaiseBehind(IntPtr leadHwnd)
    {
        if (visible && Handle != IntPtr.Zero && leadHwnd != IntPtr.Zero)
            SetWindowPos(Handle, leadHwnd, 0, 0, 0, 0, 0x413);
    }

    // Companion AI: follows primary pet at playful social spacing, rests when lead rests, exchanges banter when near!
    public void StepAndRender(
        double now, double dt, int coatId, int wantSide, Rectangle area,
        float scale, float dpi, float menuShrink, double fadeAlpha,
        bool showBones, bool allowSleep, int idleToyMode, int lang, int theme,
        bool hideFromCapture, double leadPetX, double leadPetY, string leadState,
        Point cursorPt, IntPtr leadHwnd, bool headlessTest)
    {
        if (disposed || fadeAlpha < 0.02) { HideOverlay(); return; }
        if (!headlessTest)
        {
            EnsureWindow();
            if (Handle == IntPtr.Zero) return;
            SetCaptureHide(hideFromCapture);
        }
        if (stage == null) stage = new PetStageRenderer();
        if (!EnsureSurface(wantSide)) return;

        // Freeze orbit when lead pet is calm/resting/sleeping so companion pets settle naturally beside lead pet!
        bool leadCalm = leadState == "idle" || leadState == "sit" || leadState == "sleep";
        if (!leadCalm)
            orbitPhase += dt * (slotIndex == 1 ? 0.35 : 0.28);
        else
        {
            // Gently settle to tidy left/right side spots beside the resting lead pet
            double restAng = slotIndex == 1 ? 2.55 : -0.58;
            double diff = Math.Atan2(Math.Sin(restAng - orbitPhase), Math.Cos(restAng - orbitPhase));
            orbitPhase += diff * Math.Min(1.0, dt * 1.8);
        }

        double offDist = (slotIndex == 1 ? 84.0 : 122.0) * scale * dpi;
        int tx = (int)Math.Round(leadPetX + Math.Cos(orbitPhase) * offDist);
        int ty = (int)Math.Round(leadPetY + Math.Sin(orbitPhase) * offDist * 0.42);
        tx = Math.Max(area.Left + 40, Math.Min(area.Right - 40, tx));
        ty = Math.Max(area.Top + 40, Math.Min(area.Bottom - 40, ty));

        localInput.pointer = new Point(tx, ty);
        localInput.time = now;
        localInput.dt = dt;
        localInput.toy = CursorToys.Default;
        localInput.toyReaction = true;
        localInput.press = 0;
        localInput.scroll = 0;
        localInput.volume = 0;
        localInput.grab = false;
        localInput.busy = false;
        localInput.typed = false;
        localInput.reset = !ready;
        localInput.demo = "";

        if (!ready)
        {
            nextBanterAt = now + 10.0 + slotIndex * 3.0;
        }
        else
        {
            double distToLead = Math.Sqrt((stage.PetScreenX - leadPetX) * (stage.PetScreenX - leadPetX) + (stage.PetScreenY - leadPetY) * (stage.PetScreenY - leadPetY));
            if (leadState == "sleep" && distToLead < 200.0 && now > nextBanterAt)
            {
                localInput.demo = "sleep";
                nextBanterAt = now + 22.0;
            }
            else if (distToLead < 155.0 && now > nextBanterAt && leadState != "sleep")
            {
                localInput.demo = (slotIndex == 1) ? "meow" : "pounce";
                nextBanterAt = now + 15.0 + slotIndex * 4.0;
            }
        }

        ready = true;
        ClearRect(bits, side, prevDirty);
        DesktopCat.Pose pose;
        prevDirty = stage.RenderFrame(
            bits, side, bmpGraphics, area, scale * 0.92f, dpi, menuShrink,
            coatId, showBones, allowSleep, false, idleToyMode, lang, theme, localInput, out pose);

        if (headlessTest) return;

        var sz = new Size(side, side);
        var srcPt = Point.Empty;
        byte op = (byte)Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, fadeAlpha)));
        var blend = new Blend { opacity = op, alpha = 1 };
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref pose.origin, ref sz, dc, ref srcPt, 0, ref blend, 2))
        {
            if (!visible)
            {
                ShowWindow(Handle, 8);
                visible = true;
                RaiseBehind(leadHwnd);
            }
        }
        else
        {
            visible = false;
        }
    }

    public bool HasRenderedPixels()
    {
        return !prevDirty.IsEmpty && prevDirty.Width >= 8 && prevDirty.Height >= 8;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        HideOverlay();
        ReleaseSurface();
        if (stage != null) { stage.Dispose(); stage = null; }
        IntPtr h = Handle;
        if (h != IntPtr.Zero)
        {
            if (ownerThreadId == 0 || Thread.CurrentThread.ManagedThreadId == ownerThreadId)
                DestroyHandle();
            else
                PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }
    }
}

static class MultiPetSquad
{
    public static int PickCompanionCoat(int primaryCoat, int slot)
    {
        // Smart thematic pairing!
        if (primaryCoat == Characters.Snowball) return slot == 1 ? Characters.Max : Characters.Gidget;
        if (primaryCoat == Characters.Chiikawa) return slot == 1 ? Characters.Hachiware : Characters.Usagi;
        if (primaryCoat == Characters.Voltpaw) return slot == 1 ? Characters.Emberfox : Characters.Frostbun;
        int group = Characters.GroupOf(primaryCoat);
        int start = Characters.GroupStart[group];
        int count = Characters.GroupCount[group];
        int rel = (primaryCoat - start + slot) % count;
        return start + rel;
    }

    public static void RunSelfTest()
    {
        var area = new Rectangle(0, 0, 1280, 720);
        using (var m1 = new SquadMemberOverlay(1))
        using (var m2 = new SquadMemberOverlay(2))
        {
            int c1 = PickCompanionCoat(Characters.Snowball, 1);
            int c2 = PickCompanionCoat(Characters.Snowball, 2);
            if (c1 != Characters.Max || c2 != Characters.Gidget)
                throw new InvalidDataException("Squad pairing mismatch");
            for (int f = 0; f < 4; f++)
            {
                m1.StepAndRender(f * 0.032, 0.032, c1, 240, area, 1f, 1f, 1f, 1.0, false, true, 0, 0, 0, false, 640, 360, "idle", new Point(640, 360), IntPtr.Zero, true);
                m2.StepAndRender(f * 0.032, 0.032, c2, 240, area, 1f, 1f, 1f, 1.0, false, true, 0, 0, 0, false, 640, 360, "idle", new Point(640, 360), IntPtr.Zero, true);
            }
            if (!m1.HasRenderedPixels() || !m2.HasRenderedPixels())
                throw new InvalidDataException("Multi-pet squad rendered empty frames");
            m1.Deactivate();
            m2.Deactivate();
        }
    }
}
