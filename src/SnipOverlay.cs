using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// Phase 1 V2 Snip Overlay & Window Snapper ("Zero Select-Button" WeChat/Zalo Interaction Model)
// Strictly C# 5 (.NET Framework 4.x csc.exe /warn:4 /unsafe), zero dependency on legacy SnipTools.cs.

public sealed class SnipWindowEntry
{
    public Rectangle Bounds;
    public readonly List<Rectangle> Children = new List<Rectangle>();
}

public static class SnipWindowSnapper
{
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int L, T, R, B; }

    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rc);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT pv, int cb);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int pv, int cb);

    public static List<SnipWindowEntry> CaptureWindowHierarchy(IntPtr ignoreHwnd)
    {
        var list = new List<SnipWindowEntry>(56);
        Rectangle vs = SystemInformation.VirtualScreen;
        EnumWindows(delegate(IntPtr h, IntPtr lp)
        {
            if (h == ignoreHwnd || !IsWindowVisible(h) || IsIconic(h)) return true;
            int cloaked;
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            int ex = GetWindowLong(h, -20);
            if ((ex & 0x20) != 0) return true; // WS_EX_TRANSPARENT

            Rectangle r = GetVisibleBounds(h);
            r.Intersect(vs);
            if (r.Width >= 24 && r.Height >= 24)
            {
                var entry = new SnipWindowEntry { Bounds = r };
                int childCap = 0;
                EnumChildWindows(h, delegate(IntPtr ch, IntPtr clp)
                {
                    if (++childCap > 64) return false;
                    if (!IsWindowVisible(ch)) return true;
                    Rectangle cr = GetVisibleBounds(ch);
                    cr.Intersect(r);
                    if (cr.Width >= 20 && cr.Height >= 20 && (cr.Width < r.Width - 6 || cr.Height < r.Height - 6))
                        entry.Children.Add(cr);
                    return true;
                }, IntPtr.Zero);
                list.Add(entry);
            }
            return list.Count < 96;
        }, IntPtr.Zero);
        return list;
    }

    static Rectangle GetVisibleBounds(IntPtr hwnd)
    {
        RECT r;
        if (DwmGetWindowAttribute(hwnd, 9, out r, Marshal.SizeOf(typeof(RECT))) == 0 && r.R > r.L && r.B > r.T)
            return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        if (GetWindowRect(hwnd, out r) && r.R > r.L && r.B > r.T)
            return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        return Rectangle.Empty;
    }

    // Z-order accurate hit-test with optional reusable scratch list to avoid per-frame allocations
    public static Rectangle HitTestHierarchy(List<SnipWindowEntry> zOrdered, Point pt, int depthOffset)
    {
        return HitTestHierarchy(zOrdered, pt, depthOffset, null);
    }

    public static Rectangle HitTestHierarchy(List<SnipWindowEntry> zOrdered, Point pt, int depthOffset, List<Rectangle> scratch)
    {
        if (zOrdered != null)
        {
            for (int i = 0; i < zOrdered.Count; i++)
            {
                if (!zOrdered[i].Bounds.Contains(pt)) continue;
                List<Rectangle> stack = scratch ?? new List<Rectangle>(12);
                stack.Clear();
                List<Rectangle> ch = zOrdered[i].Children;
                for (int j = 0; j < ch.Count; j++)
                    if (ch[j].Contains(pt)) stack.Add(ch[j]);
                if (stack.Count > 1)
                {
                    stack.Sort(delegate(Rectangle a, Rectangle b)
                    {
                        return ((long)a.Width * a.Height).CompareTo((long)b.Width * b.Height);
                    });
                }
                stack.Add(zOrdered[i].Bounds);
                stack.Add(Screen.FromPoint(pt).Bounds);
                int idx = Math.Max(0, Math.Min(stack.Count - 1, depthOffset));
                return stack[idx];
            }
        }
        return Screen.FromPoint(pt).Bounds;
    }
}

public sealed class SnipOverlayFormV2 : Form
{
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    // ===================== PHASE 2 DECOUPLED HOOKS & BRIDGES =====================

    public Func<Graphics, SnipToolbarState, Rectangle, Rectangle, Point, bool, Bitmap, SnipToolbarLayout> ToolbarRenderer { get; set; }
    public Action<Graphics, SnipToolbarHit, SnipToolbarState, Rectangle, SnipToolbarLayout> TooltipRenderer { get; set; }
    public SnipCallbacks Callbacks { get; set; }

    // OCR overlay bridge: keeps frozen capture open cleanly when wired, or hands off via Callbacks.RequestOcrAsync
    public Action<SnipOverlayFormV2, Bitmap, bool> OnInOverlayOcrRequested { get; set; }
    public Action<Graphics, Rectangle> CustomOverlayPainter { get; set; }
    public Func<MouseEventArgs, Rectangle, float, bool> CustomOverlayMouseDown { get; set; }
    public Func<MouseEventArgs, Rectangle, float, bool> CustomOverlayMouseMove { get; set; }
    public Func<MouseEventArgs, Rectangle, float, bool> CustomOverlayMouseUp { get; set; }
    public Func<KeyEventArgs, bool> CustomOverlayKeyDown { get; set; }
    public bool CloseOnOcrHandoff { get; set; }

    // Headless self-test hooks (avoid touching real user clipboard or modal closing during tests)
    internal Action<Bitmap> TestCopyInterceptor;
    internal bool SuppressCloseForTest;
    internal int TestCloseCount;

    // ===================== CORE STATE =====================

    readonly Bitmap frozenScreen;
    readonly Rectangle virtualBounds;
    readonly List<SnipWindowEntry> snapHierarchy;
    readonly List<Rectangle> snapScratch = new List<Rectangle>(16);
    readonly SnipAnnotationEngineV2 engine = new SnipAnnotationEngineV2();
    readonly SnipToolbarState toolbarState = new SnipToolbarState();
    readonly bool standaloneEditMode;
    readonly Bitmap petWatcherBadge;

    SnipThemePalette palette;
    SnipToolbarLayout lastToolbarLayout = new SnipToolbarLayout();
    float viewScale = 1f;
    float currentDpi = 1f;
    float activeTextFontSize = 22f;
    float activeStrokeOverride = -1f;

    bool selecting = true;
    bool draggingSel;
    bool movingSel;
    int resizeHandle = -1;
    Point dragOrigin;
    Point moveOffset;
    Rectangle selRect;
    int wheelDepth;

    // Pending undo snapshot for selection resize/move or item drag (committed ONLY on actual movement)
    SnipUndoSnapshot pendingDragUndo;
    bool pendingDragDirty;

    SnipAnnotationItem draftItem;
    int selectedItemIdx = -1;
    SnipItemHandleKind draggingItemHandle = SnipItemHandleKind.None;
    bool movingItem;
    PointF itemDragLast;
    PointF handleDragStart, handleDragEnd;

    // Inline Text Editor (IME-ready, auto-sizing, re-editable on double-click)
    TextBox inlineTextBox;
    Font inlineTextFont;
    PointF inlineTextLocalPt;
    int editingTextItemIdx = -1;

    // Built-in OCR overlay state (used when Callbacks.RequestOcrAsync returns OcrDocumentResult directly)
    OcrDocumentResult activeOcrResult;
    bool ocrScanning;
    OcrLangMode ocrLangMode = OcrLangMode.Auto;

    // Mouse, Hover Tooltip & Toast
    Point mousePos;
    bool mouseDownOnToolbar;
    SnipToolbarHit hoveredHit;
    bool showTooltip;
    readonly System.Windows.Forms.Timer tooltipTimer = new System.Windows.Forms.Timer();

    string toastMsg = "";
    DateTime toastUntil = DateTime.MinValue;
    readonly System.Windows.Forms.Timer toastTimer = new System.Windows.Forms.Timer();
    bool themeEventSubscribed;

    public SnipToolbarState ToolbarState { get { return toolbarState; } }
    public SnipAnnotationEngineV2 Engine { get { return engine; } }
    public Rectangle SelectionClientRect { get { return selRect; } }
    public float ViewScale { get { return viewScale; } }
    public bool IsSelectingRegion { get { return selecting; } }
    public int SelectedItemIndex { get { return selectedItemIdx; } }
    public bool IsInlineTextEditing { get { return inlineTextBox != null; } }
    public bool IsOcrScanning { get { return ocrScanning; } }
    public OcrDocumentResult ActiveOcrResult { get { return activeOcrResult; } }

    public Rectangle SelectionScreenRect
    {
        get
        {
            if (standaloneEditMode) return new Rectangle(0, 0, frozenScreen.Width, frozenScreen.Height);
            return new Rectangle(virtualBounds.X + selRect.X, virtualBounds.Y + selRect.Y, selRect.Width, selRect.Height);
        }
    }

    public SnipOverlayFormV2(
        Bitmap screenFreeze,
        Rectangle vBounds,
        List<SnipWindowEntry> windows,
        int langId,
        int coatId,
        bool editExisting)
        : this(screenFreeze, vBounds, windows, langId, coatId, 0, false, editExisting, null)
    {
    }

