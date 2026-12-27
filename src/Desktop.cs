using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// Testable Tray Click State Router:
// - Single left-click (after double-click debounce) -> Open Cat-Eared Popover Menu
// - Right-click -> Open Cat-Eared Popover Menu immediately
// - Double left-click -> Cancel pending menu open & open/focus StudioWindow (NEVER quits the app!)
internal sealed class TrayClickRouter
{
    bool pendingMenu;
    Point pendingPos;
    DateTime suppressLeftUntilUtc = DateTime.MinValue;
    public Action<Point> OpenMenu;
    public Action OpenStudio;

    public bool HasPendingMenu { get { return pendingMenu; } }

    public void OnLeftClick(Point pt, bool menuVisibleOrJustClosed, DateTime nowUtc)
    {
        if (menuVisibleOrJustClosed || nowUtc < suppressLeftUntilUtc)
        {
            pendingMenu = false;
            return;
        }
        pendingPos = pt;
        pendingMenu = true;
    }

    public void OnRightClick(Point pt, bool menuVisibleOrJustClosed)
    {
        pendingMenu = false;
        if (menuVisibleOrJustClosed) return;
        if (OpenMenu != null) OpenMenu(pt);
    }

    public void OnDoubleClick(DateTime nowUtc, int doubleClickMs)
    {
        pendingMenu = false;
        // Suppress trailing WM_LBUTTONUP / MouseClick after a double-click so TrayCatMenu NEVER pops over Studio!
        suppressLeftUntilUtc = nowUtc.AddMilliseconds(Math.Max(360, doubleClickMs + 140));
        if (OpenStudio != null) OpenStudio();
    }

    public void OnDebounceTick()
    {
        if (!pendingMenu) return;
        pendingMenu = false;
        if (OpenMenu != null) OpenMenu(pendingPos);
    }
}