    public SnipOverlayFormV2(
        Bitmap screenFreeze,
        Rectangle vBounds,
        List<SnipWindowEntry> windows,
        int langId,
        int coatId,
        int studioTheme,
        bool includePetInCapture,
        bool editExisting,
        SnipCallbacks callbacks)
    {
        if (screenFreeze == null) throw new ArgumentNullException("screenFreeze");
        frozenScreen = screenFreeze;
        virtualBounds = vBounds;
        snapHierarchy = windows ?? new List<SnipWindowEntry>();
        standaloneEditMode = editExisting;
        Callbacks = callbacks;

        currentDpi = GetMonitorDpi(Cursor.Position);
        bool isDark = SnipThemePalette.DetectSystemDarkTheme();
        palette = SnipThemePalette.Create(isDark, studioTheme);

        toolbarState.ActiveGroup = SnipPrimaryGroup.None; // Zero Select-Button model!
        toolbarState.ShapeVar = SnipShapeVariant.Rect;
        toolbarState.ArrowVar = SnipArrowVariant.Straight;
        toolbarState.PenVar = SnipPenVariant.Freehand;
        toolbarState.PrivacyVar = SnipPrivacyVariant.BrushMosaic;
        toolbarState.TextVar = SnipTextVariant.OutlinedClean;
        toolbarState.StrokeStep = 1;
        toolbarState.ColorIndex = 0;
        toolbarState.NextStepNumber = 1;
        toolbarState.StandaloneEditMode = editExisting;
        toolbarState.IncludePetInCapture = includePetInCapture;
        toolbarState.IsDarkTheme = isDark;
        toolbarState.StudioTheme = studioTheme;
        toolbarState.Dpi = currentDpi;
        toolbarState.LangId = langId;
        toolbarState.CoatId = coatId;
        activeTextFontSize = toolbarState.ResolveTextFontSize();

        try { petWatcherBadge = StudioWindow.RenderRoundPortrait(coatId, 56); }
        catch (Exception) { petWatcherBadge = null; }

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = editExisting ? Cursors.Default : Cursors.Cross;

        if (editExisting)
        {
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            int minW = (int)Math.Round(660f * currentDpi);
            int padX = (int)Math.Round(40f * currentDpi);
            int padTop = (int)Math.Round(36f * currentDpi);
            int padBottom = (int)Math.Round(108f * currentDpi);
            int maxW = Math.Max(minW, work.Width - padX);
            int maxH = Math.Max((int)Math.Round(340f * currentDpi), work.Height - padX);
            float availW = Math.Max(64f, maxW - padX);
            float availH = Math.Max(64f, maxH - padTop - padBottom);
            viewScale = Math.Min(1f, Math.Min(availW / Math.Max(1, frozenScreen.Width), availH / Math.Max(1, frozenScreen.Height)));
            int dispW = Math.Max(16, (int)Math.Round(frozenScreen.Width * viewScale));
            int dispH = Math.Max(16, (int)Math.Round(frozenScreen.Height * viewScale));
            int w = Math.Max(minW, Math.Min(maxW, dispW + padX));
            int h = Math.Max((int)Math.Round(280f * currentDpi), Math.Min(maxH, dispH + padTop + padBottom));
            Bounds = new Rectangle(work.Left + (work.Width - w) / 2, work.Top + (work.Height - h) / 2, w, h);
            selecting = false;
            selRect = new Rectangle((w - dispW) / 2, padTop, dispW, dispH);
        }
        else
        {
            Bounds = vBounds;
        }

        tooltipTimer.Interval = 320;
        tooltipTimer.Tick += delegate
        {
            tooltipTimer.Stop();
            if (!hoveredHit.IsEmpty && !mouseDownOnToolbar)
            {
                showTooltip = true;
                Invalidate();
            }
        };

        toastTimer.Interval = 220;
        toastTimer.Tick += delegate
        {
            if (DateTime.UtcNow > toastUntil)
            {
                toastMsg = "";
                toastTimer.Stop();
                Invalidate();
            }
        };

        try
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            themeEventSubscribed = true;
        }
        catch (Exception) { }
    }

    public static Bitmap CaptureVirtualScreen(out Rectangle bounds)
    {
        bounds = SystemInformation.VirtualScreen;
        var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
        return bmp;
    }

    public static float GetMonitorDpi(Point screenPt)
    {
        try
        {
            uint dx, dy;
            IntPtr mon = MonitorFromPoint(screenPt, 2);
            if (GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx > 0)
            {
                float f = dx / 96f;
                return Math.Max(1f, Math.Min(3f, f));
            }
        }
        catch (Exception) { }
        return 1f;
    }

    void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (IsDisposed) return;
        if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color)
        {
            Action refresh = delegate
            {
                if (IsDisposed) return;
                bool darkNow = SnipThemePalette.DetectSystemDarkTheme();
                if (darkNow != toolbarState.IsDarkTheme)
                {
                    toolbarState.IsDarkTheme = darkNow;
                    palette = SnipThemePalette.Create(darkNow, toolbarState.StudioTheme);
                    Invalidate();
                }
            };
            try
            {
                if (InvokeRequired && IsHandleCreated) BeginInvoke(refresh);
                else refresh();
            }
            catch (Exception) { }
        }
    }

    public void SetIncludePetInCapture(bool includePet)
    {
        toolbarState.IncludePetInCapture = includePet;
        Invalidate();
    }

    public void SetOcrOverlayResult(OcrDocumentResult result)
    {
        ocrScanning = false;
        activeOcrResult = result;
        toolbarState.OcrModeActive = (result != null);
        toolbarState.ActiveGroup = SnipPrimaryGroup.None;
        selectedItemIdx = -1;
        Invalidate();
    }

    public void ExitOcrMode()
    {
        ocrScanning = false;
        activeOcrResult = null;
        toolbarState.OcrModeActive = false;
        toolbarState.TranslateModeActive = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    public Bitmap CaptureCurrentSelectionBitmap()
    {
        CommitInlineText();
        return BuildFinalCroppedBitmap();
    }

    float GetActiveDpiForClientPoint(Point clientPt)
    {
        if (standaloneEditMode) return currentDpi;
        Point scr = new Point(virtualBounds.X + clientPt.X, virtualBounds.Y + clientPt.Y);
        float d = GetMonitorDpi(scr);
        currentDpi = d;
        toolbarState.Dpi = d;
        return d;
    }

    Rectangle GetMonitorClientRect(Point clientPt)
    {
        if (standaloneEditMode) return new Rectangle(0, 0, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
        Point scr = new Point(virtualBounds.X + clientPt.X, virtualBounds.Y + clientPt.Y);
        Rectangle m = Screen.FromPoint(scr).Bounds;
        return new Rectangle(m.X - virtualBounds.X, m.Y - virtualBounds.Y, m.Width, m.Height);
    }

    PointF ClientToImageLocal(Point clientPt)
    {
        float inv = standaloneEditMode ? (1f / Math.Max(0.05f, viewScale)) : 1f;
        float lx = (clientPt.X - selRect.X) * inv;
        float ly = (clientPt.Y - selRect.Y) * inv;
        float maxW = standaloneEditMode ? frozenScreen.Width : selRect.Width;
        float maxH = standaloneEditMode ? frozenScreen.Height : selRect.Height;
        return new PointF(Math.Max(0f, Math.Min(maxW, lx)), Math.Max(0f, Math.Min(maxH, ly)));
    }

    Point ImageLocalToClient(PointF localPt)
    {
        float s = standaloneEditMode ? viewScale : 1f;
        return new Point(
            selRect.X + (int)Math.Round(localPt.X * s),
            selRect.Y + (int)Math.Round(localPt.Y * s));
    }

    Rectangle GetClientDirtyRectForItem(SnipAnnotationItem it)
    {
        if (it == null) return Rectangle.Empty;
        RectangleF b = SnipAnnotationEngineV2.GetItemBounds(it);
        if (b.IsEmpty) b = new RectangleF(it.Start.X, it.Start.Y, 1f, 1f);
        float s = standaloneEditMode ? viewScale : 1f;
        int pad = Math.Max(28, (int)Math.Ceiling((Math.Max(it.StrokeWidth, it.BrushRadius) * 2.5f + 22f) * Math.Max(1f, currentDpi)));
        int x = selRect.X + (int)Math.Floor(b.Left * s) - pad;
        int y = selRect.Y + (int)Math.Floor(b.Top * s) - pad;
        int w = (int)Math.Ceiling(b.Width * s) + pad * 2;
        int h = (int)Math.Ceiling(b.Height * s) + pad * 2;
        return Rectangle.Intersect(new Rectangle(x, y, w, h), new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)));
    }

    float ResolveEffectiveStrokeWidth()
    {
        return activeStrokeOverride > 0f ? activeStrokeOverride : toolbarState.ResolveStrokeWidth();
    }

    void SyncToolbarStateFlags()
    {
        toolbarState.CanUndo = engine.CanUndo;
        toolbarState.CanRedo = engine.CanRedo;
        toolbarState.NextStepNumber = engine.NextStepNumber;
        toolbarState.HasSelectedAnnotation = (selectedItemIdx >= 0 && selectedItemIdx < engine.Count);
        toolbarState.SelectedAnnotationGroup = toolbarState.HasSelectedAnnotation
            ? engine.GetAt(selectedItemIdx).GetPrimaryGroup()
            : SnipPrimaryGroup.None;
    }

    void ShowToast(string msg, int ms = 1400)
    {
        toastMsg = msg ?? "";
        toastUntil = DateTime.UtcNow.AddMilliseconds(ms);
        if (!SuppressCloseForTest) toastTimer.Start();
        if (Callbacks != null && Callbacks.NotifyStatus != null && !string.IsNullOrEmpty(msg))
            Callbacks.NotifyStatus(msg);
        Invalidate();
    }

    void CloseOverlaySafely()
    {
        TestCloseCount++;
        if (SuppressCloseForTest) return;
        Close();
    }

    Bitmap BuildFinalCroppedBitmap()
    {
        if (standaloneEditMode)
            return engine.RenderComposite(frozenScreen, null, -1, 1f);

        Rectangle r = selRect;
        r.Intersect(new Rectangle(0, 0, frozenScreen.Width, frozenScreen.Height));
        if (r.Width < 2 || r.Height < 2) return null;
        return engine.RenderCompositeRegion(frozenScreen, r, null, -1, 1f);
    }

    // ===================== OUTPUT ACTIONS =====================

    void CommitCopyAndClose()
    {
        CommitInlineText();
        using (var outBmp = BuildFinalCroppedBitmap())
        {
            if (outBmp != null)
            {
                if (TestCopyInterceptor != null)
                {
                    TestCopyInterceptor((Bitmap)outBmp.Clone());
                }
                else
                {
                    // Closing now would throw the capture and its annotations away.
                    try { Clipboard.SetImage(outBmp); }
                    catch (Exception) { ShowToast(ClipboardText.Busy(toolbarState.LangId), 4000); return; }
                    DailyStats.RecordCapture();
                    if (Callbacks != null && Callbacks.PlayShutterSound != null) Callbacks.PlayShutterSound();
                }
            }
        }
        CloseOverlaySafely();
    }

    void CommitSaveAndClose(bool saveAsDialog)
    {
        CommitInlineText();
        using (var outBmp = BuildFinalCroppedBitmap())
        {
            if (outBmp == null) { CloseOverlaySafely(); return; }
            SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);

            if (saveAsDialog)
            {
                bool prevTop = TopMost;
                TopMost = false;
                try
                {
                    using (var sfd = new SaveFileDialog
                    {
                        Filter = "PNG Image|*.png|JPEG Image|*.jpg",
                        DefaultExt = "png",
                        FileName = Path.GetFileName(CaptureStore.NextFilePath("png"))
                    })
                    {
                        if (sfd.ShowDialog(this) != DialogResult.OK)
                        {
                            TopMost = prevTop;
                            return;
                        }
                        string ext = Path.GetExtension(sfd.FileName);
                        ImageFormat fmt = string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase)
                            ? ImageFormat.Jpeg
                            : ImageFormat.Png;
                        outBmp.Save(sfd.FileName, fmt);
                        DailyStats.RecordCapture();
                    }
                }
                catch (Exception)
                {
                    TopMost = prevTop;
                    MessageBox.Show(this, str.SaveErrorMsg, "MyCursorPet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            else
            {
                try
                {
                    CaptureStore.SaveBitmap(outBmp, "png");
                }
                catch (Exception)
                {
                    bool prevTop = TopMost;
                    TopMost = false;
                    MessageBox.Show(this, str.SaveErrorMsg, "MyCursorPet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    TopMost = prevTop;
                    return;
                }
            }

            try { Clipboard.SetImage(outBmp); } catch (Exception) { }
            if (Callbacks != null && Callbacks.PlayShutterSound != null) Callbacks.PlayShutterSound();
        }
        CloseOverlaySafely();
    }

    void CommitPinAndClose()
    {
        CommitInlineText();
        Bitmap outBmp = BuildFinalCroppedBitmap();
        if (outBmp != null)
        {
            Point screenAt = standaloneEditMode ? Cursor.Position : PointToScreen(selRect.Location);
            if (Callbacks != null && Callbacks.RequestPinBitmap != null)
            {
                if (Callbacks.PlayShutterSound != null) Callbacks.PlayShutterSound();
                Action<Bitmap, Point> cb = Callbacks.RequestPinBitmap;
                CloseOverlaySafely();
                cb(outBmp, screenAt);
                return;
            }
            try
            {
                PinManager.PinBitmap(outBmp, screenAt, toolbarState.LangId);
                DailyStats.RecordCapture();
                if (Callbacks != null && Callbacks.PlayShutterSound != null) Callbacks.PlayShutterSound();
            }
            finally { outBmp.Dispose(); }
        }
        CloseOverlaySafely();
    }

    void CommitQrAndClose()
    {
        CommitInlineText();
        Bitmap outBmp = BuildFinalCroppedBitmap();
        if (outBmp != null)
        {
            if (Callbacks != null && Callbacks.PlayShutterSound != null) Callbacks.PlayShutterSound();
            Action<Bitmap, string> cb = Callbacks != null ? Callbacks.RequestQrShare : null;
            CloseOverlaySafely();
            if (cb != null) cb(outBmp, Path.GetFileName(CaptureStore.NextFilePath("png")));
            else outBmp.Dispose();
        }
        else CloseOverlaySafely();
    }

    void TriggerOcrOrTranslate(bool startTranslate)
    {
        CommitInlineText();
        Bitmap outBmp = BuildFinalCroppedBitmap();
        if (outBmp == null) return;

        // Priority 1: Dedicated in-overlay bridge (keeps frozen capture open cleanly!)
        if (OnInOverlayOcrRequested != null)
        {
            toolbarState.OcrModeActive = true;
            toolbarState.TranslateModeActive = startTranslate;
            toolbarState.ActiveGroup = SnipPrimaryGroup.None;
            selectedItemIdx = -1;
            Invalidate();
            OnInOverlayOcrRequested(this, outBmp, startTranslate);
            return;
        }

        // Priority 2: Standard SnipCallbacks.RequestOcrAsync (+ optional RequestTranslateAsync)
        if (Callbacks != null && Callbacks.RequestOcrAsync != null)
        {
            if (CloseOnOcrHandoff)
            {
                Action<Bitmap, OcrLangMode, Action<OcrDocumentResult>> ocrCb = Callbacks.RequestOcrAsync;
                OcrLangMode mode = ocrLangMode;
                CloseOverlaySafely();
                ocrCb(outBmp, mode, null);
                return;
            }

            toolbarState.OcrModeActive = true;
            toolbarState.TranslateModeActive = startTranslate;
            toolbarState.ActiveGroup = SnipPrimaryGroup.None;
            selectedItemIdx = -1;
            ocrScanning = true;
            activeOcrResult = null;
            SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);
            ShowToast(str.OcrScanning);

            Callbacks.RequestOcrAsync(outBmp, ocrLangMode, delegate(OcrDocumentResult res)
            {
                Action apply = delegate
                {
                    if (IsDisposed) return;
                    ocrScanning = false;
                    activeOcrResult = res;
                    if (startTranslate && res != null && res.HasText && Callbacks != null && Callbacks.RequestTranslateAsync != null)
                    {
                        string target = OcrTranslationConfig.DefaultTargetForUiLang(toolbarState.LangId);
                        Callbacks.RequestTranslateAsync(res, target, delegate(OcrDocumentResult tr)
                        {
                            Action applyTr = delegate
                            {
                                if (IsDisposed) return;
                                if (tr != null) activeOcrResult = tr;
                                Invalidate();
                            };
                            try { if (InvokeRequired && IsHandleCreated) BeginInvoke(applyTr); else applyTr(); }
                            catch (Exception) { }
                        });
                    }
                    Invalidate();
                };
                try { if (InvokeRequired && IsHandleCreated) BeginInvoke(apply); else apply(); }
                catch (Exception) { }
            });
            return;
        }

        outBmp.Dispose();
    }

    // ===================== AUTO-SIZING IME-READY INLINE TEXT EDITOR =====================

    void DisposeInlineTextBox()
    {
        if (inlineTextBox != null)
        {
            Controls.Remove(inlineTextBox);
            inlineTextBox.Dispose();
            inlineTextBox = null;
        }
        if (inlineTextFont != null)
        {
            inlineTextFont.Dispose();
            inlineTextFont = null;
        }
        editingTextItemIdx = -1;
    }

    void StartInlineText(Point clientPt, PointF imageLocal, int existingItemIndex)
    {
        CommitInlineText();

        SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);
        string fontFamily = str.FontFamily;
        float fontSize = activeTextFontSize;
        Color fg = toolbarState.ResolveActiveColor();
        string initialText = "";

        if (existingItemIndex >= 0 && existingItemIndex < engine.Count)
        {
            SnipAnnotationItem existing = engine.GetAt(existingItemIndex);
            editingTextItemIdx = existingItemIndex;
            inlineTextLocalPt = existing.Start;
            clientPt = ImageLocalToClient(existing.Start);
            if (!string.IsNullOrEmpty(existing.FontFamily)) fontFamily = existing.FontFamily;
            if (existing.FontSize > 1f) fontSize = existing.FontSize;
            fg = existing.Color;
            initialText = existing.Text ?? "";
            selectedItemIdx = existingItemIndex;
            SyncToolbarControlsToItem(existing);
        }
        else
        {
            editingTextItemIdx = -1;
            inlineTextLocalPt = imageLocal;
        }

        float displayFontPx = Math.Max(10f, fontSize * (standaloneEditMode ? viewScale : 1f));
        inlineTextFont = CreateSafeFont(fontFamily, displayFontPx, FontStyle.Bold);
        Color bg = PickReadableEditorBackground(clientPt, fg);

        int initW = Math.Max((int)Math.Round(96f * currentDpi), (int)Math.Round(displayFontPx * 5.2f));
        int initH = Math.Max((int)Math.Round(28f * currentDpi), (int)Math.Round(displayFontPx * 1.55f));
        int x = Math.Max(selRect.Left + 2, Math.Min(Math.Max(selRect.Left + 2, selRect.Right - initW - 2), clientPt.X));
        int y = Math.Max(selRect.Top + 2, Math.Min(Math.Max(selRect.Top + 2, selRect.Bottom - initH - 2), clientPt.Y));
        // Near an edge the editor moves inwards; the text has to land where it was typed.
        if (existingItemIndex < 0 && (x != clientPt.X || y != clientPt.Y))
            inlineTextLocalPt = ClientToImageLocal(new Point(x, y));

        inlineTextBox = new TextBox
        {
            Multiline = true,
            AcceptsReturn = true,
            WordWrap = false,
            BorderStyle = BorderStyle.None,
            ImeMode = ImeMode.On,
            Font = inlineTextFont,
            ForeColor = fg,
            BackColor = bg,
            Text = initialText,
            Bounds = new Rectangle(x, y, initW, initH)
        };
        inlineTextBox.TextChanged += delegate { ResizeInlineTextBoxToContent(); Invalidate(); };
        inlineTextBox.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                CancelInlineText();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.Enter)
            {
                CommitInlineText();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };

        Controls.Add(inlineTextBox);
        ResizeInlineTextBoxToContent();
        inlineTextBox.SelectionStart = inlineTextBox.Text.Length;
        try { inlineTextBox.Focus(); } catch (Exception) { }
        Invalidate();
    }

    void ResizeInlineTextBoxToContent()
    {
        if (inlineTextBox == null || inlineTextFont == null) return;
        string txt = string.IsNullOrEmpty(inlineTextBox.Text) ? "W" : (inlineTextBox.Text + " ");
        Size measured = TextRenderer.MeasureText(txt, inlineTextFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl);
        int minW = (int)Math.Round(96f * currentDpi);
        int minH = Math.Max((int)Math.Round(26f * currentDpi), (int)Math.Ceiling(inlineTextFont.Height * 1.25f));
        int maxW = Math.Max(minW, Math.Min(Width - inlineTextBox.Left - 8, Math.Max(selRect.Right - inlineTextBox.Left - 4, minW)));
        int maxH = Math.Max(minH, Math.Min(Height - inlineTextBox.Top - 8, Math.Max(selRect.Bottom - inlineTextBox.Top - 4, minH)));
        int w = Math.Max(minW, Math.Min(maxW, measured.Width + (int)Math.Round(20f * currentDpi)));
        int h = Math.Max(minH, Math.Min(maxH, measured.Height + (int)Math.Round(10f * currentDpi)));
        if (inlineTextBox.Width != w || inlineTextBox.Height != h)
            inlineTextBox.Size = new Size(w, h);
    }

    Color PickReadableEditorBackground(Point clientPt, Color fg)
    {
        Color sampled = SamplePixelAtClient(clientPt);
        if (SnipThemePalette.ContrastRatio(fg, sampled) >= 3.5)
            return Color.FromArgb(255, sampled.R, sampled.G, sampled.B);
        bool lightFg = SnipThemePalette.RelativeLuminance(fg) > 0.45;
        return lightFg ? Color.FromArgb(255, 24, 26, 34) : Color.FromArgb(255, 252, 251, 249);
    }

    void CommitInlineText()
    {
        if (inlineTextBox == null) return;
        string txt = inlineTextBox.Text.TrimEnd('\r', '\n');
        int editIdx = editingTextItemIdx;
        PointF pt = inlineTextLocalPt;
        DisposeInlineTextBox();

        SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);
        if (editIdx >= 0 && editIdx < engine.Count)
        {
            if (string.IsNullOrWhiteSpace(txt))
            {
                engine.RemoveAt(editIdx, selRect);
                selectedItemIdx = -1;
            }
            else
            {
                engine.PushUndoSnapshot(selRect);
                SnipAnnotationItem it = engine.GetAt(editIdx);
                it.Text = txt;
                it.Color = toolbarState.ResolveActiveColor();
                it.FontSize = activeTextFontSize;
                it.FontFamily = str.FontFamily;
                it.Kind = toolbarState.TextVar == SnipTextVariant.PillCard
                    ? SnipAnnotationKind.TextCard
                    : SnipAnnotationKind.TextOutlined;
                selectedItemIdx = editIdx;
            }
            Invalidate();
            return;
        }

        if (!string.IsNullOrWhiteSpace(txt))
        {
            var item = new SnipAnnotationItem
            {
                Kind = toolbarState.TextVar == SnipTextVariant.PillCard
                    ? SnipAnnotationKind.TextCard
                    : SnipAnnotationKind.TextOutlined,
                Start = pt,
                End = pt,
                Color = toolbarState.ResolveActiveColor(),
                StrokeWidth = ResolveEffectiveStrokeWidth(),
                FontSize = activeTextFontSize,
                FontFamily = str.FontFamily,
                Text = txt
            };
            engine.Add(item, selRect);
            selectedItemIdx = engine.Count - 1;
            Invalidate();
        }
    }

    void CancelInlineText()
    {
        if (inlineTextBox == null) return;
        DisposeInlineTextBox();
        Invalidate();
    }

    // ===================== SELECTION & RESIZE HANDLES =====================

    int HitResizeHandle(Point p)
    {
        if (standaloneEditMode || selRect.Width < 12 || selRect.Height < 12) return -1;
        float dpi = GetActiveDpiForClientPoint(p);
        int hitHalf = Math.Max(8, (int)Math.Round(8f * dpi)); // 16px * dpi total hit zone
        Point[] pts = GetHandleCenters(selRect);
        for (int i = 0; i < pts.Length; i++)
        {
            if (Math.Abs(p.X - pts[i].X) <= hitHalf && Math.Abs(p.Y - pts[i].Y) <= hitHalf)
                return i;
        }
        return -1;
    }

    static Point[] GetHandleCenters(Rectangle r)
    {
        int mx = r.Left + r.Width / 2;
        int my = r.Top + r.Height / 2;
        return new[]
        {
            new Point(r.Left, r.Top), new Point(mx, r.Top), new Point(r.Right, r.Top),
            new Point(r.Right, my), new Point(r.Right, r.Bottom), new Point(mx, r.Bottom),
            new Point(r.Left, r.Bottom), new Point(r.Left, my)
        };
    }

    public static Cursor CursorForResizeHandle(int handleIdx)
    {
        switch (handleIdx)
        {
            case 0:
            case 4:
                return Cursors.SizeNWSE;
            case 1:
            case 5:
                return Cursors.SizeNS;
            case 2:
            case 6:
                return Cursors.SizeNESW;
            case 3:
            case 7:
                return Cursors.SizeWE;
            default:
                return Cursors.Default;
        }
    }

    void UpdateAutoWindowSelection(Point clientPt)
    {
        Point scrPt = new Point(virtualBounds.X + clientPt.X, virtualBounds.Y + clientPt.Y);
        Rectangle r = SnipWindowSnapper.HitTestHierarchy(snapHierarchy, scrPt, wheelDepth, snapScratch);
        selRect = new Rectangle(r.X - virtualBounds.X, r.Y - virtualBounds.Y, r.Width, r.Height);
    }

    void UpdateHoverCursor(Point clientPt)
    {
        if (selecting)
        {
            Cursor = Cursors.Cross;
            return;
        }
        if (lastToolbarLayout != null && lastToolbarLayout.Contains(clientPt))
        {
            SnipToolbarHit h = lastToolbarLayout.HitTest(clientPt);
            Cursor = (!h.IsEmpty && h.Enabled) ? Cursors.Hand : Cursors.Default;
            return;
        }
        if (toolbarState.OcrModeActive)
        {
            Cursor = selRect.Contains(clientPt) ? Cursors.IBeam : Cursors.Default;
            return;
        }

        float dpi = GetActiveDpiForClientPoint(clientPt);
        PointF local = ClientToImageLocal(clientPt);

        // 1. Selected annotation item handle takes priority even during drawing mode
        if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
        {
            SnipItemHandleKind ih = engine.HitTestItemHandle(selectedItemIdx, local, dpi);
            if (ih != SnipItemHandleKind.None)
            {
                Cursor = SnipAnnotationEngineV2.CursorForItemHandle(ih);
                return;
            }
        }

        // 2. Selection box 8-direction resize handles
        int rh = HitResizeHandle(clientPt);
        if (rh >= 0)
        {
            Cursor = CursorForResizeHandle(rh);
            return;
        }

        // 3. Inside selection region
        if (selRect.Contains(clientPt))
        {
            if (toolbarState.ActiveGroup == SnipPrimaryGroup.None)
            {
                int hit = engine.HitTestWithDpi(local, dpi);
                if (hit >= 0)
                    Cursor = Cursors.SizeAll;
                else
                    Cursor = standaloneEditMode ? Cursors.Default : Cursors.SizeAll;
                return;
            }
            if (toolbarState.ActiveGroup == SnipPrimaryGroup.Text)
            {
                int hit = engine.HitTestWithDpi(local, dpi);
                Cursor = (hit >= 0 && engine.GetAt(hit).IsTextKind()) ? Cursors.SizeAll : Cursors.IBeam;
                return;
            }
            Cursor = Cursors.Cross;
            return;
        }

        Cursor = Cursors.Default;
    }

    // ===================== INPUT HANDLERS =====================

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (selecting && !draggingSel)
        {
            wheelDepth = Math.Max(0, wheelDepth + (e.Delta > 0 ? 1 : -1));
            UpdateAutoWindowSelection(e.Location);
            Invalidate();
        }
        else if (!selecting && inlineTextBox == null)
        {
            bool textTarget = toolbarState.ActiveGroup == SnipPrimaryGroup.Text
                || (selectedItemIdx >= 0 && selectedItemIdx < engine.Count && engine.GetAt(selectedItemIdx).IsTextKind());

            if (textTarget)
            {
                activeTextFontSize = Math.Max(12f, Math.Min(72f, activeTextFontSize + (e.Delta > 0 ? 2f : -2f)));
                if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count && engine.GetAt(selectedItemIdx).IsTextKind())
                {
                    engine.PushUndoSnapshot(selRect);
                    engine.GetAt(selectedItemIdx).FontSize = activeTextFontSize;
                }
                ShowToast(string.Format(CultureInfo.InvariantCulture, "{0:F0} px", activeTextFontSize));
            }
            else if (toolbarState.ActiveGroup == SnipPrimaryGroup.Privacy)
            {
                toolbarState.StrokeStep = Math.Max(0, Math.Min(2, toolbarState.StrokeStep + (e.Delta > 0 ? 1 : -1)));
                SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);
                string lbl = toolbarState.StrokeStep == 0 ? str.TipSizeSmall : (toolbarState.StrokeStep == 2 ? str.TipSizeLarge : str.TipSizeMedium);
                ShowToast(lbl);
            }
            else
            {
                float baseW = ResolveEffectiveStrokeWidth();
                activeStrokeOverride = Math.Max(1.5f, Math.Min(16f, baseW + (e.Delta > 0 ? 1f : -1f)));
                if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
                {
                    engine.PushUndoSnapshot(selRect);
                    engine.GetAt(selectedItemIdx).StrokeWidth = activeStrokeOverride;
                }
                ShowToast(string.Format(CultureInfo.InvariantCulture, "{0:F1} px", activeStrokeOverride));
            }
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        mousePos = e.Location;
        tooltipTimer.Stop();
        showTooltip = false;

        if (e.Button == MouseButtons.Right)
        {
            HandleRightClickStepBack();
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        mouseDownOnToolbar = false; // a dialog opened from the toolbar swallows the mouse-up

        // Toolbar click check first
        if (!selecting && lastToolbarLayout != null && lastToolbarLayout.Contains(e.Location))
        {
            CommitInlineText();
            SnipToolbarHit hit = lastToolbarLayout.HitTest(e.Location);
            mouseDownOnToolbar = true;
            if (!hit.IsEmpty && hit.Enabled)
            {
                HandleToolbarHit(hit, (ModifierKeys & Keys.Shift) != 0);
            }
            Invalidate();
            return;
        }

        // Attached custom OCR overlay mouse interceptor
        if (!selecting && CustomOverlayMouseDown != null && CustomOverlayMouseDown(e, selRect, viewScale))
        {
            Invalidate();
            return;
        }

        if (selecting)
        {
            if (selRect.Width < 8 || selRect.Height < 8)
                UpdateAutoWindowSelection(e.Location);
            draggingSel = true;
            dragOrigin = e.Location;
            return;
        }

        CommitInlineText();

        float dpi = GetActiveDpiForClientPoint(e.Location);
        PointF local = ClientToImageLocal(e.Location);

        // 1. Even while in drawing mode, clicking a selected item's draggable handle edits that handle!
        if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
        {
            SnipItemHandleKind ih = engine.HitTestItemHandle(selectedItemIdx, local, dpi);
            if (ih != SnipItemHandleKind.None)
            {
                draggingItemHandle = ih;
                handleDragStart = engine.GetAt(selectedItemIdx).Start;
                handleDragEnd = engine.GetAt(selectedItemIdx).End;
                pendingDragUndo = engine.CaptureSnapshot(selRect);
                pendingDragDirty = false;
                return;
            }
        }

        // 2. 8 DPI-scaled selection resize handles (available immediately in RegionReady AND accessible from drawing mode!)
        int rh = HitResizeHandle(e.Location);
        if (rh >= 0)
        {
            resizeHandle = rh;
            pendingDragUndo = engine.CaptureSnapshot(selRect);
            pendingDragDirty = false;
            return;
        }

        if (!selRect.Contains(e.Location))
        {
            if (selectedItemIdx >= 0)
            {
                selectedItemIdx = -1;
                Invalidate();
            }
            return;
        }

        // 3. Zero Select-Button RegionReady mode (ActiveGroup == None): hit existing item OR drag selection!
        if (toolbarState.ActiveGroup == SnipPrimaryGroup.None)
        {
            int hit = engine.HitTestWithDpi(local, dpi);
            selectedItemIdx = hit;
            if (hit >= 0)
            {
                SyncToolbarControlsToItem(engine.GetAt(hit));
                movingItem = true;
                itemDragLast = local;
                pendingDragUndo = engine.CaptureSnapshot(selRect);
                pendingDragDirty = false;
            }
            else if (!standaloneEditMode)
            {
                movingSel = true;
                moveOffset = new Point(e.X - selRect.X, e.Y - selRect.Y);
                pendingDragUndo = engine.CaptureSnapshot(selRect);
                pendingDragDirty = false;
            }
            Invalidate();
            return;
        }

        // 4. Text tool: click existing text to select/move, click empty space to open inline editor
        if (toolbarState.ActiveGroup == SnipPrimaryGroup.Text)
        {
            int hit = engine.HitTestWithDpi(local, dpi);
            if (hit >= 0 && engine.GetAt(hit).IsTextKind())
            {
                selectedItemIdx = hit;
                SyncToolbarControlsToItem(engine.GetAt(hit));
                movingItem = true;
                itemDragLast = local;
                pendingDragUndo = engine.CaptureSnapshot(selRect);
                pendingDragDirty = false;
                Invalidate();
                return;
            }
            selectedItemIdx = -1;
            StartInlineText(e.Location, local, -1);
            return;
        }

        // 5. Drawing mode: if clicking directly on the already-selected item body, allow repositioning it
        if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count && engine.HitTestWithDpi(local, dpi) == selectedItemIdx)
        {
            movingItem = true;
            itemDragLast = local;
            pendingDragUndo = engine.CaptureSnapshot(selRect);
            pendingDragDirty = false;
            Invalidate();
            return;
        }

        // Start a new vector / privacy draft item
        SnipAnnotationKind kind = toolbarState.ResolveActiveAnnotationKind();
        selectedItemIdx = -1;
        draftItem = new SnipAnnotationItem
        {
            Kind = kind,
            Start = local,
            End = local,
            Color = toolbarState.ResolveActiveColor(),
            StrokeWidth = ResolveEffectiveStrokeWidth(),
            FontSize = activeTextFontSize,
            BrushRadius = toolbarState.ResolvePrivacyBrushRadius(),
            StepNum = kind == SnipAnnotationKind.StepNumber ? engine.NextStepNumber : 0
        };
        if (kind == SnipAnnotationKind.Freehand || kind == SnipAnnotationKind.Highlighter || kind == SnipAnnotationKind.BrushMosaic)
            draftItem.Points = new List<PointF> { local };
        Invalidate();
    }

    // The pointer stops on the last pixel, one short of the edge.
    static int ReachEdge(int v, int size)
    {
        return v >= size - 1 ? size : v;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        mousePos = e.Location;

        if (!selecting && CustomOverlayMouseMove != null && CustomOverlayMouseMove(e, selRect, viewScale))
        {
            Invalidate();
            return;
        }

        if (selecting)
        {
            if (draggingSel)
            {
                int ox = ReachEdge(dragOrigin.X, Width), oy = ReachEdge(dragOrigin.Y, Height);
                int ex = ReachEdge(e.X, Width), ey = ReachEdge(e.Y, Height);
                int x0 = Math.Min(ox, ex);
                int y0 = Math.Min(oy, ey);
                int w = Math.Abs(ex - ox);
                int h = Math.Abs(ey - oy);
                if (w >= 4 || h >= 4)
                    selRect = new Rectangle(x0, y0, Math.Max(4, w), Math.Max(4, h));
            }
            else
            {
                UpdateAutoWindowSelection(e.Location);
            }
            Invalidate();
            return;
        }

        bool shiftDown = (ModifierKeys & Keys.Shift) != 0;

        if (draggingItemHandle != SnipItemHandleKind.None && selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
        {
            CommitPendingDragUndoOnce();
            PointF local = ClientToImageLocal(e.Location);
            // Always from the shape at the start of the drag, so a side pulled past the opposite one flips the shape.
            engine.GetAt(selectedItemIdx).Start = handleDragStart;
            engine.GetAt(selectedItemIdx).End = handleDragEnd;
            engine.ApplyItemHandleDrag(selectedItemIdx, draggingItemHandle, local, shiftDown);
            Invalidate();
            return;
        }

        if (resizeHandle >= 0)
        {
            int oldL = selRect.Left, oldT = selRect.Top;
            int l = oldL, t = oldT, r = selRect.Right, b = selRect.Bottom;
            int ex = Math.Max(0, ReachEdge(e.X, Width));
            int ey = Math.Max(0, ReachEdge(e.Y, Height));
            if (resizeHandle == 0 || resizeHandle == 6 || resizeHandle == 7) l = Math.Min(r - 16, ex);
            if (resizeHandle == 2 || resizeHandle == 3 || resizeHandle == 4) r = Math.Max(l + 16, ex);
            if (resizeHandle == 0 || resizeHandle == 1 || resizeHandle == 2) t = Math.Min(b - 16, ey);
            if (resizeHandle == 4 || resizeHandle == 5 || resizeHandle == 6) b = Math.Max(t + 16, ey);
            Rectangle nextR = Rectangle.FromLTRB(l, t, r, b);
            if (nextR != selRect)
            {
                CommitPendingDragUndoOnce();
                selRect = nextR;
                // Keep privacy Blur/Mosaic/Arrows pinned to exact screen pixels!
                if (l != oldL || t != oldT)
                    engine.OffsetAll(oldL - l, oldT - t);
                Invalidate();
            }
            return;
        }

        if (movingSel)
        {
            int nx = Math.Max(0, Math.Min(Width - selRect.Width, e.X - moveOffset.X));
            int ny = Math.Max(0, Math.Min(Height - selRect.Height, e.Y - moveOffset.Y));
            Rectangle nextR = new Rectangle(nx, ny, selRect.Width, selRect.Height);
            if (nextR != selRect)
            {
                CommitPendingDragUndoOnce();
                engine.OffsetAll(selRect.X - nx, selRect.Y - ny); // what is hidden must stay hidden
                selRect = nextR;
                Invalidate();
            }
            return;
        }

        if (movingItem && selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
        {
            PointF local = ClientToImageLocal(e.Location);
            float dx = local.X - itemDragLast.X;
            float dy = local.Y - itemDragLast.Y;
            if (Math.Abs(dx) > 0.01f || Math.Abs(dy) > 0.01f)
            {
                CommitPendingDragUndoOnce();
                SnipAnnotationItem it = engine.GetAt(selectedItemIdx);
                it.Offset(dx, dy);
                if (it.IsPrivacyKind()) engine.InvalidatePrivacyCache();
                itemDragLast = local;
                Invalidate();
            }
            return;
        }

        if (draftItem != null)
        {
            Rectangle oldDirty = GetClientDirtyRectForItem(draftItem);
            PointF local = ClientToImageLocal(e.Location);
            if (draftItem.Points != null)
            {
                PointF prev = draftItem.Points[draftItem.Points.Count - 1];
                float minDist2 = draftItem.Kind == SnipAnnotationKind.BrushMosaic ? 6f : 4f;
                if ((local.X - prev.X) * (local.X - prev.X) + (local.Y - prev.Y) * (local.Y - prev.Y) >= minDist2)
                    draftItem.Points.Add(local);
                draftItem.End = local;
            }
            else
            {
                draftItem.End = shiftDown
                    ? SnipAnnotationEngineV2.ApplyShiftConstraint(draftItem.Kind, draftItem.Start, local)
                    : local;
            }
            Rectangle newDirty = GetClientDirtyRectForItem(draftItem);
            Rectangle dirty = oldDirty.IsEmpty ? newDirty : (newDirty.IsEmpty ? oldDirty : Rectangle.Union(oldDirty, newDirty));
            if (!dirty.IsEmpty) Invalidate(dirty);
            else Invalidate();
            return;
        }

        // Hover state & tooltip update
        UpdateHoverCursor(e.Location);
        UpdateToolbarHoverTooltip(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;

        if (mouseDownOnToolbar)
        {
            mouseDownOnToolbar = false;
            Invalidate();
            return;
        }

        if (!selecting && CustomOverlayMouseUp != null && CustomOverlayMouseUp(e, selRect, viewScale))
        {
            Invalidate();
            return;
        }

        if (selecting && draggingSel)
        {
            draggingSel = false;
            if (selRect.Width >= 8 && selRect.Height >= 8)
            {
                selecting = false;
                toolbarState.ActiveGroup = SnipPrimaryGroup.None; // Zero Select-Button: immediately ready to resize/move/copy!
                selectedItemIdx = -1;
                UpdateHoverCursor(e.Location);
                Invalidate();
            }
            return;
        }

        resizeHandle = -1;
        movingSel = false;
        movingItem = false;
        draggingItemHandle = SnipItemHandleKind.None;
        pendingDragUndo = null;
        pendingDragDirty = false;

        if (draftItem != null)
        {
            bool valid = draftItem.Kind == SnipAnnotationKind.StepNumber;
            if (!valid && draftItem.Points != null)
                valid = draftItem.Kind == SnipAnnotationKind.BrushMosaic ? draftItem.Points.Count >= 1 : draftItem.Points.Count >= 2;
            else if (!valid)
            {
                float dx = Math.Abs(draftItem.End.X - draftItem.Start.X);
                float dy = Math.Abs(draftItem.End.Y - draftItem.Start.Y);
                valid = (dx >= 3f || dy >= 3f);
            }
            if (valid)
            {
                engine.Add(draftItem, selRect);
                // Auto-select geometric/arrow items immediately after drawing so endpoint & CurvedArrow bend handles are instantly draggable!
                bool autoSelect = draftItem.Kind == SnipAnnotationKind.Arrow
                    || draftItem.Kind == SnipAnnotationKind.CurvedArrow
                    || draftItem.Kind == SnipAnnotationKind.Line
                    || draftItem.Kind == SnipAnnotationKind.Rect
                    || draftItem.Kind == SnipAnnotationKind.RoundRect
                    || draftItem.Kind == SnipAnnotationKind.Ellipse;
                selectedItemIdx = autoSelect ? (engine.Count - 1) : -1;
            }
            draftItem = null;
            UpdateHoverCursor(e.Location);
            Invalidate();
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) { base.OnMouseDoubleClick(e); return; }
        if (selecting || inlineTextBox != null) { base.OnMouseDoubleClick(e); return; }
        if (lastToolbarLayout != null && lastToolbarLayout.Contains(e.Location)) { base.OnMouseDoubleClick(e); return; }
        if (HitResizeHandle(e.Location) >= 0) { base.OnMouseDoubleClick(e); return; }
        if (!selRect.Contains(e.Location)) { base.OnMouseDoubleClick(e); return; }

        // Double-click existing text item -> re-edit inline!
        float dpi = GetActiveDpiForClientPoint(e.Location);
        PointF local = ClientToImageLocal(e.Location);
        int hit = engine.HitTestWithDpi(local, dpi);
        if (draftItem != null && draftItem.Kind == SnipAnnotationKind.StepNumber && hit > 0 && hit == engine.Count - 1
            && engine.GetAt(hit).Kind == SnipAnnotationKind.StepNumber)
        {
            // The first click of the pair has just put a number on top of the text being opened.
            int under = hit - 1;
            while (under >= 0 && !(engine.GetAt(under).IsTextKind() && SnipAnnotationEngineV2.GetItemBounds(engine.GetAt(under)).Contains(local))) under--;
            if (under >= 0) { engine.Undo(ref selRect); hit = under; }
        }
        if (hit >= 0 && engine.GetAt(hit).IsTextKind())
        {
            draftItem = null; // started by the second press when a drawing tool is active
            StartInlineText(e.Location, local, hit);
            base.OnMouseDoubleClick(e);
            return;
        }

        // Zero Select-Button Copy Guard:
        // Allow instant double-click Copy & Close in RegionReady (ActiveGroup == None),
        // while guarding StepNumber / Text / OCR rapid-click modes against accidental close!
        if (!toolbarState.OcrModeActive && toolbarState.ActiveGroup == SnipPrimaryGroup.None)
        {
            CommitCopyAndClose();
            return;
        }

        base.OnMouseDoubleClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (inlineTextBox != null)
        {
            if (e.KeyCode == Keys.Escape) { CancelInlineText(); e.Handled = true; }
            return;
        }

        if (!selecting && CustomOverlayKeyDown != null && CustomOverlayKeyDown(e))
        {
            Invalidate();
            return;
        }

        if (e.KeyCode == Keys.Escape)
        {
            HandleEscapeStepBack();
            e.Handled = true;
            return;
        }

        // Selecting mode: C copies pixel HEX
        if (selecting && !e.Control && !e.Alt && e.KeyCode == Keys.C)
        {
            Color px = SamplePixelAtClient(mousePos);
            string hex = string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", px.R, px.G, px.B);
            string toast = SnipUiStrings.ForLang(toolbarState.LangId).CopiedToast + " " + hex;
            if (!SuppressCloseForTest)
            {
                try { Clipboard.SetText(hex); } catch (Exception) { toast = ClipboardText.Busy(toolbarState.LangId); }
            }
            ShowToast(toast);
            e.Handled = true;
            return;
        }

        // Undo / Redo (selection-aware!)
        if (e.Control && !e.Shift && e.KeyCode == Keys.Z)
        {
            PerformUndo();
            e.Handled = true;
            return;
        }
        if ((e.Control && e.KeyCode == Keys.Y) || (e.Control && e.Shift && e.KeyCode == Keys.Z))
        {
            PerformRedo();
            e.Handled = true;
            return;
        }

        if (selecting) return;

        // Arrow key nudging: 1px normal, 10px with Shift!
        if (!e.Control && !e.Alt && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
        {
            int step = e.Shift ? 10 : 1;
            int dx = e.KeyCode == Keys.Left ? -step : (e.KeyCode == Keys.Right ? step : 0);
            int dy = e.KeyCode == Keys.Up ? -step : (e.KeyCode == Keys.Down ? step : 0);
            PerformArrowNudge(dx, dy);
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Enter || (e.Control && e.KeyCode == Keys.C))
        {
            CommitCopyAndClose();
            e.Handled = true;
            return;
        }
        if (e.Control && e.KeyCode == Keys.S)
        {
            CommitSaveAndClose(e.Shift);
            e.Handled = true;
            return;
        }
        if (e.Control && e.KeyCode == Keys.T)
        {
            CommitPinAndClose();
            e.Handled = true;
            return;
        }
        if ((e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back) && selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
        {
            engine.RemoveAt(selectedItemIdx, selRect);
            selectedItemIdx = -1;
            Invalidate();
            e.Handled = true;
            return;
        }

        if (!e.Control && !e.Alt)
        {
            if (e.KeyCode == Keys.R) SelectPrimaryGroup(SnipPrimaryGroup.Shape);
            else if (e.KeyCode == Keys.A) SelectPrimaryGroup(SnipPrimaryGroup.Arrow);
            else if (e.KeyCode == Keys.P) SelectPrimaryGroup(SnipPrimaryGroup.Pen);
            else if (e.KeyCode == Keys.M) SelectPrimaryGroup(SnipPrimaryGroup.Privacy);
            else if (e.KeyCode == Keys.N) SelectPrimaryGroup(SnipPrimaryGroup.Step);
            else if (e.KeyCode == Keys.T) SelectPrimaryGroup(SnipPrimaryGroup.Text);
            else if (e.KeyCode == Keys.O) TriggerOcrOrTranslate(false);
            else if (e.KeyCode == Keys.L) TriggerOcrOrTranslate(true);
            else if (e.KeyCode == Keys.S && !standaloneEditMode) TriggerScrollCapture();
            else if (e.KeyCode == Keys.G && !standaloneEditMode) TriggerGifRecord();
            else if (e.KeyCode == Keys.Q) CommitQrAndClose();
        }
    }

    void HandleEscapeStepBack()
    {
        if (inlineTextBox != null) { CancelInlineText(); return; }
        if (toolbarState.OcrModeActive) { ExitOcrMode(); return; }
        if (toolbarState.ActiveGroup != SnipPrimaryGroup.None || selectedItemIdx >= 0)
        {
            toolbarState.ActiveGroup = SnipPrimaryGroup.None;
            selectedItemIdx = -1;
            draftItem = null;
            UpdateHoverCursor(mousePos);
            Invalidate();
            return;
        }
        CloseOverlaySafely();
    }

    void HandleRightClickStepBack()
    {
        if (inlineTextBox != null) { CancelInlineText(); return; }
        if (toolbarState.OcrModeActive) { ExitOcrMode(); return; }
        if (toolbarState.ActiveGroup != SnipPrimaryGroup.None)
        {
            toolbarState.ActiveGroup = SnipPrimaryGroup.None;
            selectedItemIdx = -1;
            draftItem = null;
            UpdateHoverCursor(mousePos);
            Invalidate();
            return;
        }
        if (!selecting && !standaloneEditMode)
        {
            // Cleanly discard engine items + undo/redo when abandoning selection so nothing leaks to the new region!
            engine.ResetSession();
            selectedItemIdx = -1;
            draftItem = null;
            selecting = true;
            Cursor = Cursors.Cross;
            Invalidate();
            return;
        }
        if (standaloneEditMode)
        {
            // The picture may exist only here (a scrolling capture): a stray right-click must not discard it.
            selectedItemIdx = -1;
            Invalidate();
            return;
        }
        CloseOverlaySafely();
    }

    void PerformUndo()
    {
        if (engine.Undo(ref selRect))
        {
            selectedItemIdx = -1;
            draftItem = null;
            Invalidate();
        }
    }

    void PerformRedo()
    {
        if (engine.Redo(ref selRect))
        {
            selectedItemIdx = -1;
            draftItem = null;
            Invalidate();
        }
    }

    void PerformArrowNudge(int dx, int dy)
    {
        if (dx == 0 && dy == 0) return;
        if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
        {
            engine.PushUndoSnapshot(selRect);
            SnipAnnotationItem it = engine.GetAt(selectedItemIdx);
            it.Offset(dx, dy);
            if (it.IsPrivacyKind()) engine.InvalidatePrivacyCache();
            Invalidate();
            return;
        }
        if (!standaloneEditMode)
        {
            int nx = Math.Max(0, Math.Min(Math.Max(0, Width - selRect.Width), selRect.X + dx));
            int ny = Math.Max(0, Math.Min(Math.Max(0, Height - selRect.Height), selRect.Y + dy));
            if (nx != selRect.X || ny != selRect.Y)
            {
                engine.PushUndoSnapshot(selRect);
                engine.OffsetAll(selRect.X - nx, selRect.Y - ny);
                selRect = new Rectangle(nx, ny, selRect.Width, selRect.Height);
                Invalidate();
            }
        }
    }

    void CommitPendingDragUndoOnce()
    {
        if (pendingDragUndo != null && !pendingDragDirty)
        {
            engine.PushPrebuiltSnapshot(pendingDragUndo);
            pendingDragDirty = true;
        }
    }

    void SelectPrimaryGroup(SnipPrimaryGroup group)
    {
        if (toolbarState.OcrModeActive) ExitOcrMode();
        toolbarState.ActiveGroup = (toolbarState.ActiveGroup == group) ? SnipPrimaryGroup.None : group;
        if (toolbarState.ActiveGroup != SnipPrimaryGroup.None) selectedItemIdx = -1;
        activeStrokeOverride = -1f;
        UpdateHoverCursor(mousePos);
        Invalidate();
    }

    void SyncToolbarControlsToItem(SnipAnnotationItem it)
    {
        if (it == null) return;
        Color[] pal = SnipThemePalette.AnnotationColors;
        for (int i = 0; i < pal.Length; i++)
        {
            if (pal[i].ToArgb() == it.Color.ToArgb()) { toolbarState.ColorIndex = i; break; }
        }
        switch (it.Kind)
        {
            case SnipAnnotationKind.Rect: toolbarState.ShapeVar = SnipShapeVariant.Rect; break;
            case SnipAnnotationKind.RoundRect: toolbarState.ShapeVar = SnipShapeVariant.RoundRect; break;
            case SnipAnnotationKind.Ellipse: toolbarState.ShapeVar = SnipShapeVariant.Ellipse; break;
            case SnipAnnotationKind.Line: toolbarState.ShapeVar = SnipShapeVariant.Line; break;
            case SnipAnnotationKind.Arrow: toolbarState.ArrowVar = SnipArrowVariant.Straight; break;
            case SnipAnnotationKind.CurvedArrow: toolbarState.ArrowVar = SnipArrowVariant.Curved; break;
            case SnipAnnotationKind.Freehand: toolbarState.PenVar = SnipPenVariant.Freehand; break;
            case SnipAnnotationKind.Highlighter: toolbarState.PenVar = SnipPenVariant.Highlighter; break;
            case SnipAnnotationKind.BrushMosaic: toolbarState.PrivacyVar = SnipPrivacyVariant.BrushMosaic; break;
            case SnipAnnotationKind.RectMosaic: toolbarState.PrivacyVar = SnipPrivacyVariant.RectMosaic; break;
            case SnipAnnotationKind.RectBlur: toolbarState.PrivacyVar = SnipPrivacyVariant.RectBlur; break;
            case SnipAnnotationKind.RectBlackout: toolbarState.PrivacyVar = SnipPrivacyVariant.RectBlackout; break;
            case SnipAnnotationKind.TextOutlined: toolbarState.TextVar = SnipTextVariant.OutlinedClean; break;
            case SnipAnnotationKind.TextCard: toolbarState.TextVar = SnipTextVariant.PillCard; break;
        }
        if (it.IsTextKind())
        {
            activeTextFontSize = it.FontSize > 1f ? it.FontSize : activeTextFontSize;
            toolbarState.StrokeStep = FindClosestStep(SnipThemePalette.TextFontSizes, activeTextFontSize);
        }
        else if (it.IsPrivacyKind())
        {
            toolbarState.StrokeStep = FindClosestStep(SnipThemePalette.PrivacyBrushRadii, it.BrushRadius > 1f ? it.BrushRadius : toolbarState.ResolvePrivacyBrushRadius());
        }
        else
        {
            toolbarState.StrokeStep = FindClosestStep(SnipThemePalette.StrokeWidths, it.StrokeWidth > 0.5f ? it.StrokeWidth : toolbarState.ResolveStrokeWidth());
        }
    }

    static int FindClosestStep(float[] table, float val)
    {
        int best = 1;
        float bestDiff = float.MaxValue;
        for (int i = 0; i < table.Length; i++)
        {
            float d = Math.Abs(table[i] - val);
            if (d < bestDiff) { bestDiff = d; best = i; }
        }
        return best;
    }

    void TriggerScrollCapture()
    {
        if (standaloneEditMode) return;
        Rectangle scr = SelectionScreenRect;
        Action<Rectangle> cb = Callbacks != null ? Callbacks.RequestScrollCapture : null;
        CloseOverlaySafely();
        if (cb != null) cb(scr);
    }

    void TriggerGifRecord()
    {
        if (standaloneEditMode) return;
        Rectangle scr = SelectionScreenRect;
        Action<Rectangle> cb = Callbacks != null ? Callbacks.RequestGifRecord : null;
        CloseOverlaySafely();
        if (cb != null) cb(scr);
    }

    void HandleToolbarHit(SnipToolbarHit hit, bool shiftHeld)
    {
        switch (hit.Kind)
        {
            case SnipToolbarHitKind.PrimaryGroup:
                SelectPrimaryGroup(hit.Group);
                break;

            case SnipToolbarHitKind.SubVariant:
            {
                SnipPrimaryGroup grp = toolbarState.EffectiveSubBarGroup();
                SnipAnnotationItem selIt = (selectedItemIdx >= 0 && selectedItemIdx < engine.Count) ? engine.GetAt(selectedItemIdx) : null;
                if (grp == SnipPrimaryGroup.Shape)
                {
                    toolbarState.ShapeVar = (SnipShapeVariant)hit.VariantIndex;
                    if (selIt != null && selIt.GetPrimaryGroup() == SnipPrimaryGroup.Shape)
                    {
                        engine.PushUndoSnapshot(selRect);
                        if (toolbarState.ShapeVar == SnipShapeVariant.RoundRect) selIt.Kind = SnipAnnotationKind.RoundRect;
                        else if (toolbarState.ShapeVar == SnipShapeVariant.Ellipse) selIt.Kind = SnipAnnotationKind.Ellipse;
                        else if (toolbarState.ShapeVar == SnipShapeVariant.Line) selIt.Kind = SnipAnnotationKind.Line;
                        else selIt.Kind = SnipAnnotationKind.Rect;
                    }
                }
                else if (grp == SnipPrimaryGroup.Arrow)
                {
                    toolbarState.ArrowVar = (SnipArrowVariant)hit.VariantIndex;
                    if (selIt != null && selIt.GetPrimaryGroup() == SnipPrimaryGroup.Arrow)
                    {
                        engine.PushUndoSnapshot(selRect);
                        selIt.Kind = toolbarState.ArrowVar == SnipArrowVariant.Curved
                            ? SnipAnnotationKind.CurvedArrow
                            : SnipAnnotationKind.Arrow;
                    }
                }
                else if (grp == SnipPrimaryGroup.Pen)
                {
                    toolbarState.PenVar = (SnipPenVariant)hit.VariantIndex;
                    if (selIt != null && selIt.GetPrimaryGroup() == SnipPrimaryGroup.Pen)
                    {
                        engine.PushUndoSnapshot(selRect);
                        selIt.Kind = toolbarState.PenVar == SnipPenVariant.Highlighter
                            ? SnipAnnotationKind.Highlighter
                            : SnipAnnotationKind.Freehand;
                    }
                }
                else if (grp == SnipPrimaryGroup.Privacy)
                {
                    toolbarState.PrivacyVar = (SnipPrivacyVariant)hit.VariantIndex;
                    if (selIt != null && selIt.IsPrivacyKind() && selIt.Kind != SnipAnnotationKind.BrushMosaic && toolbarState.PrivacyVar != SnipPrivacyVariant.BrushMosaic)
                    {
                        engine.PushUndoSnapshot(selRect);
                        if (toolbarState.PrivacyVar == SnipPrivacyVariant.RectMosaic) selIt.Kind = SnipAnnotationKind.RectMosaic;
                        else if (toolbarState.PrivacyVar == SnipPrivacyVariant.RectBlur) selIt.Kind = SnipAnnotationKind.RectBlur;
                        else if (toolbarState.PrivacyVar == SnipPrivacyVariant.RectBlackout) selIt.Kind = SnipAnnotationKind.RectBlackout;
                        engine.InvalidatePrivacyCache();
                    }
                }
                else if (grp == SnipPrimaryGroup.Text)
                {
                    toolbarState.TextVar = (SnipTextVariant)hit.VariantIndex;
                    if (selIt != null && selIt.IsTextKind())
                    {
                        engine.PushUndoSnapshot(selRect);
                        selIt.Kind = toolbarState.TextVar == SnipTextVariant.PillCard
                            ? SnipAnnotationKind.TextCard
                            : SnipAnnotationKind.TextOutlined;
                    }
                }
                break;
            }

            case SnipToolbarHitKind.StrokeStep:
            {
                toolbarState.StrokeStep = Math.Max(0, Math.Min(2, hit.VariantIndex));
                activeStrokeOverride = -1f;
                SnipPrimaryGroup grp = toolbarState.EffectiveSubBarGroup();
                if (grp == SnipPrimaryGroup.Text)
                    activeTextFontSize = toolbarState.ResolveTextFontSize();

                if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
                {
                    engine.PushUndoSnapshot(selRect);
                    SnipAnnotationItem it = engine.GetAt(selectedItemIdx);
                    if (it.IsTextKind()) it.FontSize = activeTextFontSize;
                    else if (it.IsPrivacyKind()) { it.BrushRadius = toolbarState.ResolvePrivacyBrushRadius(); engine.InvalidatePrivacyCache(); }
                    else it.StrokeWidth = toolbarState.ResolveStrokeWidth();
                }
                break;
            }

            case SnipToolbarHitKind.ColorSwatch:
            {
                toolbarState.ColorIndex = Math.Max(0, Math.Min(SnipThemePalette.AnnotationColors.Length - 1, hit.VariantIndex));
                if (selectedItemIdx >= 0 && selectedItemIdx < engine.Count)
                {
                    engine.PushUndoSnapshot(selRect);
                    engine.GetAt(selectedItemIdx).Color = toolbarState.ResolveActiveColor();
                }
                break;
            }

            case SnipToolbarHitKind.SubAction:
            case SnipToolbarHitKind.Action:
                ExecuteToolbarAction(hit.Action, shiftHeld);
                break;
        }
    }

    void ExecuteToolbarAction(SnipActionId action, bool shiftHeld)
    {
        switch (action)
        {
            case SnipActionId.TogglePetInCapture:
                toolbarState.IncludePetInCapture = !toolbarState.IncludePetInCapture;
                if (Callbacks != null && Callbacks.RequestToggleIncludePet != null)
                    Callbacks.RequestToggleIncludePet();
                SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);
                ShowToast(toolbarState.IncludePetInCapture ? str.TipPetIncludeOn : str.TipPetIncludeOff);
                break;
            case SnipActionId.Ocr:
                TriggerOcrOrTranslate(false);
                break;
            case SnipActionId.Translate:
                TriggerOcrOrTranslate(true);
                break;
            case SnipActionId.ScrollCapture:
                TriggerScrollCapture();
                break;
            case SnipActionId.GifRecord:
                TriggerGifRecord();
                break;
            case SnipActionId.Undo:
                PerformUndo();
                break;
            case SnipActionId.Redo:
                PerformRedo();
                break;
            case SnipActionId.Save:
                CommitSaveAndClose(shiftHeld);
                break;
            case SnipActionId.SaveAs:
                CommitSaveAndClose(true);
                break;
            case SnipActionId.Pin:
                CommitPinAndClose();
                break;
            case SnipActionId.QrShare:
                CommitQrAndClose();
                break;
            case SnipActionId.Cancel:
                CloseOverlaySafely();
                break;
            case SnipActionId.ConfirmCopy:
                CommitCopyAndClose();
                break;
            case SnipActionId.ResetStepCounter:
                engine.ResetStepNumber(1);
                toolbarState.NextStepNumber = 1;
                break;
        }
    }

    void UpdateToolbarHoverTooltip(Point pt)
    {
        if (lastToolbarLayout == null || !lastToolbarLayout.Contains(pt))
        {
            if (!hoveredHit.IsEmpty || showTooltip)
            {
                hoveredHit = new SnipToolbarHit();
                showTooltip = false;
                tooltipTimer.Stop();
                Invalidate();
            }
            return;
        }

        SnipToolbarHit hit = lastToolbarLayout.HitTest(pt);
        bool changed = hit.Kind != hoveredHit.Kind || hit.Group != hoveredHit.Group
            || hit.Action != hoveredHit.Action || hit.VariantIndex != hoveredHit.VariantIndex;
        if (changed)
        {
            hoveredHit = hit;
            showTooltip = false;
            tooltipTimer.Stop();
            if (!hit.IsEmpty && !string.IsNullOrEmpty(hit.TooltipTitle))
                tooltipTimer.Start();
            Invalidate();
        }
    }

    Color SamplePixelAtClient(Point clientPt)
    {
        int x = clientPt.X;
        int y = clientPt.Y;
        if (standaloneEditMode)
        {
            PointF local = ClientToImageLocal(clientPt);
            x = (int)Math.Floor(local.X);
            y = (int)Math.Floor(local.Y);
        }
        if (x < 0 || y < 0 || x >= frozenScreen.Width || y >= frozenScreen.Height)
            return Color.Black;
        return frozenScreen.GetPixel(x, y);
    }

    // ===================== RENDERING =====================

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        float dpi = GetActiveDpiForClientPoint(selecting ? mousePos : new Point(Math.Max(0, selRect.Right - 1), Math.Max(0, selRect.Bottom - 1)));
        toolbarState.Dpi = dpi;
        SyncToolbarStateFlags();

        // 1. Background & Scrim
        if (standaloneEditMode)
        {
            g.Clear(palette.IsDark ? Color.FromArgb(24, 26, 34) : Color.FromArgb(236, 233, 228));
            Rectangle fullClip = new Rectangle(0, 0, frozenScreen.Width, frozenScreen.Height);
            engine.RenderOntoGraphics(g, frozenScreen, fullClip, selRect, draftItem, selectedItemIdx, editingTextItemIdx, dpi, true);
        }
        else
        {
            CompositingMode prevComp = g.CompositingMode;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(frozenScreen, 0, 0);
            g.CompositingMode = prevComp;

            using (var scrim = new SolidBrush(palette.Scrim))
            {
                if (selRect.Width <= 0 || selRect.Height <= 0)
                {
                    g.FillRectangle(scrim, 0, 0, Width, Height);
                }
                else
                {
                    g.FillRectangle(scrim, 0, 0, Width, selRect.Top);
                    g.FillRectangle(scrim, 0, selRect.Bottom, Width, Height - selRect.Bottom);
                    g.FillRectangle(scrim, 0, selRect.Top, selRect.Left, selRect.Height);
                    g.FillRectangle(scrim, selRect.Right, selRect.Top, Width - selRect.Right, selRect.Height);
                }
            }

            if (!selecting && selRect.Width >= 2 && selRect.Height >= 2)
            {
                Rectangle clip = Rectangle.Intersect(selRect, new Rectangle(0, 0, frozenScreen.Width, frozenScreen.Height));
                if (clip.Width >= 2 && clip.Height >= 2)
                {
                    engine.RenderOntoGraphics(g, frozenScreen, clip, clip, draftItem, selectedItemIdx, editingTextItemIdx, dpi, false);
                }
            }
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        // 2. Selection border, 8 DPI-scaled handles, and clean dimension badge
        if (selRect.Width >= 4 && selRect.Height >= 4)
        {
            float borderW = 1.5f * dpi;
            using (var pen = new Pen(palette.SelectionBorder, borderW))
                g.DrawRectangle(pen, selRect.X, selRect.Y, selRect.Width, selRect.Height);

            if (!selecting && !standaloneEditMode)
                DrawSelectionResizeHandles(g, dpi);

            DrawSelectionDimensionBadge(g, dpi);
        }

        // 3. Inline text dashed frame while typing
        if (inlineTextBox != null)
        {
            Rectangle tr = inlineTextBox.Bounds;
            tr.Inflate(2, 2);
            using (var tp = new Pen(palette.Accent, 1.4f * dpi) { DashStyle = DashStyle.Dash })
                g.DrawRectangle(tp, tr);
        }

        // 4. Built-in / Attached OCR overlay layer
        if (!selecting)
        {
            if (CustomOverlayPainter != null)
                CustomOverlayPainter(g, selRect);
            else if (toolbarState.OcrModeActive)
            {
                if (activeOcrResult != null) DrawBuiltInOcrBoxes(g, dpi);
                else if (ocrScanning) DrawOcrScanningBadge(g, dpi);
            }
        }

        // 5. Magnifier Loupe (selecting) OR Decoupled Floating Toolbar (RegionReady / Drawing)
        if (selecting)
        {
            lastToolbarLayout = new SnipToolbarLayout();
            DrawMagnifierLoupe(g, dpi);
        }
        else
        {
            Point anchor = new Point(Math.Max(0, selRect.Right - 1), Math.Max(0, selRect.Bottom - 1));
            Rectangle mon = GetMonitorClientRect(anchor);
            if (ToolbarRenderer != null)
                lastToolbarLayout = ToolbarRenderer(g, toolbarState, selRect, mon, mousePos, mouseDownOnToolbar, petWatcherBadge) ?? new SnipToolbarLayout();
            else
                lastToolbarLayout = RenderFallbackToolbar(g, toolbarState, selRect, mon, mousePos, mouseDownOnToolbar, petWatcherBadge);

            if (showTooltip && !hoveredHit.IsEmpty && !mouseDownOnToolbar)
            {
                if (TooltipRenderer != null) TooltipRenderer(g, hoveredHit, toolbarState, mon, lastToolbarLayout);
                else DrawFallbackTooltip(g, hoveredHit, toolbarState, mon);
            }
        }

        // 6. Status Toast
        if (!string.IsNullOrEmpty(toastMsg))
            DrawToast(g, dpi);
    }

    void DrawSelectionResizeHandles(Graphics g, float dpi)
    {
        float size = 8f * dpi;
        float half = size * 0.5f;
        Point[] hs = GetHandleCenters(selRect);
        using (var fill = new SolidBrush(palette.HandleFill))
        using (var pen = new Pen(palette.HandleBorder, 1.75f * dpi))
        {
            for (int i = 0; i < hs.Length; i++)
            {
                var r = new RectangleF(hs[i].X - half, hs[i].Y - half, size, size);
                g.FillEllipse(fill, r);
                g.DrawEllipse(pen, r);
            }
        }
    }

    void DrawSelectionDimensionBadge(Graphics g, float dpi)
    {
        SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);
        int dispW = standaloneEditMode ? frozenScreen.Width : selRect.Width;
        int dispH = standaloneEditMode ? frozenScreen.Height : selRect.Height;
        string dim = string.Format(CultureInfo.InvariantCulture, str.SizeDimFormat, dispW, dispH);

        float fontPx = 11.5f * dpi;
        using (var f = CreateSafeFont(str.FontFamily, fontPx, FontStyle.Bold))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            SizeF ds = g.MeasureString(dim, f);
            float padX = 8f * dpi;
            float bh = 22f * dpi;
            float bw = Math.Max(78f * dpi, ds.Width + padX * 2f);
            float gap = 6f * dpi;
            Rectangle mon = GetMonitorClientRect(new Point(
                Math.Max(0, Math.Min(Math.Max(0, Width - 1), selRect.Left)),
                Math.Max(0, Math.Min(Math.Max(0, Height - 1), selRect.Top))));
            float bx = selRect.Left;
            bool fitsAbove = (selRect.Top - mon.Top) >= (bh + gap + 2f);
            float by = fitsAbove ? (selRect.Top - bh - gap) : (selRect.Top + gap);
            if (!fitsAbove) bx = selRect.Left + gap;
            bx = Math.Max(mon.Left + 4f * dpi, Math.Min(mon.Right - bw - 4f * dpi, bx));
            by = Math.Max(mon.Top + 4f * dpi, Math.Min(mon.Bottom - bh - 4f * dpi, by));

            var pill = new RectangleF(bx, by, bw, bh);
            using (var gp = MakeRoundedRect(pill, 5f * dpi))
            using (var bg = new SolidBrush(Color.FromArgb(204, 20, 22, 30)))
            using (var fg = new SolidBrush(Color.FromArgb(250, 250, 252)))
            {
                g.FillPath(bg, gp);
                g.DrawString(dim, f, fg, pill, sf);
            }
        }
    }

    void DrawBuiltInOcrBoxes(Graphics g, float dpi)
    {
        if (activeOcrResult == null || activeOcrResult.Lines == null) return;
        float s = standaloneEditMode ? viewScale : 1f;
        SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);
        using (var fill = new SolidBrush(palette.OcrBoxFill))
        using (var pen = new Pen(palette.OcrBoxBorder, 1.1f * dpi))
        using (var trBg = new SolidBrush(palette.SurfaceBg))
        using (var trFg = new SolidBrush(palette.TextPrimary))
        using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            for (int i = 0; i < activeOcrResult.Lines.Count; i++)
            {
                OcrLineBox line = activeOcrResult.Lines[i];
                RectangleF r = line.ImageRect;
                var cr = new RectangleF(selRect.X + r.X * s, selRect.Y + r.Y * s, r.Width * s, r.Height * s);
                if (cr.Width <= 1f || cr.Height <= 1f) continue;

                if (toolbarState.TranslateModeActive && !string.IsNullOrEmpty(line.TranslatedText))
                {
                    using (var gp = MakeRoundedRect(cr, 3f * dpi))
                        g.FillPath(trBg, gp);
                    g.DrawRectangle(pen, cr.X, cr.Y, cr.Width, cr.Height);
                    float fpx = Math.Max(10f, Math.Min(cr.Height * 0.72f, 18f * dpi));
                    using (var f = CreateSafeFont(str.FontFamily, fpx, FontStyle.Regular))
                        g.DrawString(line.TranslatedText, f, trFg, cr, sf);
                }
                else
                {
                    g.FillRectangle(fill, cr);
                    g.DrawRectangle(pen, cr.X, cr.Y, cr.Width, cr.Height);
                }
            }
        }
    }

    void DrawOcrScanningBadge(Graphics g, float dpi)
    {
        SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);
        using (var f = CreateSafeFont(str.FontFamily, 12f * dpi, FontStyle.Bold))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            SizeF sz = g.MeasureString(str.OcrScanning, f);
            float pw = sz.Width + 24f * dpi;
            float ph = 30f * dpi;
            var r = new RectangleF(selRect.X + (selRect.Width - pw) * 0.5f, selRect.Y + (selRect.Height - ph) * 0.5f, pw, ph);
            DrawElevationShadow(g, r, 8f * dpi, dpi);
            using (var gp = MakeRoundedRect(r, 8f * dpi))
            using (var bg = new SolidBrush(palette.SurfaceBg))
            using (var brd = new Pen(palette.Accent, 1.2f * dpi))
            using (var fg = new SolidBrush(palette.TextPrimary))
            {
                g.FillPath(bg, gp);
                g.DrawPath(brd, gp);
                g.DrawString(str.OcrScanning, f, fg, r, sf);
            }
        }
    }

    // DPI-scaled 6x Magnifier Loupe with exact PixelOffsetMode.Half + NearestNeighbor alignment
    void DrawMagnifierLoupe(Graphics g, float dpi)
    {
        Rectangle mon = GetMonitorClientRect(mousePos);
        int cellPx = Math.Max(6, (int)Math.Round(6f * dpi)); // Exact 6x per source pixel at 100%, scaled cleanly with DPI
        const int srcW = 35;
        const int srcH = 19;
        int zoomW = srcW * cellPx;
        int zoomH = srcH * cellPx;

        int pad = (int)Math.Round(10f * dpi);
        int infoH = (int)Math.Round(64f * dpi);
        int lw = zoomW + pad * 2;
        int lh = zoomH + pad * 2 + infoH;
        int offset = (int)Math.Round(20f * dpi);
        int margin = (int)Math.Round(8f * dpi);

        int lx = mousePos.X + offset;
        int ly = mousePos.Y + offset;
        if (lx + lw > mon.Right - margin) lx = mousePos.X - lw - offset;
        if (ly + lh > mon.Bottom - margin) ly = mousePos.Y - lh - offset;
        lx = Math.Max(mon.Left + margin, Math.Min(mon.Right - lw - margin, lx));
        ly = Math.Max(mon.Top + margin, Math.Min(mon.Bottom - lh - margin, ly));

        var card = new RectangleF(lx, ly, lw, lh);
        float rad = 10f * dpi;
        DrawElevationShadow(g, card, rad, dpi);

        using (var gp = MakeRoundedRect(card, rad))
        using (var bg = new SolidBrush(palette.SurfaceBg))
        using (var border = new Pen(palette.SurfaceBorder, 1f * dpi))
        {
            g.FillPath(bg, gp);
            g.DrawPath(border, gp);
        }

        Rectangle zoomBox = new Rectangle(lx + pad, ly + pad, zoomW, zoomH);
        using (var blk = new SolidBrush(Color.FromArgb(255, 16, 18, 24)))
            g.FillRectangle(blk, zoomBox);

        int sx0 = mousePos.X - (srcW / 2);
        int sy0 = mousePos.Y - (srcH / 2);
        Rectangle srcR = new Rectangle(sx0, sy0, srcW, srcH);
        Rectangle validSrc = Rectangle.Intersect(srcR, new Rectangle(0, 0, frozenScreen.Width, frozenScreen.Height));
        if (validSrc.Width > 0 && validSrc.Height > 0)
        {
            Rectangle dstR = new Rectangle(
                zoomBox.X + (validSrc.X - sx0) * cellPx,
                zoomBox.Y + (validSrc.Y - sy0) * cellPx,
                validSrc.Width * cellPx,
                validSrc.Height * cellPx);

            InterpolationMode prevInterp = g.InterpolationMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;
            SmoothingMode prevSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(frozenScreen, dstR, validSrc, GraphicsUnit.Pixel);
            g.PixelOffsetMode = prevOffset;
            g.InterpolationMode = prevInterp;
            g.SmoothingMode = prevSmooth;
        }

        // Crosshair framing the exact center pixel
        int centerCellX = zoomBox.X + (srcW / 2) * cellPx;
        int centerCellY = zoomBox.Y + (srcH / 2) * cellPx;
        using (var cross = new Pen(Color.FromArgb(170, palette.Accent.R, palette.Accent.G, palette.Accent.B), Math.Max(1f, 1.2f * dpi)))
        {
            g.DrawLine(cross, centerCellX + cellPx * 0.5f, zoomBox.Top, centerCellX + cellPx * 0.5f, centerCellY);
            g.DrawLine(cross, centerCellX + cellPx * 0.5f, centerCellY + cellPx, centerCellX + cellPx * 0.5f, zoomBox.Bottom);
            g.DrawLine(cross, zoomBox.Left, centerCellY + cellPx * 0.5f, centerCellX, centerCellY + cellPx * 0.5f);
            g.DrawLine(cross, centerCellX + cellPx, centerCellY + cellPx * 0.5f, zoomBox.Right, centerCellY + cellPx * 0.5f);
        }
        using (var boxPen = new Pen(palette.Accent, Math.Max(1.4f, 1.5f * dpi)))
            g.DrawRectangle(boxPen, centerCellX, centerCellY, cellPx, cellPx);
        using (var framePen = new Pen(palette.SurfaceBorder, 1f * dpi))
            g.DrawRectangle(framePen, zoomBox);

        Color c = SamplePixelAtClient(mousePos);
        string hex = string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        string rgb = string.Format(CultureInfo.InvariantCulture, "RGB({0}, {1}, {2})", c.R, c.G, c.B);
        int scrX = standaloneEditMode ? mousePos.X : (virtualBounds.X + mousePos.X);
        int scrY = standaloneEditMode ? mousePos.Y : (virtualBounds.Y + mousePos.Y);
        string coords = string.Format(CultureInfo.InvariantCulture, "({0}, {1})", scrX, scrY);
        SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);

        int infoY = zoomBox.Bottom + (int)Math.Round(7f * dpi);
        int swSz = (int)Math.Round(16f * dpi);
        var swRect = new RectangleF(lx + pad, infoY + 1f * dpi, swSz, swSz);
        using (var swGp = MakeRoundedRect(swRect, 4f * dpi))
        using (var swBr = new SolidBrush(c))
        using (var swPen = new Pen(palette.SurfaceBorder, 1f * dpi))
        {
            g.FillPath(swBr, swGp);
            g.DrawPath(swPen, swGp);
        }

        using (var fHex = CreateSafeFont("Consolas", 12f * dpi, FontStyle.Bold))
        using (var fSub = CreateSafeFont(str.FontFamily, 10.5f * dpi, FontStyle.Regular))
        using (var fHint = CreateSafeFont(str.FontFamily, 9.8f * dpi, FontStyle.Regular))
        using (var brPri = new SolidBrush(palette.TextPrimary))
        using (var brMut = new SolidBrush(palette.TextMuted))
        {
            g.DrawString(hex, fHex, brPri, lx + pad + swSz + 6f * dpi, infoY);
            SizeF cSz = g.MeasureString(coords, fSub);
            g.DrawString(coords, fSub, brMut, lx + lw - pad - cSz.Width, infoY + 1f * dpi);
            g.DrawString(rgb, fSub, brMut, lx + pad, infoY + 20f * dpi);
            RectangleF hintR = new RectangleF(lx + pad, infoY + 38f * dpi, lw - pad * 2, 20f * dpi);
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(str.LoupeHint, fHint, brMut, hintR, sf);
        }
    }

    void DrawToast(Graphics g, float dpi)
    {
        SnipUiStrings str = SnipUiStrings.ForLang(toolbarState.LangId);
        Point activeAnchor = (!selecting && selRect.Width > 0 && selRect.Height > 0)
            ? new Point(selRect.Left + selRect.Width / 2, selRect.Top + selRect.Height / 2)
            : mousePos;
        Rectangle mon = GetMonitorClientRect(activeAnchor);
        using (var f = CreateSafeFont(str.FontFamily, 12.5f * dpi, FontStyle.Bold))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            SizeF sz = g.MeasureString(toastMsg, f);
            float pw = Math.Min(mon.Width - 24f * dpi, sz.Width + 28f * dpi);
            float ph = 32f * dpi;
            var r = new RectangleF(mon.Left + (mon.Width - pw) * 0.5f, mon.Top + 20f * dpi, pw, ph);
            DrawElevationShadow(g, r, 8f * dpi, dpi);
            using (var gp = MakeRoundedRect(r, 8f * dpi))
            using (var bg = new SolidBrush(palette.TooltipBg))
            using (var fg = new SolidBrush(palette.TooltipText))
            {
                g.FillPath(bg, gp);
                g.DrawString(toastMsg, f, fg, r, sf);
            }
        }
    }

    void DrawElevationShadow(Graphics g, RectangleF r, float rad, float dpi)
    {
        float[] dys = { 6f * dpi, 3f * dpi, 1f * dpi };
        float[] exp = { 4f * dpi, 2f * dpi, 1f * dpi };
        Color[] cols = { palette.ShadowFar, palette.ShadowMid, palette.ShadowNear };
        for (int i = 0; i < 3; i++)
        {
            var sr = new RectangleF(r.X - exp[i], r.Y - exp[i] * 0.4f + dys[i], r.Width + exp[i] * 2f, r.Height + exp[i] * 1.6f);
            using (var gp = MakeRoundedRect(sr, rad + exp[i] * 0.5f))
            using (var br = new SolidBrush(cols[i]))
                g.FillPath(br, gp);
        }
    }

    // ===================== BUILT-IN FALLBACK TOOLBAR (USED WHEN ToolbarRenderer == null) =====================

    SnipToolbarLayout RenderFallbackToolbar(
        Graphics g,
        SnipToolbarState st,
        Rectangle sel,
        Rectangle mon,
        Point mouseClient,
        bool isMouseDown,
        Bitmap petBadge)
    {
        var layout = new SnipToolbarLayout();
        SnipThemePalette pal = SnipThemePalette.Create(st.IsDarkTheme, st.StudioTheme);
        SnipUiStrings str = SnipUiStrings.ForLang(st.LangId);
        float d = Math.Max(1f, st.Dpi);

        float barH = 40f * d;
        float padX = 8f * d;
        float btnS = 32f * d;
        float gap = 4f * d;
        float divW = 13f * d;
        float rOut = 10f * d;
        float rIn = 6f * d;

        int smartCount = st.StandaloneEditMode ? 2 : 4;
        float totalW = padX * 2f
            + (28f * d) + divW
            + (6 * btnS + 5 * gap) + divW
            + (smartCount * btnS + (smartCount - 1) * gap) + divW
            + (7 * btnS + 6 * gap);

        float margin = 8f * d;
        float barGap = 8f * d;
        float subH = 36f * d;
        float subGap = 6f * d;
        SnipPrimaryGroup subGrp = st.EffectiveSubBarGroup();
        bool showSub = subGrp != SnipPrimaryGroup.None;

        float bx = Math.Max(mon.Left + margin, Math.Min(mon.Right - totalW - margin, sel.Right - totalW));
        float by = sel.Bottom + barGap;
        bool placeSubAbove = false;
        float neededBelow = barH + (showSub ? (subGap + subH) : 0f);
        if (by + neededBelow > mon.Bottom - margin)
        {
            float aboveY = sel.Top - barGap - barH;
            if (aboveY - (showSub ? (subGap + subH) : 0f) >= mon.Top + margin)
            {
                by = aboveY;
                placeSubAbove = true;
            }
            else
            {
                by = Math.Max(mon.Top + margin, mon.Bottom - barH - margin);
                placeSubAbove = true;
            }
        }

        layout.MainBarRect = new RectangleF(bx, by, totalW, barH);
        DrawElevationShadow(g, layout.MainBarRect, rOut, d);
        using (var gp = MakeRoundedRect(layout.MainBarRect, rOut))
        using (var bg = new SolidBrush(pal.SurfaceBg))
        using (var brd = new Pen(pal.SurfaceBorder, 1f * d))
        {
            g.FillPath(bg, gp);
            g.DrawPath(brd, gp);
        }

        float x = bx + padX;
        float byBtn = by + (barH - btnS) * 0.5f;

        // Pet toggle badge
        float petS = 24f * d;
        var petR = new RectangleF(x + 2f * d, by + (barH - petS) * 0.5f, petS, petS);
        layout.PetBadgeRect = petR;
        if (petBadge != null) g.DrawImage(petBadge, petR);
        else using (var pb = new SolidBrush(pal.Accent)) g.FillEllipse(pb, petR);
        layout.MainItems.Add(new SnipToolbarHit
        {
            Kind = SnipToolbarHitKind.Action,
            Action = SnipActionId.TogglePetInCapture,
            Bounds = new RectangleF(x, byBtn, 28f * d, btnS),
            Enabled = true,
            Active = st.IncludePetInCapture,
            TooltipTitle = st.IncludePetInCapture ? str.TipPetIncludeOn : str.TipPetIncludeOff
        });
        x += 28f * d;
        x = AddFallbackDivider(g, layout.MainDividerXs, x, by, barH, divW, d, pal.GroupDivider);

        // Group 1: 6 annotation buttons
        SnipPrimaryGroup[] groups = { SnipPrimaryGroup.Shape, SnipPrimaryGroup.Arrow, SnipPrimaryGroup.Pen, SnipPrimaryGroup.Privacy, SnipPrimaryGroup.Step, SnipPrimaryGroup.Text };
        string[] gGlyphs = { "□", "↗", "✎", "▦", st.NextStepNumber.ToString(CultureInfo.InvariantCulture), "T" };
        string[] gTips = { str.TipGroupShape, str.TipGroupArrow, str.TipGroupPen, str.TipGroupPrivacy, str.TipGroupStep, str.TipGroupText };
        string[] gKeys = { "R", "A", "P", "M", "N", "T" };
        for (int i = 0; i < groups.Length; i++)
        {
            var r = new RectangleF(x, byBtn, btnS, btnS);
            bool active = st.ActiveGroup == groups[i];
            var hit = new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.PrimaryGroup,
                Group = groups[i],
                Bounds = r,
                Enabled = true,
                Active = active,
                HasSubMenuIndicator = i < 4,
                TooltipTitle = gTips[i],
                TooltipShortcut = gKeys[i]
            };
            DrawFallbackButton(g, r, gGlyphs[i], hit, mouseClient, isMouseDown, rIn, d, pal, str.FontFamily, false, false);
            layout.MainItems.Add(hit);
            x += btnS + (i < groups.Length - 1 ? gap : 0f);
        }

        x = AddFallbackDivider(g, layout.MainDividerXs, x, by, barH, divW, d, pal.GroupDivider);

        // Group 2: Smart tools
        SnipActionId[] smartActs = st.StandaloneEditMode
            ? new[] { SnipActionId.Ocr, SnipActionId.Translate }
            : new[] { SnipActionId.Ocr, SnipActionId.Translate, SnipActionId.ScrollCapture, SnipActionId.GifRecord };
        string[] smartGlyphs = st.StandaloneEditMode ? new[] { "OCR", "译" } : new[] { "OCR", "译", "↕", "GIF" };
        string[] smartTips = st.StandaloneEditMode
            ? new[] { str.TipActionOcr, str.TipActionTranslate }
            : new[] { str.TipActionOcr, str.TipActionTranslate, str.TipActionScroll, str.TipActionGif };
        string[] smartKeys = st.StandaloneEditMode ? new[] { "O", "L" } : new[] { "O", "L", "S", "G" };
        for (int i = 0; i < smartActs.Length; i++)
        {
            var r = new RectangleF(x, byBtn, btnS, btnS);
            bool active = (smartActs[i] == SnipActionId.Ocr && st.OcrModeActive) || (smartActs[i] == SnipActionId.Translate && st.TranslateModeActive);
            var hit = new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.Action,
                Action = smartActs[i],
                Bounds = r,
                Enabled = true,
                Active = active,
                TooltipTitle = smartTips[i],
                TooltipShortcut = smartKeys[i]
            };
            DrawFallbackButton(g, r, smartGlyphs[i], hit, mouseClient, isMouseDown, rIn, d, pal, str.FontFamily, false, false);
            layout.MainItems.Add(hit);
            x += btnS + (i < smartActs.Length - 1 ? gap : 0f);
        }

        x = AddFallbackDivider(g, layout.MainDividerXs, x, by, barH, divW, d, pal.GroupDivider);

        // Group 3: 7 Actions
        SnipActionId[] acts = { SnipActionId.Undo, SnipActionId.Redo, SnipActionId.Save, SnipActionId.Pin, SnipActionId.QrShare, SnipActionId.Cancel, SnipActionId.ConfirmCopy };
        string[] actGlyphs = { "↶", "↷", "↓", "◈", "QR", "✕", "✓" };
        string[] actTips = { str.TipActionUndo, str.TipActionRedo, str.TipActionSave, str.TipActionPin, str.TipActionQr, str.TipActionCancel, str.TipActionConfirm };
        string[] actKeys = { "Ctrl+Z", "Ctrl+Y", "Ctrl+S", "Ctrl+T", "Q", "Esc", "Enter" };
        for (int i = 0; i < acts.Length; i++)
        {
            var r = new RectangleF(x, byBtn, btnS, btnS);
            bool en = acts[i] == SnipActionId.Undo ? st.CanUndo : (acts[i] == SnipActionId.Redo ? st.CanRedo : true);
            var hit = new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.Action,
                Action = acts[i],
                Bounds = r,
                Enabled = en,
                TooltipTitle = actTips[i],
                TooltipShortcut = actKeys[i]
            };
            DrawFallbackButton(g, r, actGlyphs[i], hit, mouseClient, isMouseDown, rIn, d, pal, str.FontFamily, acts[i] == SnipActionId.Cancel, acts[i] == SnipActionId.ConfirmCopy);
            layout.MainItems.Add(hit);
            x += btnS + (i < acts.Length - 1 ? gap : 0f);
        }

        // Contextual Sub-toolbar (only shown when subGrp != None)
        layout.SubBarVisible = showSub;
        layout.SubBarAboveMain = placeSubAbove;
        if (showSub)
            RenderFallbackSubBar(g, layout, st, subGrp, mon, mouseClient, isMouseDown, d, pal, str);

        return layout;
    }

    void RenderFallbackSubBar(
        Graphics g,
        SnipToolbarLayout layout,
        SnipToolbarState st,
        SnipPrimaryGroup grp,
        Rectangle mon,
        Point mouseClient,
        bool isMouseDown,
        float d,
        SnipThemePalette pal,
        SnipUiStrings str)
    {
        float subH = 36f * d;
        float subGap = 6f * d;
        float btnS = 28f * d;
        float gap = 4f * d;
        float divW = 11f * d;
        float padX = 8f * d;
        float swS = 18f * d;

        string[] varLabels = null;
        int activeVar = 0;
        bool showColors = grp != SnipPrimaryGroup.Privacy;
        bool showReset = grp == SnipPrimaryGroup.Step;

        if (grp == SnipPrimaryGroup.Shape) { varLabels = new[] { "□", "▢", "○", "╱" }; activeVar = (int)st.ShapeVar; }
        else if (grp == SnipPrimaryGroup.Arrow) { varLabels = new[] { "↗", "⤴" }; activeVar = (int)st.ArrowVar; }
        else if (grp == SnipPrimaryGroup.Pen) { varLabels = new[] { "✎", "▬" }; activeVar = (int)st.PenVar; }
        else if (grp == SnipPrimaryGroup.Privacy) { varLabels = new[] { "✦", "▦", "◎", "■" }; activeVar = (int)st.PrivacyVar; }
        else if (grp == SnipPrimaryGroup.Text) { varLabels = new[] { "T", "[T]" }; activeVar = (int)st.TextVar; }

        int varCount = varLabels != null ? varLabels.Length : 0;
        float subW = padX * 2f;
        if (varCount > 0) subW += varCount * btnS + (varCount - 1) * gap + divW;
        subW += 3 * btnS + 2 * gap;
        if (showColors) subW += divW + 8 * swS + 7 * gap;
        if (showReset) subW += divW + btnS;

        float margin = 8f * d;
        float sx = Math.Max(mon.Left + margin, Math.Min(mon.Right - subW - margin, layout.MainBarRect.Left));
        float sy = layout.SubBarAboveMain ? (layout.MainBarRect.Top - subGap - subH) : (layout.MainBarRect.Bottom + subGap);
        layout.SubBarRect = new RectangleF(sx, sy, subW, subH);

        DrawElevationShadow(g, layout.SubBarRect, 8f * d, d);
        using (var gp = MakeRoundedRect(layout.SubBarRect, 8f * d))
        using (var bg = new SolidBrush(pal.SubSurfaceBg))
        using (var brd = new Pen(pal.SurfaceBorder, 1f * d))
        {
            g.FillPath(bg, gp);
            g.DrawPath(brd, gp);
        }

        float x = sx + padX;
        float yBtn = sy + (subH - btnS) * 0.5f;

        if (varCount > 0)
        {
            for (int i = 0; i < varCount; i++)
            {
                var r = new RectangleF(x, yBtn, btnS, btnS);
                var hit = new SnipToolbarHit
                {
                    Kind = SnipToolbarHitKind.SubVariant,
                    Group = grp,
                    VariantIndex = i,
                    Bounds = r,
                    Enabled = true,
                    Active = (i == activeVar)
                };
                DrawFallbackButton(g, r, varLabels[i], hit, mouseClient, isMouseDown, 5f * d, d, pal, str.FontFamily, false, false);
                layout.SubItems.Add(hit);
                x += btnS + (i < varCount - 1 ? gap : 0f);
            }
            x = AddFallbackDivider(g, layout.SubDividerXs, x, sy, subH, divW, d, pal.GroupDivider);
        }

        string[] sizeLabels = { "S", "M", "L" };
        for (int i = 0; i < 3; i++)
        {
            var r = new RectangleF(x, yBtn, btnS, btnS);
            var hit = new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.StrokeStep,
                Group = grp,
                VariantIndex = i,
                Bounds = r,
                Enabled = true,
                Active = (st.StrokeStep == i)
            };
            DrawFallbackButton(g, r, sizeLabels[i], hit, mouseClient, isMouseDown, 5f * d, d, pal, str.FontFamily, false, false);
            layout.SubItems.Add(hit);
            x += btnS + (i < 2 ? gap : 0f);
        }

        if (showColors)
        {
            x = AddFallbackDivider(g, layout.SubDividerXs, x, sy, subH, divW, d, pal.GroupDivider);
            Color[] cols = SnipThemePalette.AnnotationColors;
            float cy = sy + (subH - swS) * 0.5f;
            for (int i = 0; i < cols.Length; i++)
            {
                var cr = new RectangleF(x, cy, swS, swS);
                using (var br = new SolidBrush(cols[i])) g.FillEllipse(br, cr);
                using (var rim = new Pen(pal.SurfaceBorder, 1f * d)) g.DrawEllipse(rim, cr);
                if (st.ColorIndex == i)
                {
                    var ring = RectangleF.Inflate(cr, 2f * d, 2f * d);
                    using (var ap = new Pen(pal.Accent, 1.8f * d)) g.DrawEllipse(ap, ring);
                }
                layout.SubItems.Add(new SnipToolbarHit
                {
                    Kind = SnipToolbarHitKind.ColorSwatch,
                    VariantIndex = i,
                    Bounds = RectangleF.Inflate(cr, 2f * d, 2f * d),
                    Enabled = true,
                    Active = (st.ColorIndex == i)
                });
                x += swS + (i < cols.Length - 1 ? gap : 0f);
            }
        }

        if (showReset)
        {
            x = AddFallbackDivider(g, layout.SubDividerXs, x, sy, subH, divW, d, pal.GroupDivider);
            var r = new RectangleF(x, yBtn, btnS, btnS);
            var hit = new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.SubAction,
                Action = SnipActionId.ResetStepCounter,
                Bounds = r,
                Enabled = true,
                TooltipTitle = str.TipStepReset
            };
            DrawFallbackButton(g, r, "↺", hit, mouseClient, isMouseDown, 5f * d, d, pal, str.FontFamily, false, false);
            layout.SubItems.Add(hit);
        }
    }

    static float AddFallbackDivider(Graphics g, List<float> list, float x, float barY, float barH, float divW, float dpi, Color col)
    {
        float cx = x + divW * 0.5f;
        list.Add(cx);
        float h = 18f * dpi;
        float y0 = barY + (barH - h) * 0.5f;
        using (var p = new Pen(col, 1f * dpi))
            g.DrawLine(p, cx, y0, cx, y0 + h);
        return x + divW;
    }

    static void DrawFallbackButton(
        Graphics g,
        RectangleF r,
        string glyph,
        SnipToolbarHit hit,
        Point mouseClient,
        bool isMouseDown,
        float radius,
        float dpi,
        SnipThemePalette pal,
        string fontFamily,
        bool isCancel,
        bool isConfirm)
    {
        bool hov = hit.Enabled && r.Contains(mouseClient);
        Color bg = Color.Transparent;
        Color fg = hit.Enabled ? pal.IconPrimary : pal.IconDisabled;
        if (isCancel) fg = pal.CancelIcon;
        else if (isConfirm) fg = pal.ConfirmIcon;

        if (hit.Active)
        {
            bg = pal.ActiveBg;
            fg = pal.ActiveIcon;
        }
        else if (hov)
        {
            bg = isCancel ? pal.CancelHoverBg : (isConfirm ? pal.ConfirmHoverBg : (isMouseDown ? pal.BtnPressedBg : pal.BtnHoverBg));
        }

        if (bg.A > 0)
        {
            using (var gp = MakeRoundedRect(r, radius))
            using (var br = new SolidBrush(bg))
                g.FillPath(br, gp);
            if (hit.Active)
            {
                using (var gp = MakeRoundedRect(r, radius))
                using (var bp = new Pen(pal.ActiveBorder, 1f * dpi))
                    g.DrawPath(bp, gp);
            }
        }

        float fpx = glyph.Length >= 3 ? 9.2f * dpi : 13f * dpi;
        using (var f = CreateSafeFont(fontFamily, fpx, FontStyle.Bold))
        using (var br = new SolidBrush(fg))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(glyph, f, br, r, sf);
    }

    void DrawFallbackTooltip(Graphics g, SnipToolbarHit hit, SnipToolbarState st, Rectangle mon)
    {
        if (string.IsNullOrEmpty(hit.TooltipTitle)) return;
        SnipThemePalette pal = SnipThemePalette.Create(st.IsDarkTheme, st.StudioTheme);
        SnipUiStrings str = SnipUiStrings.ForLang(st.LangId);
        float d = Math.Max(1f, st.Dpi);
        string text = string.IsNullOrEmpty(hit.TooltipShortcut)
            ? hit.TooltipTitle
            : (hit.TooltipTitle + " (" + hit.TooltipShortcut + ")");

        using (var f = CreateSafeFont(str.FontFamily, 11.5f * d, FontStyle.Regular))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            SizeF sz = g.MeasureString(text, f);
            float tw = sz.Width + 16f * d;
            float th = 26f * d;
            float tx = Math.Max(mon.Left + 8f * d, Math.Min(mon.Right - tw - 8f * d, hit.Bounds.X + (hit.Bounds.Width - tw) * 0.5f));
            float ty = hit.Bounds.Top - th - 6f * d;
            if (ty < mon.Top + 8f * d) ty = hit.Bounds.Bottom + 6f * d;
            var r = new RectangleF(tx, ty, tw, th);
            using (var gp = MakeRoundedRect(r, 6f * d))
            using (var bg = new SolidBrush(pal.TooltipBg))
            using (var fg = new SolidBrush(pal.TooltipText))
            {
                g.FillPath(bg, gp);
                g.DrawString(text, f, fg, r, sf);
            }
        }
    }

    static GraphicsPath MakeRoundedRect(RectangleF r, float rad)
    {
        float d = Math.Max(2f, Math.Min(rad * 2f, Math.Min(r.Width, r.Height)));
        var gp = new GraphicsPath();
        gp.AddArc(r.X, r.Y, d, d, 180, 90);
        gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }

    static Font CreateSafeFont(string family, float pixelSize, FontStyle style)
    {
        try { return new Font(family, pixelSize, style, GraphicsUnit.Pixel); }
        catch (Exception) { return new Font("Segoe UI", pixelSize, style, GraphicsUnit.Pixel); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (themeEventSubscribed)
            {
                try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch (Exception) { }
                themeEventSubscribed = false;
            }
            tooltipTimer.Stop();
            tooltipTimer.Dispose();
            toastTimer.Stop();
            toastTimer.Dispose();
            DisposeInlineTextBox();
            engine.Dispose();
            if (petWatcherBadge != null) petWatcherBadge.Dispose();
            if (frozenScreen != null) frozenScreen.Dispose();
        }
        base.Dispose(disposing);
    }

    // ===================== SELF-TEST SUITE =====================

    public static void RunSelfTest()
    {
        var bg = new Bitmap(800, 600, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bg))
        {
            g.Clear(Color.FromArgb(240, 242, 248));
            using (var br = new SolidBrush(Color.FromArgb(30, 36, 48)))
                for (int x = 0; x < 800; x += 6) g.FillRectangle(br, x, 0, 3, 600);
        }

        int copyTriggered = 0;
        Size lastCopiedSize = Size.Empty;

        using (var form = new SnipOverlayFormV2(bg, new Rectangle(0, 0, 800, 600), null, 0, 0, 0, false, false, null))
        {
            form.SuppressCloseForTest = true;
            form.ClientSize = new Size(800, 600);
            form.currentDpi = 1f;
            form.toolbarState.Dpi = 1f;
            form.TestCopyInterceptor = delegate(Bitmap copied)
            {
                copyTriggered++;
                lastCopiedSize = copied.Size;
                copied.Dispose();
            };

            // 1. Initial state: selecting == true, double-click during selecting MUST NOT copy!
            if (!form.IsSelectingRegion || form.ToolbarState.ActiveGroup != SnipPrimaryGroup.None)
                throw new InvalidDataException("Initial SnipOverlayFormV2 state invalid");
            form.OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, 200, 200, 0));
            if (copyTriggered != 0)
                throw new InvalidDataException("Double-click during region selection erroneously copied!");

            // 2. Drag region (100,100) -> (420,340) -> enters RegionReady with ActiveGroup == None ("Zero Select-Button")!
            form.OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 100, 100, 0));
            form.OnMouseMove(new MouseEventArgs(MouseButtons.Left, 1, 420, 340, 0));
            form.OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 420, 340, 0));
            if (form.IsSelectingRegion)
                throw new InvalidDataException("Selection drag >= 8x8 did not transition to RegionReady");
            if (form.ToolbarState.ActiveGroup != SnipPrimaryGroup.None)
                throw new InvalidDataException("Zero Select-Button violated: ActiveGroup must start at None after region drag!");
            if (form.SelectionClientRect != new Rectangle(100, 100, 320, 240))
                throw new InvalidDataException("Unexpected selRect after drag: " + form.SelectionClientRect);

            // Paint once to verify loupe/toolbar fallback layout and DPI scaling
            using (var paintTarget = new Bitmap(800, 600, PixelFormat.Format32bppArgb))
            using (var pg = Graphics.FromImage(paintTarget))
                form.OnPaint(new PaintEventArgs(pg, new Rectangle(0, 0, 800, 600)));

            // 3. Verify 8-direction resize handle cursors immediately available in RegionReady!
            Point[] handles = GetHandleCenters(form.SelectionClientRect);
            Cursor[] expectedCursors =
            {
                Cursors.SizeNWSE, Cursors.SizeNS, Cursors.SizeNESW, Cursors.SizeWE,
                Cursors.SizeNWSE, Cursors.SizeNS, Cursors.SizeNESW, Cursors.SizeWE
            };
            for (int i = 0; i < 8; i++)
            {
                form.OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, handles[i].X, handles[i].Y, 0));
                if (form.Cursor != expectedCursors[i])
                    throw new InvalidDataException("Resize handle #" + i + " set wrong cursor: " + form.Cursor);
            }

            // 4. Add BrushMosaic privacy stroke, resize Top-Left handle from (100,100) to (60,70), then Ctrl+Z -> 0px drift!
            form.Engine.Add(new SnipAnnotationItem
            {
                Kind = SnipAnnotationKind.BrushMosaic,
                Points = new List<PointF> { new PointF(50, 40), new PointF(140, 40) },
                BrushRadius = 14f
            }, form.SelectionClientRect);
            float origScreenX = form.SelectionClientRect.Left + form.Engine.GetAt(0).Points[0].X;
            float origScreenY = form.SelectionClientRect.Top + form.Engine.GetAt(0).Points[0].Y;

            form.OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 100, 100, 0)); // TopLeft handle
            form.OnMouseMove(new MouseEventArgs(MouseButtons.Left, 1, 60, 70, 0));
            form.OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 60, 70, 0));
            if (form.SelectionClientRect.Left != 60 || form.SelectionClientRect.Top != 70)
                throw new InvalidDataException("Top-Left handle resize failed: " + form.SelectionClientRect);
            float afterResizeX = form.SelectionClientRect.Left + form.Engine.GetAt(0).Points[0].X;
            float afterResizeY = form.SelectionClientRect.Top + form.Engine.GetAt(0).Points[0].Y;
            if (Math.Abs(afterResizeX - origScreenX) > 0.001f || Math.Abs(afterResizeY - origScreenY) > 0.001f)
                throw new InvalidDataException("Privacy stroke drifted during Top-Left selection resize!");

            form.OnKeyDown(new KeyEventArgs(Keys.Z | Keys.Control));
            if (form.SelectionClientRect.Left != 100 || form.SelectionClientRect.Top != 100)
                throw new InvalidDataException("Ctrl+Z did not restore SelectionRect after Top-Left resize!");
            float afterUndoX = form.SelectionClientRect.Left + form.Engine.GetAt(0).Points[0].X;
            float afterUndoY = form.SelectionClientRect.Top + form.Engine.GetAt(0).Points[0].Y;
            if (Math.Abs(afterUndoX - origScreenX) > 0.001f || Math.Abs(afterUndoY - origScreenY) > 0.001f)
                throw new InvalidDataException("Ctrl+Z after Top-Left resize caused privacy pixel drift!");

            // 5. Arrow key nudge (1px + Shift 10px)
            form.OnKeyDown(new KeyEventArgs(Keys.Right));
            if (form.SelectionClientRect.Left != 101)
                throw new InvalidDataException("Arrow Right 1px nudge failed");
            form.OnKeyDown(new KeyEventArgs(Keys.Down | Keys.Shift));
            if (form.SelectionClientRect.Top != 110)
                throw new InvalidDataException("Shift+Arrow Down 10px nudge failed");

            // 6. Step tool double-click guard (must NOT copy & close while placing steps)
            form.OnKeyDown(new KeyEventArgs(Keys.N));
            if (form.ToolbarState.ActiveGroup != SnipPrimaryGroup.Step)
                throw new InvalidDataException("Shortcut N did not activate Step group");
            form.OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, 220, 220, 0));
            if (copyTriggered != 0)
                throw new InvalidDataException("Double-click copy guard failed while in Step drawing tool!");

            // 7. Inline text Esc step-back guard (Esc cancels inline text WITHOUT closing overlay!)
            int closeBeforeEsc = form.TestCloseCount;
            form.StartInlineText(new Point(150, 150), new PointF(49, 40), -1);
            if (!form.IsInlineTextEditing)
                throw new InvalidDataException("Inline text editor failed to open");
            form.OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, 250, 250, 0));
            if (copyTriggered != 0)
                throw new InvalidDataException("Double-click copy guard failed while inline text editor open!");
            form.OnKeyDown(new KeyEventArgs(Keys.Escape));
            if (form.IsInlineTextEditing || form.TestCloseCount != closeBeforeEsc)
                throw new InvalidDataException("Esc during inline text failed to cancel without closing overlay!");

            // 8. Double-click existing text item opens re-edit instead of copying & closing
            form.Engine.Add(new SnipAnnotationItem
            {
                Kind = SnipAnnotationKind.TextOutlined,
                Start = new PointF(40, 80),
                Color = Color.Red,
                FontSize = 20f,
                FontFamily = "Segoe UI",
                Text = "Xin chào Việt Nam"
            }, form.SelectionClientRect);
            form.OnKeyDown(new KeyEventArgs(Keys.Escape)); // ActiveGroup -> None
            if (form.ToolbarState.ActiveGroup != SnipPrimaryGroup.None)
                throw new InvalidDataException("Esc did not step back from ActiveGroup to None");
            Point textClientPt = form.ImageLocalToClient(new PointF(65, 90));
            form.OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, textClientPt.X, textClientPt.Y, 0));
            if (!form.IsInlineTextEditing || copyTriggered != 0)
                throw new InvalidDataException("Double-click on existing text item did not enter re-edit mode cleanly!");
            form.OnKeyDown(new KeyEventArgs(Keys.Escape)); // cancel re-edit

            // 9. Double-click empty interior in RegionReady -> copies & closes!
            form.OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, 340, 280, 0));
            if (copyTriggered != 1 || lastCopiedSize != new Size(320, 240))
                throw new InvalidDataException("Double-click in RegionReady did not copy exact cropped bitmap!");

            // 10. Right-click cleanup: ActiveTool -> None -> back to selecting with engine items completely cleared!
            form.OnKeyDown(new KeyEventArgs(Keys.R)); // Shape active
            form.OnMouseDown(new MouseEventArgs(MouseButtons.Right, 1, 200, 200, 0)); // ActiveTool -> None
            if (form.ToolbarState.ActiveGroup != SnipPrimaryGroup.None || form.IsSelectingRegion)
                throw new InvalidDataException("First right-click should clear ActiveGroup to None without discarding selection");
            form.OnMouseDown(new MouseEventArgs(MouseButtons.Right, 1, 200, 200, 0)); // RegionReady -> selecting + reset engine!
            if (!form.IsSelectingRegion || form.Engine.Count != 0 || form.Engine.CanUndo)
                throw new InvalidDataException("Second right-click did not return to region selection with clean empty engine!");

            // Verify Shift constraints
            PointF sq = SnipAnnotationEngineV2.ApplyShiftConstraint(SnipAnnotationKind.Rect, new PointF(10, 10), new PointF(90, 40));
            if (Math.Abs((sq.X - 10f) - (sq.Y - 10f)) > 0.01f)
                throw new InvalidDataException("Shift 1:1 square constraint failed");
            PointF diag = SnipAnnotationEngineV2.ApplyShiftConstraint(SnipAnnotationKind.Arrow, new PointF(0, 0), new PointF(100, 92));
            if (Math.Abs(diag.X - diag.Y) > 0.1f)
                throw new InvalidDataException("Shift 45-degree arrow constraint failed");
        }
    }
}