// Unified MyCursorPet 3D Desktop Host:
// - 30 real-time 3D characters (8 Cats, 8 Chiikawa, 8 Secret Life of Pets, 6 Superheroes)
// - Direct3D 11 GPU HLSL Superhero Powers Overlay (Hardware GPU -> WARP -> GDI+ fallback)
// - Custom Cat-Eared Popover Tray Menu (click 1x = menu with Quit, double-click = Studio, NEVER exits on dbl-click!)
// - 4 Autonomous Idle Toys, 3 Studio Themes, live character-head Tray Icon, Admin-aware typing fade,
//   instant system cursor swap (OCR_NORMAL + OCR_APPSTARTING + SetCursor), zero-work fullscreen skip,
//   tight dirty-rect DIB clearing, and smooth multi-monitor glide.
partial class DesktopCat : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct CursorState { public int size, flags; public IntPtr cursor; public Point pos; }

    [StructLayout(LayoutKind.Sequential)]
    struct Header { public int size, width, height; public short planes, depth; public int format, length, x, y, used, important; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend { public byte op, flags, opacity, alpha; }

    [StructLayout(LayoutKind.Sequential)]
    struct Device { public ushort page, usage; public uint flags; public IntPtr target; }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeMsg { public IntPtr hwnd; public uint message; public IntPtr w, l; public uint time; public Point p; }

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorState c);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point pt);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt, int mode);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr pixels, IntPtr file, int offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr window, IntPtr target, ref Point topLeft, ref Size size, IntPtr dc, ref Point source, uint key, ref Blend blend, uint mode);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr z, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int cmd);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Device[] dev, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint command, byte[] data, ref uint size, uint header);
    [DllImport("user32.dll")] static extern bool PeekMessage(out NativeMsg msg, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref NativeMsg msg);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref NativeMsg msg);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);

    const string MutexName = @"Local\MyCursorPet3D.Desktop.Lock";
    const string QuitEventName = @"Local\MyCursorPet3D.Desktop.Show";

    public class Input
    {
        public Point pointer;
        public int press, scroll, volume, toy;
        public bool grab, busy, reset, toyReaction, typed, wearGlasses, sweatDrop;
        public string demo, customBubble;
        public double time, dt, musicPeak;
    }

    public class Pose
    {
        public Point origin;
        public string state;
        public int hit;
        public bool voice;
        public PointF? ball;
    }

    sealed class OverlayHostWindow : NativeWindow, IDisposable
    {
        public Action<IntPtr> OnRawInput;
        public OverlayHostWindow()
        {
            CreateHandle(new CreateParams
            {
                Caption = "MyCursorPet 3D Overlay",
                Style = unchecked((int)0x80000000),
                ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
            });
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0xff && OnRawInput != null) OnRawInput(m.LParam);
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }
            base.WndProc(ref m);
        }
        public void Dispose()
        {
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
    }

    static readonly string[] actions = { "idle", "walk", "run", "pawLeft", "pawRight", "pawBoth", "stretch", "loading", "roll", "meow", "purr360", "spinFall", "sit", "lieDown", "sleep", "wake" };
    static readonly int[] levels = { 0, 15, 35, 65, 100 };
    static readonly float[] sizeScales = { 0.46f, 0.70f, 1.06f, 1.42f, 1.78f };
    static readonly int[] opacityLevels = { 40, 60, 75, 90, 100 };
    static readonly int TestSwirlStart = 512;
    static readonly int TestCharsStart = 560;
    static readonly int TestFrames = TestCharsStart + 15 * Characters.Count;

    readonly EventWaitHandle showSignal;
    readonly Effects effects;
    readonly NotifyIcon tray = new NotifyIcon();
    readonly TrayCatMenu trayCatMenu = new TrayCatMenu();
    readonly TrayClickRouter trayRouter = new TrayClickRouter();
    readonly System.Windows.Forms.Timer trayClickTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer trayIconDebounce = new System.Windows.Forms.Timer();
    readonly StudioWindow studio = new StudioWindow();
    readonly string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyCursorPet", "settings3d.txt");
    readonly ConcurrentQueue<Action> renderQueue = new ConcurrentQueue<Action>();
    readonly bool test;

    readonly Icon appIcon;
    Icon liveTrayIcon;
    IntPtr liveTrayHIcon;
    int lastTrayIconCoat = -1;
    bool hkStudio, hkToggle, firstRun, sysEventsHooked, desktopDisposed, suppressNextTrayClick, hotkeysUnregistered;
    bool renderThreadJoined = true;
    readonly bool[] extraHotkeys = new bool[14]; // IDs 3..13 -> Alt+Shift+S/T/O/C/R/V/D/L/M/N/Z
    volatile bool stopRender;
    Thread renderThread;
    RegisteredWaitHandle showWait;

    // Stage 1-3 Suite Managers (created only when !test; zero overhead in headless --test!)
    ClipboardHistoryMonitor clipMonitor;
    PetDropShelfForm dropShelf;
    SpotlightOverlay spotlight;
    LiveMagnifierOverlay magnifier;
    PresentationHudOverlay presHud;
    Form activeCaptureOverlay;
    readonly List<Form> activeToolWindows = new List<Form>();
    readonly ManualResetEventSlim captureSyncAck = new ManualResetEventSlim(false);
    int captureHideRefCount;
    int scrollCaptureBusy;
    readonly PomodoroManager pomodoro = new PomodoroManager();
    readonly System.Windows.Forms.Timer companionTimer = new System.Windows.Forms.Timer();

    // Shared volatile settings read lock-free on the VSync render thread
    volatile bool paused, hidePet, yarn = true, hideFromCapture = true, laserTrail = true, toyReaction = true;
    volatile bool hideWhileTyping = true, hideOnFullscreen = true, shrinkOnMenu = true, showBones;
    volatile bool allowSleep = true, reactSystem = true;
    volatile int coat = Characters.Chiikawa, selected = 2, opacityIdx = 4, lang, cursorToy = CursorToys.Signature;
    volatile int idleToyMode = IdleToys.Any, powerOverride = 0, studioTheme = 0;
    volatile bool captureWithPet, musicDance = true, contextAware = true, eyeRest20, hydrationRem, wearGlassesManual;
    volatile int squadCount = 1;
    volatile bool tempExposeForCapture, fireworksRequested;
    volatile bool studioVisibleFlag;
    volatile bool trayMenuVisibleFlag;
    volatile bool yarnBallOutFlag;
    volatile int studioL, studioT, studioR, studioB;
    volatile string activeCompanionBubble = "";
    long companionBubbleUntilTicks;
    string customCursorPath = "";
    string savedWebhookUrl = "";

    readonly HashSet<string> seen = new HashSet<string>();
    int testCount;
    Exception renderError;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80 | 0x08000000;
            return p;
        }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312)
        {
            int id = m.WParam.ToInt32();
            if (id == 1) { ToggleStudio(); return; }
            if (id == 2) { TogglePause(); return; }
            if (id == 3) { LaunchSmartSnip(false); return; }
            if (id == 4) { PinManager.PinFromClipboard(lang); return; }
            if (id == 5) { LaunchQuickOcr(); return; }
            if (id == 6) { LaunchColorPicker(); return; }
            if (id == 7) { LaunchPixelRuler(); return; }
            if (id == 8) { LaunchClipboardPopup(); return; }
            if (id == 9) { LaunchLiveScreenDraw(); return; }
            if (id == 10) { ToggleSpotlight(); return; }
            if (id == 11) { ToggleMagnifier(); return; }
            if (id == 12) { StickyNoteManager.CreateNewNote(null, lang); return; }
            if (id == 13)
            {
                if (magnifier != null && magnifier.Active) magnifier.CycleZoom();
                if (spotlight != null && spotlight.Active) spotlight.CycleRadius();
                return;
            }
        }
        base.WndProc(ref m);
    }

    void UpdateStudioBounds(Rectangle r)
    {
        studioL = r.Left;
        studioT = r.Top;
        studioR = r.Right;
        studioB = r.Bottom;
    }

    bool StudioContains(Point pt)
    {
        return pt.X >= studioL && pt.X < studioR && pt.Y >= studioT && pt.Y < studioB;
    }

    static float GetMonitorDpi(Point pt)
    {
        try
        {
            uint dx, dy;
            IntPtr mon = MonitorFromPoint(pt, 2);
            if (GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx > 0) return dx / 96f;
        }
        catch (Exception) { }
        return 1f;
    }

    StudioWindow.State BuildStudioState(float monitorDpi)
    {
        return new StudioWindow.State
        {
            Coat = coat,
            Size = selected,
            VolumeIndex = Math.Max(0, Array.IndexOf(levels, effects.Volume)),
            OpacityIndex = opacityIdx,
            Lang = lang,
            CursorToy = cursorToy,
            PowerOverride = powerOverride,
            IdleToyMode = idleToyMode,
            Theme = studioTheme,
            SquadCount = squadCount,
            Yarn = yarn,
            HideFromCapture = hideFromCapture,
            LaserTrail = laserTrail,
            ToyReaction = toyReaction,
            HidePet = hidePet,
            HideWhileTyping = hideWhileTyping,
            HideOnFullscreen = hideOnFullscreen,
            ShrinkOnMenu = shrinkOnMenu,
            AllowSleep = allowSleep,
            ReactSystem = reactSystem,
            StartAtLogin = DesktopSense.GetStartAtLogin(),
            ShowBones = showBones,
            YarnBallOut = yarnBallOutFlag,
            CaptureWithPet = captureWithPet,
            SpotlightOn = spotlight != null && spotlight.Active,
            MagnifierOn = magnifier != null && magnifier.Active,
            PresHudOn = presHud != null && presHud.Active,
            MusicDance = musicDance,
            EyeRest20 = eyeRest20,
            HydrationRem = hydrationRem,
            ContextAware = contextAware,
            PomodoroBadge = pomodoro.FormatBadge(lang),
            StatsSummary = DailyStats.FormatSummary(lang),
            CustomCursorPath = customCursorPath,
            Paused = paused,
            Dpi = monitorDpi
        };
    }

    TrayCatMenu.MenuState BuildMenuState(float monitorDpi)
    {
        return new TrayCatMenu.MenuState
        {
            Coat = coat,
            Size = selected,
            VolumeIndex = Math.Max(0, Array.IndexOf(levels, effects.Volume)),
            Lang = lang,
            Theme = studioTheme,
            Paused = paused,
            HidePet = hidePet,
            YarnBallOut = yarnBallOutFlag,
            Dpi = monitorDpi
        };
    }

    void ApplyCursorToy()
    {
        if (test) return;
        if (paused || cursorToy == CursorToys.Default)
        {
            CursorToys.Restore();
            return;
        }
        if (!CursorToys.Apply(cursorToy, coat, customCursorPath, test))
        {
            cursorToy = CursorToys.Default;
            CursorToys.Restore();
        }
    }

    void ApplyCursorAndSync()
    {
        ApplyCursorToy();
        SaveOptions();
        SyncStudio();
        // Refresh studio cursor AFTER SyncStudio so Studio reads the new CursorToy/Paused state!
        if (!test && !studio.IsDisposed && studio.Visible)
            studio.RefreshCursorAfterApply();
    }

    void SelectCoat(int id)
    {
        if (id < 0 || id >= Characters.Count) return;
        coat = id;
        if (cursorToy == CursorToys.Signature)
            ApplyCursorToy();
        SaveOptions();
        SyncStudio();
        if (!test && cursorToy == CursorToys.Signature && !studio.IsDisposed && studio.Visible)
            studio.RefreshCursorAfterApply();
        ScheduleTrayIconRefresh();
    }

    void SelectCursor(int id)
    {
        cursorToy = id;
        if (hidePet && id == CursorToys.Default) hidePet = false;
        if (paused && id != CursorToys.Default) paused = false;
        ApplyCursorAndSync();
    }

    void SetHidePetMode(bool enable)
    {
        hidePet = enable;
        if (hidePet)
        {
            effects.Stop();
            if (cursorToy == CursorToys.Default)
                cursorToy = CursorToys.Fish;
            if (paused) paused = false;
        }
        ApplyCursorAndSync();
    }

    void TogglePause()
    {
        paused = !paused;
        if (paused) effects.Stop();
        ApplyCursorToy();
        SyncStudio();
        if (!test && !studio.IsDisposed && studio.Visible)
            studio.RefreshCursorAfterApply();
    }

    void ScheduleTrayIconRefresh()
    {
        if (test) return;
        trayIconDebounce.Stop();
        trayIconDebounce.Start();
    }

    void RefreshLiveTrayIconNow()
    {
        if (test || IsDisposed) return;
        int targetCoat = coat;
        if (targetCoat == lastTrayIconCoat && liveTrayIcon != null) return;
        try
        {
            using (var bmp = StudioWindow.RenderRoundPortrait(targetCoat, 32))
            {
                IntPtr hIcon = bmp.GetHicon();
                Icon newIco = Icon.FromHandle(hIcon);
                try
                {
                    tray.Icon = newIco;
                }
                catch (Exception)
                {
                    newIco.Dispose();
                    DestroyIcon(hIcon);
                    throw;
                }
                if (liveTrayIcon != null) liveTrayIcon.Dispose();
                if (liveTrayHIcon != IntPtr.Zero) DestroyIcon(liveTrayHIcon);
                liveTrayIcon = newIco;
                liveTrayHIcon = hIcon;
                lastTrayIconCoat = targetCoat;
            }
        }
        catch (Exception)
        {
            if (appIcon != null) tray.Icon = appIcon;
        }
    }

    void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect)
            CursorToys.ReapplyIfActive();
    }

    void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        CursorToys.ReapplyIfActive();
        if (!test && !IsDisposed && IsHandleCreated)
        {
            SafeBeginInvoke(delegate
            {
                studio.RefreshTheme();
                trayCatMenu.RefreshTheme();
            });
        }
    }

    void OnDisplaySettingsChanged(object sender, EventArgs e)
    {
        CursorToys.ReapplyIfActive();
    }

    void PickCustomCursor()
    {
        if (test) return;
        bool wasTop = studio.TopMost;
        try
        {
            studio.TopMost = false;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = Locale.Get(lang).CursorDialogTitle;
                dlg.Filter = "Cursor / Image (*.cur;*.ico;*.png)|*.cur;*.ico;*.png|All Files (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (!String.IsNullOrEmpty(customCursorPath) && Directory.Exists(Path.GetDirectoryName(customCursorPath)))
                    dlg.InitialDirectory = Path.GetDirectoryName(customCursorPath);
                if (dlg.ShowDialog(studio) == DialogResult.OK)
                {
                    customCursorPath = dlg.FileName;
                    SelectCursor(CursorToys.Custom);
                }
            }
        }
        finally
        {
            if (!studio.IsDisposed) studio.TopMost = wasTop;
        }
    }

    void SyncStudio()
    {
        if (desktopDisposed || IsDisposed) return;
        Locale loc = Locale.Get(lang);
        if (!test) tray.Text = loc.TrayText;
        float monDpi = GetMonitorDpi(Cursor.Position);
        if (!studio.IsDisposed) studio.SyncState(BuildStudioState(monDpi));
        if (!trayCatMenu.IsDisposed) trayCatMenu.SyncState(BuildMenuState(monDpi));
    }

    bool SafeBeginInvoke(Action act)
    {
        if (desktopDisposed || IsDisposed || !IsHandleCreated) return false;
        try { BeginInvoke(act); return true; } catch (Exception) { return false; }
    }

    void OpenTrayCatMenuAt(Point anchor)
    {
        if (test || desktopDisposed || IsDisposed || trayCatMenu.IsDisposed) return;
        float monDpi = GetMonitorDpi(anchor);
        trayCatMenu.OpenAt(anchor, BuildMenuState(monDpi));
    }

    void OpenOrFocusStudio()
    {
        if (test || desktopDisposed || IsDisposed || studio.IsDisposed) return;
        trayCatMenu.CloseMenu();
        if (studio.Visible)
        {
            studio.SyncState(BuildStudioState(GetMonitorDpi(Cursor.Position)));
            studio.Activate();
            studio.BringToFront();
            return;
        }
        Point pt = Cursor.Position;
        float monDpi = GetMonitorDpi(pt);
        Rectangle work = Screen.FromPoint(pt).WorkingArea;
        studio.OpenNear(pt, work, BuildStudioState(monDpi));
        studioVisibleFlag = true;
        UpdateStudioBounds(studio.Bounds);
    }

    void ToggleStudio()
    {
        if (test || IsDisposed) return;
        trayCatMenu.CloseMenu();
        if (studio.Visible)
        {
            studio.HidePanel();
            studioVisibleFlag = false;
            return;
        }
        OpenOrFocusStudio();
    }

    void SaveOptions()
    {
        if (test) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            int[] nums =
            {
                coat, selected, effects.Volume, yarn ? 1 : 0, lang,
                hideFromCapture ? 1 : 0, cursorToy, laserTrail ? 1 : 0, toyReaction ? 1 : 0,
                hidePet ? 1 : 0, hideWhileTyping ? 1 : 0, hideOnFullscreen ? 1 : 0,
                shrinkOnMenu ? 1 : 0, showBones ? 1 : 0, opacityIdx, allowSleep ? 1 : 0, reactSystem ? 1 : 0,
                idleToyMode, powerOverride, studioTheme,
                captureWithPet ? 1 : 0, squadCount, musicDance ? 1 : 0, contextAware ? 1 : 0,
                eyeRest20 ? 1 : 0, hydrationRem ? 1 : 0, wearGlassesManual ? 1 : 0
            };
            string[] parts = new string[nums.Length];
            for (int i = 0; i < nums.Length; i++)
                parts[i] = nums[i].ToString(CultureInfo.InvariantCulture);
            string line1 = String.Join(",", parts);
            string line2 = (customCursorPath ?? "").Replace("\r", "").Replace("\n", "").Trim();
            string line3 = (savedWebhookUrl ?? "").Replace("\r", "").Replace("\n", "").Trim();
            string body = String.IsNullOrEmpty(line2) && String.IsNullOrEmpty(line3)
                ? line1
                : line1 + Environment.NewLine + line2 + (String.IsNullOrEmpty(line3) ? "" : (Environment.NewLine + line3));
            string tmp = config + ".tmp";
            File.WriteAllText(tmp, body);
            try
            {
                if (File.Exists(config))
                {
                    try { File.Replace(tmp, config, null, true); }
                    catch (Exception) { File.Copy(tmp, config, true); }
                }
                else
                {
                    File.Move(tmp, config);
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    static bool TryReadInt(string[] parts, int idx, out int val)
    {
        val = 0;
        if (parts == null || idx < 0 || idx >= parts.Length) return false;
        return Int32.TryParse(parts[idx].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out val);
    }

    void LoadOptions()
    {
        int volume = 35;
        lang = Locale.Detect();
        firstRun = !test && !File.Exists(config);
        if (!test && File.Exists(config))
        {
            try
            {
                string[] lines = File.ReadAllLines(config);
                if (lines.Length > 0)
                {
                    string[] parts = lines[0].Split(',');
                    int v;
                    if (TryReadInt(parts, 0, out v) && v >= 0 && v < Characters.Count) coat = v;
                    if (TryReadInt(parts, 1, out v) && v >= 0 && v < sizeScales.Length) selected = v;
                    if (TryReadInt(parts, 2, out v) && Array.IndexOf(levels, v) >= 0) volume = v;
                    if (TryReadInt(parts, 3, out v)) yarn = v != 0;
                    if (TryReadInt(parts, 4, out v) && v >= 0 && v < Locale.Count) lang = v;
                    if (TryReadInt(parts, 5, out v)) hideFromCapture = v != 0;
                    if (TryReadInt(parts, 6, out v) && v >= 0 && v < CursorToys.Count) cursorToy = v;
                    if (TryReadInt(parts, 7, out v)) laserTrail = v != 0;
                    if (TryReadInt(parts, 8, out v)) toyReaction = v != 0;
                    if (TryReadInt(parts, 9, out v)) hidePet = v != 0;
                    if (TryReadInt(parts, 10, out v)) hideWhileTyping = v != 0;
                    if (TryReadInt(parts, 11, out v)) hideOnFullscreen = v != 0;
                    if (TryReadInt(parts, 12, out v)) shrinkOnMenu = v != 0;
                    if (TryReadInt(parts, 13, out v)) showBones = v != 0;
                    if (TryReadInt(parts, 14, out v) && v >= 0 && v < opacityLevels.Length) opacityIdx = v;
                    if (TryReadInt(parts, 15, out v)) allowSleep = v != 0;
                    if (TryReadInt(parts, 16, out v)) reactSystem = v != 0;
                    if (TryReadInt(parts, 17, out v) && v >= 0 && v < IdleToys.Count) idleToyMode = v;
                    if (TryReadInt(parts, 18, out v) && v >= 0 && v < 8) powerOverride = v;
                    if (TryReadInt(parts, 19, out v) && v >= 0 && v < 3) studioTheme = v;
                    if (TryReadInt(parts, 20, out v)) captureWithPet = v != 0;
                    if (TryReadInt(parts, 21, out v) && v >= 1 && v <= 3) squadCount = v;
                    if (TryReadInt(parts, 22, out v)) musicDance = v != 0;
                    if (TryReadInt(parts, 23, out v)) contextAware = v != 0;
                    if (TryReadInt(parts, 24, out v)) eyeRest20 = v != 0;
                    if (TryReadInt(parts, 25, out v)) hydrationRem = v != 0;
                    if (TryReadInt(parts, 26, out v)) wearGlassesManual = v != 0;

                    if (lines.Length >= 2)
                    {
                        string p = lines[1].Trim();
                        if (File.Exists(p)) customCursorPath = p;
                        else if (cursorToy == CursorToys.Custom) cursorToy = CursorToys.Signature;
                    }
                    else if (cursorToy == CursorToys.Custom) cursorToy = CursorToys.Signature;
                    if (lines.Length >= 3) savedWebhookUrl = lines[2].Trim();
                }
            }
            catch (Exception) { }
        }
        pomodoro.EyeRest20Enabled = eyeRest20;
        pomodoro.HydrationEnabled = hydrationRem;
        effects.SetVolume(volume);
        SyncStudio();
        if (!test) RefreshLiveTrayIconNow();
    }

    DesktopCat(EventWaitHandle showEvt, bool testing, bool startBackground)
    {
        test = testing;
        showSignal = showEvt;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-30000, -30000, 1, 1);
        Opacity = 0;
        AutoScaleMode = AutoScaleMode.None;
        Text = "MyCursorPet 3D";
        try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
        if (appIcon != null)
        {
            Icon = appIcon;
            studio.Icon = appIcon;
            tray.Icon = appIcon;
        }

        // Tray Click Behavior (User requirement):
        // - Single click (left or right) -> Cat-Eared Popover Menu (with Quit button inside)
        // - Double left-click -> Open/Focus StudioWindow (NEVER quit, NEVER pop menu on trailing MouseUp!)
        trayClickTimer.Interval = Math.Max(220, Math.Min(340, SystemInformation.DoubleClickTime));
        trayClickTimer.Tick += delegate { trayClickTimer.Stop(); trayRouter.OnDebounceTick(); };
        trayRouter.OpenMenu = OpenTrayCatMenuAt;
        trayRouter.OpenStudio = OpenOrFocusStudio;

        trayIconDebounce.Interval = 250;
        trayIconDebounce.Tick += delegate { trayIconDebounce.Stop(); RefreshLiveTrayIconNow(); };

        // Capture MouseDown (<50ms after OnDeactivate) so holding click >=240ms to close TrayCatMenu NEVER reopens it!
        tray.MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right)
            {
                if (trayCatMenu.Visible || trayCatMenu.RecentlyClosed)
                {
                    suppressNextTrayClick = true;
                    trayClickTimer.Stop();
                    if (trayCatMenu.Visible) trayCatMenu.CloseMenu();
                }
                else
                {
                    suppressNextTrayClick = false;
                }
            }
        };
        // Use MouseClick (automatically suppressed by WinForms on double-click) + router suppression window!
        tray.MouseClick += delegate(object s, MouseEventArgs e)
        {
            bool skip = suppressNextTrayClick || trayCatMenu.Visible || trayCatMenu.RecentlyClosed;
            suppressNextTrayClick = false;
            if (e.Button == MouseButtons.Right)
            {
                trayClickTimer.Stop();
                if (trayCatMenu.Visible) trayCatMenu.CloseMenu();
                trayRouter.OnRightClick(Cursor.Position, skip);
            }
            else if (e.Button == MouseButtons.Left)
            {
                if (trayCatMenu.Visible) trayCatMenu.CloseMenu();
                trayRouter.OnLeftClick(Cursor.Position, skip, DateTime.UtcNow);
                if (trayRouter.HasPendingMenu) { trayClickTimer.Stop(); trayClickTimer.Start(); }
            }
        };
        tray.MouseDoubleClick += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                suppressNextTrayClick = false;
                trayClickTimer.Stop();
                trayRouter.OnDoubleClick(DateTime.UtcNow, SystemInformation.DoubleClickTime);
            }
        };

        // Cat-Eared Tray Menu events
        trayCatMenu.VisibleChanged += delegate { trayMenuVisibleFlag = trayCatMenu.Visible; };
        trayCatMenu.TogglePauseRequested += delegate { TogglePause(); };
        trayCatMenu.CoatPicked += id => { SelectCoat(id); };
        trayCatMenu.ThrowYarnRequested += delegate { EnqueueToggleYarn(); };
        trayCatMenu.ToggleHidePetRequested += delegate { SetHidePetMode(!hidePet); };
        trayCatMenu.SizePicked += id => { selected = id; SaveOptions(); SyncStudio(); };
        trayCatMenu.ToggleSoundRequested += delegate
        {
            bool turningOn = effects.Volume <= 0;
            effects.SetVolume(turningOn ? 35 : 0);
            SaveOptions();
            SyncStudio();
            if (turningOn && !paused && !hidePet) EnqueueDemo("meow");
        };
        trayCatMenu.SnipRequested += delegate { LaunchSmartSnip(false); };
        trayCatMenu.PinClipboardRequested += delegate { PinManager.PinFromClipboard(lang); };
        trayCatMenu.OcrRequested += delegate { LaunchQuickOcr(); };
        trayCatMenu.StickyNoteRequested += delegate { StickyNoteManager.CreateNewNote(null, lang); };
        trayCatMenu.OpenStudioRequested += delegate { OpenOrFocusStudio(); };
        trayCatMenu.QuitRequested += delegate { Close(); };

        studio.VisibleChanged += delegate { studioVisibleFlag = studio.Visible; UpdateStudioBounds(studio.Bounds); };
        studio.Move += delegate { UpdateStudioBounds(studio.Bounds); };
        studio.Resize += delegate { UpdateStudioBounds(studio.Bounds); };

        effects = new Effects(test);
        studio.CoatPicked += id => { SelectCoat(id); };
        studio.CursorPicked += id => { SelectCursor(id); };
        studio.CustomCursorRequested += delegate { PickCustomCursor(); };
        studio.LaserTrailToggled += delegate { laserTrail = !laserTrail; SaveOptions(); SyncStudio(); };
        studio.ToyReactionToggled += delegate { toyReaction = !toyReaction; SaveOptions(); SyncStudio(); };
        studio.HidePetToggled += delegate { SetHidePetMode(!hidePet); };
        studio.ThrowYarnRequested += delegate { EnqueueToggleYarn(); };
        studio.ShowBonesToggled += delegate { showBones = !showBones; SaveOptions(); SyncStudio(); };
        studio.ActionPicked += act => { if (!paused && !hidePet) EnqueueDemo(act); };
        studio.SizePicked += id => { selected = id; SaveOptions(); SyncStudio(); };
        studio.PowerOverridePicked += id => { powerOverride = id; SaveOptions(); SyncStudio(); };
        studio.IdleToyPicked += id => { idleToyMode = id; SaveOptions(); SyncStudio(); };
        studio.ThemePicked += id => { studioTheme = id; SaveOptions(); SyncStudio(); };
        studio.VolumePicked += idx =>
        {
            effects.SetVolume(levels[idx]);
            SaveOptions();
            SyncStudio();
            if (!paused && !hidePet && idx != 0) EnqueueDemo("meow");
        };
        studio.OpacityPicked += idx => { opacityIdx = idx; SaveOptions(); SyncStudio(); };
        studio.YarnToggled += delegate { yarn = !yarn; SaveOptions(); SyncStudio(); };
        studio.CaptureHideToggled += delegate { hideFromCapture = !hideFromCapture; SaveOptions(); SyncStudio(); };
        studio.HideTypingToggled += delegate { hideWhileTyping = !hideWhileTyping; SaveOptions(); SyncStudio(); };
        studio.HideFullscreenToggled += delegate { hideOnFullscreen = !hideOnFullscreen; SaveOptions(); SyncStudio(); };
        studio.ShrinkMenuToggled += delegate { shrinkOnMenu = !shrinkOnMenu; SaveOptions(); SyncStudio(); };
        studio.AllowSleepToggled += delegate { allowSleep = !allowSleep; SaveOptions(); SyncStudio(); };
        studio.ReactSystemToggled += delegate { reactSystem = !reactSystem; SaveOptions(); SyncStudio(); };
        studio.StartLoginToggled += delegate { DesktopSense.SetStartAtLogin(!DesktopSense.GetStartAtLogin()); SyncStudio(); };
        studio.LangPicked += id => { lang = id; SaveOptions(); SyncStudio(); };
        studio.PauseToggled += delegate { TogglePause(); };
        studio.QuitRequested += delegate { Close(); };

        // Wire Stage 1-3 Suite Events from Studio Tab 5 ("Công cụ")
        studio.SnipRequested += delegate { studio.HidePanel(); LaunchSmartSnip(false); };
        studio.PinClipboardRequested += delegate { PinManager.PinFromClipboard(lang); };
        studio.CaptureHistoryRequested += delegate { LaunchCaptureHistory(); };
        studio.GifRecordRequested += delegate { studio.HidePanel(); LaunchSmartSnip(true); };
        studio.CaptureWithPetToggled += delegate { captureWithPet = !captureWithPet; SaveOptions(); SyncStudio(); };
        studio.DropShelfRequested += delegate { ToggleDropShelf(); };
        studio.OcrRequested += delegate { studio.HidePanel(); LaunchQuickOcr(); };
        studio.ColorPickerRequested += delegate { studio.HidePanel(); LaunchColorPicker(); };
        studio.PixelRulerRequested += delegate { studio.HidePanel(); LaunchPixelRuler(); };
        studio.ClipboardHistoryRequested += delegate { LaunchClipboardPopup(); };
        studio.LiveDrawRequested += delegate { studio.HidePanel(); LaunchLiveScreenDraw(); };
        studio.SpotlightToggled += delegate { ToggleSpotlight(); };
        studio.MagnifierToggled += delegate { ToggleMagnifier(); };
        studio.PresHudToggled += delegate { TogglePresHud(); };
        studio.StickyNoteRequested += delegate { StickyNoteManager.CreateNewNote(null, lang); };
        studio.PomodoroToggled += delegate { pomodoro.ToggleFocus(); SyncStudio(); };
        studio.SquadCountPicked += cnt => { squadCount = Math.Max(1, Math.Min(3, cnt)); SaveOptions(); SyncStudio(); };
        studio.MusicDanceToggled += delegate { musicDance = !musicDance; SaveOptions(); SyncStudio(); };
        studio.EyeRestToggled += delegate { eyeRest20 = !eyeRest20; pomodoro.EyeRest20Enabled = eyeRest20; SaveOptions(); SyncStudio(); };
        studio.HydrationToggled += delegate { hydrationRem = !hydrationRem; pomodoro.HydrationEnabled = hydrationRem; SaveOptions(); SyncStudio(); };
        studio.ContextAwareToggled += delegate
        {
            contextAware = !contextAware;
            if (!contextAware)
            {
                wearGlassesManual = false;
                DesktopSense.ResetCpuBaseline();
            }
            SaveOptions();
            SyncStudio();
        };
        studio.ExportPackRequested += delegate { ExportCurrentPetPack(); };
        studio.ImportPackRequested += delegate { ImportPetPackDialog(); };
        studio.PetPackDropped += path => { ApplyPetPackFromFile(path); };

        PinManager.OnReAnnotateRequested = bmp => { LaunchReAnnotate(bmp); };
        PinManager.OnQrShareRequested = (bmp, fname) => { LaunchQrShare(bmp, fname); };
        StickyNoteManager.OnTaskCheckedFireworks = delegate
        {
            fireworksRequested = true;
            if (!paused && !hidePet) EnqueueDemo("pounce");
        };
        pomodoro.OnPetReminder = delegate(string act, string msg)
        {
            ShowCompanionBubble(msg, 5.5);
            if (!paused && !hidePet) EnqueueDemo(act);
            SyncStudio();
        };

        if (!test)
        {
            clipMonitor = new ClipboardHistoryMonitor();
            spotlight = new SpotlightOverlay();
            magnifier = new LiveMagnifierOverlay();
            presHud = new PresentationHudOverlay();
            companionTimer.Interval = 1000;
            companionTimer.Tick += delegate
            {
                pomodoro.Tick(1.0, lang);
                if (studio.Visible && pomodoro.Phase != PomodoroPhase.Off) SyncStudio();
            };
            companionTimer.Start();
        }

        LoadOptions();
        tray.Visible = !test;

        Shown += delegate
        {
            Hide();
            if (!test)
            {
                const uint MOD_ALT = 0x0001, MOD_CTRL = 0x0002, MOD_SHIFT = 0x0004, MOD_NOREPEAT = 0x4000;
                hkStudio = RegisterHotKey(Handle, 1, MOD_ALT | MOD_NOREPEAT, 0x50); // Alt + P
                hkToggle = RegisterHotKey(Handle, 2, MOD_ALT | MOD_CTRL | MOD_SHIFT | MOD_NOREPEAT, 0x43); // Ctrl + Alt + Shift + C
                // Tool global hotkeys use Alt+Shift+<Key> + MOD_NOREPEAT (zero conflict with Chrome Alt+D, VS Code Alt+C/R, Win32 menus, or AltGr!)
                int[] hkVks = { 0x53, 0x54, 0x4F, 0x43, 0x52, 0x56, 0x44, 0x4C, 0x4D, 0x4E, 0x5A }; // S,T,O,C,R,V,D,L,M,N,Z
                for (int hi = 0; hi < hkVks.Length; hi++)
                    extraHotkeys[3 + hi] = RegisterHotKey(Handle, 3 + hi, MOD_ALT | MOD_SHIFT | MOD_NOREPEAT, (uint)hkVks[hi]);
                StickyNoteManager.RestoreSavedNotes(lang);
                if (!sysEventsHooked)
                {
                    try
                    {
                        SystemEvents.SessionSwitch += OnSessionSwitch;
                        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
                        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
                        sysEventsHooked = true;
                    }
                    catch (Exception) { }
                }
                ApplyCursorToy();
                if (showSignal != null)
                    showWait = ThreadPool.RegisterWaitForSingleObject(showSignal, delegate { SafeBeginInvoke(new Action(OpenOrFocusStudio)); }, null, -1, false);
                if (firstRun && !startBackground)
                {
                    SaveOptions();
                    OpenOrFocusStudio();
                }
            }
            StartRenderThread();
        };

        FormClosing += delegate
        {
            UnregisterAllHotkeysSafe();
            companionTimer.Stop();
            trayClickTimer.Stop();
            trayIconDebounce.Stop();
            if (showWait != null) { showWait.Unregister(null); showWait = null; }
            if (sysEventsHooked)
            {
                sysEventsHooked = false;
                try
                {
                    SystemEvents.SessionSwitch -= OnSessionSwitch;
                    SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                    SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
                }
                catch (Exception) { }
            }
            CloseTrackedToolWindows();
            PinManager.OnReAnnotateRequested = null;
            PinManager.OnQrShareRequested = null;
            StickyNoteManager.OnTaskCheckedFireworks = null;
        };

        FormClosed += delegate
        {
            StopRenderThread();
            CursorToys.Restore();
        };
    }

    void UnregisterAllHotkeysSafe()
    {
        if (hotkeysUnregistered || !IsHandleCreated) return;
        hotkeysUnregistered = true;
        if (hkStudio) { UnregisterHotKey(Handle, 1); hkStudio = false; }
        if (hkToggle) { UnregisterHotKey(Handle, 2); hkToggle = false; }
        for (int hi = 3; hi < extraHotkeys.Length; hi++)
            if (extraHotkeys[hi]) { UnregisterHotKey(Handle, hi); extraHotkeys[hi] = false; }
    }

    void TrackToolWindow(Form f)
    {
        if (f == null) return;
        activeToolWindows.Add(f);
        f.FormClosed += delegate { activeToolWindows.Remove(f); };
    }

    void CloseTrackedToolWindows()
    {
        if (activeCaptureOverlay != null && !activeCaptureOverlay.IsDisposed)
        {
            try { activeCaptureOverlay.Close(); } catch (Exception) { }
            activeCaptureOverlay = null;
        }
        Form[] copy = activeToolWindows.ToArray();
        activeToolWindows.Clear();
        for (int i = 0; i < copy.Length; i++)
            try { if (!copy[i].IsDisposed) copy[i].Close(); } catch (Exception) { }
    }

    bool TryActivateExistingOverlay()
    {
        if (activeCaptureOverlay != null && !activeCaptureOverlay.IsDisposed)
        {
            try { activeCaptureOverlay.Activate(); } catch (Exception) { }
            return true;
        }
        activeCaptureOverlay = null;
        return false;
    }

    void TrackCaptureOverlay(Form f)
    {
        activeCaptureOverlay = f;
        f.FormClosed += delegate { if (activeCaptureOverlay == f) activeCaptureOverlay = null; };
    }

    string queuedDemo = "";
    int queuedPreviewPaw;
    double queuedPreviewAt;
    volatile bool toggleYarnRequested;

    void ShowCompanionBubble(string text, double durationSec)
    {
        activeCompanionBubble = text ?? "";
        Interlocked.Exchange(ref companionBubbleUntilTicks, DateTime.UtcNow.AddSeconds(durationSec).Ticks);
    }

    Bitmap CaptureScreenForTool(out Rectangle vBounds, out List<SnapWindowEntry> winHierarchy)
    {
        // Flush any just-hidden Studio/Tray windows cleanly before BitBlt
        try { Application.DoEvents(); DesktopSense.DwmFlush(); } catch (Exception) { }

        bool canWaitRender = renderThread != null && renderThread.IsAlive && !paused && !hidePet;
        bool hid = false;
        bool exposed = false;

        if (!captureWithPet)
        {
            captureSyncAck.Reset();
            Interlocked.Increment(ref captureHideRefCount);
            hid = true;
            if (canWaitRender)
            {
                captureSyncAck.Wait(140);
                try { DesktopSense.DwmFlush(); } catch (Exception) { }
            }
        }
        else if (hideFromCapture)
        {
            // Temporarily clear WDA_EXCLUDEFROMCAPTURE so "Include pet in snips" genuinely captures the 3D pet!
            captureSyncAck.Reset();
            tempExposeForCapture = true;
            exposed = true;
            if (canWaitRender)
            {
                captureSyncAck.Wait(140);
                try { DesktopSense.DwmFlush(); } catch (Exception) { }
            }
        }

        try
        {
            winHierarchy = WindowSnapper.CaptureWindowHierarchy(Handle);
            return SnipOverlayForm.CaptureVirtualScreen(out vBounds);
        }
        finally
        {
            if (hid) Interlocked.Decrement(ref captureHideRefCount);
            if (exposed) tempExposeForCapture = false;
        }
    }

    void LaunchSmartSnip(bool startGifAfterSelect)
    {
        if (test || IsDisposed || TryActivateExistingOverlay()) return;
        Bitmap frozen = null;
        try
        {
            Rectangle vb;
            List<SnapWindowEntry> wins;
            frozen = CaptureScreenForTool(out vb, out wins);
            var form = new SnipOverlayForm(frozen, vb, wins, lang, coat, false);
            frozen = null; // ownership transferred to form
            form.OnOcrRequested = bmp => { RunOcrAsync(bmp); };
            form.OnQrShareRequested = (bmp, fname) => { LaunchQrShare(bmp, fname); };
            form.OnGifRecordRequested = rect => { LaunchGifRecorder(rect); };
            form.OnScrollCaptureRequested = rect => { LaunchScrollingCapture(rect); };
            form.OnShutterSound = delegate { effects.Play("tap"); };
            TrackCaptureOverlay(form);
            form.Show();
            form.Activate();
            if (startGifAfterSelect)
                ShowCompanionBubble(lang == 0 ? "Chọn vùng rồi bấm GIF!" : "Select area then click GIF!", 3.0);
        }
        catch (Exception)
        {
            if (frozen != null) frozen.Dispose();
        }
    }

    void LaunchReAnnotate(Bitmap existing)
    {
        if (existing == null || test || IsDisposed) { if (existing != null) existing.Dispose(); return; }
        try
        {
            var form = new SnipOverlayForm(existing, new Rectangle(0, 0, existing.Width, existing.Height), null, lang, coat, true);
            existing = null;
            form.OnOcrRequested = bmp => { RunOcrAsync(bmp); };
            form.OnQrShareRequested = (bmp, fname) => { LaunchQrShare(bmp, fname); };
            form.OnShutterSound = delegate { effects.Play("tap"); };
            TrackToolWindow(form);
            form.Show();
            form.Activate();
        }
        catch (Exception)
        {
            if (existing != null) existing.Dispose();
        }
    }

    void LaunchQuickOcr()
    {
        if (test || IsDisposed || TryActivateExistingOverlay()) return;
        Bitmap frozen = null;
        try
        {
            Rectangle vb;
            List<SnapWindowEntry> wins;
            frozen = CaptureScreenForTool(out vb, out wins);
            var form = new SnipOverlayForm(frozen, vb, wins, lang, coat, false);
            frozen = null;
            form.OnOcrRequested = bmp => { RunOcrAsync(bmp); };
            form.OnQrShareRequested = (bmp, fname) => { LaunchQrShare(bmp, fname); };
            form.OnGifRecordRequested = rect => { LaunchGifRecorder(rect); };
            form.OnScrollCaptureRequested = rect => { LaunchScrollingCapture(rect); };
            form.OnShutterSound = delegate { effects.Play("tap"); };
            TrackCaptureOverlay(form);
            form.Show();
            form.Activate();
            ShowCompanionBubble(lang == 0 ? "Khoanh chữ rồi bấm OCR!" : "Select text then click OCR!", 3.0);
        }
        catch (Exception)
        {
            if (frozen != null) frozen.Dispose();
        }
    }

    void RunOcrAsync(Bitmap bmp)
    {
        if (bmp == null) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string err, txt;
            try { txt = OfflineOcrEngine.RecognizeBitmap(bmp, out err); }
            finally { bmp.Dispose(); }
            SafeBeginInvoke(new Action(delegate
            {
                if (!string.IsNullOrEmpty(txt))
                {
                    DailyStats.RecordOcr();
                    try { Clipboard.SetText(txt); } catch (Exception) { }
                }
                var dlg = new OcrResultDialog(txt, err, lang, noteTxt => { StickyNoteManager.CreateNewNote(noteTxt, lang); });
                TrackToolWindow(dlg);
                dlg.Show();
                dlg.Activate();
            }));
        });
    }

    void LaunchQrShare(Bitmap bmp, string fileName)
    {
        if (bmp == null) return;
        byte[] bytes;
        try
        {
            using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); bytes = ms.ToArray(); }
        }
        finally { bmp.Dispose(); }
        var dlg = new QrShareDialog(bytes, "image/png", fileName, lang, savedWebhookUrl, url => { savedWebhookUrl = url; SaveOptions(); });
        TrackToolWindow(dlg);
        dlg.Show();
        dlg.Activate();
    }

    void LaunchGifRecorder(Rectangle region)
    {
        if (region.Width < 16 || region.Height < 16) return;
        var rec = new GifRecorderForm(region, lang, savedPath =>
        {
            ShowCompanionBubble(lang == 0 ? "Đã lưu GIF!" : "GIF saved!", 3.5);
            try { Clipboard.SetText(savedPath); } catch (Exception) { }
        });
        TrackToolWindow(rec);
        rec.Show();
        rec.Activate();
    }

    void LaunchScrollingCapture(Rectangle region)
    {
        if (Interlocked.CompareExchange(ref scrollCaptureBusy, 1, 0) != 0) return;
        bool hidForScroll = !captureWithPet;
        if (hidForScroll) Interlocked.Increment(ref captureHideRefCount);
        ThreadPool.QueueUserWorkItem(delegate
        {
            Bitmap stitched = null;
            try
            {
                if (hidForScroll) Thread.Sleep(45);
                stitched = ScrollingCaptureEngine.CaptureScrollingRegion(region);
            }
            catch (Exception) { }
            finally
            {
                if (hidForScroll) Interlocked.Decrement(ref captureHideRefCount);
                Interlocked.Exchange(ref scrollCaptureBusy, 0);
            }
            if (stitched != null)
            {
                Bitmap handed = stitched;
                if (!SafeBeginInvoke(new Action(delegate { LaunchReAnnotate(handed); })))
                    handed.Dispose();
            }
        });
    }

    void LaunchCaptureHistory()
    {
        var h = new CaptureHistoryForm(lang, bmp => { LaunchReAnnotate(bmp); }, (bmp, fn) => { LaunchQrShare(bmp, fn); });
        TrackToolWindow(h);
        h.Show();
        h.Activate();
    }

    void LaunchColorPicker()
    {
        if (test || IsDisposed || TryActivateExistingOverlay()) return;
        Bitmap frozen = null;
        try
        {
            Rectangle vb; List<SnapWindowEntry> _;
            frozen = CaptureScreenForTool(out vb, out _);
            var cp = new ColorPickerOverlay(frozen, vb, lang);
            frozen = null;
            TrackCaptureOverlay(cp);
            cp.Show();
        }
        catch (Exception)
        {
            if (frozen != null) frozen.Dispose();
        }
    }

    void LaunchPixelRuler()
    {
        if (test || IsDisposed || TryActivateExistingOverlay()) return;
        Bitmap frozen = null;
        try
        {
            Rectangle vb; List<SnapWindowEntry> _;
            frozen = CaptureScreenForTool(out vb, out _);
            var pr = new PixelRulerOverlay(frozen, vb, lang);
            frozen = null;
            TrackCaptureOverlay(pr);
            pr.Show();
        }
        catch (Exception)
        {
            if (frozen != null) frozen.Dispose();
        }
    }

    void LaunchClipboardPopup()
    {
        if (clipMonitor == null || test || IsDisposed) return;
        var pop = new ClipboardPopupForm(clipMonitor, lang, Cursor.Position);
        TrackToolWindow(pop);
        pop.Show();
        pop.Activate();
    }

    void ToggleDropShelf()
    {
        if (test || IsDisposed) return;
        if (dropShelf == null || dropShelf.IsDisposed) dropShelf = new PetDropShelfForm(lang, coat);
        else dropShelf.UpdateCoat(coat);
        if (dropShelf.Visible) dropShelf.Hide();
        else { dropShelf.PositionOnActiveMonitor(); dropShelf.Show(); dropShelf.Activate(); }
    }

    void LaunchLiveScreenDraw()
    {
        if (test || IsDisposed || TryActivateExistingOverlay()) return;
        try
        {
            var d = new LiveScreenDrawOverlay(lang);
            TrackCaptureOverlay(d);
            d.Show();
        }
        catch (Exception) { }
    }

    void ToggleSpotlight() { if (spotlight != null) { spotlight.Toggle(); SyncStudio(); } }
    void ToggleMagnifier() { if (magnifier != null) { magnifier.Toggle(); SyncStudio(); } }
    void TogglePresHud() { if (presHud != null) { presHud.Toggle(); SyncStudio(); } }

    void ExportCurrentPetPack()
    {
        bool wasTop = !studio.IsDisposed && studio.TopMost;
        try
        {
            if (!studio.IsDisposed) studio.TopMost = false;
            using (var sfd = new SaveFileDialog
            {
                Title = lang == 0 ? "Xuất gói .petpack" : "Export .petpack",
                Filter = "MyCursorPet Pack|*.petpack",
                FileName = Characters.Get(coat).Key + ".petpack"
            })
            {
                IWin32Window owner = (!studio.IsDisposed && studio.Visible) ? (IWin32Window)studio : null;
                if (sfd.ShowDialog(owner) == DialogResult.OK)
                {
                    var m = new PetPackManifest
                    {
                        Name = Path.GetFileNameWithoutExtension(sfd.FileName),
                        Coat = coat, Size = selected, PowerOverride = powerOverride,
                        IdleToyMode = idleToyMode, Theme = studioTheme, CursorToy = cursorToy,
                        WearGlasses = wearGlassesManual
                    };
                    try
                    {
                        PetPackManager.ExportPack(sfd.FileName, m, customCursorPath);
                        ShowCompanionBubble(lang == 0 ? "Đã xuất .petpack!" : "Exported .petpack!", 3.0);
                    }
                    catch (Exception ex) { MessageBox.Show(owner, ex.Message, "MyCursorPet"); }
                }
            }
        }
        finally
        {
            if (!studio.IsDisposed) studio.TopMost = wasTop;
        }
    }

    void ImportPetPackDialog()
    {
        bool wasTop = !studio.IsDisposed && studio.TopMost;
        try
        {
            if (!studio.IsDisposed) studio.TopMost = false;
            using (var ofd = new OpenFileDialog
            {
                Title = lang == 0 ? "Nhập gói .petpack" : "Import .petpack",
                Filter = "MyCursorPet Pack|*.petpack|All Files|*.*"
            })
            {
                IWin32Window owner = (!studio.IsDisposed && studio.Visible) ? (IWin32Window)studio : null;
                if (ofd.ShowDialog(owner) == DialogResult.OK) ApplyPetPackFromFile(ofd.FileName);
            }
        }
        finally
        {
            if (!studio.IsDisposed) studio.TopMost = wasTop;
        }
    }

    void ApplyPetPackFromFile(string zipPath)
    {
        PetPackManifest m; string curPath, err;
        if (!PetPackManager.ImportPack(zipPath, lang, out m, out curPath, out err))
        {
            IWin32Window owner = (!studio.IsDisposed && studio.Visible) ? (IWin32Window)studio : null;
            MessageBox.Show(owner, err, "MyCursorPet .petpack", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        coat = m.Coat; selected = m.Size; powerOverride = m.PowerOverride;
        idleToyMode = m.IdleToyMode; studioTheme = m.Theme;
        if (m.CursorToy == CursorToys.Custom && string.IsNullOrEmpty(curPath))
            cursorToy = CursorToys.Signature;
        else
            cursorToy = m.CursorToy;
        wearGlassesManual = m.WearGlasses;
        if (!string.IsNullOrEmpty(curPath)) customCursorPath = curPath;
        SaveOptions();
        ApplyCursorAndSync();
        RefreshLiveTrayIconNow();
        ShowCompanionBubble(lang == 0 ? "Đã cài gói " + m.Name + "!" : "Loaded " + m.Name + "!", 3.5);
    }

    void EnqueueDemo(string act)
    {
        renderQueue.Enqueue(delegate
        {
            if (act == "swats3") { queuedPreviewPaw = 1; queuedPreviewAt = 0; }
            else queuedDemo = act;
        });
    }

    void EnqueueToggleYarn()
    {
        toggleYarnRequested = true;
    }

    void StartRenderThread()
    {
        stopRender = false;
        renderThreadJoined = true;
        renderThread = new Thread(RenderLoop) { IsBackground = true, Name = "MyCursorPet.3DVSync" };
        renderThread.SetApartmentState(ApartmentState.STA);
        renderThread.Start();
    }

    bool StopRenderThread()
    {
        stopRender = true;
        if (renderThread != null)
        {
            if (renderThread.IsAlive && Thread.CurrentThread != renderThread)
                renderThreadJoined = renderThread.Join(2500);
            if (renderThreadJoined) renderThread = null;
        }
        return renderThreadJoined;
    }

    static bool Down(int button) { return GetAsyncKeyState(button) < 0; }

    static unsafe void ClearDibRect(IntPtr bits, int side, Rectangle dirty)
    {
        if (bits == IntPtr.Zero || side <= 0 || dirty.IsEmpty) return;
        int x0 = Math.Max(0, dirty.Left), y0 = Math.Max(0, dirty.Top);
        int x1 = Math.Min(side - 1, dirty.Right - 1), y1 = Math.Min(side - 1, dirty.Bottom - 1);
        if (x0 > x1 || y0 > y1) return;

        int span = x1 - x0 + 1;
        int* basePtr = (int*)bits;
        if (span == side)
        {
            int total = side * (y1 - y0 + 1);
            long* p = (long*)(basePtr + y0 * side);
            int quads = total >> 1;
            while (quads >= 8)
            {
                p[0] = 0; p[1] = 0; p[2] = 0; p[3] = 0;
                p[4] = 0; p[5] = 0; p[6] = 0; p[7] = 0;
                p += 8; quads -= 8;
            }
            while (quads-- > 0) *p++ = 0;
            if ((total & 1) != 0) *(int*)p = 0;
            return;
        }
        for (int y = y0; y <= y1; y++)
        {
            int* row = basePtr + y * side + x0;
            int n = span;
            while (n >= 4) { row[0] = 0; row[1] = 0; row[2] = 0; row[3] = 0; row += 4; n -= 4; }
            while (n-- > 0) *row++ = 0;
        }
    }

    void RenderLoop()
    {
        if (!test) DesktopSense.timeBeginPeriod(1);
        IntPtr dc = IntPtr.Zero, dib = IntPtr.Zero, dibPixels = IntPtr.Zero, prevObj = IntPtr.Zero;
        Bitmap bitmap = null;
        Graphics bmpGraphics = null;
        int side = 0;
        Rectangle prevDirty = Rectangle.Empty;
        IntPtr monitor = IntPtr.Zero;
        float dpi = 1f;
        Rectangle area = SystemInformation.VirtualScreen;
        bool visible = false;
        bool ready = false;
        bool lastCapHide = !hideFromCapture;
        int wheelAcc = 0, rawMouseEvents = 0, rawLeftClicks = 0, rawRightClicks = 0, rawMidClicks = 0;
        byte[] rawBuf = new byte[64];

        Action releaseSurface = delegate
        {
            if (bmpGraphics != null) { bmpGraphics.Dispose(); bmpGraphics = null; }
            if (bitmap != null) { bitmap.Dispose(); bitmap = null; }
            if (dc != IntPtr.Zero) { SelectObject(dc, prevObj); DeleteObject(dib); DeleteDC(dc); dc = IntPtr.Zero; }
            dib = IntPtr.Zero; prevObj = IntPtr.Zero; dibPixels = IntPtr.Zero;
            side = 0;
            prevDirty = Rectangle.Empty;
        };

        try
        {
            using (var win = new OverlayHostWindow())
            using (var laserOverlay = new LaserOverlay())
            using (var powerOverlay = new PowerOverlay())
            using (var stage = new PetStageRenderer())
            using (var yarnBall = new YarnBall())
            using (var squad1 = new SquadMemberOverlay(1))
            using (var squad2 = new SquadMemberOverlay(2))
            {
                win.OnRawInput = delegate(IntPtr lParam)
                {
                    uint offset = (uint)(8 + 2 * IntPtr.Size), len = 64;
                    uint read = GetRawInputData(lParam, 0x10000003, rawBuf, ref len, offset);
                    if (read == UInt32.MaxValue || read < offset + 8 || len > 64 || rawBuf[0] != 0) return;
                    rawMouseEvents++;
                    int pos = (int)offset + 4;
                    ushort flags = BitConverter.ToUInt16(rawBuf, pos);
                    if ((flags & 0x0001) != 0) rawLeftClicks++;
                    if ((flags & 0x0004) != 0) rawRightClicks++;
                    if ((flags & 0x0010) != 0) rawMidClicks++;
                    if ((flags & 0x0400) != 0)
                        wheelAcc -= BitConverter.ToInt16(rawBuf, pos + 2);
                };

                if (!test)
                    RegisterRawInputDevices(new[] { new Device { page = 1, usage = 2, flags = 0x100, target = win.Handle } }, 1, (uint)Marshal.SizeOf(typeof(Device)));

                Stopwatch clock = Stopwatch.StartNew();
                double lastTime = 0, raiseAt = 0, senseAt = 0, audioSenseAt = 0, ctxSenseAt = 0, lastVolKey = -1, lastTypingAt = -100, fireworkUntil = -1;
                int priorButtons = 0, priorVol = 0, frameCount = 0, highCpuStreak = 0;
                Point dragAnchor = Point.Empty, prevStatsPt = Point.Empty;
                bool dragging = false, ideActive = false, lowBattOrHot = false;
                float lastRawPeak = 0f, musicPeakSmooth = 0f;
                float? lastMasterVol = test ? (float?)null : DesktopSense.ReadMasterVolume();
                uint lastInputTick = test ? 0u : DesktopSense.GetLastInputTime();
                HearingLevel hearing = HearingLevel.All;
                bool typingNow = false, menuNow = false, fullscreenNow = false;
                double fadeAlpha = 1.0, menuShrink = 1.0;
                var liveInput = new Input();

                while (!stopRender)
                {
                    NativeMsg msg;
                    while (PeekMessage(out msg, IntPtr.Zero, 0, 0, 1))
                    {
                        TranslateMessage(ref msg);
                        DispatchMessage(ref msg);
                    }
                    Action job;
                    while (renderQueue.TryDequeue(out job)) { try { job(); } catch (Exception) { } }

                    if (toggleYarnRequested)
                    {
                        toggleYarnRequested = false;
                        if (yarnBall.Present) yarnBall.Remove();
                        else if (!paused && !hidePet && !fullscreenNow && hearing != HearingLevel.Elsewhere)
                        {
                            Point yp;
                            if (GetCursorPos(out yp)) yarnBall.Toss(yp, GetMonitorDpi(yp), hideFromCapture, studioTheme);
                        }
                        yarnBallOutFlag = yarnBall.Present;
                        if (!test) SafeBeginInvoke(new Action(SyncStudio));
                    }

                    bool hideForCaptureNow = !test && (Thread.VolatileRead(ref captureHideRefCount) > 0);
                    if (paused || hideForCaptureNow)
                    {
                        if (visible) { ShowWindow(win.Handle, 0); visible = false; }
                        squad1.HideOverlay();
                        squad2.HideOverlay();
                        if (paused && yarnBall.Present)
                        {
                            yarnBall.Remove();
                            yarnBallOutFlag = false;
                            if (!test) SafeBeginInvoke(new Action(SyncStudio));
                        }
                        else if (hideForCaptureNow && yarnBall.Present)
                        {
                            yarnBall.SetTemporarilyHidden(true);
                        }
                        laserOverlay.HideOverlay();
                        powerOverlay.HideOverlay();
                        if (hideForCaptureNow) captureSyncAck.Set();
                        if (paused) ready = false;
                        wheelAcc = 0;
                        rawLeftClicks = rawRightClicks = rawMidClicks = rawMouseEvents = 0;
                        Thread.Sleep(hideForCaptureNow ? 12 : 60);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }

                    // Safe cursor position lookup (BUG-01 fix: fall back to GetCursorPos when hidden while typing!)
                    var cursor = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
                    bool gotInfo = GetCursorInfo(ref cursor);
                    bool curVis = gotInfo && cursor.flags == 1;
                    bool gotPos = curVis;
                    if (!gotPos)
                    {
                        Point fallbackPt;
                        if (GetCursorPos(out fallbackPt))
                        {
                            cursor.pos = fallbackPt;
                            gotPos = true;
                        }
                    }

                    if (!test && hidePet)
                    {
                        if (visible) { ShowWindow(win.Handle, 0); visible = false; }
                        if (yarnBall.Present)
                        {
                            yarnBall.Remove();
                            yarnBallOutFlag = false;
                            SafeBeginInvoke(new Action(SyncStudio));
                        }
                        powerOverlay.HideOverlay();
                        squad1.HideOverlay();
                        squad2.HideOverlay();
                        ready = false;
                        rawLeftClicks = rawRightClicks = rawMidClicks = rawMouseEvents = 0;
                        bool laserOnly = curVis && cursorToy == CursorToys.Laser && laserTrail;
                        if (laserOnly)
                        {
                            float dL = GetMonitorDpi(cursor.pos);
                            laserOverlay.Step(cursor.pos, clock.Elapsed.TotalSeconds, dL, true, hideFromCapture);
                            if (DesktopSense.DwmFlush() != 0) Thread.Sleep(12);
                        }
                        else
                        {
                            laserOverlay.HideOverlay();
                            Thread.Sleep(80);
                        }
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }

                    if (!test && !gotPos)
                    {
                        if (visible) { ShowWindow(win.Handle, 0); visible = false; }
                        laserOverlay.HideOverlay();
                        powerOverlay.HideOverlay();
                        squad1.HideOverlay();
                        squad2.HideOverlay();
                        yarnBall.SetTemporarilyHidden(true);
                        ready = false;
                        rawLeftClicks = rawRightClicks = rawMidClicks = rawMouseEvents = 0;
                        effects.Stop();
                        Thread.Sleep(80);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }

                    double now = clock.Elapsed.TotalSeconds;
                    double dt = Math.Max(.001, Math.Min(now - lastTime, .06));
                    lastTime = now;

                    // Desktop awareness polling every ~180ms (includes Admin/UAC awareness!)
                    int volDelta = 0;
                    if (!test && now >= senseAt)
                    {
                        senseAt = now + 0.18;
                        hearing = DesktopSense.GetHearing();
                        menuNow = shrinkOnMenu && DesktopSense.IsMenuOpen();
                        fullscreenNow = hideOnFullscreen && DesktopSense.IsFullscreenAppActive();
                        float? mv = DesktopSense.ReadMasterVolume();
                        if (mv.HasValue && lastMasterVol.HasValue && Math.Abs(mv.Value - lastMasterVol.Value) > 0.006f)
                            volDelta = mv.Value > lastMasterVol.Value ? 1 : (mv.Value <= 0.001f ? -2 : -1);
                        lastMasterVol = mv;
                    }
                    // Audio peak visualizer (throttled to ~25Hz) & low-overhead 2s context telemetry (IDE / Battery / CPU)
                    if (!test)
                    {
                        if (!musicDance) lastRawPeak = 0f;
                        else if (now >= audioSenseAt)
                        {
                            audioSenseAt = now + 0.04;
                            lastRawPeak = DesktopSense.ReadAudioPeak();
                        }
                        musicPeakSmooth += (lastRawPeak - musicPeakSmooth) * (float)(1.0 - Math.Exp(-12.0 * dt));
                        if (musicPeakSmooth < 0.015f) musicPeakSmooth = 0f;

                        if (now >= ctxSenseAt)
                        {
                            ctxSenseAt = now + 2.0;
                            if (contextAware)
                            {
                                ideActive = DesktopSense.IsForegroundIdeOrTerminal();
                                int bpct; bool onAc;
                                DesktopSense.GetBatteryInfo(out bpct, out onAc);
                                float cpu = DesktopSense.GetCpuLoadPercent();
                                highCpuStreak = cpu >= 85f ? highCpuStreak + 1 : 0;
                                lowBattOrHot = (bpct >= 0 && bpct <= 20 && !onAc) || highCpuStreak >= 3;
                            }
                            else { ideActive = false; lowBattOrHot = false; highCpuStreak = 0; }
                        }
                    }

                    if (!test && hearing == HearingLevel.Elsewhere)
                    {
                        if (visible) { ShowWindow(win.Handle, 0); visible = false; }
                        laserOverlay.HideOverlay();
                        powerOverlay.HideOverlay();
                        squad1.HideOverlay();
                        squad2.HideOverlay();
                        yarnBall.SetTemporarilyHidden(true);
                        effects.Stop();
                        rawLeftClicks = rawRightClicks = rawMidClicks = rawMouseEvents = 0;
                        Thread.Sleep(80);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }

                    bool typedThisFrame = false;
                    if (!test)
                    {
                        bool volKeyHeld = Down(0xAF) || Down(0xAE) || Down(0xAD);
                        uint li = DesktopSense.GetLastInputTime();
                        if (li != lastInputTick)
                        {
                            lastInputTick = li;
                            if (hearing == HearingLevel.All && rawMouseEvents == 0 && hideWhileTyping &&
                                stage.StillTime > 0.30 && !studioVisibleFlag && !trayMenuVisibleFlag && !volKeyHeld && queuedDemo == "")
                            {
                                typingNow = true;
                                typedThisFrame = true;
                                lastTypingAt = now;
                            }
                        }
                        // Clear typing fade on mouse input, Studio/Menu focus, demo, toggle off, Admin window, or >30s idle!
                        if (rawMouseEvents > 0 || !hideWhileTyping || hearing == HearingLevel.Administrator ||
                            studioVisibleFlag || trayMenuVisibleFlag || volKeyHeld || queuedDemo != "")
                            typingNow = false;
                        else if (typingNow && now - lastTypingAt > 30.0)
                            typingNow = false;
                        rawMouseEvents = 0;
                    }

                    // Zero-work skip when fully faded out in fullscreen games/movies!
                    double userOpacity = opacityLevels[Math.Max(0, Math.Min(opacityLevels.Length - 1, opacityIdx))] / 100.0;
                    double targetFade = test ? 1.0 : (fullscreenNow ? 0.0 : typingNow ? 0.18 * userOpacity : userOpacity);
                    fadeAlpha += (targetFade - fadeAlpha) * (1.0 - Math.Exp(-10.0 * dt));
                    if (Math.Abs(targetFade - fadeAlpha) < 0.008) fadeAlpha = targetFade;

                    if (!test && fullscreenNow && fadeAlpha < 0.005)
                    {
                        if (visible) { ShowWindow(win.Handle, 0); visible = false; }
                        laserOverlay.HideOverlay();
                        powerOverlay.HideOverlay();
                        squad1.HideOverlay();
                        squad2.HideOverlay();
                        yarnBall.SetTemporarilyHidden(true);
                        effects.Stop();
                        rawLeftClicks = rawRightClicks = rawMidClicks = 0;
                        Thread.Sleep(110);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }
                    if (!test && yarnBall.Present) yarnBall.SetTemporarilyHidden(false);

                    Input input;
                    if (test)
                    {
                        input = BuildTestInput(testCount);
                    }
                    else
                    {
                        liveInput.pointer = cursor.pos;
                        liveInput.time = now;
                        liveInput.dt = dt;
                        liveInput.demo = queuedDemo;
                        liveInput.toy = cursorToy;
                        liveInput.toyReaction = toyReaction;
                        liveInput.typed = typedThisFrame;
                        liveInput.press = 0;
                        liveInput.scroll = 0;
                        liveInput.volume = 0;
                        liveInput.grab = false;
                        liveInput.busy = false;
                        liveInput.reset = false;
                        liveInput.musicPeak = musicDance ? musicPeakSmooth : 0.0;
                        liveInput.wearGlasses = wearGlassesManual || (contextAware && ideActive);
                        liveInput.sweatDrop = contextAware && lowBattOrHot;
                        long bUntil = Interlocked.Read(ref companionBubbleUntilTicks);
                        liveInput.customBubble = (bUntil > 0 && DateTime.UtcNow.Ticks < bUntil) ? activeCompanionBubble : null;
                        input = liveInput;
                        queuedDemo = "";

                        if (prevStatsPt != Point.Empty && cursor.pos != prevStatsPt)
                            DailyStats.RecordMouseMove(cursor.pos.X - prevStatsPt.X, cursor.pos.Y - prevStatsPt.Y);
                        prevStatsPt = cursor.pos;

                        // Perch on top edge of pinned screenshots when hovering near them!
                        if (!dragging && !yarnBall.Present)
                        {
                            Rectangle[] pins = PinManager.GetPerchRects();
                            for (int pi = 0; pi < pins.Length; pi++)
                            {
                                Rectangle pr = pins[pi];
                                if (cursor.pos.X >= pr.Left && cursor.pos.X <= pr.Right && cursor.pos.Y >= pr.Top - 42 && cursor.pos.Y <= pr.Top + 18)
                                {
                                    input.pointer = new Point(cursor.pos.X, pr.Top - 2);
                                    break;
                                }
                            }
                        }

                        bool swapped = GetSystemMetrics(23) != 0;
                        int vkL = swapped ? 2 : 1, vkR = swapped ? 1 : 2;
                        int buttons = (Down(vkL) ? 1 : 0) | (Down(vkR) ? 2 : 0) | (Down(4) ? 4 : 0);
                        int rawEdge = ((swapped ? rawRightClicks : rawLeftClicks) > 0 ? 1 : 0)
                                    | ((swapped ? rawLeftClicks : rawRightClicks) > 0 ? 2 : 0)
                                    | (rawMidClicks > 0 ? 4 : 0);
                        int edge = (buttons & ~priorButtons) | rawEdge;
                        if (edge != 0) DailyStats.RecordClick();
                        rawLeftClicks = rawRightClicks = rawMidClicks = 0;
                        priorButtons = buttons;
                        if ((edge & 4) != 0 && Down(0x12))
                        {
                            wheelAcc = 0;
                            SafeBeginInvoke(new Action(ToggleStudio));
                        }
                        else
                        {
                            if ((edge & 1) != 0) dragAnchor = cursor.pos;
                            if ((buttons & 1) == 0) dragging = false;
                            else if (Math.Abs(cursor.pos.X - dragAnchor.X) + Math.Abs(cursor.pos.Y - dragAnchor.Y) > 9 * dpi) dragging = true;

                            bool overStudio = studioVisibleFlag && StudioContains(cursor.pos);
                            if (!overStudio && !trayMenuVisibleFlag && !yarnBall.Held)
                            {
                                input.press = edge >= 3 ? 3 : edge;
                                input.grab = dragging && yarn && !yarnBall.Present;
                                input.scroll = wheelAcc;
                            }
                        }
                        wheelAcc = 0;
                        input.busy = reactSystem && gotInfo && (cursor.cursor == Cursors.WaitCursor.Handle || cursor.cursor == Cursors.AppStarting.Handle);
                        int vkVol = reactSystem ? (Down(0xAF) ? 1 : Down(0xAE) ? -1 : Down(0xAD) ? -2 : 0) : 0;
                        if (vkVol != 0 && (priorVol != vkVol || now - lastVolKey > .28))
                        {
                            input.volume = vkVol;
                            lastVolKey = now;
                        }
                        else if (reactSystem && volDelta != 0 && now - lastVolKey > .28)
                        {
                            input.volume = volDelta;
                            lastVolKey = now;
                        }
                        priorVol = vkVol;

                        if (queuedPreviewPaw != 0)
                        {
                            if (queuedPreviewAt <= 0) queuedPreviewAt = now + 0.08;
                            if (input.press != 0 || input.grab || input.scroll != 0 || input.volume != 0 || input.demo != "")
                                queuedPreviewPaw = 0;
                            else if (now >= queuedPreviewAt)
                            {
                                input.press = queuedPreviewPaw;
                                queuedPreviewPaw = queuedPreviewPaw == 3 ? 0 : queuedPreviewPaw + 1;
                                queuedPreviewAt = now + .78;
                            }
                        }

                        if (yarnBall.Present)
                        {
                            yarnBall.Step(dt, cursor.pos, (buttons & 1) != 0, dpi, studioTheme);
                            if (yarnBall.Present)
                            {
                                input.pointer = yarnBall.Position;
                                input.toy = CursorToys.Yarn;
                                if (yarnBall.NudgeFromPet(stage.PetScreenX, stage.PetScreenY, stage.PetSpeed))
                                    input.press = (frameCount % 2 == 0) ? 1 : 2;
                            }
                            else
                            {
                                yarnBallOutFlag = false;
                                SafeBeginInvoke(new Action(SyncStudio));
                            }
                        }
                    }

                    IntPtr mon = MonitorFromPoint(input.pointer, 2);
                    // BUG-02 fix: do NOT reset pet on monitor crossing! Smoothly update DPI and let Kitten rescale!
                    input.reset |= !ready;
                    int szIdx = Math.Max(0, Math.Min(sizeScales.Length - 1, selected));
                    float scale = sizeScales[szIdx];
                    if (input.reset || mon != monitor || frameCount % 100 == 0)
                    {
                        monitor = mon;
                        area = SystemInformation.VirtualScreen;
                        uint dxM, dyM;
                        dpi = !test && GetDpiForMonitor(mon, 0, out dxM, out dyM) == 0 ? dxM / 96f : 1f;
                    }
                    int wantSide = Math.Max(140, Math.Min(1280, (int)Math.Ceiling(232 * scale * dpi)));
                    if (wantSide != side || dc == IntPtr.Zero)
                    {
                        releaseSurface();
                        side = wantSide;
                        dc = CreateCompatibleDC(IntPtr.Zero);
                        var hdr = new Header { size = 40, width = side, height = -side, planes = 1, depth = 32 };
                        dib = CreateDIBSection(dc, ref hdr, 0, out dibPixels, IntPtr.Zero, 0);
                        if (dib == IntPtr.Zero) throw new Win32Exception();
                        prevObj = SelectObject(dc, dib);
                        bitmap = new Bitmap(side, side, side * 4, PixelFormat.Format32bppPArgb, dibPixels);
                        bmpGraphics = Graphics.FromImage(bitmap);
                        bmpGraphics.SmoothingMode = SmoothingMode.AntiAlias;
                        bmpGraphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        bmpGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    }
                    bool effCaptureHide = hideFromCapture && !tempExposeForCapture;
                    if (!test && effCaptureHide != lastCapHide)
                    {
                        lastCapHide = effCaptureHide;
                        SetWindowDisplayAffinity(win.Handle, effCaptureHide ? 0x11u : 0x00u);
                        laserOverlay.SetCaptureHide(effCaptureHide);
                        powerOverlay.SetCaptureHide(effCaptureHide);
                        yarnBall.SetCaptureHide(effCaptureHide);
                        squad1.SetCaptureHide(effCaptureHide);
                        squad2.SetCaptureHide(effCaptureHide);
                    }
                    if (!test && tempExposeForCapture) captureSyncAck.Set();
                    ready = true;

                    double targetShrink = test ? 1.0 : (menuNow ? 0.62 : 1.0);
                    menuShrink += (targetShrink - menuShrink) * (1.0 - Math.Exp(-12.0 * dt));

                    ClearDibRect(dibPixels, side, prevDirty);
                    Pose pose;
                    prevDirty = stage.RenderFrame(
                        dibPixels, side, bmpGraphics, area, scale, dpi, (float)menuShrink,
                        coat, showBones, allowSleep, test, idleToyMode, lang, studioTheme, input, out pose);

                    if (!fullscreenNow)
                        effects.Step(pose.state, input.time, Characters.Get(coat).VoiceCue, pose.hit, pose.voice);

                    // Direct3D 11 GPU Superhero Power Overlay (+ Sticky Note Checklist Celebration Fireworks!)
                    if (fireworksRequested) { fireworksRequested = false; fireworkUntil = now + 2.2; }
                    bool celebrating = now < fireworkUntil;
                    PowerKind effPower = celebrating ? PowerKind.Stars : Characters.EffectivePower(coat, powerOverride);
                    float effUnit = scale * dpi * (float)Math.Max(0.5, Math.Min(1.2, menuShrink));
                    if (!test)
                    {
                        powerOverlay.Step(
                            dt, effPower, Characters.Get(coat),
                            (float)stage.PetScreenX, (float)stage.PetScreenY, effUnit,
                            celebrating ? "pounce" : pose.state, celebrating ? 3 : pose.hit, celebrating || pose.voice,
                            stage.PawScreenX, stage.PawScreenY,
                            fadeAlpha, effCaptureHide, win.Handle);

                        // Multi-Pet Squad (up to 3 simultaneous 3D pets! Releases DIB & Cat buffers when reduced back to 1!)
                        int sqCnt = squadCount;
                        if (sqCnt >= 2)
                            squad1.StepAndRender(now, dt, MultiPetSquad.PickCompanionCoat(coat, 1), side, area, scale, dpi, (float)menuShrink, fadeAlpha, showBones, allowSleep, idleToyMode, lang, studioTheme, effCaptureHide, stage.PetScreenX, stage.PetScreenY, pose.state, cursor.pos, win.Handle, false);
                        else squad1.Deactivate();
                        if (sqCnt >= 3)
                            squad2.StepAndRender(now, dt, MultiPetSquad.PickCompanionCoat(coat, 2), side, area, scale, dpi, (float)menuShrink, fadeAlpha, showBones, allowSleep, idleToyMode, lang, studioTheme, effCaptureHide, stage.PetScreenX, stage.PetScreenY, pose.state, cursor.pos, win.Handle, false);
                        else squad2.Deactivate();
                    }

                    bool laserActive = !test && !paused && curVis && cursorToy == CursorToys.Laser && laserTrail && !fullscreenNow;
                    if (!test)
                        laserOverlay.Step(cursor.pos, input.time, dpi, laserActive, effCaptureHide);

                    if (!test && now > raiseAt && !studioVisibleFlag && !trayMenuVisibleFlag && pose.state != "roll")
                    {
                        SetWindowPos(win.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
                        powerOverlay.RaiseBehind(win.Handle);
                        squad1.RaiseBehind(win.Handle);
                        squad2.RaiseBehind(win.Handle);
                        yarnBall.Raise();
                        raiseAt = now + 0.5;
                    }

                    var sz = new Size(side, side);
                    var srcPt = Point.Empty;
                    byte op = (byte)(test ? 0 : Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, fadeAlpha))));
                    var blend = new Blend { opacity = op, alpha = 1 };
                    if (!UpdateLayeredWindow(win.Handle, IntPtr.Zero, ref pose.origin, ref sz, dc, ref srcPt, 0, ref blend, 2))
                    {
                        // BUG-03 fix: transient UAC/desktop-switch failure recovers smoothly instead of crashing!
                        if (test) throw new Win32Exception(Marshal.GetLastWin32Error());
                        visible = false;
                        Thread.Sleep(60);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }
                    if (!visible) { ShowWindow(win.Handle, 8); visible = true; }

                    frameCount++;
                    if (test)
                    {
                        VerifyTestFrame(pose, bitmap, side);
                        if (++testCount >= TestFrames)
                        {
                            RunEndOfTestAssertions();
                            BeginInvoke(new Action(Close));
                            return;
                        }
                        continue;
                    }

                    bool calm = (pose.state == "idle" || pose.state == "sit") && input.press == 0 && input.scroll == 0 && !input.grab && !yarnBall.Moving && !powerOverlay.Active;
                    if (pose.state == "sleep" || fadeAlpha < 0.02) Thread.Sleep(45);
                    else if (calm && !laserActive) Thread.Sleep(28);
                    else if (DesktopSense.DwmFlush() != 0) Thread.Sleep(14);
                }
            }
        }
        catch (Exception ex)
        {
            renderError = ex;
            if (IsHandleCreated) try { BeginInvoke(new Action(Close)); } catch (Exception) { }
        }
        finally
        {
            releaseSurface();
            if (!test)
            {
                DesktopSense.ReleaseCom();
                DesktopSense.timeEndPeriod(1);
            }
        }
    }

    Input BuildTestInput(int c)
    {
        var input = new Input
        {
            time = 1 + c * .04,
            dt = .04,
            toy = cursorToy,
            toyReaction = true,
            demo = ""
        };
        int tx = c <= 14 ? 200 + c * 8 : c < 30 ? 312 + (int)Math.Round((c - 14) * 21.125) : 650;
        input.pointer = new Point(tx, 410);
        if (c >= 262 && c < 292)
            input.pointer.X = 570 + (int)Math.Round(70 * Math.Sin((c - 262) * 1.05));
        input.press = c == 65 ? 1 : c == 84 ? 2 : c == 105 ? 3 : 0;
        input.scroll = c == 126 ? 120 : 0;
        if (c == 157) coat = Characters.PawOrange;
        if (c == 330) input.demo = "spinFall";
        if (c == 37 || c == 345 || c == 467) input.volume = 1;
        input.grab = c >= 437 && c < 463;
        input.busy = c >= 482 && c < 502;
        if (c >= TestSwirlStart && c < TestCharsStart)
        {
            if (c == TestSwirlStart) input.reset = true;
            double ang = (c - TestSwirlStart) * 0.50;
            input.pointer = new Point(580 + (int)Math.Round(68 * Math.Cos(ang)), 410 + (int)Math.Round(68 * Math.Sin(ang)));
        }
        else if (c >= TestCharsStart)
        {
            int index = c - TestCharsStart;
            int charIdx = (index / 15) % Characters.Count;
            coat = charIdx;
            selected = charIdx % sizeScales.Length;
            input.reset = index % 15 == 0;
            if (index % 15 == 2) input.demo = (charIdx == Characters.Voltpaw) ? "playToy" : "sit";
            if (index % 15 == 5) input.volume = 1;
        }
        return input;
    }

    void VerifyTestFrame(Pose pose, Bitmap bmp, int side)
    {
        int expected = testCount == 69 ? 1 : testCount == 88 ? 2 : testCount == 110 ? 3 : 0;
        if (testCount >= 65 && testCount < 126 && pose.hit != expected)
            throw new InvalidDataException("Unexpected paw contact at frame " + testCount + ", got " + pose.hit);
        seen.Add(pose.state);
        if (pose.ball.HasValue) seen.Add("yarn");
        if (testCount > 345 && testCount < 437 && pose.voice) seen.Add("queued");
        if (testCount >= TestSwirlStart && testCount < TestCharsStart && pose.state == "spinFall")
            seen.Add("swirlDizzy");
        if (testCount >= TestCharsStart && (testCount - TestCharsStart) % 15 == 12)
        {
            int painted = 0;
            for (int x = 0; x < side; x += 3)
                for (int y = 0; y < side; y += 3)
                    if (bmp.GetPixel(x, y).A > 200) painted++;
            int minPx = selected == 0 ? 28 : 80;
            if (painted < minPx)
                throw new InvalidDataException("Empty 3D character " + coat + " (" + Characters.Get(coat).Key + ", size=" + selected + ", px=" + painted + ")");
        }
    }

    void RunEndOfTestAssertions()
    {
        foreach (string key in actions)
            if (!seen.Contains(key)) throw new InvalidDataException("Missing action " + key);
        if (!seen.Contains("playToy")) throw new InvalidDataException("Missing autonomous idle toy state playToy!");
        if (!seen.Contains("yarn")) throw new InvalidDataException("No yarn");
        if (!seen.Contains("queued")) throw new InvalidDataException("Lost volume event during spinFall");
        if (!seen.Contains("swirlDizzy")) throw new InvalidDataException("Circular mouse swirl failed to trigger dizzy spinFall!");
        foreach (string name in Effects.Names)
            if (!effects.Tested.Contains(name)) throw new InvalidDataException("Missing audio cue: " + name);
        foreach (int level in levels) effects.SetVolume(level);
        Locale.VerifyAll(Characters.Count, 16, sizeScales.Length);

        // 1. Verify TrayClickRouter: single-click -> menu, double-click + trailing MouseUp -> Studio ONLY (NEVER menu or quit!)
        int menuOpens = 0, studioOpens = 0;
        var router = new TrayClickRouter { OpenMenu = pt => menuOpens++, OpenStudio = delegate { studioOpens++; } };
        DateTime t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        router.OnLeftClick(new Point(100, 100), false, t0);
        router.OnDebounceTick();
        if (menuOpens != 1 || studioOpens != 0) throw new InvalidDataException("Tray single-click failed to open menu");
        router.OnLeftClick(new Point(100, 100), false, t0.AddSeconds(2));
        router.OnDoubleClick(t0.AddSeconds(2).AddMilliseconds(120), 500);
        // Simulate WinForms trailing 2nd WM_LBUTTONUP 40ms after MouseDoubleClick -> MUST be suppressed!
        router.OnLeftClick(new Point(100, 100), false, t0.AddSeconds(2).AddMilliseconds(160));
        router.OnDebounceTick();
        if (menuOpens != 1 || studioOpens != 1) throw new InvalidDataException("Tray double-click leaked trailing menu open! menuOpens=" + menuOpens);
        router.OnRightClick(new Point(100, 100), false);
        if (menuOpens != 2) throw new InvalidDataException("Tray right-click failed to open menu");
        router.OnRightClick(new Point(100, 100), true);
        if (menuOpens != 2) throw new InvalidDataException("Tray right-click failed to suppress toggle while already open");

        // 2. Verify Kitten DPI/unit rescale produces smooth continuity (< 2px jump!)
        var rk = new Kitten();
        var f1 = new FrameInput { time = 1.0, dt = 0.016, x = 500, y = 400, width = 1920, height = 1080, unit = 1.0, dpi = 1f, reset = true };
        rk.Step(f1);
        double xBefore = rk.x, yBefore = rk.y;
        f1.reset = false; f1.time = 1.016; f1.unit = 1.5;
        rk.Step(f1);
        if (Math.Abs(rk.x - xBefore) > 5.0 || Math.Abs(rk.y - yBefore) > 5.0)
            throw new InvalidDataException("Kitten jumped on monitor DPI/unit change!");

        // 3. Verify ALL 6 GPU Superhero Powers via D3D11SparkRenderer (Hardware GPU / WARP / GDI+)
        Console.WriteLine("GPU Power Backend: " + D3D11SparkRenderer.Shared.BackendName + " (Hardware=" + D3D11SparkRenderer.Shared.IsGpuHardware + ")");
        for (int pIdx = 1; pIdx <= 6; pIdx++)
        {
            PowerKind pk = (PowerKind)pIdx;
            CharacterSpec sp = Characters.Get(Characters.Voltpaw + pIdx - 1);
            var pe = new PowerEngine();
            for (int st = 0; st < 10; st++)
                pe.Step(0.032, pk, sp, 128f + st * 4f, 160f, 1.15f, "run", st == 5 ? 1 : 0, st == 7, 144f, 138f, -120f, 0f, false);
            List<SparkGpu> list = pe.CollectSparks(sp, 1.15f);
            if (list.Count == 0) throw new InvalidDataException("PowerEngine produced 0 sparks for " + pk);
            using (var tbmp = new Bitmap(256, 256, PixelFormat.Format32bppPArgb))
            {
                using (var tg = Graphics.FromImage(tbmp))
                {
                    tg.Clear(Color.Transparent);
                    D3D11SparkRenderer.Shared.CompositeOntoGraphics(list, 0f, 0f, 256, 256, tg, 0f, 0f);
                }
                int lit = 0;
                for (int px = 0; px < 256; px += 4)
                    for (int py = 0; py < 256; py += 4)
                        if (tbmp.GetPixel(px, py).A > 20) lit++;
                if (lit < 8) throw new InvalidDataException("GPU Power rendered empty bitmap for " + pk + " (lit=" + lit + ")");
            }
        }

        // 4. Verify HidePet mode forces Fish from Default, preserves active custom toy
        cursorToy = CursorToys.Default;
        SetHidePetMode(true);
        if (!hidePet || cursorToy != CursorToys.Fish)
            throw new InvalidDataException("HidePet mode failed to select Fish from Default");
        cursorToy = CursorToys.Sword;
        SetHidePetMode(true);
        if (!hidePet || cursorToy != CursorToys.Sword)
            throw new InvalidDataException("HidePet mode failed to preserve active Sword cursor");
        SetHidePetMode(false);

        // 5. Verify ALL 13 toy cursors + ALL 30 character Signature props (all 24 PropKinds!) have OPAQUE hotspots!
        for (int toyId = 0; toyId < CursorToys.Count; toyId++)
        {
            if (toyId == CursorToys.Custom) continue;
            int hx, hy;
            using (var cb = CursorToys.RenderCursorBitmap(toyId, Characters.Rakko, 48, out hx, out hy))
            {
                if (hx < 0 || hx >= cb.Width || hy < 0 || hy >= cb.Height)
                    throw new InvalidDataException("Cursor hotspot out of bounds: " + toyId);
                if (cb.GetPixel(hx, hy).A < 180)
                    throw new InvalidDataException("Cursor hotspot pixel transparent for toy " + toyId + " at (" + hx + "," + hy + ") A=" + cb.GetPixel(hx, hy).A);
            }
        }
        var seenProps = new HashSet<PropKind>();
        for (int cid = 0; cid < Characters.Count; cid++)
        {
            seenProps.Add(Characters.Get(cid).SignatureProp);
            int hx, hy;
            using (var cb = CursorToys.RenderCursorBitmap(CursorToys.Signature, cid, 48, out hx, out hy))
            {
                if (cb.GetPixel(hx, hy).A < 180)
                    throw new InvalidDataException("Signature prop cursor hotspot transparent for char " + cid + " (" + Characters.Get(cid).Key + ") A=" + cb.GetPixel(hx, hy).A);
            }
        }
        if (seenProps.Count != Enum.GetValues(typeof(PropKind)).Length)
            throw new InvalidDataException("Not all PropKinds exercised: " + seenProps.Count);

        // 6. Verify StudioWindow snapshots across all 6 locales, ALL 5 tabs (incl. Tab 4 Tools), 3 themes & DPI scales
        float[] testDpis = { 1f, 1.25f, 1.5f, 1.75f, 2f };
        for (int id = 0; id < Locale.Count; id++)
        {
            using (var snap = studio.Snapshot(new StudioWindow.State
            {
                Coat = (id * 5) % Characters.Count,
                Size = id % sizeScales.Length, VolumeIndex = 2, OpacityIndex = 4, Lang = id,
                CursorToy = id == 0 ? CursorToys.Signature : (id + 1) % CursorToys.Custom,
                PowerOverride = id == 0 ? 0 : (id % 7),
                IdleToyMode = id % IdleToys.Count,
                Theme = id % 3,
                SquadCount = (id % 3) + 1,
                Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true,
                HidePet = (id == 0), HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true,
                AllowSleep = true, ReactSystem = true, MusicDance = true, ContextAware = true,
                ShowBones = (id == 1), Dpi = testDpis[id % testDpis.Length]
            }, id % 5, id % 2 == 1))
            {
                if (snap.Width < 700 || snap.GetPixel(snap.Width / 2, snap.Height / 2).A < 200)
                    throw new InvalidDataException("StudioWindow snapshot failed for locale " + id);
            }
        }

        // 7. Verify Cat-Eared Tray Menu renders cleanly (per-pixel alpha)
        using (var tm = new TrayCatMenu())
        using (var mb = tm.Snapshot(new TrayCatMenu.MenuState { Coat = Characters.Snowball, Size = 2, VolumeIndex = 2, Lang = 0, Theme = 1, Dpi = 1.25f }))
        {
            if (mb.Width < 300 || mb.GetPixel(mb.Width / 2, mb.Height / 2).A < 200 || mb.GetPixel(0, 0).A != 0)
                throw new InvalidDataException("TrayCatMenu per-pixel alpha snapshot invalid!");
        }

        // 8. Verify ALL Stage 1-3 Suite Subsystems (QR, GIF89a, Vector+Blur/Mosaic, Scrolling Stitch, Offline OCR, Ruler, Clipboard, Pomodoro, StickyNotes, PetPack, MultiPet)
        QrCodeEncoder.RunSelfTest();
        Gif89aEncoder.RunSelfTest();
        VectorAnnotationEngine.RunSelfTest();
        ScrollingCaptureEngine.RunSelfTest();
        OfflineOcrEngine.RunSelfTest();
        PixelRulerOverlay.RunSelfTest();
        ClipboardHistoryMonitor.RunSelfTest();
        PomodoroManager.RunSelfTest();
        StickyNoteManager.RunSelfTest();
        PetPackManager.RunSelfTest();
        MultiPetSquad.RunSelfTest();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !desktopDisposed)
        {
            desktopDisposed = true;
            UnregisterAllHotkeysSafe();
            bool joinedCleanly = StopRenderThread();
            companionTimer.Stop(); companionTimer.Dispose();
            trayClickTimer.Stop(); trayClickTimer.Dispose();
            trayIconDebounce.Stop(); trayIconDebounce.Dispose();
            CloseTrackedToolWindows();
            PinManager.CloseAll();
            StickyNoteManager.CloseAll();
            DailyStats.Flush();
            if (dropShelf != null) { dropShelf.Dispose(); dropShelf = null; }
            if (clipMonitor != null) { clipMonitor.Dispose(); clipMonitor = null; }
            if (spotlight != null) { spotlight.Dispose(); spotlight = null; }
            if (magnifier != null) { magnifier.Dispose(); magnifier = null; }
            if (presHud != null) { presHud.Dispose(); presHud = null; }
            if (sysEventsHooked)
            {
                sysEventsHooked = false;
                try
                {
                    SystemEvents.SessionSwitch -= OnSessionSwitch;
                    SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                    SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
                }
                catch (Exception) { }
            }
            if (showWait != null) { showWait.Unregister(null); showWait = null; }
            CursorToys.Restore();
            PinManager.OnReAnnotateRequested = null;
            PinManager.OnQrShareRequested = null;
            StickyNoteManager.OnTaskCheckedFireworks = null;
            if (joinedCleanly) effects.Dispose();
            tray.Visible = false;
            tray.Dispose();
            trayCatMenu.Dispose();
            if (liveTrayIcon != null) { liveTrayIcon.Dispose(); liveTrayIcon = null; }
            if (liveTrayHIcon != IntPtr.Zero) { DestroyIcon(liveTrayHIcon); liveTrayHIcon = IntPtr.Zero; }
            studio.Dispose();
            if (appIcon != null) appIcon.Dispose();
            if (joinedCleanly)
            {
                captureSyncAck.Dispose();
                D3D11SparkRenderer.ShutdownShared();
            }
        }
        base.Dispose(disposing);
    }

    static void DumpVisualGallery(string outDir)
    {
        Directory.CreateDirectory(outDir);
        Locale loc = Locale.Get(0);
        using (var cat = new Cat(2))
        {
            // 1. All 30 3D characters contact sheet (6 cols x 5 rows)
            int cols = 6, rows = 5, cellW = 216, cellH = 216;
            using (var sheet = new Bitmap(cols * cellW, rows * cellH + 48, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var titleF = new Font("Segoe UI", 20f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblF = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.FromArgb(245, 243, 238));
                using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 48);
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString("MyCursorPet 3D — All 30 Real-Time 3D Characters (Cats · Chiikawa · Đẳng Cấp Thú Cưng · Siêu Anh Hùng)", titleF, wb, new RectangleF(0, 0, sheet.Width, 48), fmtC);

                for (int i = 0; i < Characters.Count; i++)
                {
                    int c = i % cols, r = i / cols;
                    int x0 = c * cellW, y0 = 48 + r * cellH;
                    using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, cellW / 2, cellH - 28);
                    using (var db = new SolidBrush(Color.FromArgb(32, 34, 42))) g.FillRectangle(db, x0 + cellW / 2, y0, cellW / 2, cellH - 28);
                    using (var pen = new Pen(Color.FromArgb(210, 206, 200), 1f)) g.DrawRectangle(pen, x0, y0, cellW, cellH);

                    Posture pose = Moves.Idle(0.15);
                    pose.yaw = -0.32; pose.smile = 0.65; pose.blush = 0.45; pose.spark = 0.5;
                    if (Characters.Get(i).Accessory == AccKind.HeroCape) pose.wind = 0.75;
                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, cellW, cellH - 28));
                    g.TranslateTransform(x0 + cellW * .5f, y0 + (cellH - 28) * .76f);
                    g.ScaleTransform(1.18f, 1.18f);
                    cat.Draw(g, i, pose, 0.5, false);
                    g.Restore(st);

                    using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + cellH - 28, cellW - 2, 27);
                    using (var tb = new SolidBrush(Color.FromArgb(36, 32, 30)))
                        g.DrawString(string.Format("{0:D2}. {1}", i + 1, loc.Coats[i]), lblF, tb, new RectangleF(x0, y0 + cellH - 28, cellW, 27), fmtC);
                }
                sheet.Save(Path.Combine(outDir, "gallery_30_characters.png"), ImageFormat.Png);
            }

            // 2. All 8 Chiikawa characters x 5 poses
            DumpGroupPosesSheet(cat, loc, Characters.Chiikawa, 8, Path.Combine(outDir, "gallery_chiikawa_3d_poses.png"));

            // 3. All 8 Secret Life of Pets ("Đẳng Cấp Thú Cưng") x 5 poses
            DumpGroupPosesSheet(cat, loc, Characters.Snowball, 8, Path.Combine(outDir, "gallery_slop_3d_poses.png"));

            // 4. Snowball dedicated close-up 8-pose verification sheet (ALL iconic movie expressions & behaviors!)
            string[] sbNames = { "Cute Innocent (0°)", "Psycho Boss! (0°)", "Carrot Key Laugh!", "Bunny Hop (90°)", "Back View (180°)", "Karate Swat!", "Squish Sleep", "3D Skeleton" };
            int sbW = 240, sbH = 236;
            using (var sheet = new Bitmap(4 * sbW, 2 * sbH + 44, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var titleF = new Font("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblF = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(245, 243, 238));
                using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 44);
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString("Snowball (Đẳng Cấp Thú Cưng) 1:1 Movie Audit — 8 Iconic Expressions & Behaviors", titleF, wb, new RectangleF(0, 0, sheet.Width, 44), fmtC);

                for (int i = 0; i < 8; i++)
                {
                    int c = i % 4, r = i / 4;
                    int x0 = c * sbW, y0 = 44 + r * sbH;
                    using (var lb = new SolidBrush(Color.FromArgb(248, 246, 242))) g.FillRectangle(lb, x0, y0, sbW / 2, sbH - 26);
                    using (var db = new SolidBrush(Color.FromArgb(34, 38, 48))) g.FillRectangle(db, x0 + sbW / 2, y0, sbW / 2, sbH - 26);
                    using (var pen = new Pen(Color.FromArgb(200, 196, 190), 1f)) g.DrawRectangle(pen, x0, y0, sbW, sbH);

                    Posture pose = Moves.Idle(0.15);
                    bool bones = false;
                    if (i == 0) { pose.yaw = 0; pose.smile = 0.65; }
                    else if (i == 1) { pose = Moves.SnowballBossThump(0.14); pose.yaw = 0.06; }
                    else if (i == 2) { pose = Moves.SnowballCarrotChomp(0.28); pose.yaw = -0.14; pose.call = 0; }
                    else if (i == 3) { pose = Moves.SnowballHop(0.75, 0.42); pose.yaw = -Math.PI * 0.5; }
                    else if (i == 4) { pose.yaw = Math.PI; }
                    else if (i == 5) { pose.yaw = -0.22; Moves.SnowballKarateSwat(ref pose, 1, 0.34, -0.22, 0); }
                    else if (i == 6) { pose = Moves.SnowballSleep(0.35); pose.yaw = 0; }
                    else { pose.yaw = -0.30; bones = true; }

                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, sbW, sbH - 26));
                    g.TranslateTransform(x0 + sbW * .5f, y0 + (sbH - 26) * .78f);
                    g.ScaleTransform(1.22f, 1.22f);
                    cat.Draw(g, Characters.Snowball, pose, 0.5, bones);
                    g.Restore(st);

                    using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + sbH - 26, sbW - 2, 25);
                    using (var tb = new SolidBrush(Color.FromArgb(36, 32, 30)))
                        g.DrawString(sbNames[i], lblF, tb, new RectangleF(x0, y0 + sbH - 26, sbW, 25), fmtC);
                }
                sheet.Save(Path.Combine(outDir, "snowball_closeup_3d.png"), ImageFormat.Png);
            }

            // 5. 6 Superheroes with live Direct3D 11 GPU Elemental Powers!
            int hW = 280, hH = 240;
            using (var sheet = new Bitmap(3 * hW, 2 * hH + 46, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var titleF = new Font("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblF = new Font("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(22, 24, 34));
                using (var hdr = new SolidBrush(Color.FromArgb(14, 15, 22))) g.FillRectangle(hdr, 0, 0, sheet.Width, 46);
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString("6 Superheroes + Live " + D3D11SparkRenderer.Shared.BackendName + " Elemental Powers", titleF, wb, new RectangleF(0, 0, sheet.Width, 46), fmtC);

                for (int i = 0; i < 6; i++)
                {
                    int cid = Characters.Voltpaw + i;
                    CharacterSpec sp = Characters.Get(cid);
                    int c = i % 3, r = i / 3;
                    int x0 = c * hW, y0 = 46 + r * hH;
                    using (var bg = new SolidBrush(Color.FromArgb(28, 30, 42))) g.FillRectangle(bg, x0 + 2, y0 + 2, hW - 4, hH - 30);
                    using (var pen = new Pen(Color.FromArgb(56, 60, 78), 1f)) g.DrawRectangle(pen, x0, y0, hW, hH);

                    var pe = new PowerEngine();
                    for (int f = 0; f < 16; f++)
                        pe.Step(0.032, sp.DefaultPower, sp, hW * 0.54f, hH * 0.70f, 1.15f, "run", f == 8 ? 1 : 0, f == 12, hW * 0.62f, hH * 0.56f, -185f, 0f, false);
                    List<SparkGpu> sparks = pe.CollectSparks(sp, 1.15f);
                    D3D11SparkRenderer.Shared.CompositeOntoGraphics(sparks, 0f, 0f, hW, hH - 28, g, x0, y0);

                    Posture pose = Moves.Locomotion(0.25, 0.25, 78);
                    pose.yaw = -0.52;
                    pose.wind = 1.05;
                    pose.spark = 0.85;
                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, hW, hH - 28));
                    g.TranslateTransform(x0 + hW * .54f, y0 + (hH - 28) * .76f);
                    g.ScaleTransform(1.18f, 1.18f);
                    cat.Draw(g, cid, pose, 0.6, false);
                    g.Restore(st);

                    using (var bar = new SolidBrush(Color.FromArgb(18, 20, 28))) g.FillRectangle(bar, x0 + 1, y0 + hH - 28, hW - 2, 27);
                    string heroLbl = loc.Coats[cid].IndexOf('(') >= 0 ? loc.Coats[cid] : (loc.Coats[cid] + " · " + loc.PowerNames[(int)sp.DefaultPower + 1]);
                    using (var tb = new SolidBrush(Color.White))
                        g.DrawString(heroLbl, lblF, tb, new RectangleF(x0, y0 + hH - 28, hW, 27), fmtC);
                }
                sheet.Save(Path.Combine(outDir, "gallery_superheroes_gpu.png"), ImageFormat.Png);
            }
        }

        // 6. All 24 Signature Props + 7 Classic Toy Cursors contact sheet (8 cols x 4 rows)
        int[] propSampleChars =
        {
            Characters.PawBlack, Characters.SantaPaws, Characters.Chiikawa, Characters.Hachiware,
            Characters.Usagi, Characters.Momonga, Characters.Rakko, Characters.Kurimanju,
            Characters.Shisa, Characters.Furuhonya, Characters.Snowball, Characters.Max,
            Characters.Duke, Characters.Gidget, Characters.Chloe, Characters.Mel,
            Characters.Buddy, Characters.Norman, Characters.Voltpaw, Characters.Emberfox,
            Characters.Frostbun, Characters.Bouldor, Characters.Duskclaw, Characters.Novahound
        };
        int[] classicToys = { CursorToys.Default, CursorToys.Laser, CursorToys.Yarn, CursorToys.Feather, CursorToys.Mouse, CursorToys.Dot, CursorToys.Custom };
        int pCols = 8, pRows = 4, pW = 152, pH = 148;
        using (var sheet = new Bitmap(pCols * pW, pRows * pH + 44, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(sheet))
        using (var titleF = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var lblF = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var subF = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(246, 244, 240));
            using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 44);
            using (var wb = new SolidBrush(Color.White))
                g.DrawString("All 24 Signature Prop Cursors + 7 Classic Toys (Red Cross = Verified Opaque Hotspot)", titleF, wb, new RectangleF(0, 0, sheet.Width, 44), fmtC);

            for (int i = 0; i < 31; i++)
            {
                int c = i % pCols, r = i / pCols;
                int x0 = c * pW, y0 = 44 + r * pH;
                using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, pW / 2, pH - 40);
                using (var db = new SolidBrush(Color.FromArgb(34, 36, 46))) g.FillRectangle(db, x0 + pW / 2, y0, pW / 2, pH - 40);
                using (var pen = new Pen(Color.FromArgb(206, 202, 196), 1f)) g.DrawRectangle(pen, x0, y0, pW, pH);

                int toyId = i < 24 ? CursorToys.Signature : classicToys[i - 24];
                int charId = i < 24 ? propSampleChars[i] : Characters.Chiikawa;
                int hx, hy;
                int curPx = 68;
                using (var cb = CursorToys.RenderCursorBitmap(toyId, charId, curPx, out hx, out hy))
                {
                    int dx = x0 + (pW - curPx) / 2;
                    int dy = y0 + (pH - 40 - curPx) / 2;
                    g.DrawImage(cb, dx, dy, curPx, curPx);
                    using (var hp = new Pen(Color.FromArgb(220, 245, 45, 65), 1.4f))
                    {
                        g.DrawLine(hp, dx + hx - 5, dy + hy, dx + hx + 5, dy + hy);
                        g.DrawLine(hp, dx + hx, dy + hy - 5, dx + hx, dy + hy + 5);
                    }
                }
                using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + pH - 40, pW - 2, 39);
                string topTxt = i < 24 ? loc.PropNames[i] : loc.Cursors[toyId];
                string botTxt = i < 24 ? loc.Coats[charId] : "Đồ chơi cơ bản";
                using (var tb = new SolidBrush(Color.FromArgb(34, 30, 28)))
                    g.DrawString(topTxt, lblF, tb, new RectangleF(x0 + 2, y0 + pH - 38, pW - 4, 19), fmtC);
                using (var sb = new SolidBrush(Color.FromArgb(118, 108, 100)))
                    g.DrawString(botTxt, subF, sb, new RectangleF(x0 + 2, y0 + pH - 20, pW - 4, 17), fmtC);
            }
            sheet.Save(Path.Combine(outDir, "gallery_cursors_24_props.png"), ImageFormat.Png);
        }

        // 7. Studio UI snapshots across 4 tabs & 3 themes
        using (var stWin = new StudioWindow())
        {
            using (var s0 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Snowball, Size = 2, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 0, false))
                s0.Save(Path.Combine(outDir, "studio_tab0_slop_light.png"), ImageFormat.Png);
            using (var s0h = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Voltpaw, Size = 2, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 0, false))
                s0h.Save(Path.Combine(outDir, "studio_tab0_heroes_redyarn.png"), ImageFormat.Png);
            using (var s1 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Rakko, Size = 2, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HidePet = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 1, true))
                s1.Save(Path.Combine(outDir, "studio_tab1_cursor_dark.png"), ImageFormat.Png);
            using (var s2 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Chiikawa, Size = 2, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Fish, Theme = 2, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, ShowBones = true, Dpi = 1.25f }, 2, false))
                s2.Save(Path.Combine(outDir, "studio_tab2_actions_gold.png"), ImageFormat.Png);
            using (var s3 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Emberfox, Size = 2, VolumeIndex = 2, OpacityIndex = 3, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 3, false))
                s3.Save(Path.Combine(outDir, "studio_tab3_settings_light.png"), ImageFormat.Png);
            using (var s4 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Snowball, Size = 2, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, SquadCount = 3, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, MusicDance = true, ContextAware = true, EyeRest20 = true, SpotlightOn = true, PomodoroBadge = "Tập trung 24:15", StatsSummary = "Hôm nay: 18.4 m · 420 click · 6 ảnh · 2 OCR · 2 phiên tập trung", Dpi = 1.25f }, 4, false))
                s4.Save(Path.Combine(outDir, "studio_tab4_tools_light.png"), ImageFormat.Png);
            using (var s4d = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Voltpaw, Size = 2, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 1, SquadCount = 2, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, MusicDance = true, ContextAware = true, MagnifierOn = true, PresHudOn = true, StatsSummary = "Hôm nay: 18.4 m · 420 click · 6 ảnh · 2 OCR · 2 phiên tập trung", Dpi = 1.25f }, 4, true))
                s4d.Save(Path.Combine(outDir, "studio_tab4_tools_dark.png"), ImageFormat.Png);
        }
        using (var snipDemo = SnipOverlayForm.RenderToolbarDemoSnapshot(Characters.Snowball))
            snipDemo.Save(Path.Combine(outDir, "snip_editor_demo.png"), ImageFormat.Png);

        // 8. Custom Cat-Eared Popover Tray Menu previews (Light + Dark + White-Fur Snowball)
        using (var tm = new TrayCatMenu())
        {
            using (var mb = tm.Snapshot(new TrayCatMenu.MenuState { Coat = Characters.Voltpaw, Size = 2, VolumeIndex = 2, Lang = 0, Theme = 0, Paused = false, HidePet = false, YarnBallOut = false, Dpi = 1.25f }, false))
                mb.Save(Path.Combine(outDir, "tray_cat_menu_preview.png"), ImageFormat.Png);
            using (var mbDark = tm.Snapshot(new TrayCatMenu.MenuState { Coat = Characters.Snowball, Size = 2, VolumeIndex = 2, Lang = 0, Theme = 2, Paused = false, HidePet = false, YarnBallOut = true, Dpi = 1.25f }, true))
                mbDark.Save(Path.Combine(outDir, "tray_cat_menu_dark_snowball.png"), ImageFormat.Png);
        }
    }

    static void DumpGroupPosesSheet(Cat cat, Locale loc, int startId, int count, string path)
    {
        int aCols = 5, aRows = count, aW = 190, aH = 180;
        string[] poseNames = { "Front (0°)", "Side (90°)", "Back (180°)", "Paw Swat", "3D Skeleton" };
        using (var sheet = new Bitmap(aCols * aW + 152, aRows * aH + 40, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(sheet))
        using (var lblF = new Font("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(248, 246, 242));
            using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 40);
            using (var wb = new SolidBrush(Color.White))
                for (int c = 0; c < aCols; c++)
                    g.DrawString(poseNames[c], lblF, wb, new RectangleF(152 + c * aW, 0, aW, 40), fmtC);

            for (int r = 0; r < count; r++)
            {
                int id = startId + r;
                int y0 = 40 + r * aH;
                using (var b = new SolidBrush(r % 2 == 0 ? Color.FromArgb(252, 250, 246) : Color.FromArgb(240, 237, 232)))
                    g.FillRectangle(b, 0, y0, sheet.Width, aH);
                using (var tb = new SolidBrush(Color.FromArgb(36, 32, 30)))
                    g.DrawString(loc.Coats[id], lblF, tb, new RectangleF(4, y0, 144, aH), fmtC);

                for (int c = 0; c < aCols; c++)
                {
                    int x0 = 152 + c * aW;
                    Posture pose;
                    bool bones = c == 4;
                    if (c == 0) { pose = Moves.Idle(0.1); pose.yaw = 0.0; }
                    else if (c == 1) { pose = Moves.Locomotion(0.25, 0.25, 45); pose.yaw = -Math.PI * 0.5; }
                    else if (c == 2) { pose = Moves.Idle(0.1); pose.yaw = Math.PI; }
                    else if (c == 3) { pose = Moves.Idle(0.1); pose.yaw = -0.35; Moves.Swat(ref pose, 1, 0.34, -0.35, 0); }
                    else { pose = Moves.Idle(0.1); pose.yaw = -0.38; }

                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, aW, aH));
                    g.TranslateTransform(x0 + aW * .5f, y0 + aH * .76f);
                    g.ScaleTransform(1.08f, 1.08f);
                    cat.Draw(g, id, pose, 1.2, bones);
                    g.Restore(st);
                }
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }

    static int RunGuard(int parentPid)
    {
        try
        {
            using (var p = Process.GetProcessById(parentPid))
                p.WaitForExit();
        }
        catch (Exception) { }
        Thread.Sleep(150);
        Mutex existing;
        if (!Mutex.TryOpenExisting(MutexName, out existing))
            CursorToys.ForceRestoreSystemCursors();
        else
            existing.Dispose();
        return 0;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); }

            if (args.Length == 2 && args[0] == "--guard")
                return RunGuard(int.Parse(args[1], CultureInfo.InvariantCulture));

            if (args.Length == 2 && args[0] == "--dump-gallery")
            {
                DumpVisualGallery(args[1]);
                return 0;
            }

            bool test = args.Length == 1 && args[0] == "--test";
            bool bg = Array.IndexOf(args, "--background") >= 0;

            bool firstInstance;
            using (var mutex = new Mutex(true, test ? null : MutexName, out firstInstance))
            using (var showEvt = new EventWaitHandle(false, EventResetMode.AutoReset, test ? null : QuitEventName))
            {
                if (!test && !firstInstance)
                {
                    showEvt.Set();
                    return 0;
                }
                if (!test)
                {
                    try
                    {
                        string exe = Process.GetCurrentProcess().MainModule.FileName;
                        using (var guardProc = Process.Start(new ProcessStartInfo(exe, "--guard " + Process.GetCurrentProcess().Id)
                        {
                            UseShellExecute = false,
                            CreateNoWindow = true
                        })) { }
                    }
                    catch (Exception) { }
                }

                Application.EnableVisualStyles();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                using (var app = new DesktopCat(test ? null : showEvt, test, bg))
                {
                    Application.Run(app);
                    if (app.renderError != null) throw app.renderError;
                    if (test && app.testCount != TestFrames) return 2;
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (args.Length > 0) Console.Error.WriteLine(ex);
            else MessageBox.Show(ex.Message, "MyCursorPet 3D");
            return 1;
        }
        finally
        {
            CursorToys.Restore();
        }
    }
}
