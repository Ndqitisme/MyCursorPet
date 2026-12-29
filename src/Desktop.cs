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
// - Single click (left or right) -> Open Cat-Eared Popover Menu immediately
// - Double left-click -> Replace the menu with StudioWindow (NEVER quits the app!)
internal sealed class TrayClickRouter
{
    DateTime suppressLeftUntilUtc = DateTime.MinValue;
    public Action<Point> OpenMenu;
    public Action OpenStudio;

    public void OnLeftClick(Point pt, bool menuVisibleOrJustClosed, DateTime nowUtc)
    {
        if (menuVisibleOrJustClosed || nowUtc < suppressLeftUntilUtc) return;
        if (OpenMenu != null) OpenMenu(pt);
    }

    public void OnRightClick(Point pt, bool menuVisibleOrJustClosed)
    {
        if (menuVisibleOrJustClosed) return;
        if (OpenMenu != null) OpenMenu(pt);
    }

    public void OnDoubleClick(DateTime nowUtc, int doubleClickMs)
    {
        // Suppress trailing WM_LBUTTONUP / MouseClick after a double-click so TrayCatMenu NEVER pops over Studio!
        suppressLeftUntilUtc = nowUtc.AddMilliseconds(Math.Max(360, doubleClickMs + 140));
        if (OpenStudio != null) OpenStudio();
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
        public Point pointer, tapPoint;
        public PointF aside;
        public int press, scroll, volume, toy, disabledReactions;
        public bool grab, busy, reset, toyReaction, typed, bongoOnType, wearGlasses, sweatDrop, safeClickClearance;
        public bool hasTapPoint, leftHeld, pointerText, pointerPrecise;
        public string demo, customBubble, keyText;
        public int key;
        public bool keyHeld;
        public double time, dt, musicPeak, socialTurn, socialTilt, socialSmile, socialEar;
        public PetLookOptions look;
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
        public Action OnSurfaceReset;
        public Action OnNcDestroy;
        public OverlayHostWindow()
        {
            CreateHandle(new CreateParams
            {
                Caption = "MyCursorPet 3D Overlay",
                Style = unchecked((int)0x80000000),
                ExStyle = 0x80000 | 0x20 | 0x8 | 0x80 | 0x08000000
            });
            DesktopSense.HardenLayeredHwnd(Handle);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0082) // WM_NCDESTROY
            {
                if (OnNcDestroy != null) OnNcDestroy();
            }
            if (m.Msg == 0xff && OnRawInput != null) OnRawInput(m.LParam);
            if (DesktopSense.HandleLayeredWndProc(ref m, Handle, true, OnSurfaceReset)) return;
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
    PetLookOptions lastTrayIconLook;
    int lastNonZeroVolume = 35;
    bool firstRun, sysEventsHooked, desktopDisposed, suppressNextTrayClick, hotkeysUnregistered;
    bool renderThreadJoined = true;
    readonly bool[] hotkeyActive = new bool[Hotkeys.Last + 1];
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
    bool openingCapture;
    readonly List<Form> activeToolWindows = new List<Form>();
    readonly ManualResetEventSlim captureSyncAck = new ManualResetEventSlim(false);
    readonly AutoResetEvent overlayRaiseEvent = new AutoResetEvent(false);
    static readonly IntPtr[] EmptyHwndArray = new IntPtr[0];
    int overlayRaiseRequested;
    long petOverlayAnchorHwnd;
    volatile IntPtr[] petOverlayHandles = EmptyHwndArray;
    int captureHideRefCount;
    int scrollCaptureBusy;
    OcrPackLocator ocrPackLocator;
    OcrNeuralBackend ocrNeuralBackend;
    WinRtOcrBackend ocrWinRtBackend;
    OcrCoordinator ocrCoordinator;
    OcrLangMode ocrLangMode = OcrLangMode.Auto;
    OcrTranslationConfig ocrTranslateConfig = new OcrTranslationConfig();
    readonly PomodoroManager pomodoro = new PomodoroManager();
    readonly System.Windows.Forms.Timer companionTimer = new System.Windows.Forms.Timer();

    // Shared volatile settings read lock-free on the VSync render thread
    volatile bool paused, hidePet, yarn = true, hideFromCapture = true, laserTrail = true, toyReaction = true;
    volatile bool hideWhileTyping = true, bongoOnType = true, hideOnFullscreen = true, shrinkOnMenu = true, showBones;
    volatile bool allowSleep = true, reactSystem = true, avoidText = true, findSpace = true;
    volatile int coat = Characters.Solalion, selected = 2, opacityIdx = 4, lang, cursorToy = CursorToys.Signature;
    volatile int idleToyMode = IdleToys.Any, powerOverride = 0, studioTheme = 0;
    volatile int shadingMode = 0, outlineStyle = 0, customFurRgb = -1, customEyeRgb = -1, coatVariant = 0, customMarkRgb = -1;
    volatile int reactionMask = ReactionFlags.All;
    volatile int markerRgb = -1, markerSizeStep = 1;
    volatile bool safeClickClearance = false;
    volatile bool captureWithPet, musicDance = true, contextAware = true, eyeRest20, hydrationRem, wearGlassesManual, fullCursorPack = true;
    volatile int squadCount = 1;
    volatile bool tempExposeForCapture, fireworksRequested;
    volatile bool studioVisibleFlag;
    volatile bool trayMenuVisibleFlag;
    volatile bool yarnBallOutFlag;
    volatile int studioL, studioT, studioR, studioB;
    bool hasSavedStudioPos;
    int savedStudioX, savedStudioY;
    volatile string activeCompanionBubble = "";
    long companionBubbleUntilTicks;
    string customCursorPath = "";
    readonly CustomCursorSuite customSuite = new CustomCursorSuite();
    string savedWebhookUrl = "";

    readonly HashSet<string> seen = new HashSet<string>();
    readonly int initialDefaultCoat;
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
            if (!studio.IsDisposed && studio.RecordingHotkey != 0)
            {
                if (id == studio.RecordingHotkey)
                {
                    studio.FinishHotkeyRecordingNoChange();
                }
                else
                {
                    studio.ShowHotkeyConflictWarning();
                    ShowCompanionBubble(Locale.Get(lang).HotkeyConflictMsg, 3.5);
                }
                return;
            }
            if (id == Hotkeys.Studio) { ToggleStudio(); return; }
            if (id == Hotkeys.Pause) { TogglePause(); return; }
            if (id == Hotkeys.Snip) { LaunchSmartSnip(false); return; }
            if (id == Hotkeys.Pin) { PinManager.PinFromClipboard(lang); return; }
            if (id == Hotkeys.Ocr) { LaunchQuickOcr(); return; }
            if (id == Hotkeys.Color) { LaunchColorPicker(); return; }
            if (id == Hotkeys.Ruler) { LaunchPixelRuler(); return; }
            if (id == Hotkeys.Clipboard) { LaunchClipboardPopup(); return; }
            if (id == Hotkeys.LiveDraw) { LaunchLiveScreenDraw(); return; }
            if (id == Hotkeys.Spotlight) { ToggleSpotlight(); return; }
            if (id == Hotkeys.Magnifier) { ToggleMagnifier(); return; }
            if (id == Hotkeys.Note) { StickyNoteManager.CreateNewNote(null, lang); return; }
            if (id == Hotkeys.Zoom)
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

    PetLookOptions CurrentLook()
    {
        return PetLookOptions.Create(shadingMode, outlineStyle, customFurRgb, customEyeRgb, coatVariant, customMarkRgb);
    }

    static bool SameLook(PetLookOptions a, PetLookOptions b)
    {
        return a.SameAs(b);
    }

    bool RegisterHotkey(int id)
    {
        const uint MOD_NOREPEAT = 0x4000;
        if (Hotkeys.Key(id) == 0) { Hotkeys.Taken[id] = false; return true; }
        hotkeyActive[id] = RegisterHotKey(Handle, id, (uint)Hotkeys.Mods(id) | MOD_NOREPEAT, (uint)Hotkeys.Key(id));
        Hotkeys.Taken[id] = !hotkeyActive[id];
        return hotkeyActive[id];
    }

    void UnregisterHotkey(int id)
    {
        if (hotkeyActive[id]) UnregisterHotKey(Handle, id);
        hotkeyActive[id] = false;
    }

    void ApplyHotkey(int id, int newMods, int newKey)
    {
        int prevMods = Hotkeys.Mods(id), prevKey = Hotkeys.Key(id);
        bool ok = Hotkeys.CanAssign(id, newMods, newKey);
        if (ok)
        {
            UnregisterHotkey(id);
            Hotkeys.Set(id, newMods, newKey);
            ok = RegisterHotkey(id);
            if (!ok)
            {
                Hotkeys.Set(id, prevMods, prevKey);
                RegisterHotkey(id);
            }
        }
        if (ok) SaveOptions();
        else
        {
            studio.ShowHotkeyConflictWarning();
            ShowCompanionBubble(Locale.Get(lang).HotkeyConflictMsg, 3.5);
        }
        SyncStudio();
    }

    StudioWindow.State BuildStudioState(float monitorDpi)
    {
        return new StudioWindow.State
        {
            Coat = coat,
            Size = selected,
            Volume = effects.Volume,
            OpacityIndex = opacityIdx,
            Lang = lang,
            CursorToy = cursorToy,
            PowerOverride = powerOverride,
            IdleToyMode = idleToyMode,
            Theme = studioTheme,
            SquadCount = squadCount,
            ShadingMode = shadingMode,
            OutlineStyle = outlineStyle,
            CustomFurRgb = customFurRgb,
            CustomEyeRgb = customEyeRgb,
            CoatVariant = coatVariant,
            CustomMarkRgb = customMarkRgb,
            ReactionMask = reactionMask,
            MarkerRgb = markerRgb,
            MarkerSizeStep = markerSizeStep,
            Yarn = yarn,
            HideFromCapture = hideFromCapture,
            LaserTrail = laserTrail,
            ToyReaction = toyReaction,
            SafeClickClearance = safeClickClearance,
            HidePet = hidePet,
            FullCursorPack = fullCursorPack,
            HasCustomSuite = (!string.IsNullOrEmpty(customCursorPath) && File.Exists(customCursorPath)) || customSuite.HasAnyExplicitFile() || customSuite.HasAnyCustomHotspot(),
            HideWhileTyping = hideWhileTyping,
            BongoOnType = bongoOnType,
            HideOnFullscreen = hideOnFullscreen,
            ShrinkOnMenu = shrinkOnMenu,
            AllowSleep = allowSleep,
            AvoidText = avoidText,
            FindSpace = findSpace,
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
            Volume = effects.Volume,
            Lang = lang,
            Theme = studioTheme,
            Paused = paused,
            HidePet = hidePet,
            YarnBallOut = yarnBallOutFlag,
            Dpi = monitorDpi,
            Look = CurrentLook()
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
        if (!CursorToys.Apply(cursorToy, coat, customCursorPath, fullCursorPack, studioTheme, customSuite, test, markerRgb, markerSizeStep))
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
        PetLookOptions targetLook = CurrentLook();
        if (targetCoat == lastTrayIconCoat && SameLook(targetLook, lastTrayIconLook) && liveTrayIcon != null) return;
        try
        {
            using (var bmp = StudioWindow.RenderRoundPortrait(targetCoat, 32, targetLook))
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
                lastTrayIconLook = targetLook;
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
                bool darkNow = SnipThemePalette.DetectSystemDarkTheme();
                for (int i = 0; i < activeToolWindows.Count; i++)
                {
                    Form f = activeToolWindows[i];
                    if (f == null || f.IsDisposed) continue;
                    var ocrWin = f as OcrInteractiveForm;
                    if (ocrWin != null) ocrWin.ApplyTheme(darkNow, studioTheme);
                    var scrollWin = f as ScrollCaptureSessionForm;
                    if (scrollWin != null) scrollWin.ApplyTheme(darkNow, studioTheme);
                    var histWin = f as CaptureHistoryForm;
                    if (histWin != null) histWin.ApplyTheme(darkNow, studioTheme);
                }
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
            studio.SetTopMost(false);
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = Locale.Get(lang).CursorDialogTitle;
                dlg.Filter = "Cursor / Animation / Image (*.ani;*.gif;*.cur;*.ico;*.png)|*.ani;*.gif;*.cur;*.ico;*.png|All Files (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (!String.IsNullOrEmpty(customCursorPath) && Directory.Exists(Path.GetDirectoryName(customCursorPath)))
                    dlg.InitialDirectory = Path.GetDirectoryName(customCursorPath);
                if (dlg.ShowDialog(studio) == DialogResult.OK)
                {
                    Locale loc = Locale.Get(lang);
                    var fi = new FileInfo(dlg.FileName);
                    if (fi.Length <= 0 || fi.Length > 4L * 1024 * 1024)
                    {
                        MessageBox.Show(studio, loc.CursorEditorErrSize, loc.StudioTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    Bitmap[] testFrames = AniCursorEncoder.ExtractPreviewFrames(dlg.FileName, 48, 2);
                    bool ok = testFrames.Length > 0;
                    for (int i = 0; i < testFrames.Length; i++) testFrames[i].Dispose();
                    if (!ok)
                    {
                        MessageBox.Show(studio, loc.CursorEditorErrDecode, loc.StudioTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    customCursorPath = dlg.FileName;
                    customSuite.Normal.Path = dlg.FileName;
                    customSuite.Normal.HotXPermille = -1;
                    customSuite.Normal.HotYPermille = -1;
                    SelectCursor(CursorToys.Custom);
                }
            }
        }
        finally
        {
            if (!studio.IsDisposed) studio.SetTopMost(wasTop);
        }
    }

    void OpenCustomCursorEditor()
    {
        if (test || IsDisposed) return;
        bool wasTop = !studio.IsDisposed && studio.TopMost;
        try
        {
            if (!studio.IsDisposed) studio.SetTopMost(false);
            customSuite.Normal.Path = customCursorPath ?? customSuite.Normal.Path;
            float monDpi = GetMonitorDpi(Cursor.Position);
            bool isDark = StudioWindow.DetectDarkTheme();
            using (var dlg = new CustomCursorEditorDialog(customSuite, lang, coat, studioTheme, monDpi, isDark))
            {
                IWin32Window owner = (!studio.IsDisposed && studio.Visible) ? (IWin32Window)studio : null;
                if (dlg.ShowDialog(owner) == DialogResult.OK && dlg.ResultSuite != null)
                {
                    for (int i = 0; i < CustomCursorSuite.RoleCount; i++)
                        customSuite.Slots[i] = dlg.ResultSuite.Slots[i].Clone();
                    customCursorPath = customSuite.Normal.Path;
                    if (customSuite.HasAnyExplicitFile() || customSuite.HasAnyCustomHotspot())
                    {
                        cursorToy = CursorToys.Custom;
                        if (paused) paused = false;
                    }
                    else if (cursorToy == CursorToys.Custom)
                    {
                        cursorToy = CursorToys.Signature;
                    }
                    ApplyCursorAndSync();
                }
            }
        }
        finally
        {
            if (!studio.IsDisposed) studio.SetTopMost(wasTop);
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

    IntPtr GetPetOverlayAnchor()
    {
        return new IntPtr(Interlocked.Read(ref petOverlayAnchorHwnd));
    }

    IntPtr[] GetPetOverlayHandles()
    {
        return petOverlayHandles;
    }

    void RequestPetOverlayRaise()
    {
        Interlocked.Exchange(ref overlayRaiseRequested, 1);
        if (!desktopDisposed)
        {
            try { overlayRaiseEvent.Set(); } catch (ObjectDisposedException) { }
        }
    }

    void PublishOverlayHandles(
        IntPtr h0, IntPtr h1, IntPtr h2, IntPtr h3, IntPtr h4, IntPtr h5,
        ref IntPtr c0, ref IntPtr c1, ref IntPtr c2, ref IntPtr c3, ref IntPtr c4, ref IntPtr c5)
    {
        if (h0 == c0 && h1 == c1 && h2 == c2 && h3 == c3 && h4 == c4 && h5 == c5) return;
        c0 = h0; c1 = h1; c2 = h2; c3 = h3; c4 = h4; c5 = h5;
        int n = 0;
        IntPtr anchor = IntPtr.Zero;
        if (h0 != IntPtr.Zero) { n++; anchor = h0; }
        if (h1 != IntPtr.Zero) { n++; anchor = h1; }
        if (h2 != IntPtr.Zero) { n++; anchor = h2; }
        if (h3 != IntPtr.Zero) { n++; anchor = h3; }
        if (h4 != IntPtr.Zero) { n++; anchor = h4; }
        if (h5 != IntPtr.Zero) { n++; anchor = h5; }
        if (n == 0)
        {
            petOverlayHandles = EmptyHwndArray;
            Interlocked.Exchange(ref petOverlayAnchorHwnd, 0L);
            return;
        }
        var arr = new IntPtr[n];
        int k = 0;
        if (h0 != IntPtr.Zero) arr[k++] = h0;
        if (h1 != IntPtr.Zero) arr[k++] = h1;
        if (h2 != IntPtr.Zero) arr[k++] = h2;
        if (h3 != IntPtr.Zero) arr[k++] = h3;
        if (h4 != IntPtr.Zero) arr[k++] = h4;
        if (h5 != IntPtr.Zero) arr[k++] = h5;
        petOverlayHandles = arr;
        Interlocked.Exchange(ref petOverlayAnchorHwnd, anchor.ToInt64());
    }

    // Strict Win32 topmost stack (top -> bottom):
    // Primary Pet -> PowerOverlay -> Squad1 -> Squad2 -> LaserOverlay -> ScrollCursorOverlay (-> YarnBall when panels closed)
    // All calls pass SWP_NOSIZE|SWP_NOMOVE|SWP_NOREDRAW|SWP_NOACTIVATE|SWP_NOSENDCHANGING (0x041B): zero focus steal & zero flicker.
    static void RaiseOverlayStack(
        IntPtr petHwnd, bool petVisible,
        PowerOverlay powerOverlay,
        SquadMemberOverlay squad1, SquadMemberOverlay squad2,
        LaserOverlay laserOverlay, ScrollCursorOverlay scrollOverlay,
        YarnBall yarnBall, bool allowYarnOnTop)
    {
        IntPtr prev = IntPtr.Zero;
        if (petVisible && petHwnd != IntPtr.Zero)
        {
            SetWindowPos(petHwnd, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
            prev = petHwnd;
        }
        if (powerOverlay != null && powerOverlay.Active && powerOverlay.Handle != IntPtr.Zero)
        {
            if (prev != IntPtr.Zero) powerOverlay.RaiseBehind(prev);
            else powerOverlay.RaiseTopMost();
            prev = powerOverlay.Handle;
        }
        if (squad1 != null && squad1.Active && squad1.Handle != IntPtr.Zero)
        {
            if (prev != IntPtr.Zero) squad1.RaiseBehind(prev);
            else squad1.RaiseTopMost();
            prev = squad1.Handle;
        }
        if (squad2 != null && squad2.Active && squad2.Handle != IntPtr.Zero)
        {
            if (prev != IntPtr.Zero) squad2.RaiseBehind(prev);
            else squad2.RaiseTopMost();
            prev = squad2.Handle;
        }
        if (laserOverlay != null && laserOverlay.Active && laserOverlay.Handle != IntPtr.Zero)
        {
            if (prev != IntPtr.Zero) laserOverlay.RaiseBehind(prev);
            else laserOverlay.Raise();
            prev = laserOverlay.Handle;
        }
        if (scrollOverlay != null && scrollOverlay.Active && scrollOverlay.Handle != IntPtr.Zero)
        {
            if (prev != IntPtr.Zero) scrollOverlay.RaiseBehind(prev);
            else scrollOverlay.Raise();
            prev = scrollOverlay.Handle;
        }
        if (yarnBall != null && yarnBall.Present)
        {
            if (allowYarnOnTop)
            {
                if (prev != IntPtr.Zero) yarnBall.RaiseBehind(prev);
                else yarnBall.Raise();
            }
            else
            {
                yarnBall.DemoteBelowTopMost();
            }
        }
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
            RequestPetOverlayRaise();
            return;
        }
        Point pt = Cursor.Position;
        Screen[] allScreens = Screen.AllScreens;
        Rectangle[] allWorks = new Rectangle[allScreens.Length];
        for (int i = 0; i < allScreens.Length; i++) allWorks[i] = allScreens[i].WorkingArea;
        float monDpi = GetMonitorDpi(pt);
        Rectangle work = Screen.FromPoint(pt).WorkingArea;
        studio.OpenPositioned(pt, work, BuildStudioState(monDpi), hasSavedStudioPos, savedStudioX, savedStudioY, allWorks, GetMonitorDpi);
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
                eyeRest20 ? 1 : 0, hydrationRem ? 1 : 0, wearGlassesManual ? 1 : 0, fullCursorPack ? 1 : 0, bongoOnType ? 1 : 0,
                shadingMode, outlineStyle, customFurRgb, customEyeRgb, reactionMask,
                Hotkeys.Mods(Hotkeys.Pause), Hotkeys.Key(Hotkeys.Pause), markerRgb, markerSizeStep, safeClickClearance ? 1 : 0,
                avoidText ? 1 : 0, findSpace ? 1 : 0, coatVariant, customMarkRgb
            };
            string[] parts = new string[nums.Length];
            for (int i = 0; i < nums.Length; i++)
                parts[i] = nums[i].ToString(CultureInfo.InvariantCulture);
            string line1 = String.Join(",", parts);
            string line2 = (customCursorPath ?? "").Replace("\r", "").Replace("\n", "").Trim();
            string line3 = (savedWebhookUrl ?? "").Replace("\r", "").Replace("\n", "").Trim();
            string roleLines = Hotkeys.Serialize();
            if (roleLines != "") roleLines += Environment.NewLine;
            string ocrLines = SerializeOcrOptionLines();
            if (ocrLines != "") roleLines += ocrLines + Environment.NewLine;
            if (hasSavedStudioPos)
                roleLines += "studio_pos=" + savedStudioX.ToString(CultureInfo.InvariantCulture) + "," + savedStudioY.ToString(CultureInfo.InvariantCulture) + Environment.NewLine;
            roleLines += customSuite.SerializeLines();
            string body = String.IsNullOrEmpty(line2) && String.IsNullOrEmpty(line3) && String.IsNullOrEmpty(roleLines)
                ? line1
                : line1 + Environment.NewLine + line2 + Environment.NewLine + line3 +
                  (String.IsNullOrEmpty(roleLines) ? "" : (Environment.NewLine + roleLines.TrimEnd('\r', '\n')));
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

    internal static int MigrateReactionMask(int rawMask, bool isLegacy8Bit)
    {
        return ReactionFlags.MigrateLegacyMask(rawMask, isLegacy8Bit);
    }

    internal static void StepStudioDragOutGuard(bool inputBlocked, bool leftHeldNow, int rawEdge,
        ref bool leftDownIgnored, out int effEdge, out bool effLeftHeld)
    {
        if (inputBlocked)
        {
            leftDownIgnored = leftHeldNow;
            effEdge = 0;
            effLeftHeld = false;
            return;
        }
        if (leftDownIgnored)
        {
            effEdge = rawEdge & ~1;
            effLeftHeld = false;
            if (!leftHeldNow) leftDownIgnored = false;
            return;
        }
        effEdge = rawEdge;
        effLeftHeld = leftHeldNow;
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
                    if (TryReadInt(parts, 2, out v) && v >= 0 && v <= 100) volume = v;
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
                    if (TryReadInt(parts, 18, out v) && v >= 0 && v < Characters.PowerOverrideCount) powerOverride = v;
                    if (TryReadInt(parts, 19, out v) && v >= 0 && v < 3) studioTheme = v;
                    if (TryReadInt(parts, 20, out v)) captureWithPet = v != 0;
                    if (TryReadInt(parts, 21, out v) && v >= 1 && v <= 3) squadCount = v;
                    if (TryReadInt(parts, 22, out v)) musicDance = v != 0;
                    if (TryReadInt(parts, 23, out v)) contextAware = v != 0;
                    if (TryReadInt(parts, 24, out v)) eyeRest20 = v != 0;
                    if (TryReadInt(parts, 25, out v)) hydrationRem = v != 0;
                    if (TryReadInt(parts, 26, out v)) wearGlassesManual = v != 0;
                    if (TryReadInt(parts, 27, out v)) fullCursorPack = v != 0;
                    if (TryReadInt(parts, 28, out v)) bongoOnType = v != 0;
                    if (TryReadInt(parts, 29, out v) && v >= 0 && v <= 2) shadingMode = v;
                    if (TryReadInt(parts, 30, out v) && v >= 0 && v <= 3) outlineStyle = v;
                    if (TryReadInt(parts, 31, out v) && (v == -1 || (v >= 0 && v <= 0xFFFFFF))) customFurRgb = v;
                    if (TryReadInt(parts, 32, out v) && (v == -1 || (v >= 0 && v <= 0xFFFFFF))) customEyeRgb = v;
                    bool legacy8BitMask = parts.Length <= 41;
                    int maxMaskVal = legacy8BitMask ? 0xFF : ReactionFlags.All;
                    if (TryReadInt(parts, 33, out v) && v >= 0 && v <= maxMaskVal)
                    {
                        reactionMask = MigrateReactionMask(v, legacy8BitMask);
                        yarn = (reactionMask & ReactionFlags.DragYarn) != 0;
                        reactSystem = (reactionMask & (ReactionFlags.VolumeCall | ReactionFlags.BusySpin)) != 0;
                    }
                    else
                    {
                        int rm = ReactionFlags.All;
                        if (!yarn) rm &= ~ReactionFlags.DragYarn;
                        if (!reactSystem) rm &= ~(ReactionFlags.VolumeCall | ReactionFlags.BusySpin);
                        reactionMask = rm;
                    }
                    // Settings saved before every hotkey became editable hold only this one; 7 + C was its default.
                    int hkM, hkV;
                    if (TryReadInt(parts, 34, out hkM) && TryReadInt(parts, 35, out hkV) && !(hkM == 7 && hkV == 'C') &&
                        Hotkeys.CanAssign(Hotkeys.Pause, hkM, hkV))
                        Hotkeys.Set(Hotkeys.Pause, hkM, hkV);
                    if (TryReadInt(parts, 36, out v) && (v == -1 || (v >= 0 && v <= 0xFFFFFF))) markerRgb = v;
                    if (TryReadInt(parts, 37, out v) && v >= 0 && v <= 2) markerSizeStep = v;
                    if (TryReadInt(parts, 38, out v)) safeClickClearance = v != 0;
                    if (TryReadInt(parts, 39, out v)) avoidText = v != 0;
                    if (TryReadInt(parts, 40, out v)) findSpace = v != 0;
                    if (TryReadInt(parts, 41, out v) && v >= 0 && v < Characters.CoatVariantCount) coatVariant = v;
                    if (TryReadInt(parts, 42, out v) && (v == -1 || (v >= 0 && v <= 0xFFFFFF))) customMarkRgb = v;

                    for (int li = 3; li < lines.Length; li++)
                    {
                        string trimmedLine = lines[li].Trim();
                        if (!TryParseOcrOptionLine(trimmedLine) && !TryParseStudioOptionLine(trimmedLine) && !Hotkeys.TryParseLine(trimmedLine))
                            customSuite.TryParseLine(trimmedLine);
                    }

                    if (lines.Length >= 2)
                    {
                        string p = lines[1].Trim();
                        if (File.Exists(p)) { customCursorPath = p; if (!customSuite.Normal.HasFile) customSuite.Normal.Path = p; }
                        else if (customSuite.Normal.HasFile) customCursorPath = customSuite.Normal.Path;
                        else if (cursorToy == CursorToys.Custom && !customSuite.HasAnyExplicitFile() && !customSuite.HasAnyCustomHotspot()) cursorToy = CursorToys.Signature;
                    }
                    else if (cursorToy == CursorToys.Custom && !customSuite.HasAnyExplicitFile() && !customSuite.HasAnyCustomHotspot()) cursorToy = CursorToys.Signature;
                    if (lines.Length >= 3) savedWebhookUrl = lines[2].Trim();
                }
            }
            catch (Exception) { }
        }
        if (volume > 0) lastNonZeroVolume = volume;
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
        trayClickTimer.Tick += delegate { trayClickTimer.Stop(); trayCatMenu.TakeFocus(); };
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
                trayCatMenu.TakeFocus();
            }
            else if (e.Button == MouseButtons.Left)
            {
                if (trayCatMenu.Visible) trayCatMenu.CloseMenu();
                trayRouter.OnLeftClick(Cursor.Position, skip, DateTime.UtcNow);
                trayClickTimer.Stop();
                trayClickTimer.Start();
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
        trayCatMenu.VisibleChanged += delegate
        {
            trayMenuVisibleFlag = trayCatMenu.Visible;
            if (yarnBallOutFlag) RequestPetOverlayRaise();
        };
        trayCatMenu.TogglePauseRequested += delegate { TogglePause(); };
        trayCatMenu.CoatPicked += id => { SelectCoat(id); };
        trayCatMenu.ThrowYarnRequested += delegate { EnqueueToggleYarn(); };
        trayCatMenu.ToggleHidePetRequested += delegate { SetHidePetMode(!hidePet); };
        trayCatMenu.SizePicked += id => { selected = id; SaveOptions(); SyncStudio(); };
        trayCatMenu.ToggleSoundRequested += delegate
        {
            bool turningOn = effects.Volume <= 0;
            int nextVol = turningOn ? Math.Max(10, lastNonZeroVolume) : 0;
            if (effects.Volume > 0) lastNonZeroVolume = effects.Volume;
            effects.SetVolume(nextVol);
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

        studio.VisibleChanged += delegate
        {
            studioVisibleFlag = studio.Visible;
            UpdateStudioBounds(studio.Bounds);
            if (yarnBallOutFlag) RequestPetOverlayRaise();
        };
        studio.Move += delegate { UpdateStudioBounds(studio.Bounds); };
        studio.Resize += delegate { UpdateStudioBounds(studio.Bounds); };
        studio.GetPetOverlayAnchor = GetPetOverlayAnchor;
        studio.GetPetOverlayHandles = GetPetOverlayHandles;
        studio.RequestPetOverlayRaise = RequestPetOverlayRaise;
        trayCatMenu.GetPetOverlayAnchor = GetPetOverlayAnchor;
        trayCatMenu.GetPetOverlayHandles = GetPetOverlayHandles;
        trayCatMenu.RequestPetOverlayRaise = RequestPetOverlayRaise;

        effects = new Effects(test);
        studio.CoatPicked += id => { SelectCoat(id); };
        studio.CursorPicked += id => { SelectCursor(id); };
        studio.CustomCursorRequested += delegate { PickCustomCursor(); };
        studio.AdvancedCursorRequested += delegate { OpenCustomCursorEditor(); };
        studio.FullCursorPackToggled += delegate { fullCursorPack = !fullCursorPack; ApplyCursorAndSync(); };
        studio.LaserTrailToggled += delegate { laserTrail = !laserTrail; SaveOptions(); SyncStudio(); };
        studio.ToyReactionToggled += delegate { toyReaction = !toyReaction; SaveOptions(); SyncStudio(); };
        studio.SafeClearanceToggled += delegate { safeClickClearance = !safeClickClearance; SaveOptions(); SyncStudio(); };
        studio.HidePetToggled += delegate { SetHidePetMode(!hidePet); };
        studio.ThrowYarnRequested += delegate { EnqueueToggleYarn(); };
        studio.ShowBonesToggled += delegate { showBones = !showBones; SaveOptions(); SyncStudio(); };
        studio.ActionPicked += act => { if (!paused && !hidePet) EnqueueDemo(act); };
        studio.SizePicked += id => { selected = id; SaveOptions(); SyncStudio(); };
        studio.PowerOverridePicked += id => { powerOverride = id; SaveOptions(); SyncStudio(); };
        studio.IdleToyPicked += id => { idleToyMode = id; SaveOptions(); SyncStudio(); };
        studio.ThemePicked += id => { studioTheme = id; ApplyCursorAndSync(); };
        studio.ShadingChanged += m => { shadingMode = Math.Max(0, Math.Min(2, m)); SaveOptions(); SyncStudio(); ScheduleTrayIconRefresh(); };
        studio.OutlineChanged += o => { outlineStyle = Math.Max(0, Math.Min(3, o)); SaveOptions(); SyncStudio(); ScheduleTrayIconRefresh(); };
        studio.CoatVariantChanged += v => { coatVariant = Math.Max(0, Math.Min(Characters.CoatVariantCount - 1, v)); SaveOptions(); SyncStudio(); ScheduleTrayIconRefresh(); };
        studio.CustomFurChanged += rgb => { customFurRgb = rgb < 0 ? -1 : (rgb & 0xFFFFFF); SaveOptions(); SyncStudio(); ScheduleTrayIconRefresh(); };
        studio.CustomMarkChanged += rgb => { customMarkRgb = rgb < 0 ? -1 : (rgb & 0xFFFFFF); SaveOptions(); SyncStudio(); ScheduleTrayIconRefresh(); };
        studio.CustomEyeChanged += rgb => { customEyeRgb = rgb < 0 ? -1 : (rgb & 0xFFFFFF); SaveOptions(); SyncStudio(); ScheduleTrayIconRefresh(); };
        studio.ReactionToggled += bit =>
        {
            reactionMask = (reactionMask ^ bit) & ReactionFlags.All;
            yarn = (reactionMask & ReactionFlags.DragYarn) != 0;
            reactSystem = (reactionMask & (ReactionFlags.VolumeCall | ReactionFlags.BusySpin)) != 0;
            SaveOptions();
            SyncStudio();
        };
        studio.ReactionsResetRequested += delegate
        {
            reactionMask = ReactionFlags.All;
            yarn = true;
            reactSystem = true;
            SaveOptions();
            SyncStudio();
        };
        studio.VolumeLiveChanged += vol =>
        {
            int v = Math.Max(0, Math.Min(100, vol));
            if (v > 0) lastNonZeroVolume = v;
            effects.SetVolume(v);
        };
        studio.VolumeChanged += vol =>
        {
            int v = Math.Max(0, Math.Min(100, vol));
            if (v > 0) lastNonZeroVolume = v;
            effects.SetVolume(v);
            SaveOptions();
            SyncStudio();
            if (!paused && !hidePet && v > 0) EnqueueDemo("meow");
        };
        studio.VolumeMuteToggled += delegate
        {
            bool turningOn = effects.Volume <= 0;
            if (!turningOn) lastNonZeroVolume = effects.Volume;
            int nextVol = turningOn ? Math.Max(10, lastNonZeroVolume) : 0;
            effects.SetVolume(nextVol);
            SaveOptions();
            SyncStudio();
            if (turningOn && !paused && !hidePet) EnqueueDemo("meow");
        };
        studio.HotkeyChanged += ApplyHotkey;
        studio.MarkerRgbChanged += rgb => { markerRgb = rgb < 0 ? -1 : (rgb & 0xFFFFFF); ApplyCursorAndSync(); };
        studio.MarkerSizeChanged += step => { markerSizeStep = Math.Max(0, Math.Min(2, step)); ApplyCursorAndSync(); };
        studio.OpacityPicked += idx => { opacityIdx = idx; SaveOptions(); SyncStudio(); };
        studio.YarnToggled += delegate
        {
            yarn = !yarn;
            if (yarn) reactionMask |= ReactionFlags.DragYarn;
            else reactionMask &= ~ReactionFlags.DragYarn;
            SaveOptions();
            SyncStudio();
        };
        studio.CaptureHideToggled += delegate { hideFromCapture = !hideFromCapture; SaveOptions(); SyncStudio(); };
        studio.HideTypingToggled += delegate { hideWhileTyping = !hideWhileTyping; SaveOptions(); SyncStudio(); };
        studio.BongoOnTypeToggled += delegate { bongoOnType = !bongoOnType; SaveOptions(); SyncStudio(); };
        studio.HideFullscreenToggled += delegate { hideOnFullscreen = !hideOnFullscreen; SaveOptions(); SyncStudio(); };
        studio.ShrinkMenuToggled += delegate { shrinkOnMenu = !shrinkOnMenu; SaveOptions(); SyncStudio(); };
        studio.AllowSleepToggled += delegate { allowSleep = !allowSleep; SaveOptions(); SyncStudio(); };
        studio.AvoidTextToggled += delegate { avoidText = !avoidText; SaveOptions(); SyncStudio(); };
        studio.FindSpaceToggled += delegate { findSpace = !findSpace; SaveOptions(); SyncStudio(); };
        studio.ReactSystemToggled += delegate
        {
            reactSystem = !reactSystem;
            if (reactSystem) reactionMask |= (ReactionFlags.VolumeCall | ReactionFlags.BusySpin);
            else reactionMask &= ~(ReactionFlags.VolumeCall | ReactionFlags.BusySpin);
            SaveOptions();
            SyncStudio();
        };
        studio.StartLoginToggled += delegate { DesktopSense.SetStartAtLogin(!DesktopSense.GetStartAtLogin()); SyncStudio(); };
        studio.LangPicked += id =>
        {
            lang = id;
            if (ocrCoordinator != null) ocrCoordinator.UiLangId = lang;
            SaveOptions();
            SyncStudio();
        };
        studio.PositionCommitted += (sx, sy) =>
        {
            hasSavedStudioPos = true;
            savedStudioX = sx;
            savedStudioY = sy;
            SaveOptions();
        };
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
        PinManager.OnOcrRequested = bmp => { OpenOcrInteractive(bmp, false, false); };
        PinManager.OnTranslateRequested = bmp => { OpenOcrInteractive(bmp, true, false); };
        StickyNoteManager.OnTaskCheckedFireworks = delegate
        {
            fireworksRequested = true;
            if (!paused && !hidePet) EnqueueDemo("victoryDance");
        };
        pomodoro.OnPetReminder = delegate(string act, string msg)
        {
            if (act == "victoryDance") fireworksRequested = true;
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
            ocrPackLocator = new OcrPackLocator();
            ocrNeuralBackend = new OcrNeuralBackend(ocrPackLocator);
            ocrWinRtBackend = new WinRtOcrBackend(lang);
            ocrCoordinator = new OcrCoordinator(ocrWinRtBackend, ocrNeuralBackend, ocrPackLocator, lang);
            companionTimer.Interval = 1000;
            companionTimer.Tick += delegate
            {
                pomodoro.Tick(1.0, lang);
                if (studio.Visible && pomodoro.Phase != PomodoroPhase.Off) SyncStudio();
            };
            companionTimer.Start();
        }

        LoadOptions();
        if (ocrCoordinator != null) ocrCoordinator.UiLangId = lang;
        initialDefaultCoat = coat;
        tray.Visible = !test;

        Shown += delegate
        {
            Hide();
            if (!test)
            {
                for (int id = 1; id <= Hotkeys.Last; id++) RegisterHotkey(id);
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
                DesktopSense.OverlayCloseRequested = delegate { SafeBeginInvoke(new Action(Close)); };
                var warmUp = new System.Windows.Forms.Timer { Interval = 2500 }; // after the pet has settled on screen
                warmUp.Tick += delegate { warmUp.Dispose(); if (!desktopDisposed && !IsDisposed) trayCatMenu.Prepare(BuildMenuState(GetMonitorDpi(Cursor.Position))); };
                warmUp.Start();
                CursorToys.ForceRestoreSystemCursors(); // cursors left behind by a killed session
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

        FormClosing += (s, e) =>
        {
            // The shutdown can still be cancelled; when it goes ahead FormClosed and Dispose clean up.
            if (e.CloseReason == CloseReason.WindowsShutDown) return;
            if (!studio.IsDisposed) studio.CommitPendingPosition();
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
            PinManager.OnOcrRequested = null;
            PinManager.OnTranslateRequested = null;
            StickyNoteManager.OnTaskCheckedFireworks = null;
        };

        FormClosed += delegate
        {
            DesktopSense.OverlayCloseRequested = null;
            CursorToys.Restore(); // before the join below, which can take up to 2.5 s
            StopRenderThread();
            GifRecorderForm.WaitForExport(15000);
        };
    }

    void UnregisterAllHotkeysSafe()
    {
        if (hotkeysUnregistered || !IsHandleCreated) return;
        hotkeysUnregistered = true;
        for (int id = 1; id <= Hotkeys.Last; id++) UnregisterHotkey(id);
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
        if (openingCapture) return true;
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

    string SerializeOcrOptionLines()
    {
        var lines = new List<string>(4);
        if (ocrLangMode != OcrLangMode.Auto)
            lines.Add("ocr_lang=" + ((int)ocrLangMode).ToString(CultureInfo.InvariantCulture));
        if (ocrTranslateConfig != null)
        {
            if (ocrTranslateConfig.UserConsented)
                lines.Add("ocr_tr_consent=1");
            string defaultTarget = OcrTranslationConfig.DefaultTargetForUiLang(lang);
            if (!string.IsNullOrEmpty(ocrTranslateConfig.TargetLangCode)
                && !string.Equals(ocrTranslateConfig.TargetLangCode, defaultTarget, StringComparison.OrdinalIgnoreCase))
                lines.Add("ocr_tr_target=" + ocrTranslateConfig.TargetLangCode.Replace("\r", "").Replace("\n", "").Trim());
            if (!string.IsNullOrEmpty(ocrTranslateConfig.CustomEndpointUrl))
                lines.Add("ocr_tr_endpoint=" + ocrTranslateConfig.CustomEndpointUrl.Replace("\r", "").Replace("\n", "").Trim());
        }
        return lines.Count > 0 ? String.Join(Environment.NewLine, lines.ToArray()) : "";
    }

    bool TryParseOcrOptionLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return false;
        if (line.StartsWith("ocr_lang=", StringComparison.Ordinal))
        {
            int v;
            if (Int32.TryParse(line.Substring(9).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) && v >= 0 && v <= 3)
                ocrLangMode = (OcrLangMode)v;
            return true;
        }
        if (line.StartsWith("ocr_tr_consent=", StringComparison.Ordinal))
        {
            ocrTranslateConfig.UserConsented = (line.Substring(15).Trim() == "1");
            return true;
        }
        if (line.StartsWith("ocr_tr_target=", StringComparison.Ordinal))
        {
            string t = line.Substring(14).Trim();
            if (t.Length >= 2 && t.Length <= 16) ocrTranslateConfig.TargetLangCode = t;
            return true;
        }
        if (line.StartsWith("ocr_tr_endpoint=", StringComparison.Ordinal))
        {
            string ep = line.Substring(16).Trim();
            if (ep.Length == 0)
            {
                ocrTranslateConfig.CustomEndpointUrl = "";
            }
            else
            {
                Uri u;
                if (Uri.TryCreate(ep, UriKind.Absolute, out u))
                {
                    bool isHttps = string.Equals(u.Scheme, "https", StringComparison.OrdinalIgnoreCase);
                    bool isLocalHttp = string.Equals(u.Scheme, "http", StringComparison.OrdinalIgnoreCase)
                        && (string.Equals(u.Host, "localhost", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(u.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase));
                    if (isHttps || isLocalHttp)
                        ocrTranslateConfig.CustomEndpointUrl = ep;
                }
            }
            return true;
        }
        return false;
    }

    bool TryParseStudioOptionLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return false;
        if (line.StartsWith("studio_pos=", StringComparison.Ordinal))
        {
            string[] xy = line.Substring(11).Split(',');
            int sx, sy;
            if (xy.Length == 2
                && Int32.TryParse(xy[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out sx)
                && Int32.TryParse(xy[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out sy))
            {
                hasSavedStudioPos = true;
                savedStudioX = sx;
                savedStudioY = sy;
            }
            return true;
        }
        return false;
    }

    OcrPackStatus GetOcrPackStatusLive()
    {
        if (ocrNeuralBackend != null) return ocrNeuralBackend.GetPackStatus();
        if (ocrPackLocator != null) return ocrPackLocator.GetStatus();
        return OcrPackStatus.CreateDefaultPaths();
    }

    OcrPackStatus RescanOcrPackLive()
    {
        if (ocrNeuralBackend != null) return ocrNeuralBackend.Rescan();
        if (ocrPackLocator != null) return ocrPackLocator.Rescan();
        return OcrPackStatus.CreateDefaultPaths();
    }

    void OpenOcrFolderLive()
    {
        if (ocrNeuralBackend != null) ocrNeuralBackend.OpenOcrFolder();
        else if (ocrPackLocator != null) ocrPackLocator.OpenOcrFolder();
        else OcrCoordinator.OpenDefaultOcrFolder();
    }

    OcrTranslationConfig GetEffectiveTranslateConfig()
    {
        OcrTranslationConfig cfg = ocrTranslateConfig != null ? ocrTranslateConfig.Clone() : new OcrTranslationConfig();
        if (string.IsNullOrEmpty(cfg.TargetLangCode))
            cfg.TargetLangCode = OcrTranslationConfig.DefaultTargetForUiLang(lang);
        return cfg;
    }

    void ApplyAndSaveTranslateConfig(OcrTranslationConfig cfg)
    {
        if (cfg == null) return;
        ocrTranslateConfig = cfg.Clone();
        SaveOptions();
    }

    SnipCallbacks BuildSnipCallbacks(SnipOverlayFormV2 ownerForm)
    {
        return new SnipCallbacks
        {
            RequestOcrAsync = delegate(Bitmap bmp, OcrLangMode mode, Action<OcrDocumentResult> done)
            {
                if (ocrCoordinator != null)
                {
                    ocrCoordinator.UiLangId = lang;
                    ocrCoordinator.RecognizeAsync(bmp, mode, done, this);
                }
                else if (bmp != null)
                {
                    bmp.Dispose();
                }
            },
            RequestTranslateAsync = delegate(OcrDocumentResult doc, string targetLang, Action<OcrDocumentResult> done)
            {
                OcrTranslationConfig cfg = GetEffectiveTranslateConfig();
                if (!string.IsNullOrEmpty(targetLang)) cfg.TargetLangCode = targetLang;
                if (!QuickTranslateClient.CanSendNetworkRequest(cfg))
                {
                    if (done != null) done(doc);
                    return;
                }
                QuickTranslateClient.TranslateDocumentAsync(doc, cfg, lang, delegate(OcrDocumentResult tr, string err)
                {
                    if (done != null) done(tr ?? doc);
                }, this);
            },
            RequestOpenOcrFolder = delegate { OpenOcrFolderLive(); },
            RequestRescanOcrPack = delegate { return RescanOcrPackLive(); },
            QueryOcrPackStatus = delegate { return GetOcrPackStatusLive(); },
            GetTranslationConfig = delegate { return GetEffectiveTranslateConfig(); },
            SaveTranslationConfig = delegate(OcrTranslationConfig cfg) { ApplyAndSaveTranslateConfig(cfg); },
            RequestQrShare = delegate(Bitmap bmp, string fname) { LaunchQrShare(bmp, fname); },
            RequestGifRecord = delegate(Rectangle rect) { LaunchGifRecorder(rect); },
            RequestScrollCapture = delegate(Rectangle rect) { LaunchScrollingCapture(rect); },
            RequestPinBitmap = delegate(Bitmap bmp, Point screenPt)
            {
                if (bmp == null) return;
                try
                {
                    PinManager.PinBitmap(bmp, screenPt, lang);
                    DailyStats.RecordCapture();
                }
                finally { bmp.Dispose(); }
            },
            RequestPinStickyNote = delegate(string noteText) { StickyNoteManager.CreateNewNote(noteText, lang); },
            RequestToggleIncludePet = delegate
            {
                captureWithPet = !captureWithPet;
                SaveOptions();
                SyncStudio();
                if (ownerForm != null && !ownerForm.IsDisposed) ownerForm.SetIncludePetInCapture(captureWithPet);
            },
            PlayShutterSound = delegate { effects.Play("tap"); }
        };
    }

    SnipOverlayFormV2 CreateWiredSnipOverlay(Bitmap frozen, Rectangle vBounds, List<SnipWindowEntry> wins, bool editExisting)
    {
        var form = new SnipOverlayFormV2(frozen, vBounds, wins, lang, coat, studioTheme, captureWithPet, editExisting, null);
        form.ToolbarRenderer = SnipToolbarRenderer.Render;
        form.TooltipRenderer = SnipToolbarRenderer.DrawTooltip;
        form.Callbacks = BuildSnipCallbacks(form);
        form.OnInOverlayOcrRequested = delegate(SnipOverlayFormV2 overlay, Bitmap cropBmp, bool startTranslate)
        {
            // The editor stays: its picture and annotations may not be saved anywhere yet.
            if (editExisting) overlay.ExitOcrMode();
            else if (overlay != null && !overlay.IsDisposed) overlay.Close();
            OpenOcrInteractive(cropBmp, startTranslate, false);
        };
        return form;
    }

    Bitmap CaptureScreenForTool(out Rectangle vBounds, out List<SnipWindowEntry> winHierarchy)
    {
        // Flush any just-hidden Studio/Tray windows cleanly before BitBlt.
        // A second capture shortcut waiting in the queue must not open an overlay inside this one.
        openingCapture = true;
        try { Application.DoEvents(); DesktopSense.DwmFlush(); }
        catch (Exception) { }
        finally { openingCapture = false; }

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
            winHierarchy = SnipWindowSnapper.CaptureWindowHierarchy(Handle);
            return SnipOverlayFormV2.CaptureVirtualScreen(out vBounds);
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
            List<SnipWindowEntry> wins;
            frozen = CaptureScreenForTool(out vb, out wins);
            SnipOverlayFormV2 form = CreateWiredSnipOverlay(frozen, vb, wins, false);
            frozen = null; // ownership transferred to form
            TrackCaptureOverlay(form);
            form.Show();
            form.Activate();
            if (startGifAfterSelect)
                ShowCompanionBubble(SnipUiStrings.ForLang(lang).TipActionGif, 3.0);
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
            SnipOverlayFormV2 form = CreateWiredSnipOverlay(existing, new Rectangle(0, 0, existing.Width, existing.Height), null, true);
            existing = null;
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
            List<SnipWindowEntry> wins;
            frozen = CaptureScreenForTool(out vb, out wins);
            SnipOverlayFormV2 form = CreateWiredSnipOverlay(frozen, vb, wins, false);
            frozen = null;
            TrackCaptureOverlay(form);
            form.Show();
            form.Activate();
            ShowCompanionBubble(SnipUiStrings.ForLang(lang).TipActionOcr, 3.0);
        }
        catch (Exception)
        {
            if (frozen != null) frozen.Dispose();
        }
    }

    void OpenOcrInteractive(Bitmap bmp, bool startTranslate, bool autoCopyOnOpen)
    {
        if (bmp == null) return;
        if (test || IsDisposed) { bmp.Dispose(); return; }

        if (ocrCoordinator == null)
        {
            ocrPackLocator = new OcrPackLocator();
            ocrNeuralBackend = new OcrNeuralBackend(ocrPackLocator);
            ocrWinRtBackend = new WinRtOcrBackend(lang);
            ocrCoordinator = new OcrCoordinator(ocrWinRtBackend, ocrNeuralBackend, ocrPackLocator, lang);
        }
        ocrCoordinator.UiLangId = lang;

        // Lightweight per-window coordinator sharing stateless/thread-safe backends so concurrent OCR windows never starve each other (GD5 isolation).
        var windowCoordinator = new OcrCoordinator(ocrWinRtBackend, ocrNeuralBackend, ocrPackLocator, lang);

        Bitmap scanClone = null;
        OcrInteractiveForm dlg = null;
        try
        {
            scanClone = new Bitmap(bmp);
            dlg = new OcrInteractiveForm(
                sourceImage: bmp,
                initialResult: null,
                initialLangMode: ocrLangMode,
                uiLangId: lang,
                isDarkTheme: SnipThemePalette.DetectSystemDarkTheme(),
                studioTheme: studioTheme,
                dpi: GetMonitorDpi(Cursor.Position),
                packStatus: GetOcrPackStatusLive(),
                autoCopyOnOpen: autoCopyOnOpen,
                onLanguageChanged: null,
                onTranslateRequested: null,
                onPinStickyNote: noteTxt => { StickyNoteManager.CreateNewNote(noteTxt, lang); },
                onOpenOcrFolder: delegate { OpenOcrFolderLive(); },
                onRescanOcrPack: delegate { return RescanOcrPackLive(); },
                translationConfig: GetEffectiveTranslateConfig(),
                onSaveTranslationConfig: cfg => { ApplyAndSaveTranslateConfig(cfg); },
                coordinator: windowCoordinator);
        }
        catch (Exception)
        {
            if (scanClone != null) scanClone.Dispose();
            throw;
        }
        finally
        {
            bmp.Dispose();
        }

        dlg.SidePanelControl.LanguageModeChanged += delegate(OcrLangMode mode)
        {
            ocrLangMode = mode;
            SaveOptions();
        };
        dlg.SetScanning(true);
        TrackToolWindow(dlg);
        dlg.Show();
        dlg.Activate();

        windowCoordinator.RecognizeAsync(scanClone, ocrLangMode, delegate(OcrDocumentResult res)
        {
            if (dlg.IsDisposed) return;
            if (res != null && res.HasText) DailyStats.RecordOcr();
            dlg.ApplyResult(res, GetOcrPackStatusLive());
            if (startTranslate && res != null && res.HasText)
                dlg.RequestTranslate();
        }, dlg);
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
        ShowQrShare(bytes, "image/png", fileName);
    }

    // Sends the saved file as it is: re-encoding would reduce a recording to its first frame.
    void LaunchQrShareFile(string path)
    {
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); } catch (IOException) { return; }
        string ext = Path.GetExtension(path).ToLowerInvariant();
        ShowQrShare(bytes, ext == ".gif" ? "image/gif" : ext == ".jpg" || ext == ".jpeg" ? "image/jpeg" : "image/png", Path.GetFileName(path));
    }

    void ShowQrShare(byte[] bytes, string mime, string fileName)
    {
        var dlg = new QrShareDialog(bytes, mime, fileName, lang, savedWebhookUrl, url => { savedWebhookUrl = url; SaveOptions(); });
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
        if (test || IsDisposed) return;
        if (Interlocked.CompareExchange(ref scrollCaptureBusy, 1, 0) != 0) return;

        int petHideApplied = 0;
        int petExposeApplied = 0;
        Action<bool> setPetHidden = delegate(bool hide)
        {
            bool canWaitRender = renderThread != null && renderThread.IsAlive && !paused && !hidePet;
            if (hide)
            {
                if (captureWithPet)
                {
                    if (hideFromCapture && Interlocked.CompareExchange(ref petExposeApplied, 1, 0) == 0)
                    {
                        captureSyncAck.Reset();
                        tempExposeForCapture = true;
                        if (canWaitRender)
                        {
                            captureSyncAck.Wait(140);
                            try { DesktopSense.DwmFlush(); } catch (Exception) { }
                        }
                    }
                    return;
                }
                if (Interlocked.CompareExchange(ref petHideApplied, 1, 0) == 0)
                {
                    captureSyncAck.Reset();
                    Interlocked.Increment(ref captureHideRefCount);
                    if (canWaitRender)
                    {
                        captureSyncAck.Wait(140);
                        try { DesktopSense.DwmFlush(); } catch (Exception) { }
                    }
                }
            }
            else
            {
                if (Interlocked.CompareExchange(ref petHideApplied, 0, 1) == 1)
                    Interlocked.Decrement(ref captureHideRefCount);
                if (Interlocked.CompareExchange(ref petExposeApplied, 0, 1) == 1)
                    tempExposeForCapture = false;
            }
        };
        Action releaseSession = delegate
        {
            setPetHidden(false);
            Interlocked.Exchange(ref scrollCaptureBusy, 0);
        };

        var cb = new ScrollCaptureCallbacks
        {
            OnCaptureVisibilityRequested = setPetHidden,
            OnCompleted = delegate(Bitmap stitched)
            {
                releaseSession();
                if (stitched != null) LaunchReAnnotate(stitched);
            },
            OnCancelled = delegate { releaseSession(); },
            OnError = delegate(string err)
            {
                releaseSession();
                if (!string.IsNullOrEmpty(err)) ShowCompanionBubble(err, 4.0);
            }
        };

        try
        {
            Point center = new Point(region.Left + region.Width / 2, region.Top + region.Height / 2);
            var session = new ScrollCaptureSessionForm(
                region,
                cb,
                lang,
                SnipThemePalette.DetectSystemDarkTheme(),
                studioTheme,
                GetMonitorDpi(center));
            session.FormClosed += delegate { releaseSession(); };
            TrackToolWindow(session);
            session.Show();
        }
        catch (Exception)
        {
            releaseSession();
        }
    }

    void LaunchCaptureHistory()
    {
        var h = new CaptureHistoryForm(
            lang,
            bmp => { LaunchReAnnotate(bmp); },
            path => { LaunchQrShareFile(path); },
            bmp => { OpenOcrInteractive(bmp, false, false); },
            studioTheme);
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
            Rectangle vb; List<SnipWindowEntry> _;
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
            Rectangle vb; List<SnipWindowEntry> _;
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
            if (!studio.IsDisposed) studio.SetTopMost(false);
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
                        WearGlasses = wearGlassesManual, FullCursorPack = fullCursorPack,
                        ShadingMode = shadingMode, OutlineStyle = outlineStyle,
                        CustomFurRgb = customFurRgb, CustomEyeRgb = customEyeRgb,
                        CoatVariant = coatVariant, CustomMarkRgb = customMarkRgb,
                        ReactionMask = reactionMask, MarkerRgb = markerRgb,
                        MarkerSizeStep = markerSizeStep, SafeClickClearance = safeClickClearance,
                        CursorSuite = customSuite.Clone()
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
            if (!studio.IsDisposed) studio.SetTopMost(wasTop);
        }
    }

    void ImportPetPackDialog()
    {
        bool wasTop = !studio.IsDisposed && studio.TopMost;
        try
        {
            if (!studio.IsDisposed) studio.SetTopMost(false);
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
            if (!studio.IsDisposed) studio.SetTopMost(wasTop);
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
        fullCursorPack = m.FullCursorPack;
        shadingMode = m.ShadingMode;
        outlineStyle = m.OutlineStyle;
        customFurRgb = m.CustomFurRgb;
        customEyeRgb = m.CustomEyeRgb;
        coatVariant = m.CoatVariant;
        customMarkRgb = m.CustomMarkRgb;
        reactionMask = m.ReactionMask & ReactionFlags.All;
        yarn = (reactionMask & ReactionFlags.DragYarn) != 0;
        reactSystem = (reactionMask & (ReactionFlags.VolumeCall | ReactionFlags.BusySpin)) != 0;
        markerRgb = m.MarkerRgb;
        markerSizeStep = m.MarkerSizeStep;
        safeClickClearance = m.SafeClickClearance;
        if (m.CursorSuite != null)
        {
            for (int i = 0; i < CustomCursorSuite.RoleCount; i++)
                customSuite.Slots[i] = m.CursorSuite.Slots[i].Clone();
        }
        bool hasAnyCur = !string.IsNullOrEmpty(curPath) || customSuite.HasAnyExplicitFile() || customSuite.HasAnyCustomHotspot();
        if (m.CursorToy == CursorToys.Custom && !hasAnyCur)
            cursorToy = CursorToys.Signature;
        else
            cursorToy = m.CursorToy;
        wearGlassesManual = m.WearGlasses;
        customCursorPath = curPath ?? "";
        if (!string.IsNullOrEmpty(curPath)) customSuite.Normal.Path = curPath;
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
        RequestPetOverlayRaise();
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
        try { overlayRaiseEvent.Set(); } catch (ObjectDisposedException) { }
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
        bool affinitySynced = false;
        bool surfaceResetPending = false;
        int wheelAcc = 0, hWheelAcc = 0, rawMouseEvents = 0, rawLeftClicks = 0, rawRightClicks = 0, rawMidClicks = 0;
        byte[] rawBuf = new byte[64];
        IntPtr pubH0 = IntPtr.Zero, pubH1 = IntPtr.Zero, pubH2 = IntPtr.Zero, pubH3 = IntPtr.Zero, pubH4 = IntPtr.Zero, pubH5 = IntPtr.Zero;
        Action clearPublishedOverlays = delegate
        {
            PublishOverlayHandles(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                ref pubH0, ref pubH1, ref pubH2, ref pubH3, ref pubH4, ref pubH5);
        };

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
            using (var scrollOverlay = new ScrollCursorOverlay())
            using (var powerOverlay = new PowerOverlay())
            using (var stage = new PetStageRenderer())
            using (var yarnBall = new YarnBall())
            using (var squad1 = new SquadMemberOverlay(1))
            using (var squad2 = new SquadMemberOverlay(2))
            {
                win.OnSurfaceReset = delegate { surfaceResetPending = true; };
                win.OnNcDestroy = delegate
                {
                    visible = false;
                    affinitySynced = false;
                    surfaceResetPending = true;
                    clearPublishedOverlays();
                    releaseSurface();
                };
                if (!test && Characters.EffectivePower(coat, powerOverride) != PowerKind.None) D3D11SparkRenderer.Prepare();
                var keys = new KeySense();
                Stopwatch clock = Stopwatch.StartNew();
                win.OnRawInput = delegate(IntPtr lParam)
                {
                    uint offset = (uint)(8 + 2 * IntPtr.Size), len = 64;
                    uint read = GetRawInputData(lParam, 0x10000003, rawBuf, ref len, offset);
                    if (read == UInt32.MaxValue || read < offset + 8 || len > 64) return;
                    if (rawBuf[0] == 1 && read >= offset + 16) keys.Read(rawBuf, (int)offset, BitConverter.ToInt64(rawBuf, 8) == 0, clock.Elapsed.TotalSeconds);
                    if (rawBuf[0] != 0) return;
                    rawMouseEvents++;
                    int pos = (int)offset + 4;
                    ushort flags = BitConverter.ToUInt16(rawBuf, pos);
                    if ((flags & 0x0001) != 0) rawLeftClicks++;
                    if ((flags & 0x0004) != 0) rawRightClicks++;
                    if ((flags & 0x0010) != 0) rawMidClicks++;
                    if ((flags & 0x0400) != 0)
                        wheelAcc -= BitConverter.ToInt16(rawBuf, pos + 2);
                    if ((flags & 0x0800) != 0)
                        hWheelAcc += BitConverter.ToInt16(rawBuf, pos + 2);
                };

                if (!test)
                    RegisterRawInputDevices(new[] { new Device { page = 1, usage = 2, flags = 0x100, target = win.Handle } }, 1, (uint)Marshal.SizeOf(typeof(Device)));

                double lastTime = 0, raiseAt = 0, senseAt = 0, audioSenseAt = 0, ctxSenseAt = 0, lastVolKey = -1, lastTypingAt = -100, fireworkUntil = -1;
                int priorButtons = 0, priorVol = 0, frameCount = 0, highCpuStreak = 0;
                var guard = new SpaceGuard();
                Point dragAnchor = Point.Empty, prevStatsPt = Point.Empty;
                bool dragging = false, leftDownIgnored = false, guardActivePrev = false, ideActive = false, lowBattOrHot = false;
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
                            if (GetCursorPos(out yp)) yarnBall.Toss(yp, GetMonitorDpi(yp), hideFromCapture, studioTheme, studioVisibleFlag || trayMenuVisibleFlag);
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
                        scrollOverlay.HideOverlay();
                        powerOverlay.HideOverlay();
                        clearPublishedOverlays();
                        if (hideForCaptureNow) captureSyncAck.Set();
                        if (paused) ready = false;
                        wheelAcc = hWheelAcc = 0;
                        rawLeftClicks = rawRightClicks = rawMidClicks = rawMouseEvents = 0;
                        overlayRaiseEvent.WaitOne(hideForCaptureNow ? 12 : 60);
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

                    // Periodic desktop awareness polling BEFORE hidePet branch so Cursor-Only obeys Fullscreen & Secure Desktop!
                    double nowTick = clock.Elapsed.TotalSeconds;
                    int volDelta = 0;
                    if (!test && nowTick >= senseAt)
                    {
                        senseAt = nowTick + 0.18;
                        hearing = DesktopSense.GetHearing();
                        fullscreenNow = hideOnFullscreen && DesktopSense.IsFullscreenAppActive();
                        if (!hidePet)
                        {
                            menuNow = shrinkOnMenu && DesktopSense.IsMenuOpen();
                            float? mv = DesktopSense.ReadMasterVolume();
                            if (mv.HasValue && lastMasterVol.HasValue && Math.Abs(mv.Value - lastMasterVol.Value) > 0.006f)
                                volDelta = mv.Value > lastMasterVol.Value ? 1 : (mv.Value <= 0.001f ? -2 : -1);
                            lastMasterVol = mv;
                        }
                    }

                    if (!test && hidePet)
                    {
                        if (visible && win.Handle != IntPtr.Zero) { ShowWindow(win.Handle, 0); visible = false; }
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
                        if (hearing == HearingLevel.Elsewhere)
                        {
                            laserOverlay.HideOverlay();
                            scrollOverlay.HideOverlay();
                            clearPublishedOverlays();
                            wheelAcc = hWheelAcc = 0;
                            overlayRaiseEvent.WaitOne(80);
                            lastTime = clock.Elapsed.TotalSeconds;
                            continue;
                        }
                        bool laserOnly = curVis && cursorToy == CursorToys.Laser && laserTrail && !fullscreenNow;
                        bool scrollCueEn = curVis && fullCursorPack && cursorToy != CursorToys.Default && !fullscreenNow;
                        float dL = (laserOnly || scrollCueEn) ? GetMonitorDpi(cursor.pos) : 1f;
                        bool midScrollOnly = scrollCueEn && Down(4) && !Down(0x12);
                        scrollOverlay.Step(cursor.pos, nowTick, dL, wheelAcc, hWheelAcc, midScrollOnly, studioTheme, coat, scrollCueEn, hideFromCapture);
                        wheelAcc = hWheelAcc = 0;
                        if (laserOnly || scrollOverlay.Active)
                        {
                            if (laserOnly) laserOverlay.Step(cursor.pos, nowTick, dL, true, hideFromCapture);
                            else laserOverlay.HideOverlay();
                            bool needRaiseHide = laserOverlay.ConsumeJustShown() || scrollOverlay.ConsumeJustShown() ||
                                Interlocked.Exchange(ref overlayRaiseRequested, 0) != 0 || nowTick > raiseAt;
                            if (needRaiseHide)
                            {
                                RaiseOverlayStack(IntPtr.Zero, false, null, null, null, laserOverlay, scrollOverlay, null, false);
                                raiseAt = nowTick + 0.5;
                            }
                            PublishOverlayHandles(
                                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                                laserOverlay.Active ? laserOverlay.Handle : IntPtr.Zero,
                                scrollOverlay.Active ? scrollOverlay.Handle : IntPtr.Zero,
                                ref pubH0, ref pubH1, ref pubH2, ref pubH3, ref pubH4, ref pubH5);
                            if (DesktopSense.DwmFlush() != 0) overlayRaiseEvent.WaitOne(12);
                        }
                        else
                        {
                            laserOverlay.HideOverlay();
                            clearPublishedOverlays();
                            overlayRaiseEvent.WaitOne(80);
                        }
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }

                    if (!test && !gotPos)
                    {
                        if (visible && win.Handle != IntPtr.Zero) { ShowWindow(win.Handle, 0); visible = false; }
                        laserOverlay.HideOverlay();
                        scrollOverlay.HideOverlay();
                        powerOverlay.HideOverlay();
                        squad1.HideOverlay();
                        squad2.HideOverlay();
                        clearPublishedOverlays();
                        yarnBall.SetTemporarilyHidden(true);
                        ready = false;
                        wheelAcc = hWheelAcc = 0;
                        rawLeftClicks = rawRightClicks = rawMidClicks = rawMouseEvents = 0;
                        effects.Stop();
                        overlayRaiseEvent.WaitOne(80);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }

                    double now = nowTick;
                    double dt = Math.Max(.001, Math.Min(now - lastTime, .06));
                    lastTime = now;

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
                        scrollOverlay.HideOverlay();
                        powerOverlay.HideOverlay();
                        squad1.HideOverlay();
                        squad2.HideOverlay();
                        clearPublishedOverlays();
                        yarnBall.SetTemporarilyHidden(true);
                        effects.Stop();
                        wheelAcc = hWheelAcc = 0;
                        rawLeftClicks = rawRightClicks = rawMidClicks = rawMouseEvents = 0;
                        overlayRaiseEvent.WaitOne(80);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }

                    bool typedThisFrame = false;
                    KeySense.Stroke stroke = default(KeySense.Stroke);
                    if (!test)
                    {
                        bool volKeyHeld = Down(0xAF) || Down(0xAE) || Down(0xAD);
                        bool watchTyping = hideWhileTyping || bongoOnType;
                        keys.Listen(win.Handle, bongoOnType && !hidePet);
                        uint li = DesktopSense.GetLastInputTime();
                        if (keys.Active)
                        {
                            if (hearing != HearingLevel.All || studioVisibleFlag || trayMenuVisibleFlag || queuedDemo != "") keys.Forget();
                            else typedThisFrame = keys.Next(now, out stroke);
                            if (typedThisFrame) lastTypingAt = now;
                        }
                        else if (li != lastInputTick)
                        {
                            lastInputTick = li;
                            if (hearing == HearingLevel.All && rawMouseEvents == 0 && watchTyping &&
                                (bongoOnType || stage.StillTime > 0.30) && !studioVisibleFlag && !trayMenuVisibleFlag && !volKeyHeld && queuedDemo == "")
                            {
                                typingNow = hideWhileTyping && !bongoOnType;
                                typedThisFrame = true;
                                lastTypingAt = now;
                            }
                        }
                        // Clear typing fade on mouse input, Studio/Menu focus, demo, toggle off, Bongo override, Admin window, or >30s idle!
                        if (rawMouseEvents > 0 || !hideWhileTyping || bongoOnType || hearing == HearingLevel.Administrator ||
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
                        scrollOverlay.HideOverlay();
                        powerOverlay.HideOverlay();
                        squad1.HideOverlay();
                        squad2.HideOverlay();
                        clearPublishedOverlays();
                        yarnBall.SetTemporarilyHidden(true);
                        effects.Stop();
                        wheelAcc = hWheelAcc = 0;
                        rawLeftClicks = rawRightClicks = rawMidClicks = 0;
                        overlayRaiseEvent.WaitOne(110);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }
                    if (!test && yarnBall.Present) yarnBall.SetTemporarilyHidden(false);

                    Input input;
                    int frameVWheel = 0, frameHWheel = 0;
                    bool frameMidScroll = false;
                    if (test)
                    {
                        input = BuildTestInput(testCount);
                    }
                    else
                    {
                        frameVWheel = wheelAcc;
                        frameHWheel = hWheelAcc;
                        liveInput.pointer = cursor.pos;
                        liveInput.time = now;
                        liveInput.dt = dt;
                        liveInput.demo = queuedDemo;
                        liveInput.toy = cursorToy;
                        liveInput.toyReaction = toyReaction;
                        liveInput.typed = typedThisFrame;
                        liveInput.bongoOnType = bongoOnType;
                        liveInput.key = stroke.Scan;
                        liveInput.keyText = stroke.Text;
                        liveInput.keyHeld = keys.Held;
                        liveInput.disabledReactions = (~reactionMask) & ReactionFlags.All;
                        liveInput.safeClickClearance = safeClickClearance;
                        liveInput.look = CurrentLook();
                        liveInput.press = 0;
                        liveInput.scroll = 0;
                        liveInput.volume = 0;
                        liveInput.grab = false;
                        liveInput.busy = false;
                        liveInput.reset = false;
                        liveInput.hasTapPoint = false;
                        liveInput.tapPoint = Point.Empty;
                        liveInput.leftHeld = false;
                        liveInput.pointerText = false;
                        liveInput.pointerPrecise = false;
                        int sqCur = squadCount;
                        if (sqCur >= 2)
                        {
                            liveInput.socialTurn = squad1.LeadGlanceTurn + (sqCur >= 3 ? squad2.LeadGlanceTurn : 0.0);
                            liveInput.socialTilt = squad1.LeadGlanceTilt + (sqCur >= 3 ? squad2.LeadGlanceTilt : 0.0);
                            liveInput.socialSmile = squad1.LeadGlanceSmile + (sqCur >= 3 ? squad2.LeadGlanceSmile : 0.0);
                            liveInput.socialEar = squad1.LeadGlanceEar + (sqCur >= 3 ? squad2.LeadGlanceEar : 0.0);
                        }
                        else
                        {
                            liveInput.socialTurn = liveInput.socialTilt = liveInput.socialSmile = liveInput.socialEar = 0.0;
                        }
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
                        wheelAcc = hWheelAcc = 0;

                        PointerKind? ptrKind = curVis ? SpaceGuard.Classify(cursor.cursor) : (PointerKind?)null;
                        bool leftHeldNow = (buttons & 1) != 0;
                        input.pointerText = ptrKind == PointerKind.Text;
                        input.pointerPrecise = ptrKind == PointerKind.Precise;

                        // Refresh monitor & DPI BEFORE SpaceGuard / FilterPress / drag threshold / YarnBall so monitor switches scale accurately!
                        IntPtr earlyMon = MonitorFromPoint(input.pointer, 2);
                        if (!ready || earlyMon != monitor || frameCount % 100 == 0)
                        {
                            monitor = earlyMon;
                            area = SystemInformation.VirtualScreen;
                            uint dxM, dyM;
                            dpi = !test && GetDpiForMonitor(earlyMon, 0, out dxM, out dyM) == 0 ? dxM / 96f : 1f;
                        }

                        bool altMidToggle = (edge & 4) != 0 && Down(0x12);
                        if (altMidToggle)
                        {
                            frameVWheel = frameHWheel = 0;
                            SafeBeginInvoke(new Action(ToggleStudio));
                        }

                        if (yarnBall.Present)
                        {
                            yarnBall.Step(dt, cursor.pos, leftHeldNow, dpi, studioTheme);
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

                        bool overStudio = studioVisibleFlag && StudioContains(cursor.pos);
                        bool inputBlocked = altMidToggle || overStudio || trayMenuVisibleFlag || yarnBall.Held;
                        int effEdge;
                        bool effLeftHeld;
                        StepStudioDragOutGuard(inputBlocked || yarnBall.Present, leftHeldNow, edge, ref leftDownIgnored, out effEdge, out effLeftHeld);
                        input.leftHeld = effLeftHeld;

                        if (!altMidToggle)
                        {
                            frameMidScroll = (buttons & 4) != 0 && !Down(0x12);
                            if (inputBlocked || leftDownIgnored)
                                dragging = false;
                            else
                            {
                                if ((effEdge & 1) != 0) dragAnchor = cursor.pos;
                                if (!effLeftHeld) dragging = false;
                                else if (Math.Abs(cursor.pos.X - dragAnchor.X) + Math.Abs(cursor.pos.Y - dragAnchor.Y) > 9 * dpi) dragging = true;
                            }
                        }

                        // Step SpaceGuard BEFORE FilterPress so Selecting on Text/Precise suppresses accidental clicks & yarn drags!
                        // Use ResetAside() (NOT full Reset()) when Studio/menu is open or perched so desktop FilterPress & HoldYarnActive keep working!
                        bool scrolledThisFrame = frameVWheel != 0 || frameHWheel != 0;
                        if (!ready)
                        {
                            guard.Reset();
                            guardActivePrev = false;
                            input.aside = PointF.Empty;
                        }
                        else if (input.pointer == cursor.pos && !studioVisibleFlag && !trayMenuVisibleFlag)
                        {
                            if (avoidText || findSpace)
                            {
                                guardActivePrev = true;
                                input.aside = guard.Step(now, dt, cursor.pos, ptrKind,
                                    (effEdge & 1) != 0, effLeftHeld, scrolledThisFrame, typedThisFrame,
                                    new PointF((float)stage.PetScreenX, (float)stage.PetScreenY),
                                    sizeScales[Math.Max(0, Math.Min(sizeScales.Length - 1, selected))] * dpi, dpi, avoidText, findSpace);
                                if (guard.Choosing) input.typed = false;
                            }
                            else
                            {
                                if (guardActivePrev) { guard.ResetAside(); guardActivePrev = false; }
                                input.aside = PointF.Empty;
                            }
                        }
                        else
                        {
                            if (guardActivePrev) { guard.ResetAside(); guardActivePrev = false; }
                            input.aside = PointF.Empty;
                        }

                        bool allowDragYarn = (reactionMask & ReactionFlags.DragYarn) != 0;
                        if (!inputBlocked)
                        {
                            if (!yarnBall.Present)
                            {
                                Point tapPx;
                                int filteredPress = guard.FilterPress(now, dt, effEdge, effLeftHeld, cursor.pos, ptrKind, scrolledThisFrame, typedThisFrame, dpi, true, out tapPx);
                                if (filteredPress != 0)
                                {
                                    input.press = filteredPress >= 3 ? 3 : filteredPress;
                                    input.hasTapPoint = true;
                                    input.tapPoint = tapPx;
                                }
                                input.grab = allowDragYarn && ((dragging && !guard.Selecting) || guard.HoldYarnActive);
                            }
                            else
                            {
                                Point ignoredTap;
                                guard.FilterPress(now, dt, 0, false, cursor.pos, ptrKind, true, false, dpi, true, out ignoredTap);
                            }
                            input.scroll = frameVWheel;
                        }
                        else
                        {
                            Point ignoredTap;
                            guard.FilterPress(now, dt, 0, false, cursor.pos, ptrKind, true, false, dpi, true, out ignoredTap);
                        }

                        bool allowBusyFlag = (reactionMask & ReactionFlags.BusySpin) != 0;
                        bool allowVolFlag = (reactionMask & ReactionFlags.VolumeCall) != 0;
                        input.busy = allowBusyFlag && gotInfo && (cursor.cursor == Cursors.WaitCursor.Handle || cursor.cursor == Cursors.AppStarting.Handle);
                        int vkVol = allowVolFlag ? (Down(0xAF) ? 1 : Down(0xAE) ? -1 : Down(0xAD) ? -2 : 0) : 0;
                        if (vkVol != 0 && (priorVol != vkVol || now - lastVolKey > .28))
                        {
                            input.volume = vkVol;
                            lastVolKey = now;
                        }
                        else if (allowVolFlag && volDelta != 0 && now - lastVolKey > .28)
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
                                input.demo = queuedPreviewPaw == 1 ? "pawLeft" : queuedPreviewPaw == 2 ? "pawRight" : "pawBoth";
                                queuedPreviewPaw = queuedPreviewPaw == 3 ? 0 : queuedPreviewPaw + 1;
                                queuedPreviewAt = now + .78;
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
                    if (surfaceResetPending)
                    {
                        surfaceResetPending = false;
                        prevDirty = new Rectangle(0, 0, side, side);
                        affinitySynced = false;
                    }
                    ready = true;

                    double targetShrink = test ? 1.0 : (menuNow ? 0.62 : 1.0);
                    menuShrink += (targetShrink - menuShrink) * (1.0 - Math.Exp(-12.0 * dt));

                    DesktopSense.FlushGdi();
                    ClearDibRect(dibPixels, side, prevDirty);
                    Pose pose;
                    prevDirty = stage.RenderFrame(
                        dibPixels, side, bmpGraphics, area, scale, dpi, (float)menuShrink,
                        coat, showBones, allowSleep, test, idleToyMode, lang, studioTheme, input, out pose);
                    bmpGraphics.Flush(FlushIntention.Sync);
                    DesktopSense.FlushGdi();

                    if (!fullscreenNow)
                    {
                        effects.Step(pose.state, input.time, Characters.Get(coat).VoiceCue, pose.hit, pose.voice);
                        effects.StepSurface(coat, pose.state, stage.PetSpeed, input.dt, input.time, (reactionMask & ReactionFlags.FootstepAudio) != 0);
                    }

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
                            celebrating ? "victoryDance" : pose.state, celebrating ? 3 : pose.hit, celebrating || pose.voice,
                            stage.PawScreenX, stage.PawScreenY,
                            fadeAlpha, effCaptureHide, win.Handle);

                        // Multi-Pet Squad (up to 3 simultaneous 3D pets! Releases DIB & Cat buffers when reduced back to 1!)
                        int sqCnt = squadCount;
                        PetLookOptions squadLook = PetLookOptions.Create(shadingMode, outlineStyle, -1, -1, coatVariant, customMarkRgb);
                        if (sqCnt >= 2)
                            squad1.StepAndRender(now, dt, MultiPetSquad.PickCompanionCoat(coat, 1), side, area, scale, dpi, (float)menuShrink, fadeAlpha, showBones, allowSleep, idleToyMode, lang, studioTheme, effCaptureHide, stage.PetScreenX, stage.PetScreenY, pose.state, cursor.pos, win.Handle, false, squadLook, sqCnt);
                        else squad1.Deactivate();
                        if (sqCnt >= 3)
                            squad2.StepAndRender(now, dt, MultiPetSquad.PickCompanionCoat(coat, 2), side, area, scale, dpi, (float)menuShrink, fadeAlpha, showBones, allowSleep, idleToyMode, lang, studioTheme, effCaptureHide, stage.PetScreenX, stage.PetScreenY, pose.state, cursor.pos, win.Handle, false, squadLook, sqCnt);
                        else squad2.Deactivate();

                        string echo1 = (sqCnt >= 2) ? squad1.ConsumeLeadEcho() : null;
                        string echo2 = (sqCnt >= 3) ? squad2.ConsumeLeadEcho() : null;
                        string echo = !string.IsNullOrEmpty(echo1) ? echo1 : echo2;
                        if (!string.IsNullOrEmpty(echo) && (pose.state == "idle" || pose.state == "sit") && string.IsNullOrEmpty(queuedDemo))
                            queuedDemo = echo;
                    }

                    bool laserActive = !test && !paused && curVis && cursorToy == CursorToys.Laser && laserTrail && !fullscreenNow;
                    bool scrollCueEnabled = !test && !paused && curVis && fullCursorPack && cursorToy != CursorToys.Default && !fullscreenNow;
                    if (!test)
                    {
                        laserOverlay.Step(cursor.pos, input.time, dpi, laserActive, effCaptureHide);
                        scrollOverlay.Step(cursor.pos, input.time, dpi, frameVWheel, frameHWheel, frameMidScroll, studioTheme, coat, scrollCueEnabled, effCaptureHide);
                    }

                    var sz = new Size(side, side);
                    var srcPt = Point.Empty;
                    byte op = (byte)(test ? 0 : Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, fadeAlpha))));
                    var blend = new Blend { opacity = op, alpha = 1 };
                    if (!UpdateLayeredWindow(win.Handle, IntPtr.Zero, ref pose.origin, ref sz, dc, ref srcPt, 0, ref blend, 2))
                    {
                        // Hide stale HWND cleanly on transient UAC/desktop-switch failure so an empty square never sticks!
                        if (test) throw new Win32Exception(Marshal.GetLastWin32Error());
                        if (visible) { ShowWindow(win.Handle, 0); visible = false; }
                        clearPublishedOverlays();
                        overlayRaiseEvent.WaitOne(60);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }
                    bool justBecameVisible = false;
                    if (!visible)
                    {
                        ShowWindow(win.Handle, 8);
                        visible = true;
                        justBecameVisible = true;
                        DesktopSense.HardenLayeredHwnd(win.Handle);
                    }
                    if (!test && (!affinitySynced || effCaptureHide != lastCapHide))
                    {
                        lastCapHide = effCaptureHide;
                        affinitySynced = true;
                        if (SetWindowDisplayAffinity(win.Handle, effCaptureHide ? 0x11u : 0x00u))
                            UpdateLayeredWindow(win.Handle, IntPtr.Zero, ref pose.origin, ref sz, dc, ref srcPt, 0, ref blend, 2);
                        laserOverlay.SetCaptureHide(effCaptureHide);
                        scrollOverlay.SetCaptureHide(effCaptureHide);
                        powerOverlay.SetCaptureHide(effCaptureHide);
                        yarnBall.SetCaptureHide(effCaptureHide);
                        squad1.SetCaptureHide(effCaptureHide);
                        squad2.SetCaptureHide(effCaptureHide);
                    }
                    if (!test && tempExposeForCapture) captureSyncAck.Set();
                    if (guard.Covering)
                    {
                        guard.Cover(win.Handle, dc, pose.origin);
                        powerOverlay.CoverIn(guard);
                        squad1.CoverIn(guard);
                        squad2.CoverIn(guard);
                        laserOverlay.CoverIn(guard);
                        scrollOverlay.CoverIn(guard);
                        guard.FrameCovered();
                    }

                    if (!test && visible)
                    {
                        bool anyJustShown = justBecameVisible
                            || powerOverlay.ConsumeJustShown()
                            || squad1.ConsumeJustShown()
                            || squad2.ConsumeJustShown()
                            || laserOverlay.ConsumeJustShown()
                            || scrollOverlay.ConsumeJustShown()
                            || yarnBall.ConsumeJustShown();
                        bool raiseNow = anyJustShown || Interlocked.Exchange(ref overlayRaiseRequested, 0) != 0 || now > raiseAt;
                        if (raiseNow)
                        {
                            RaiseOverlayStack(
                                win.Handle, true, powerOverlay, squad1, squad2,
                                laserOverlay, scrollOverlay, yarnBall, !studioVisibleFlag && !trayMenuVisibleFlag);
                            raiseAt = now + 0.5;
                        }
                        PublishOverlayHandles(
                            win.Handle,
                            powerOverlay.Active ? powerOverlay.Handle : IntPtr.Zero,
                            squad1.Active ? squad1.Handle : IntPtr.Zero,
                            squad2.Active ? squad2.Handle : IntPtr.Zero,
                            laserOverlay.Active ? laserOverlay.Handle : IntPtr.Zero,
                            scrollOverlay.Active ? scrollOverlay.Handle : IntPtr.Zero,
                            ref pubH0, ref pubH1, ref pubH2, ref pubH3, ref pubH4, ref pubH5);
                    }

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

                    bool calm = (pose.state == "idle" || pose.state == "sit") && input.press == 0 && input.scroll == 0 && !input.grab && !yarnBall.Moving && !powerOverlay.Active && !scrollOverlay.Active;
                    if (pose.state == "sleep" || fadeAlpha < 0.02) overlayRaiseEvent.WaitOne(45);
                    else if (calm && !laserActive) overlayRaiseEvent.WaitOne(28);
                    else if (DesktopSense.DwmFlush() != 0) overlayRaiseEvent.WaitOne(14);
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
            clearPublishedOverlays();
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
        Locale.VerifyAll(Characters.Count, StudioWindow.ActionCount, sizeScales.Length);

        // 1. Verify TrayClickRouter: single-click -> menu, double-click + trailing MouseUp -> Studio ONLY (NEVER menu or quit!)
        int menuOpens = 0, studioOpens = 0;
        var router = new TrayClickRouter { OpenMenu = pt => menuOpens++, OpenStudio = delegate { studioOpens++; } };
        DateTime t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        router.OnLeftClick(new Point(100, 100), false, t0);
        if (menuOpens != 1 || studioOpens != 0) throw new InvalidDataException("Tray single-click failed to open menu");
        router.OnLeftClick(new Point(100, 100), false, t0.AddSeconds(2));
        router.OnDoubleClick(t0.AddSeconds(2).AddMilliseconds(120), 500);
        // Simulate WinForms trailing 2nd WM_LBUTTONUP 40ms after MouseDoubleClick -> MUST be suppressed!
        router.OnLeftClick(new Point(100, 100), false, t0.AddSeconds(2).AddMilliseconds(160));
        if (menuOpens != 2 || studioOpens != 1) throw new InvalidDataException("Tray double-click leaked trailing menu open! menuOpens=" + menuOpens);
        router.OnRightClick(new Point(100, 100), false);
        if (menuOpens != 3) throw new InvalidDataException("Tray right-click failed to open menu");
        router.OnRightClick(new Point(100, 100), true);
        if (menuOpens != 3) throw new InvalidDataException("Tray right-click failed to suppress toggle while already open");

        // 2. Verify Kitten DPI/unit rescale produces smooth continuity (< 2px jump!)
        var rk = new Kitten();
        var f1 = new FrameInput { time = 1.0, dt = 0.016, x = 500, y = 400, width = 1920, height = 1080, unit = 1.0, dpi = 1f, reset = true };
        rk.Step(f1);
        double xBefore = rk.x, yBefore = rk.y;
        f1.reset = false; f1.time = 1.016; f1.unit = 1.5;
        rk.Step(f1);
        if (Math.Abs(rk.x - xBefore) > 5.0 || Math.Abs(rk.y - yBefore) > 5.0)
            throw new InvalidDataException("Kitten jumped on monitor DPI/unit change!");

        // 3. Verify ALL 12 GPU Superhero Powers via D3D11SparkRenderer (Hardware GPU / WARP / GDI+)
        Console.WriteLine("GPU Power Backend: " + D3D11SparkRenderer.Shared.BackendName + " (Hardware=" + D3D11SparkRenderer.Shared.IsGpuHardware + ")");
        int[] heroRoster = Characters.GroupMembers[3];
        for (int pIdx = 1; pIdx <= Characters.PowerCount; pIdx++)
        {
            PowerKind pk = (PowerKind)pIdx;
            CharacterSpec sp = Characters.Get(heroRoster[pIdx - 1]);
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

        // 5. Verify ALL 13 toy cursors + ALL 42 character Signature props (all 36 PropKinds!) have OPAQUE hotspots!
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

        // 6. Verify StudioWindow snapshots across all 20 locales, ALL 6 tabs (incl. Tab 4 Tools & Tab 5 Support), 3 themes & DPI scales
        float[] testDpis = { 1f, 1.25f, 1.5f, 1.75f, 2f };
        for (int id = 0; id < Locale.Count; id++)
        {
            using (var snap = studio.Snapshot(new StudioWindow.State
            {
                Coat = id == 0 ? Characters.Tideguin : (id * 7) % Characters.Count,
                Size = id % sizeScales.Length, Volume = 60, OpacityIndex = 4, Lang = id,
                CursorToy = id == 0 ? CursorToys.PawPrint : id == 1 ? CursorToys.Signature : (id + 1) % CursorToys.Custom,
                PowerOverride = id == 0 ? 8 : ((id * 2 + 1) % Characters.PowerOverrideCount),
                IdleToyMode = id % IdleToys.Count,
                Theme = id % 3,
                SquadCount = (id % 3) + 1,
                ShadingMode = id % 3,
                OutlineStyle = id % 4,
                CustomFurRgb = id == 2 ? 0xF49AC2 : -1,
                CustomEyeRgb = id == 2 ? 0x2AB8FF : -1,
                ReactionMask = ReactionFlags.All,
                MarkerRgb = id == 0 ? 0xE84B3C : -1,
                MarkerSizeStep = id % 3,
                SafeClickClearance = (id % 2 == 0),
                Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true,
                HidePet = (id == 0), HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true,
                AllowSleep = true, ReactSystem = true, MusicDance = true, ContextAware = true,
                ShowBones = (id == 1), Dpi = testDpis[id % testDpis.Length]
            }, id % 6, id % 2 == 1, id == 5 ? 1 : 0))
            {
                if (snap.Width < 700 || snap.GetPixel(snap.Width / 2, snap.Height / 2).A < 200)
                    throw new InvalidDataException("StudioWindow snapshot failed for locale " + id);
            }
        }

        // 7. Verify Cat-Eared Tray Menu renders cleanly (per-pixel alpha, 5 groups, 12-hero 4x3 dynamic height)
        using (var tm = new TrayCatMenu())
        using (var mb = tm.Snapshot(new TrayCatMenu.MenuState
        {
            Coat = Characters.RedPanda, Size = 2, Volume = 60, Lang = 0, Theme = 1, Dpi = 1.25f,
            Look = PetLookOptions.Create(2, 1, 0xF49AC2, 0x2AB8FF)
        }))
        using (var mbHero = tm.Snapshot(new TrayCatMenu.MenuState
        {
            Coat = Characters.Tideguin, Size = 2, Volume = 60, Lang = 0, Theme = 0, Dpi = 1.25f,
            Look = PetLookOptions.Default
        }))
        using (var mbMute = tm.Snapshot(new TrayCatMenu.MenuState
        {
            Coat = Characters.Snowball, Size = 2, Volume = 0, Lang = 1, Theme = 0, Dpi = 1.0f,
            Look = PetLookOptions.Default
        }))
        {
            if (mb.Width < 300 || mb.GetPixel(mb.Width / 2, mb.Height / 2).A < 200 || mb.GetPixel(0, 0).A != 0 ||
                mbHero.Height <= mb.Height || mbHero.GetPixel(mbHero.Width / 2, mbHero.Height / 2).A < 200 || mbHero.GetPixel(0, 0).A != 0 ||
                mbMute.Width < 300 || mbMute.GetPixel(0, 0).A != 0)
                throw new InvalidDataException("TrayCatMenu per-pixel alpha or 12-hero expansion snapshot invalid!");
        }

        // 8. Verify ALL Suite Subsystems (incl. Snip V2 + Two-Tier OCR) + Full Windows Cursor Pack (.ani / 13 OCR_* / Scroll Cue) + Donate VietQR
        StudioWindow.RunWindowPositionSelfTest();
        QrCodeEncoder.RunSelfTest();
        DonateInfo.RunSelfTest();
        Gif89aEncoder.RunSelfTest();
        SnipContractsSelfTest.Run();
        SnipIcons.RunSelfTest();
        SnipToolbarRenderer.RunSelfTest();
        SnipAnnotationEngineV2.RunSelfTest();
        SnipOverlayFormV2.RunSelfTest();
        ScrollCaptureEngineV2.RunSelfTest();
        ScrollCaptureSessionForm.RunSelfTest();
        OcrCoreSelfTest.Run();
        OcrNeuralBackend.RunSelfTest();
        PixelRulerOverlay.RunSelfTest();
        ClipboardHistoryMonitor.RunSelfTest();
        PomodoroManager.RunSelfTest();
        StickyNoteManager.RunSelfTest();
        PetPackManager.RunSelfTest();
        MultiPetSquad.RunSelfTest();
        AniCursorEncoder.RunSelfTest();
        CursorToys.VerifyAll13RolesSelfTest();
        ScrollCursorOverlay.RunSelfTest();

        // 9. Verify Mảng C: 12 advanced gestures x 4 group coats (0px top clip!), live bongoOnType, live reversal drift, Tab 2 Pages 0 & 1
        string[] advKeys = { "backflip", "drift", "stalk", "chaseTail", "waveHello", "sneeze", "bigYawn", "bellyFlop", "victoryDance", "edgePeek", "bongoPaws", "heroHover" };
        double[] advMidSec = { 0.56, 0.32, 1.35, 1.10, 1.05, 0.90, 1.05, 1.30, 1.20, 1.20, 0.50, 1.25 };
        int[] repCoats = { Characters.PawBlack, Characters.Usagi, Characters.Snowball, Characters.Frostbun, Characters.Tideguin, Characters.Galewolf, Characters.Prismbara };
        const int gSide = 232;
        int[] gBuf = new int[gSide * gSide];
        GCHandle gPin = GCHandle.Alloc(gBuf, GCHandleType.Pinned);
        try
        {
            using (var gBmp = new Bitmap(gSide, gSide, gSide * 4, PixelFormat.Format32bppPArgb, gPin.AddrOfPinnedObject()))
            using (var gGfx = Graphics.FromImage(gBmp))
            using (var gCat = new Cat(2))
            {
                for (int gi = 0; gi < advKeys.Length; gi++)
                {
                    for (int ci = 0; ci < repCoats.Length; ci++)
                    {
                        var gk = new Kitten();
                        var gf = new FrameInput { time = 1.0, dt = 0.02, x = 640, y = 360, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = repCoats[ci], fastRest = true, reset = true };
                        gk.Step(gf);
                        gf.reset = false;
                        gf.demo = advKeys[gi];
                        gf.time += 0.02;
                        gk.Step(gf);
                        gf.demo = "";
                        int steps = Math.Max(2, (int)Math.Round(advMidSec[gi] / 0.02));
                        for (int s = 0; s < steps; s++) { gf.time += 0.02; gk.Step(gf); }
                        if (gk.state != advKeys[gi])
                            throw new InvalidDataException("Mảng C gesture '" + advKeys[gi] + "' state mismatch on coat " + repCoats[ci] + ": got '" + gk.state + "'");

                        Array.Clear(gBuf, 0, gBuf.Length);
                        gCat.DrawDirect(gPin.AddrOfPinnedObject(), gSide, gSide, gGfx, gSide * 0.5f, gSide * 0.725f, 1.0f, repCoats[ci], gk.pose, gf.time, false, 0, 0);
                        int painted = 0, topRowOpaque = 0;
                        for (int py = 0; py < gSide; py++)
                        {
                            int rowOff = py * gSide;
                            for (int px = 0; px < gSide; px++)
                            {
                                int a = (gBuf[rowOff + px] >> 24) & 255;
                                if (a > 12)
                                {
                                    painted++;
                                    if (py == 0) topRowOpaque++;
                                }
                            }
                        }
                        if (painted < 80)
                            throw new InvalidDataException("Mảng C gesture '" + advKeys[gi] + "' rendered empty on coat " + repCoats[ci] + " (px=" + painted + ")");
                        if (topRowOpaque > 0)
                            throw new InvalidDataException("Mảng C gesture '" + advKeys[gi] + "' clipped top row y==0 on coat " + repCoats[ci] + " (topRow=" + topRowOpaque + ")");
                    }
                }
            }
        }
        finally { gPin.Free(); }

        // 9b. Live Bongo Paws typing trigger + clean timeout exit to sit
        {
            var bk = new Kitten();
            var bf = new FrameInput { time = 1.0, dt = 0.02, x = 500, y = 400, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = Characters.Chiikawa, fastRest = false, bongoOnType = true, reset = true };
            bk.Step(bf);
            bf.reset = false;
            bf.typed = true;
            bf.time += 0.02;
            bk.Step(bf);
            if (bk.state != "bongoPaws")
                throw new InvalidDataException("Live bongoOnType failed to enter bongoPaws: state=" + bk.state);
            bf.typed = false;
            for (int s = 0; s < 215; s++) { bf.time += 0.02; bk.Step(bf); }
            if (bk.state != "sit")
                throw new InvalidDataException("Live bongoOnType failed to exit to sit after timeout: state=" + bk.state);
        }

        // 9c. Live high-speed >135-deg reversal Drift trigger + cooldown enforcement
        {
            var dk = new Kitten();
            var df = new FrameInput { time = 1.0, dt = 0.02, x = 100, y = 400, width = 1920, height = 1080, unit = 1.0, dpi = 1f, coat = Characters.Voltpaw, fastRest = false, reset = true };
            dk.Step(df);
            df.reset = false;
            for (int s = 0; s < 35; s++) { df.time += 0.02; df.x += 20; dk.Step(df); }
            bool enteredDrift = false;
            for (int s = 0; s < 16; s++)
            {
                df.time += 0.02; df.x -= 24; dk.Step(df);
                if (dk.state == "drift") { enteredDrift = true; break; }
            }
            if (!enteredDrift)
                throw new InvalidDataException("Live high-speed reversal failed to trigger drift (state=" + dk.state + ")");
            for (int s = 0; s < 42; s++) { df.time += 0.02; df.x -= 6; dk.Step(df); }
            if (dk.state == "drift")
                throw new InvalidDataException("Live drift failed to exit after 0.72s");
            // Immediate second reversal within cooldown must NOT re-trigger drift
            for (int s = 0; s < 25; s++) { df.time += 0.02; df.x -= 20; dk.Step(df); }
            bool retriggered = false;
            for (int s = 0; s < 14; s++)
            {
                df.time += 0.02; df.x += 24; dk.Step(df);
                if (dk.state == "drift") { retriggered = true; break; }
            }
            if (retriggered)
                throw new InvalidDataException("Live drift violated cooldown and re-triggered immediately!");
        }

        // 9d. Tab 2 Page 0, Page 1 & Page 2 (Triggers) snapshots across all 20 locales
        for (int lid = 0; lid < Locale.Count; lid++)
        {
            var st2 = new StudioWindow.State
            {
                Coat = Characters.RedPanda, Size = 2, Volume = 60, OpacityIndex = 4, Lang = lid,
                CursorToy = CursorToys.PawPrint, IdleToyMode = IdleToys.Fish, Theme = lid % 3,
                CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All & ~ReactionFlags.ShakeDizzy,
                MarkerRgb = 0xE84B3C, MarkerSizeStep = 1, SafeClickClearance = true,
                Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true,
                HideWhileTyping = true, BongoOnType = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f
            };
            using (var p0 = studio.Snapshot(st2, 2, lid % 2 == 1, 0))
            using (var p1 = studio.Snapshot(st2, 2, lid % 2 == 0, 1))
            using (var p2 = studio.Snapshot(st2, 2, lid % 2 == 1, 2))
            {
                if (p0.Width < 700 || p1.Width < 700 || p2.Width < 700 || p2.GetPixel(p2.Width / 2, p2.Height / 2).A < 200)
                    throw new InvalidDataException("Tab 2 Page 0/1/2 snapshot failed for locale " + lid);
            }
        }

        // 10. Complete Roster & Look Studio Self-Test Suite (42 chars, 12 GPU powers, 36 props)
        if (Characters.Count != 42 || Characters.GroupTotal != 5 || Characters.PowerCount != 12 || Characters.PowerOverrideCount != 14 || CursorToys.Count != 14 || Enum.GetValues(typeof(PropKind)).Length != 36)
            throw new InvalidDataException("Character/Power/Prop count invariant failed");

        // 10a. Look Studio (3 Shading x 4 Outline x Custom Fur/Eye delta + Outline 1->3 zero ghosting)
        //      & 0px top clip on all 6 Wild pets (30..35) in Backflip & HeroHover
        {
            const int lSide = 232;
            int[] lBuf = new int[lSide * lSide];
            int[] lBase = new int[lSide * lSide];
            GCHandle lPin = GCHandle.Alloc(lBuf, GCHandleType.Pinned);
            try
            {
                using (var lBmp = new Bitmap(lSide, lSide, lSide * 4, PixelFormat.Format32bppPArgb, lPin.AddrOfPinnedObject()))
                using (var lGfx = Graphics.FromImage(lBmp))
                using (var lCat = new Cat(2))
                {
                    int[] lookCoats = { Characters.PawBlack, Characters.Chiikawa, Characters.RedPanda, Characters.Capybara };
                    Posture lookPose = Moves.Idle(0.15);
                    lookPose.yaw = -0.25;
                    for (int li = 0; li < lookCoats.Length; li++)
                    {
                        int cid = lookCoats[li];
                        Array.Clear(lBuf, 0, lBuf.Length);
                        lCat.DrawDirect(lPin.AddrOfPinnedObject(), lSide, lSide, lGfx, lSide * 0.5f, lSide * 0.725f, 1.0f, cid, lookPose, 0.5, false, 0, 0, PetLookOptions.Default);
                        Array.Copy(lBuf, lBase, lBuf.Length);
                        int basePx = 0;
                        for (int k = 0; k < lBase.Length; k++) if (((lBase[k] >> 24) & 255) > 20) basePx++;
                        if (basePx < 80) throw new InvalidDataException("Look base render empty for coat " + cid);

                        PetLookOptions[] variants =
                        {
                            PetLookOptions.Create(1, 0, -1, -1),          // Flat
                            PetLookOptions.Create(2, 0, -1, -1),          // Velvet
                            PetLookOptions.Create(0, 1, -1, -1),          // Sticker White
                            PetLookOptions.Create(0, 2, -1, -1),          // Thin Ink
                            PetLookOptions.Create(0, 3, -1, -1),          // Outline None
                            PetLookOptions.Create(0, 0, 0xFF55AA, -1),    // Custom Fur
                            PetLookOptions.Create(0, 0, -1, 0x00E5FF)     // Custom Eye
                        };
                        for (int vi = 0; vi < variants.Length; vi++)
                        {
                            Array.Clear(lBuf, 0, lBuf.Length);
                            lCat.DrawDirect(lPin.AddrOfPinnedObject(), lSide, lSide, lGfx, lSide * 0.5f, lSide * 0.725f, 1.0f, cid, lookPose, 0.5, false, 0, 0, variants[vi]);
                            int painted = 0, diff = 0;
                            for (int k = 0; k < lBuf.Length; k++)
                            {
                                if (((lBuf[k] >> 24) & 255) > 20) painted++;
                                if (lBuf[k] != lBase[k]) diff++;
                            }
                            if (painted < 80)
                                throw new InvalidDataException("Look variant #" + vi + " rendered empty on coat " + cid);
                            if (vi == 0 || vi == 1 || vi == 4 || vi == 5 || vi == 6)
                            {
                                if (diff < 8)
                                    throw new InvalidDataException("Look variant #" + vi + " had no visible delta on coat " + cid + " (diff=" + diff + ")");
                            }
                        }
                    }

                    // Outline 1 (Sticker) -> 3 (None) reuse zero-ghosting check vs fresh Cat
                    int[] lFresh = new int[lSide * lSide];
                    GCHandle fPin = GCHandle.Alloc(lFresh, GCHandleType.Pinned);
                    try
                    {
                        using (var fBmp = new Bitmap(lSide, lSide, lSide * 4, PixelFormat.Format32bppPArgb, fPin.AddrOfPinnedObject()))
                        using (var fGfx = Graphics.FromImage(fBmp))
                        using (var freshCat = new Cat(2))
                        {
                            Array.Clear(lBuf, 0, lBuf.Length);
                            lCat.DrawDirect(lPin.AddrOfPinnedObject(), lSide, lSide, lGfx, lSide * 0.5f, lSide * 0.725f, 1.0f, Characters.RedPanda, lookPose, 0.5, false, 0, 0, PetLookOptions.Create(0, 1, -1, -1));
                            Array.Clear(lBuf, 0, lBuf.Length);
                            lCat.DrawDirect(lPin.AddrOfPinnedObject(), lSide, lSide, lGfx, lSide * 0.5f, lSide * 0.725f, 1.0f, Characters.RedPanda, lookPose, 0.5, false, 0, 0, PetLookOptions.Create(0, 3, -1, -1));
                            freshCat.DrawDirect(fPin.AddrOfPinnedObject(), lSide, lSide, fGfx, lSide * 0.5f, lSide * 0.725f, 1.0f, Characters.RedPanda, lookPose, 0.5, false, 0, 0, PetLookOptions.Create(0, 3, -1, -1));
                            for (int k = 0; k < lBuf.Length; k++)
                                if (lBuf[k] != lFresh[k])
                                    throw new InvalidDataException("OutlineStyle 1->3 reuse left ghosting pixels at index " + k);
                        }
                    }
                    finally { fPin.Free(); }

                    // 0px top clip on ALL 6 Wild pets (30..35) + ALL 6 new Superheroes (36..41) in Backflip & HeroHover
                    string[] wildGest = { "backflip", "heroHover" };
                    double[] wildTimes = { 0.56, 1.25 };
                    for (int wc = Characters.RedFox; wc <= Characters.Prismbara; wc++)
                    {
                        for (int wg = 0; wg < wildGest.Length; wg++)
                        {
                            var wk = new Kitten();
                            var wf = new FrameInput { time = 1.0, dt = 0.02, x = 640, y = 360, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = wc, fastRest = true, reset = true };
                            wk.Step(wf);
                            wf.reset = false;
                            wf.demo = wildGest[wg];
                            wf.time += 0.02;
                            wk.Step(wf);
                            wf.demo = "";
                            int steps = Math.Max(2, (int)Math.Round(wildTimes[wg] / 0.02));
                            for (int s = 0; s < steps; s++) { wf.time += 0.02; wk.Step(wf); }
                            Array.Clear(lBuf, 0, lBuf.Length);
                            lCat.DrawDirect(lPin.AddrOfPinnedObject(), lSide, lSide, lGfx, lSide * 0.5f, lSide * 0.725f, 1.0f, wc, wk.pose, wf.time, false, 0, 0);
                            int painted = 0, topRowOpaque = 0;
                            for (int py = 0; py < lSide; py++)
                            {
                                int rowOff = py * lSide;
                                for (int px = 0; px < lSide; px++)
                                {
                                    if (((lBuf[rowOff + px] >> 24) & 255) > 12)
                                    {
                                        painted++;
                                        if (py == 0) topRowOpaque++;
                                    }
                                }
                            }
                            if (painted < 80)
                                throw new InvalidDataException("Wild pet " + wc + " gesture " + wildGest[wg] + " rendered empty");
                            if (topRowOpaque > 0)
                                throw new InvalidDataException("Wild pet " + wc + " gesture " + wildGest[wg] + " clipped top row y==0 (px=" + topRowOpaque + ")");
                        }
                    }
                }
            }
            finally { lPin.Free(); }
        }

        // 10b. All 8 ReactionFlags live gating + manual demo preservation + SafeClickClearance radius
        {
            // ClickSwat
            var k1 = new Kitten();
            var f1r = new FrameInput { time = 1.0, dt = 0.02, x = 500, y = 400, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = Characters.RedFox, disabledReactions = ReactionFlags.ClickSwat, reset = true };
            k1.Step(f1r); f1r.reset = false;
            bool sawHit = false;
            for (int s = 0; s < 25; s++) { f1r.time += 0.02; f1r.press = s == 0 ? 1 : 0; k1.Step(f1r); if (k1.hit != 0) sawHit = true; }
            if (sawHit) throw new InvalidDataException("ReactionFlags.ClickSwat failed to gate live click swat");

            // ScrollRoll (and manual demo override)
            var k2 = new Kitten();
            var f2r = new FrameInput { time = 1.0, dt = 0.02, x = 500, y = 400, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = Characters.RedPanda, disabledReactions = ReactionFlags.ScrollRoll, reset = true };
            k2.Step(f2r); f2r.reset = false; f2r.scroll = 240; f2r.time += 0.02; k2.Step(f2r);
            if (k2.state == "roll") throw new InvalidDataException("ReactionFlags.ScrollRoll failed to gate live scroll");
            f2r.disabledReactions = ReactionFlags.All; f2r.scroll = 0; f2r.demo = "roll"; f2r.time += 0.02; k2.Step(f2r);
            if (k2.state != "roll") throw new InvalidDataException("Manual Studio demo 'roll' was blocked by disabledReactions");

            // ShakeDizzy
            var k3 = new Kitten();
            var f3r = new FrameInput { time = 1.0, dt = 0.02, x = 570, y = 410, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = Characters.CoralCrab, disabledReactions = ReactionFlags.ShakeDizzy, reset = true };
            k3.Step(f3r); f3r.reset = false;
            for (int s = 0; s < 40; s++)
            {
                f3r.time += 0.02;
                f3r.x = 570 + 85 * Math.Sin(s * 1.15);
                k3.Step(f3r);
                if (k3.state == "spinFall" || k3.state == "purr360")
                    throw new InvalidDataException("ReactionFlags.ShakeDizzy failed to gate shake");
            }

            // DragYarn
            var k4 = new Kitten();
            var f4r = new FrameInput { time = 1.0, dt = 0.02, x = 500, y = 400, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = Characters.GoldenDog, disabledReactions = ReactionFlags.DragYarn, reset = true };
            k4.Step(f4r); f4r.reset = false; f4r.grab = true;
            for (int s = 0; s < 20; s++) { f4r.time += 0.02; k4.Step(f4r); if (k4.ball) throw new InvalidDataException("ReactionFlags.DragYarn failed to gate yarn drag"); }

            // VolumeCall
            var k5 = new Kitten();
            var f5r = new FrameInput { time = 1.0, dt = 0.02, x = 500, y = 400, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = Characters.Capybara, disabledReactions = ReactionFlags.VolumeCall, reset = true };
            k5.Step(f5r); f5r.reset = false; f5r.volume = 1; f5r.time += 0.02; k5.Step(f5r);
            if (k5.voice) throw new InvalidDataException("ReactionFlags.VolumeCall failed to gate volume call");

            // BusySpin
            var k6 = new Kitten();
            var f6r = new FrameInput { time = 1.0, dt = 0.02, x = 500, y = 400, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = Characters.Penguin, disabledReactions = ReactionFlags.BusySpin, reset = true };
            k6.Step(f6r); f6r.reset = false; f6r.busy = true;
            for (int s = 0; s < 30; s++) { f6r.time += 0.02; k6.Step(f6r); if (k6.state == "loading") throw new InvalidDataException("ReactionFlags.BusySpin failed to gate busy spin"); }

            // PounceDrift
            var k7 = new Kitten();
            var f7r = new FrameInput { time = 1.0, dt = 0.02, x = 100, y = 400, width = 1920, height = 1080, unit = 1.0, dpi = 1f, coat = Characters.Voltpaw, disabledReactions = ReactionFlags.PounceDrift, reset = true };
            k7.Step(f7r); f7r.reset = false;
            for (int s = 0; s < 35; s++) { f7r.time += 0.02; f7r.x += 20; k7.Step(f7r); }
            for (int s = 0; s < 20; s++)
            {
                f7r.time += 0.02; f7r.x -= 24; k7.Step(f7r);
                if (k7.state == "drift" || k7.state == "pounce")
                    throw new InvalidDataException("ReactionFlags.PounceDrift failed to gate live drift/pounce");
            }

            // IdleQuirks
            var k8 = new Kitten();
            var f8r = new FrameInput { time = 1.0, dt = 0.05, x = 500, y = 400, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = Characters.Chiikawa, idleToyMode = IdleToys.Yarn, allowSleep = false, disabledReactions = ReactionFlags.IdleQuirks, reset = true };
            k8.Step(f8r); f8r.reset = false;
            for (int s = 0; s < 320; s++)
            {
                f8r.time += 0.05; k8.Step(f8r);
                if (k8.state == "playToy" || k8.state == "wash" || k8.state == "knead" || k8.state == "earScratch" || k8.state == "peekBug")
                    throw new InvalidDataException("ReactionFlags.IdleQuirks failed to gate idle quirk '" + k8.state + "'");
            }

            // SafeClickClearance radius check
            var ks = new Kitten();
            var fs = new FrameInput { time = 1.0, dt = 0.02, x = 500, y = 400, width = 1280, height = 720, unit = 1.0, dpi = 1f, coat = Characters.PawBlack, safeClickClearance = true, reset = true };
            ks.Step(fs); fs.reset = false;
            fs.x = 760;
            for (int s = 0; s < 140; s++) { fs.time += 0.02; ks.Step(fs); }
            double restDist = (ks.path.cursor - ks.path.center).Length;
            if (ks.path.RestRadius < Pursuit.Radius * 1.5 || restDist < Pursuit.Radius * 1.45)
                throw new InvalidDataException("SafeClickClearance failed: RestRadius=" + ks.path.RestRadius + ", dist=" + restDist);
        }

        // 10c. PawPrint & Dot marker color + S < M < L area monotonicity
        {
            int[] markerToys = { CursorToys.PawPrint, CursorToys.Dot };
            for (int mi = 0; mi < markerToys.Length; mi++)
            {
                int[] areas = new int[3];
                bool sawTint = false;
                for (int step = 0; step < 3; step++)
                {
                    int mhx, mhy;
                    using (var mb = CursorToys.RenderCursorBitmap(markerToys[mi], Characters.RedPanda, 48, out mhx, out mhy, 0xE84B3C, step))
                    {
                        if (mb.GetPixel(mhx, mhy).A < 180)
                            throw new InvalidDataException("Marker toy " + markerToys[mi] + " step " + step + " hotspot transparent");
                        int cnt = 0;
                        for (int py = 0; py < mb.Height; py++)
                            for (int px = 0; px < mb.Width; px++)
                            {
                                Color c = mb.GetPixel(px, py);
                                if (c.A >= 160) cnt++;
                                if (c.A >= 200 && c.R > 200 && c.G < 110 && c.B < 100) sawTint = true;
                            }
                        areas[step] = cnt;
                    }
                }
                if (!(areas[0] < areas[1] && areas[1] < areas[2]) || !sawTint)
                    throw new InvalidDataException("Marker S<M<L monotonicity or tint failed for toy " + markerToys[mi] + " (" + areas[0] + "," + areas[1] + "," + areas[2] + ")");
            }
        }

        // 10d. Continuous Volume == 60, surface footsteps PCM16, 9-bit reactionMask migration, squad default == 1, yaw-synced variant preview, hotkeys & SpaceGuard/Kitten motion tests
        effects.SetVolume(60);
        if (effects.Volume != 60)
            throw new InvalidDataException("Continuous Volume 60 failed: got " + effects.Volume);
        effects.RunSurfaceSelfTest();
        if (ReactionFlags.FootstepAudio != (1 << 8) || ReactionFlags.All != 0x1FF)
            throw new InvalidDataException("ReactionFlags 9-bit invariant failed");
        if (MigrateReactionMask(0xAB, true) != (0xAB | ReactionFlags.FootstepAudio) ||
            MigrateReactionMask(0xFF, true) != ReactionFlags.All ||
            MigrateReactionMask(0xAB, false) != 0xAB ||
            MigrateReactionMask(0x00, true) != 0)
            throw new InvalidDataException("Legacy 8-bit reactionMask migration failed");
        if (squadCount != 1 || new StudioWindow.State().SquadCount != 1)
            throw new InvalidDataException("Default squadCount invariant failed (expected 1)");

        // Verify Studio drag-out guard prevents phantom yarn grab and phantom click when dragging out of Studio onto desktop!
        {
            var gDrag = new SpaceGuard();
            bool lIgn = false;
            int e1, e2, e3;
            bool h1, h2, h3;
            Point tp;
            var ptIn = new Point(200, 200);
            var ptOut = new Point(900, 500);
            StepStudioDragOutGuard(true, true, 1, ref lIgn, out e1, out h1);
            int p1 = gDrag.FilterPress(1.0, 0.016, e1, h1, ptIn, PointerKind.Arrow, true, false, 1f, true, out tp);
            StepStudioDragOutGuard(false, true, 0, ref lIgn, out e2, out h2);
            int p2 = gDrag.FilterPress(1.6, 0.6, e2, h2, ptOut, PointerKind.Arrow, false, false, 1f, true, out tp);
            StepStudioDragOutGuard(false, false, 0, ref lIgn, out e3, out h3);
            int p3 = gDrag.FilterPress(1.62, 0.02, e3, h3, ptOut, PointerKind.Arrow, false, false, 1f, true, out tp);
            if (p1 != 0 || p2 != 0 || p3 != 0 || h2 || gDrag.HoldYarnActive || lIgn)
                throw new InvalidDataException("Studio drag-out guard leaked click/drag: p=" + p1 + "," + p2 + "," + p3 + " h2=" + h2 + " yarn=" + gDrag.HoldYarnActive + " lIgn=" + lIgn);

            // A press and release inside Studio must not swallow the next press on the desktop.
            StepStudioDragOutGuard(true, true, 1, ref lIgn, out e1, out h1);
            StepStudioDragOutGuard(true, false, 0, ref lIgn, out e2, out h2);
            StepStudioDragOutGuard(false, true, 1, ref lIgn, out e3, out h3);
            if (e3 != 1 || !h3)
                throw new InvalidDataException("Studio drag-out guard swallowed the first desktop press");

            // Also verify yarnBall.Present mid-hold drains SpaceGuard cleanly (0 phantom click <0.5s, 0 phantom HoldYarnActive >=0.5s)
            for (int longHold = 0; longHold <= 1; longHold++)
            {
                var gYarn = new SpaceGuard();
                bool yIgn = false;
                int ye; bool yh;
                StepStudioDragOutGuard(false, true, 1, ref yIgn, out ye, out yh);
                gYarn.FilterPress(2.0, 0.016, ye, yh, ptOut, PointerKind.Arrow, false, false, 1f, true, out tp);
                // Yarn ball tossed while left button held -> drains FilterPress
                StepStudioDragOutGuard(true, true, 0, ref yIgn, out ye, out yh);
                gYarn.FilterPress(2.02, 0.02, 0, false, ptOut, PointerKind.Arrow, true, false, 1f, true, out tp);
                double relT = longHold == 1 ? 2.65 : 2.10;
                StepStudioDragOutGuard(false, false, 0, ref yIgn, out ye, out yh);
                int yRel = gYarn.FilterPress(relT, relT - 2.02, ye, yh, ptOut, PointerKind.Arrow, false, false, 1f, true, out tp);
                if (yRel != 0 || gYarn.HoldYarnActive || yIgn)
                    throw new InvalidDataException("YarnBall mid-hold drain leaked phantom click/yarn (long=" + longHold + "): rel=" + yRel + " yarn=" + gYarn.HoldYarnActive);
            }
        }

        // Verify Studio hit zones (>= 24x24px on Look Studio/Squad/Size/Theme, 0 overlaps, 0 out-of-bounds) + Badge tint sync
        studio.VerifyHitZonesSelfTest();
        if (Characters.EffectiveBadgeTintRgb(Characters.PawSiamese, PetLookOptions.Default) != Characters.Get(Characters.PawSiamese).Fur ||
            Characters.EffectiveBadgeTintRgb(Characters.PawSiamese, PetLookOptions.Create(0, 0, -1, -1, 1, -1)) == Characters.Get(Characters.PawSiamese).Fur ||
            Characters.EffectiveBadgeTintRgb(Characters.PawSiamese, PetLookOptions.Create(0, 0, -1, -1, 0, 0xCC4488)) == Characters.Get(Characters.PawSiamese).Fur)
            throw new InvalidDataException("EffectiveBadgeTintRgb failed to reflect CoatVariant/CustomMarkRgb");

        // Verify Look Studio 3-variant preview thumbnails rotate synchronously with stage yaw!
        var rotState = new StudioWindow.State
        {
            Coat = Characters.PawSiamese, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0,
            CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, SquadCount = 1,
            CoatVariant = 1, CustomFurRgb = -1, CustomEyeRgb = -1, CustomMarkRgb = -1,
            ReactionMask = ReactionFlags.All, Dpi = 1.0f
        };
        int bucket0, bucket90;
        using (var snapFront = studio.Snapshot(rotState, 0, false, 0, "", 0.0))
        {
            bucket0 = studio.DebugCurrentYawBucket();
            using (var snapTurned = studio.Snapshot(rotState, 0, false, 0, "", 1.57))
            {
                bucket90 = studio.DebugCurrentYawBucket();
                int varDiff = 0;
                // Variant strip occupies right pane Look Studio Row 2 (x: 388..788, y: 516..560 at dpi=1.0)
                for (int px = 388; px < 788; px += 2)
                    for (int py = 516; py < 560; py += 2)
                        if (snapFront.GetPixel(px, py).ToArgb() != snapTurned.GetPixel(px, py).ToArgb())
                            varDiff++;
                if (varDiff < 80 || bucket0 == bucket90)
                    throw new InvalidDataException("Look Studio 3-variant preview cards did not rotate with stageYawOffset (diff=" + varDiff + ", b0=" + bucket0 + ", b90=" + bucket90 + ")");
            }
        }
        Hotkeys.RunSelfTest();
        SpaceGuard.RunSelfTest();

        // 10e. Verify fresh default character is Solalion (39, "solalion", Solar Hero, Group 3) without reordering IDs
        if (initialDefaultCoat != Characters.Solalion ||
            Characters.Solalion != 39 ||
            Characters.PawBlack != 0 ||
            Characters.Get(0).Key != "paw-black" ||
            Characters.Get(-1).Id != 0 ||
            Characters.Get(Characters.Count).Id != 0 ||
            Characters.Get(Characters.Solalion).Key != "solalion" ||
            Characters.Get(Characters.Solalion).DefaultPower != PowerKind.Solar ||
            Characters.GroupOf(Characters.Solalion) != 3 ||
            new StudioWindow.State().Coat != Characters.Solalion ||
            new TrayCatMenu.MenuState().Coat != Characters.Solalion ||
            new PetPackManifest().Coat != Characters.Solalion)
            throw new InvalidDataException("Default character Solalion invariant failed (initialDefaultCoat=" + initialDefaultCoat + ")");
        using (var freshStudio = new StudioWindow())
        using (var freshMenu = new TrayCatMenu())
        {
            if (freshStudio.ActiveGroup != Characters.GroupOf(Characters.Solalion) ||
                freshMenu.ActiveGroup != Characters.GroupOf(Characters.Solalion))
                throw new InvalidDataException("Fresh Studio/TrayMenu activeGroup did not default to Heroes (3)");
        }

        // 10f. Real Win32 TopMost Z-Order & Click-Through invariant test (offscreen 1x1 SW_SHOWNA: zero flash, zero focus steal)
        VerifyWin32ZOrderSelfTest();
    }

    sealed class ZTestPanelWindow : NativeWindow, IDisposable
    {
        public Func<IntPtr> GetAnchor;
        public Func<IntPtr[]> GetSet;
        public Action OnRaise;
        public ZTestPanelWindow()
        {
            CreateHandle(new CreateParams
            {
                Caption = "MyCursorPet ZTest Panel",
                X = -24000, Y = -24000, Width = 1, Height = 1,
                Style = unchecked((int)0x80000000),
                ExStyle = 0x80000 | 0x8 | 0x80 | 0x08000000
            });
        }
        protected override void WndProc(ref Message m)
        {
            DesktopSense.KeepBehindTopMostOverlay(ref m, Handle, GetAnchor, GetSet, OnRaise);
            base.WndProc(ref m);
        }
        public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }
    }

    static void VerifyWin32ZOrderSelfTest()
    {
        const long RequiredOverlayEx = 0x08000028L; // WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOPMOST
        using (var zPet = new OverlayHostWindow())
        using (var zPow = new OverlayHostWindow())
        using (var zPanel = new ZTestPanelWindow())
        {
            SetWindowPos(zPet.Handle, new IntPtr(-1), -24000, -24000, 1, 1, 0x0010);
            SetWindowPos(zPow.Handle, zPet.Handle, -24000, -24000, 1, 1, 0x0010);
            ShowWindow(zPet.Handle, 8);
            ShowWindow(zPow.Handle, 8);
            ShowWindow(zPanel.Handle, 8);

            IntPtr[] overlaySet = new[] { zPet.Handle, zPow.Handle };
            bool raiseFired = false;
            zPanel.GetAnchor = delegate { return zPow.Handle; };
            zPanel.GetSet = delegate { return overlaySet; };
            zPanel.OnRaise = delegate { raiseFired = true; };

            // Assert Pet -> PowerOverlay -> Panel stacking
            SetWindowPos(zPet.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
            SetWindowPos(zPow.Handle, zPet.Handle, 0, 0, 0, 0, 0x041B);

            long petEx = DesktopSense.GetWindowExStyle(zPet.Handle);
            long powEx = DesktopSense.GetWindowExStyle(zPow.Handle);
            if ((petEx & RequiredOverlayEx) != RequiredOverlayEx || (powEx & RequiredOverlayEx) != RequiredOverlayEx)
                throw new InvalidDataException(string.Format("Overlay exStyle missing TOPMOST|TRANSPARENT|NOACTIVATE: pet=0x{0:X} pow=0x{1:X}", petEx, powEx));

            // Simulate StudioWindow / TrayCatMenu attempting to promote itself to HWND_TOP / HWND_TOPMOST
            // both before and after a pet stack re-raise (verifies concrete/cross-band hwndInsertAfter clamping!)
            for (int iter = 0; iter < 2; iter++)
            {
                raiseFired = false;
                SetWindowPos(zPanel.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0013);
                if (raiseFired)
                {
                    SetWindowPos(zPet.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
                    SetWindowPos(zPow.Handle, zPet.Handle, 0, 0, 0, 0, 0x041B);
                }
                if (!DesktopSense.IsAboveInZOrder(zPet.Handle, zPow.Handle) ||
                    !DesktopSense.IsAboveInZOrder(zPow.Handle, zPanel.Handle) ||
                    !DesktopSense.IsAboveInZOrder(zPet.Handle, zPanel.Handle))
                    throw new InvalidDataException("Win32 Z-Order invariant violated at iter " + iter + ": Pet must be strictly above PowerOverlay and both strictly above Panel!");
                SetWindowPos(zPet.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x041B);
                SetWindowPos(zPow.Handle, zPet.Handle, 0, 0, 0, 0, 0x041B);
            }
        }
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
            if (!test) StickyNoteManager.CloseAll(); // --test never loads the notes, saving would erase them
            DailyStats.Flush();
            if (dropShelf != null) { dropShelf.Dispose(); dropShelf = null; }
            if (clipMonitor != null) { clipMonitor.Dispose(); clipMonitor = null; }
            if (spotlight != null) { spotlight.Dispose(); spotlight = null; }
            if (magnifier != null) { magnifier.Dispose(); magnifier = null; }
            if (presHud != null) { presHud.Dispose(); presHud = null; }
            if (ocrNeuralBackend != null) { ocrNeuralBackend.Dispose(); ocrNeuralBackend = null; }
            ocrCoordinator = null;
            ocrWinRtBackend = null;
            ocrPackLocator = null;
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
            PinManager.OnOcrRequested = null;
            PinManager.OnTranslateRequested = null;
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
                overlayRaiseEvent.Dispose();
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
            // 1. All 42 3D characters contact sheet (7 cols x 6 rows)
            int cols = 7, rows = 6, cellW = 216, cellH = 216;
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
                    g.DrawString("MyCursorPet 3D — All 42 Real-Time 3D Characters (Cats · Chiikawa · Đẳng Cấp Thú Cưng · 12 Siêu Anh Hùng · Hoang Dã)", titleF, wb, new RectangleF(0, 0, sheet.Width, 48), fmtC);

                for (int i = 0; i < Characters.Count; i++)
                {
                    int c = i % cols, r = i / cols;
                    int x0 = c * cellW, y0 = 48 + r * cellH;
                    using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, cellW / 2, cellH - 28);
                    using (var db = new SolidBrush(Color.FromArgb(32, 34, 42))) g.FillRectangle(db, x0 + cellW / 2, y0, cellW / 2, cellH - 28);
                    using (var pen = new Pen(Color.FromArgb(210, 206, 200), 1f)) g.DrawRectangle(pen, x0, y0, cellW, cellH);

                    Posture pose = Moves.Idle(0.15);
                    pose.yaw = -0.32; pose.smile = 0.65; pose.blush = 0.45; pose.spark = 0.5;
                    if (Characters.IsHero(i)) pose.wind = 0.75;
                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, cellW, cellH - 28));
                    g.TranslateTransform(x0 + cellW * .5f, y0 + (cellH - 28) * .76f);
                    g.ScaleTransform(1.14f, 1.14f);
                    cat.Draw(g, i, pose, 0.5, false);
                    g.Restore(st);

                    using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + cellH - 28, cellW - 2, 27);
                    using (var tb = new SolidBrush(Color.FromArgb(36, 32, 30)))
                        g.DrawString(string.Format("{0:D2}. {1}", i + 1, loc.Coats[i]), lblF, tb, new RectangleF(x0, y0 + cellH - 28, cellW, 27), fmtC);
                }
                sheet.Save(Path.Combine(outDir, "gallery_all_characters.png"), ImageFormat.Png);
            }

            // 1b. Multi-angle Hero Audit Sheets (2 sheets x 6 heroes x 8 views: Front, 3/4, Side, Back, Sit Back, Run Back, Sleep, HeroHover)
            DumpHeroesAnglesSheet(cat, loc,
                new[] { Characters.Voltpaw, Characters.Emberfox, Characters.Frostbun, Characters.Bouldor, Characters.Duskclaw, Characters.Novahound },
                "Superheroes 1/2 (Voltpaw–Novahound) — 8-View Zero-Clip Audit",
                Path.Combine(outDir, "gallery_heroes_angles_1.png"));
            DumpHeroesAnglesSheet(cat, loc,
                new[] { Characters.Tideguin, Characters.Bloompan, Characters.Galewolf, Characters.Solalion, Characters.Pulsechip, Characters.Prismbara },
                "Superheroes 2/2 (Tideguin–Prismbara) — 8-View Zero-Clip Audit",
                Path.Combine(outDir, "gallery_heroes_angles_2.png"));

            // 1c. Rakko 6-View Cape/Sword Sibling Audit
            DumpRakkoAnglesSheet(cat, Path.Combine(outDir, "gallery_rakko_angles.png"));

            // 1d. All 12 Heroes Solid Black Silhouette Distinctness Test (4x3 on pure white, 3/4 view)
            DumpHeroSilhouettesSheet(cat, loc, Path.Combine(outDir, "gallery_hero_silhouettes.png"));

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
                    else if (i == 1) { pose = Moves.SnowballBossThump(0.62); pose.yaw = 0.06; }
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

            // 5. All 12 Superheroes + 12 Live Direct3D 11 GPU Elemental Powers over split Light (#F5F7FA) / Dark (#14161F) backdrop (4x3)!
            int[] allHeroes = Characters.GroupMembers[3];
            int hCols = 4, hRows = 3, hW = 316, hH = 268;
            using (var sheet = new Bitmap(hCols * hW, hRows * hH + 48, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var titleF = new Font("Segoe UI", 18.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblF = new Font("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.FromArgb(20, 22, 31));
                using (var hdr = new SolidBrush(Color.FromArgb(14, 15, 22))) g.FillRectangle(hdr, 0, 0, sheet.Width, 48);
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString("12 Superheroes + 12 Live " + D3D11SparkRenderer.Shared.BackendName + " Elemental Powers (Split Light #F5F7FA / Dark #14161F)", titleF, wb, new RectangleF(0, 0, sheet.Width, 48), fmtC);

                for (int i = 0; i < allHeroes.Length; i++)
                {
                    int cid = allHeroes[i];
                    CharacterSpec sp = Characters.Get(cid);
                    int c = i % hCols, r = i / hCols;
                    int x0 = c * hW, y0 = 48 + r * hH;
                    int bodyH = hH - 28;
                    int splitX = (int)Math.Round(hW * 0.44f);
                    using (var lb = new SolidBrush(Color.FromArgb(245, 247, 250))) g.FillRectangle(lb, x0 + 1, y0 + 1, splitX - 1, bodyH - 1);
                    using (var db = new SolidBrush(Color.FromArgb(20, 22, 31))) g.FillRectangle(db, x0 + splitX, y0 + 1, hW - splitX - 1, bodyH - 1);
                    using (var pen = new Pen(Color.FromArgb(72, 76, 94), 1f)) g.DrawRectangle(pen, x0, y0, hW, hH);

                    float heroCx = hW * 0.60f;
                    var pe = new PowerEngine();
                    for (int f = 0; f < 20; f++)
                        pe.Step(0.032, sp.DefaultPower, sp, heroCx, bodyH * 0.72f, 1.15f, "run", f == 10 ? 1 : 0, f == 16, heroCx + 22f, bodyH * 0.56f, -195f, 0f, false);
                    List<SparkGpu> sparks = pe.CollectSparks(sp, 1.15f);
                    D3D11SparkRenderer.Shared.CompositeOntoGraphics(sparks, 0f, 0f, hW, bodyH, g, x0, y0);

                    Posture pose = Moves.Locomotion(0.25, 0.25, 78);
                    pose.yaw = -0.52;
                    pose.wind = 1.05;
                    pose.spark = 0.85;
                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, hW, bodyH));
                    g.TranslateTransform(x0 + heroCx, y0 + bodyH * .76f);
                    g.ScaleTransform(1.12f, 1.12f);
                    cat.Draw(g, cid, pose, 0.6, false);
                    g.Restore(st);

                    using (var bar = new SolidBrush(Color.FromArgb(18, 20, 28))) g.FillRectangle(bar, x0 + 1, y0 + bodyH, hW - 2, 27);
                    string heroLbl = loc.Coats[cid].IndexOf('(') >= 0 ? loc.Coats[cid] : (loc.Coats[cid] + " · " + loc.PowerNames[(int)sp.DefaultPower + 1]);
                    using (var tb = new SolidBrush(Color.White))
                        g.DrawString(heroLbl, lblF, tb, new RectangleF(x0, y0 + bodyH, hW, 27), fmtC);
                }
                sheet.Save(Path.Combine(outDir, "gallery_superheroes_gpu.png"), ImageFormat.Png);
            }

            // 5b. High-Res Cinematic VFX Showcase for the 6 New Heroes (Dark Cinema Run+Burst · Split Light/Dark Audit · HeroHover Unleash)!
            int[] newSix = { Characters.Tideguin, Characters.Bloompan, Characters.Galewolf, Characters.Solalion, Characters.Pulsechip, Characters.Prismbara };
            string[] newSixSub =
            {
                "Water · Hydro-Jet Abyssal Surge",
                "Nature · Anime Sakura Tempest",
                "Wind · Supersonic Tempest Blade",
                "Solar · Supernova God-Ray Corona",
                "Sonic · Cyber Bass Overdrive",
                "Crystal · Arcane Prism Singularity"
            };
            int cCols = 3, cW = 368, cH = 264, hdrH = 74;
            string[] colNames = { "Dark Cinema · Dash + Burst", "Split Light #F8FAFC / Dark #14161F", "HeroHover Ultimate Unleash" };
            using (var sheet = new Bitmap(cCols * cW, newSix.Length * cH + hdrH, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var titleF = new Font("Segoe UI", 20f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var subF = new Font("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblF = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.FromArgb(14, 16, 24));
                using (var hdr = new SolidBrush(Color.FromArgb(11, 13, 20))) g.FillRectangle(hdr, 0, 0, sheet.Width, hdrH);
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString("6 New Superheroes — Cinematic " + D3D11SparkRenderer.Shared.BackendName + " VFX Showcase", titleF, wb, new RectangleF(0, 6, sheet.Width, 34), fmtC);
                using (var mb = new SolidBrush(Color.FromArgb(170, 184, 212)))
                    for (int c = 0; c < cCols; c++)
                        g.DrawString(colNames[c], subF, mb, new RectangleF(c * cW, 42, cW, 28), fmtC);

                for (int r = 0; r < newSix.Length; r++)
                {
                    int cid = newSix[r];
                    CharacterSpec sp = Characters.Get(cid);
                    int y0 = hdrH + r * cH;
                    int bodyH = cH - 28;
                    for (int c = 0; c < cCols; c++)
                    {
                        int x0 = c * cW;
                        if (c == 0)
                        {
                            using (var bg = new LinearGradientBrush(new Rectangle(x0, y0, cW, bodyH), Color.FromArgb(14, 18, 30), Color.FromArgb(8, 10, 18), LinearGradientMode.Vertical))
                                g.FillRectangle(bg, x0 + 1, y0 + 1, cW - 2, bodyH - 1);
                        }
                        else if (c == 1)
                        {
                            int splitX = (int)Math.Round(cW * 0.48f);
                            using (var lb = new SolidBrush(Color.FromArgb(248, 250, 252))) g.FillRectangle(lb, x0 + 1, y0 + 1, splitX - 1, bodyH - 1);
                            using (var db = new SolidBrush(Color.FromArgb(20, 22, 31))) g.FillRectangle(db, x0 + splitX, y0 + 1, cW - splitX - 1, bodyH - 1);
                        }
                        else
                        {
                            using (var bg = new LinearGradientBrush(new Rectangle(x0, y0, cW, bodyH), Color.FromArgb(19, 23, 38), Color.FromArgb(11, 13, 22), LinearGradientMode.Vertical))
                                g.FillRectangle(bg, x0 + 1, y0 + 1, cW - 2, bodyH - 1);
                        }
                        using (var pen = new Pen(Color.FromArgb(52, 58, 78), 1f)) g.DrawRectangle(pen, x0, y0, cW, cH);

                        var pe = new PowerEngine();
                        float heroCx = c == 2 ? cW * 0.50f : cW * 0.62f;
                        float feetY = bodyH * (c == 2 ? 0.78f : 0.74f);
                        float kSc = 1.24f;
                        if (c < 2)
                        {
                            for (int f = 0; f < 20; f++)
                                pe.Step(0.032, sp.DefaultPower, sp, heroCx, feetY, kSc, "run", f == 10 ? 1 : 0, f == 16, heroCx + 24f, feetY - 30f, -210f, 0f, false, sp.DefaultPower == PowerKind.Sonic ? 0.80f : 0f);
                        }
                        else
                        {
                            for (int f = 0; f < 18; f++)
                                pe.Step(0.032, sp.DefaultPower, sp, heroCx, feetY, kSc, "heroHover", f == 13 ? 3 : 0, f == 15, heroCx, feetY - 34f, 0f, 0f, false, sp.DefaultPower == PowerKind.Sonic ? 0.92f : 0f);
                        }
                        List<SparkGpu> sparks = pe.CollectSparks(sp, kSc);
                        D3D11SparkRenderer.Shared.CompositeOntoGraphics(sparks, 0f, 0f, cW, bodyH, g, x0, y0);

                        Posture pose = c == 2 ? Moves.HeroHover(0.50, cid) : Moves.Locomotion(0.25, 0.25, 78);
                        pose.yaw = c == 2 ? -0.32 : -0.52;
                        pose.wind = 1.10;
                        pose.spark = 0.95;
                        var st = g.Save();
                        g.SetClip(new Rectangle(x0, y0, cW, bodyH));
                        g.TranslateTransform(x0 + heroCx, y0 + bodyH * (c == 2 ? 0.80f : 0.77f));
                        g.ScaleTransform(1.18f, 1.18f);
                        cat.Draw(g, cid, pose, 0.6, false);
                        g.Restore(st);

                        using (var bar = new SolidBrush(Color.FromArgb(16, 18, 26))) g.FillRectangle(bar, x0 + 1, y0 + bodyH, cW - 2, 27);
                        using (var tb = new SolidBrush(Color.FromArgb(236, 240, 248)))
                            g.DrawString(loc.Coats[cid] + " — " + newSixSub[r], lblF, tb, new RectangleF(x0, y0 + bodyH, cW, 27), fmtC);
                    }
                }
                sheet.Save(Path.Combine(outDir, "gallery_vfx_cinematic_6new.png"), ImageFormat.Png);
            }
        }

        // 6. All 36 Signature Props + 7 Classic Toy Cursors contact sheet (8 cols x 6 rows)
        int propTotal = Enum.GetValues(typeof(PropKind)).Length;
        int[] propSampleChars = new int[propTotal];
        for (int p = 0; p < propTotal; p++) propSampleChars[p] = -1;
        for (int cid = 0; cid < Characters.Count; cid++)
        {
            int pk = (int)Characters.Get(cid).SignatureProp;
            if (pk >= 0 && pk < propTotal && propSampleChars[pk] < 0)
                propSampleChars[pk] = cid;
        }
        int[] classicToys = { CursorToys.Default, CursorToys.Laser, CursorToys.Yarn, CursorToys.Feather, CursorToys.Mouse, CursorToys.Dot, CursorToys.Custom };
        int totalTiles = propTotal + classicToys.Length;
        int pCols = 8, pRows = (totalTiles + pCols - 1) / pCols, pW = 152, pH = 148;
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
                g.DrawString("All " + propTotal + " Signature Prop Cursors + 7 Classic Toys (Red Cross = Verified Opaque Hotspot)", titleF, wb, new RectangleF(0, 0, sheet.Width, 44), fmtC);

            for (int i = 0; i < totalTiles; i++)
            {
                int c = i % pCols, r = i / pCols;
                int x0 = c * pW, y0 = 44 + r * pH;
                using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, pW / 2, pH - 40);
                using (var db = new SolidBrush(Color.FromArgb(34, 36, 46))) g.FillRectangle(db, x0 + pW / 2, y0, pW / 2, pH - 40);
                using (var pen = new Pen(Color.FromArgb(206, 202, 196), 1f)) g.DrawRectangle(pen, x0, y0, pW, pH);

                int toyId = i < propTotal ? CursorToys.Signature : classicToys[i - propTotal];
                int charId = i < propTotal ? Math.Max(0, propSampleChars[i]) : Characters.Chiikawa;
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
                string topTxt = i < propTotal ? loc.PropNames[i] : loc.Cursors[toyId];
                string botTxt = i < propTotal ? loc.Coats[charId] : "Đồ chơi cơ bản";
                using (var tb = new SolidBrush(Color.FromArgb(34, 30, 28)))
                    g.DrawString(topTxt, lblF, tb, new RectangleF(x0 + 2, y0 + pH - 38, pW - 4, 19), fmtC);
                using (var sb = new SolidBrush(Color.FromArgb(118, 108, 100)))
                    g.DrawString(botTxt, subF, sb, new RectangleF(x0 + 2, y0 + pH - 20, pW - 4, 17), fmtC);
            }
            sheet.Save(Path.Combine(outDir, "gallery_cursors_props.png"), ImageFormat.Png);
        }

        // 7. Studio UI snapshots across 5 tabs, 3 themes & Mảng D features
        using (var stWin = new StudioWindow())
        {
            using (var s0 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Snowball, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 0, false))
                s0.Save(Path.Combine(outDir, "studio_tab0_slop_light.png"), ImageFormat.Png);
            using (var s0h = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Voltpaw, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 1, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 0, false))
                s0h.Save(Path.Combine(outDir, "studio_tab0_heroes_redyarn.png"), ImageFormat.Png);
            using (var s0hd = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Tideguin, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, PowerOverride = 8, IdleToyMode = IdleToys.Any, Theme = 0, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 0, true))
                s0hd.Save(Path.Combine(outDir, "studio_tab0_heroes_dark.png"), ImageFormat.Png);
            using (var s0hj = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Galewolf, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 4, CursorToy = CursorToys.Signature, PowerOverride = 10, IdleToyMode = IdleToys.Any, Theme = 2, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 0, false))
                s0hj.Save(Path.Combine(outDir, "studio_tab0_heroes_ja.png"), ImageFormat.Png);
            using (var s0w = stWin.Snapshot(new StudioWindow.State { Coat = Characters.RedPanda, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, ShadingMode = 2, OutlineStyle = 1, CoatVariant = 1, CustomFurRgb = 0xF49AC2, CustomMarkRgb = 0x8F7AA8, CustomEyeRgb = 0x2AB8FF, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 0, true))
                s0w.Save(Path.Combine(outDir, "studio_tab0_wild_look_dark.png"), ImageFormat.Png);
            using (var s0varL = stWin.Snapshot(new StudioWindow.State { Coat = Characters.PawSiamese, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, CoatVariant = 1, CustomFurRgb = -1, CustomMarkRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 0, false, 0, "", 0.0))
                s0varL.Save(Path.Combine(outDir, "studio_tab0_look_variants_light.png"), ImageFormat.Png);
            using (var s0varRot = stWin.Snapshot(new StudioWindow.State { Coat = Characters.PawWhite, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, CoatVariant = 2, CustomFurRgb = -1, CustomMarkRgb = 0xE67E35, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 0, true, 0, "", 1.35))
                s0varRot.Save(Path.Combine(outDir, "studio_tab0_look_variants_rotated_dark.png"), ImageFormat.Png);
            using (var s1 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Rakko, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.PawPrint, IdleToyMode = IdleToys.Any, Theme = 0, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = 0xE84B3C, MarkerSizeStep = 1, SafeClickClearance = true, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HidePet = true, FullCursorPack = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 1, true))
                s1.Save(Path.Combine(outDir, "studio_tab1_cursor_dark.png"), ImageFormat.Png);
            using (var s2 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Chiikawa, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Fish, Theme = 2, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, ShowBones = true, Dpi = 1.25f }, 2, false, 0))
                s2.Save(Path.Combine(outDir, "studio_tab2_actions_gold.png"), ImageFormat.Png);
            using (var s2tL = stWin.Snapshot(new StudioWindow.State { Coat = Characters.PawSiamese, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Fish, Theme = 0, CoatVariant = 1, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, BongoOnType = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 2, false, 2))
                s2tL.Save(Path.Combine(outDir, "studio_tab2_triggers_light.png"), ImageFormat.Png);
            using (var s2t = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Capybara, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Fish, Theme = 0, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All & ~ReactionFlags.ShakeDizzy, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, BongoOnType = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 2, true, 2))
                s2t.Save(Path.Combine(outDir, "studio_tab2_triggers_dark.png"), ImageFormat.Png);
            using (var s3 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Emberfox, Size = 2, Volume = 60, OpacityIndex = 3, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, SquadCount = 1, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 3, false))
                s3.Save(Path.Combine(outDir, "studio_tab3_settings_light.png"), ImageFormat.Png);
            using (var s3d = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Solalion, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 1, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, SquadCount = 1, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 3, true))
                s3d.Save(Path.Combine(outDir, "studio_tab3_settings_dark_en.png"), ImageFormat.Png);
            using (var s4 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Snowball, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, SquadCount = 3, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, MusicDance = true, ContextAware = true, EyeRest20 = true, SpotlightOn = true, PomodoroBadge = "Tập trung 24:15", StatsSummary = "Hôm nay: 18.4 m · 420 click · 6 ảnh · 2 OCR · 2 phiên tập trung", Dpi = 1.25f }, 4, false))
                s4.Save(Path.Combine(outDir, "studio_tab4_tools_light.png"), ImageFormat.Png);
            using (var s4d = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Voltpaw, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 1, SquadCount = 2, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, MusicDance = true, ContextAware = true, MagnifierOn = true, PresHudOn = true, StatsSummary = "Hôm nay: 18.4 m · 420 click · 6 ảnh · 2 OCR · 2 phiên tập trung", Dpi = 1.25f }, 4, true))
                s4d.Save(Path.Combine(outDir, "studio_tab4_tools_dark.png"), ImageFormat.Png);
            using (var s2a = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Voltpaw, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Fish, Theme = 2, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, BongoOnType = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, ShowBones = false, Dpi = 1.25f }, 2, false, 1))
                s2a.Save(Path.Combine(outDir, "studio_tab2_actions_adv_gold.png"), ImageFormat.Png);
            using (var s5w = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Solalion, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 5, false, 0))
                s5w.Save(Path.Combine(outDir, "studio_tab5_support_wise_light.png"), ImageFormat.Png);
            using (var s5wd = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Solalion, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 1, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 5, true, 0))
                s5wd.Save(Path.Combine(outDir, "studio_tab5_support_wise_dark.png"), ImageFormat.Png);
            using (var s5s = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Solalion, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 0, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 5, false, 1))
                s5s.Save(Path.Combine(outDir, "studio_tab5_support_swift_light.png"), ImageFormat.Png);
            using (var s5sd = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Voltpaw, Size = 2, Volume = 60, OpacityIndex = 4, Lang = 4, CursorToy = CursorToys.Signature, IdleToyMode = IdleToys.Any, Theme = 1, CustomFurRgb = -1, CustomEyeRgb = -1, ReactionMask = ReactionFlags.All, MarkerRgb = -1, MarkerSizeStep = 1, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 5, true, 1))
                s5sd.Save(Path.Combine(outDir, "studio_tab5_support_swift_dark_ja.png"), ImageFormat.Png);
        }
        using (var snipDemo = RenderV2SnipEditorDemo(Characters.Snowball))
            snipDemo.Save(Path.Combine(outDir, "snip_editor_demo.png"), ImageFormat.Png);
        using (var tbDemo = SnipToolbarRenderer.RenderDemoComparison(Characters.Snowball, 1.25f))
            tbDemo.Save(Path.Combine(outDir, "snip_v2_toolbar_showcase.png"), ImageFormat.Png);
        using (var scDemo = RenderV2ScrollPreviewComparison())
            scDemo.Save(Path.Combine(outDir, "snip_v2_scroll_preview.png"), ImageFormat.Png);
        using (var ocrDemo = RenderV2OcrOverlayComparison())
            ocrDemo.Save(Path.Combine(outDir, "snip_v2_ocr_overlay.png"), ImageFormat.Png);

        // 8. Custom Cat-Eared Popover Tray Menu previews (Light + Dark + White-Fur Snowball + 12-Hero 4x3 strip)
        using (var tm = new TrayCatMenu())
        {
            using (var mb = tm.Snapshot(new TrayCatMenu.MenuState { Coat = Characters.RedPanda, Size = 2, Volume = 60, Lang = 0, Theme = 0, Paused = false, HidePet = false, YarnBallOut = false, Dpi = 1.25f, Look = PetLookOptions.Default }, false))
                mb.Save(Path.Combine(outDir, "tray_cat_menu_preview.png"), ImageFormat.Png);
            using (var mbDark = tm.Snapshot(new TrayCatMenu.MenuState { Coat = Characters.Snowball, Size = 2, Volume = 60, Lang = 0, Theme = 2, Paused = false, HidePet = false, YarnBallOut = true, Dpi = 1.25f, Look = PetLookOptions.Default }, true))
                mbDark.Save(Path.Combine(outDir, "tray_cat_menu_dark_snowball.png"), ImageFormat.Png);
            using (var mbHeroL = tm.Snapshot(new TrayCatMenu.MenuState { Coat = Characters.Tideguin, Size = 2, Volume = 60, Lang = 0, Theme = 0, Paused = false, HidePet = false, YarnBallOut = false, Dpi = 1.25f, Look = PetLookOptions.Default }, false))
                mbHeroL.Save(Path.Combine(outDir, "tray_cat_menu_heroes_light.png"), ImageFormat.Png);
            using (var mbHeroD = tm.Snapshot(new TrayCatMenu.MenuState { Coat = Characters.Prismbara, Size = 2, Volume = 60, Lang = 0, Theme = 1, Paused = false, HidePet = false, YarnBallOut = false, Dpi = 1.25f, Look = PetLookOptions.Default }, true))
                mbHeroD.Save(Path.Combine(outDir, "tray_cat_menu_heroes_dark.png"), ImageFormat.Png);
        }

        // 8b. Gallery: 6 Wild 3D Pets (30..35) on clean split Light/Dark showcase
        using (var wCat = new Cat(2))
        {
            int wCols = 3, wRows = 2, wW = 260, wH = 248;
            using (var sheet = new Bitmap(wCols * wW, wRows * wH + 48, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var titleF = new Font("Segoe UI", 19f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblF = new Font("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var subF = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.FromArgb(245, 243, 238));
                using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 48);
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString("MyCursorPet 3D — 6 New Wild 3D Animals (Group 5 · Mảng D Showcase)", titleF, wb, new RectangleF(0, 0, sheet.Width, 48), fmtC);

                for (int i = 0; i < 6; i++)
                {
                    int cid = Characters.RedFox + i;
                    int c = i % wCols, r = i / wCols;
                    int x0 = c * wW, y0 = 48 + r * wH;
                    using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, wW / 2, wH - 42);
                    using (var db = new SolidBrush(Color.FromArgb(32, 34, 42))) g.FillRectangle(db, x0 + wW / 2, y0, wW / 2, wH - 42);
                    using (var pen = new Pen(Color.FromArgb(206, 202, 196), 1f)) g.DrawRectangle(pen, x0, y0, wW, wH);

                    Posture pose = Moves.Idle(0.18);
                    pose.yaw = -0.32; pose.smile = 0.72; pose.blush = 0.45; pose.spark = 0.55;
                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, wW, wH - 42));
                    g.TranslateTransform(x0 + wW * .5f, y0 + (wH - 42) * .76f);
                    g.ScaleTransform(1.26f, 1.26f);
                    wCat.Draw(g, cid, pose, 0.5, false);
                    g.Restore(st);

                    // Corner signature prop preview
                    CursorToys.DrawToyIcon(g, new RectangleF(x0 + wW - 44, y0 + 10, 34, 34), CursorToys.Signature, cid, true, null);

                    using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + wH - 42, wW - 2, 41);
                    using (var tb = new SolidBrush(Color.FromArgb(34, 30, 28)))
                        g.DrawString(string.Format("{0:D2}. {1}", cid + 1, loc.Coats[cid]), lblF, tb, new RectangleF(x0 + 4, y0 + wH - 41, wW - 8, 21), fmtC);
                    using (var sb = new SolidBrush(Color.FromArgb(118, 108, 100)))
                        g.DrawString(loc.PropNames[(int)Characters.Get(cid).SignatureProp] + " · " + Locale.LocalizeCallWord(0, Characters.Get(cid).CallWord), subF, sb, new RectangleF(x0 + 4, y0 + wH - 21, wW - 8, 19), fmtC);
                }
                sheet.Save(Path.Combine(outDir, "gallery_wild_6_pets.png"), ImageFormat.Png);
            }

            // 8c. Gallery: Look Studio Modes (Soft 3D vs Flat vs Velvet + 4 Outlines + Custom Fur/Eye Colors)
            int lCols = 4, lRows = 3, lW = 240, lH = 228;
            int[] lmCoats =
            {
                Characters.RedPanda, Characters.RedPanda, Characters.RedPanda, Characters.Capybara,
                Characters.PawBlack, Characters.PawBlack, Characters.PawBlack, Characters.PawBlack,
                Characters.Chiikawa, Characters.Chiikawa, Characters.CoralCrab, Characters.Penguin
            };
            PetLookOptions[] lmOpts =
            {
                PetLookOptions.Create(0, 0, -1, -1),
                PetLookOptions.Create(1, 0, -1, -1),
                PetLookOptions.Create(2, 0, -1, -1),
                PetLookOptions.Create(1, 1, 0xF49AC2, 0x2AB8FF),
                PetLookOptions.Create(0, 0, -1, -1),
                PetLookOptions.Create(0, 1, -1, -1),
                PetLookOptions.Create(0, 2, -1, -1),
                PetLookOptions.Create(0, 3, -1, -1),
                PetLookOptions.Create(0, 0, 0xA78BFA, 0x2AB8FF),
                PetLookOptions.Create(2, 1, 0xF48C45, 0x4ADE80),
                PetLookOptions.Create(2, 1, 0x68B8F0, 0xFFCC33),
                PetLookOptions.Create(1, 2, 0xF49AC2, 0xFFCC33)
            };
            string[] lmLabels =
            {
                "Soft 3D (Default)", "Flat Cartoon", "Plush Velvet", "Flat + Pink Capybara",
                "Outline: Auto", "Outline: Sticker White", "Outline: Thin Ink", "Outline: Off (None)",
                "Custom Fur + Eye (Violet)", "Velvet + Ginger Chiikawa", "Velvet + Sky Coral Crab", "Flat + Sakura Penguin"
            };
            using (var sheet = new Bitmap(lCols * lW, lRows * lH + 46, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var titleF = new Font("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblF = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.FromArgb(245, 243, 238));
                using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 46);
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString("MyCursorPet 3D — Look Studio (Soft 3D · Flat · Velvet · 4 Outlines · Custom Fur & Eye RGB)", titleF, wb, new RectangleF(0, 0, sheet.Width, 46), fmtC);

                for (int i = 0; i < 12; i++)
                {
                    int c = i % lCols, r = i / lCols;
                    int x0 = c * lW, y0 = 46 + r * lH;
                    using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, lW / 2, lH - 32);
                    using (var db = new SolidBrush(Color.FromArgb(32, 34, 42))) g.FillRectangle(db, x0 + lW / 2, y0, lW / 2, lH - 32);
                    using (var pen = new Pen(Color.FromArgb(206, 202, 196), 1f)) g.DrawRectangle(pen, x0, y0, lW, lH);

                    Posture pose = Moves.Idle(0.16);
                    pose.yaw = -0.26; pose.smile = 0.72; pose.blush = 0.45; pose.spark = 0.5;
                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, lW, lH - 32));
                    g.TranslateTransform(x0 + lW * .5f, y0 + (lH - 32) * .76f);
                    g.ScaleTransform(1.20f, 1.20f);
                    wCat.Draw(g, lmCoats[i], pose, 0.5, false, 0, 0, lmOpts[i]);
                    g.Restore(st);

                    using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + lH - 32, lW - 2, 31);
                    using (var tb = new SolidBrush(Color.FromArgb(34, 30, 28)))
                        g.DrawString(lmLabels[i], lblF, tb, new RectangleF(x0 + 4, y0 + lH - 32, lW - 8, 30), fmtC);
                }
                sheet.Save(Path.Combine(outDir, "gallery_look_modes.png"), ImageFormat.Png);
            }

            // 8d. Gallery: 3 Coat Pattern Variants Comparison Sheet (6 iconic pets x 3 variants on split Light/Dark backdrop)
            int[] cvCoats =
            {
                Characters.PawSiamese,
                Characters.PawWhite,
                Characters.PawBlack,
                Characters.RedFox,
                Characters.RedPanda,
                Characters.Solalion
            };
            int cvCols = 3, cvRows = cvCoats.Length, cvW = 248, cvH = 212, cvLeft = 148, cvHdr = 48;
            using (var sheet = new Bitmap(cvLeft + cvCols * cvW, cvHdr + cvRows * cvH, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var titleF = new Font("Segoe UI", 15.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblF = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.FromArgb(245, 243, 238));
                using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, cvHdr);
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString("MyCursorPet 3D — 3 Coat Variants (Xiêm Lynx/Star · Trắng Tuyền/Van · Tất Trắng/Sao Trán · Tuyết/Hoàng Hôn)", titleF, wb, new RectangleF(8, 0, sheet.Width - 16, cvHdr), fmtC);

                for (int r = 0; r < cvRows; r++)
                {
                    int cid = cvCoats[r];
                    int y0 = cvHdr + r * cvH;
                    using (var rowBg = new SolidBrush(r % 2 == 0 ? Color.FromArgb(250, 248, 244) : Color.FromArgb(240, 237, 232)))
                        g.FillRectangle(rowBg, 0, y0, cvLeft, cvH);
                    using (var tb = new SolidBrush(Color.FromArgb(34, 30, 28)))
                        g.DrawString(loc.Coats[cid], lblF, tb, new RectangleF(6, y0, cvLeft - 12, cvH), fmtC);

                    for (int v = 0; v < cvCols; v++)
                    {
                        int x0 = cvLeft + v * cvW;
                        int bodyH = cvH - 28;
                        using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, cvW / 2, bodyH);
                        using (var db = new SolidBrush(Color.FromArgb(32, 34, 42))) g.FillRectangle(db, x0 + cvW / 2, y0, cvW / 2, bodyH);
                        using (var pen = new Pen(Color.FromArgb(206, 202, 196), 1f)) g.DrawRectangle(pen, x0, y0, cvW, cvH);

                        Posture pose = Moves.Idle(0.16);
                        pose.yaw = -0.38; pose.smile = 0.72; pose.blush = 0.45; pose.spark = 0.5;
                        var st = g.Save();
                        g.SetClip(new Rectangle(x0, y0, cvW, bodyH));
                        g.TranslateTransform(x0 + cvW * 0.5f, y0 + bodyH * 0.77f);
                        g.ScaleTransform(1.16f, 1.16f);
                        wCat.Draw(g, cid, pose, 0.5, false, 0, 0, PetLookOptions.Create(0, 0, -1, -1, v, -1));
                        g.Restore(st);

                        using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + bodyH, cvW - 2, 27);
                        using (var tb = new SolidBrush(Color.FromArgb(34, 30, 28)))
                            g.DrawString(string.Format("V{0}: {1}", v, loc.GetCoatVariantLabel(cid, v)), lblF, tb, new RectangleF(x0 + 4, y0 + bodyH, cvW - 8, 26), fmtC);
                    }
                }
                sheet.Save(Path.Combine(outDir, "gallery_coat_variants.png"), ImageFormat.Png);
            }
        }

        // 9. All 12 New Advanced 3D Gestures 4x3 Showcase Contact Sheet (across representative pets)
        int[] advCoats =
        {
            Characters.PawBlack, Characters.Voltpaw, Characters.PawTabby, Characters.PawOrange,
            Characters.Chiikawa, Characters.Hachiware, Characters.PawCalico, Characters.Max,
            Characters.Usagi, Characters.Snowball, Characters.PawWhite, Characters.Frostbun
        };
        int agCols = 4, agRows = 3, agW = 240, agH = 236;
        using (var agCat = new Cat(2))
        using (var sheet = new Bitmap(agCols * agW, agRows * agH + 46, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(sheet))
        using (var titleF = new Font("Segoe UI", 18f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var lblF = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var subF = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.FromArgb(245, 243, 238));
            using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 46);
            using (var wb = new SolidBrush(Color.White))
                g.DrawString("MyCursorPet 3D — 12 Advanced Procedural 3D Gestures (Mảng C Showcase)", titleF, wb, new RectangleF(0, 0, sheet.Width, 46), fmtC);

            for (int i = 0; i < 12; i++)
            {
                int c = i % agCols, r = i / agCols;
                int x0 = c * agW, y0 = 46 + r * agH;
                using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, agW / 2, agH - 38);
                using (var db = new SolidBrush(Color.FromArgb(32, 34, 42))) g.FillRectangle(db, x0 + agW / 2, y0, agW / 2, agH - 38);
                using (var pen = new Pen(Color.FromArgb(206, 202, 196), 1f)) g.DrawRectangle(pen, x0, y0, agW, agH);

                int cid = advCoats[i];
                Posture pose;
                switch (i)
                {
                    case 0: pose = Moves.Backflip(0.42); pose.yaw = -0.78; break;
                    case 1: pose = Moves.Drift(0.36, 1); pose.yaw -= 0.45; break;
                    case 2: pose = Moves.Stalk(0.55); pose.yaw = -0.62; break;
                    case 3: pose = Moves.ChaseTail(0.44); pose.yaw = -0.82; break;
                    case 4: pose = Moves.WaveHello(0.44); pose.yaw = -0.14; break;
                    case 5: pose = Moves.Sneeze(0.52); pose.yaw = -0.35; break;
                    case 6: pose = Moves.BigYawn(0.36); pose.yaw = -0.68; break;
                    case 7: pose = Moves.BellyFlop(0.50); pose.yaw = -0.32; break;
                    case 8: pose = Moves.VictoryDance(0.45); pose.yaw = -0.14; break;
                    case 9: pose = Moves.EdgePeek(0.56); pose.yaw = -0.25; break;
                    case 10: pose = Moves.BongoPaws(0.044, 1); pose.yaw = -0.28; break;
                    default: pose = Moves.HeroHover(0.50, cid); pose.yaw = -0.32; break;
                }

                var st = g.Save();
                g.SetClip(new Rectangle(x0, y0, agW, agH - 38));
                g.TranslateTransform(x0 + agW * .5f, y0 + (agH - 38) * .76f);
                g.ScaleTransform(1.06f, 1.06f);
                agCat.Draw(g, cid, pose, 0.55, false);
                g.Restore(st);

                using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + agH - 38, agW - 2, 37);
                using (var tb = new SolidBrush(Color.FromArgb(34, 30, 28)))
                    g.DrawString(string.Format("{0:D2}. {1}", i + 1, loc.StudioActions[16 + i]), lblF, tb, new RectangleF(x0 + 4, y0 + agH - 37, agW - 8, 19), fmtC);
                using (var sb = new SolidBrush(Color.FromArgb(118, 108, 100)))
                    g.DrawString(loc.Coats[cid], subF, sb, new RectangleF(x0 + 4, y0 + agH - 19, agW - 8, 17), fmtC);
            }
            sheet.Save(Path.Combine(outDir, "gallery_advanced_gestures.png"), ImageFormat.Png);
        }
    }

    static void DumpHeroesAnglesSheet(Cat cat, Locale loc, int[] heroIds, string title, string path)
    {
        int aCols = 8, aRows = heroIds.Length, aW = 196, aH = 192, leftW = 156, hdrH = 66;
        string[] viewNames = { "Front 0°", "3/4 -35°", "Side 90°", "Back 180°", "Sit Back 155°", "Run Back 160°", "Sleep", "HeroHover" };
        using (var sheet = new Bitmap(leftW + aCols * aW, hdrH + aRows * aH, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(sheet))
        using (var titleF = new Font("Segoe UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var lblF = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.FromArgb(242, 240, 236));
            using (var hdr = new SolidBrush(Color.FromArgb(24, 25, 34))) g.FillRectangle(hdr, 0, 0, sheet.Width, hdrH);
            using (var wb = new SolidBrush(Color.White))
            {
                g.DrawString(title, titleF, wb, new RectangleF(0, 2, sheet.Width, 32), fmtC);
                for (int c = 0; c < aCols; c++)
                    g.DrawString(viewNames[c], lblF, wb, new RectangleF(leftW + c * aW, 34, aW, 30), fmtC);
            }

            for (int r = 0; r < aRows; r++)
            {
                int id = heroIds[r];
                int y0 = hdrH + r * aH;
                using (var b = new SolidBrush(r % 2 == 0 ? Color.FromArgb(246, 244, 240) : Color.FromArgb(232, 234, 240)))
                    g.FillRectangle(b, 0, y0, sheet.Width, aH);
                using (var floorPen = new Pen(Color.FromArgb(65, 110, 120, 140), 1f) { DashStyle = DashStyle.Dot })
                    g.DrawLine(floorPen, leftW, y0 + aH * 0.79f, sheet.Width, y0 + aH * 0.79f);
                using (var tb = new SolidBrush(Color.FromArgb(30, 28, 34)))
                    g.DrawString(loc.Coats[id], lblF, tb, new RectangleF(6, y0, leftW - 12, aH), fmtC);

                for (int c = 0; c < aCols; c++)
                {
                    int x0 = leftW + c * aW;
                    using (var gridP = new Pen(Color.FromArgb(210, 208, 204), 1f))
                        g.DrawRectangle(gridP, x0, y0, aW, aH);

                    Posture pose;
                    if (c == 0) { pose = Moves.Idle(0.15); pose.yaw = 0.0; pose.wind = 0.55; pose.smile = 0.65; }
                    else if (c == 1) { pose = Moves.Idle(0.15); pose.yaw = -35.0 * Math.PI / 180.0; pose.wind = 0.65; pose.smile = 0.65; }
                    else if (c == 2) { pose = Moves.Locomotion(0.35, 0.25, 55); pose.yaw = -Math.PI * 0.5; pose.wind = 0.85; }
                    else if (c == 3) { pose = Moves.Idle(0.15); pose.yaw = Math.PI; pose.wind = 0.55; }
                    else if (c == 4) { pose = Moves.Sit(0.20, false); pose.yaw = 155.0 * Math.PI / 180.0; pose.wind = 0.45; }
                    else if (c == 5) { pose = Moves.Locomotion(0.95, 0.30, 95); pose.yaw = 160.0 * Math.PI / 180.0; pose.wind = 1.15; }
                    else if (c == 6) { pose = Moves.Sleep(0.40); pose.yaw = -0.35; pose.wind = 0.08; }
                    else { pose = Moves.HeroHover(0.50, id); pose.yaw = -0.35; }

                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, aW, aH));
                    g.TranslateTransform(x0 + aW * 0.5f, y0 + aH * 0.79f);
                    g.ScaleTransform(0.98f, 0.98f);
                    cat.Draw(g, id, pose, 0.55, false);
                    g.Restore(st);
                }
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }

    static void DumpRakkoAnglesSheet(Cat cat, string path)
    {
        string[] labels = { "Front 0°", "Side 90°", "Back 180°", "Sit Back 155°", "Sleep", "Swat" };
        int rCols = 3, rRows = 2, rW = 240, rH = 226, hdrH = 44;
        using (var sheet = new Bitmap(rCols * rW, rRows * rH + hdrH, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(sheet))
        using (var titleF = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var lblF = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.FromArgb(245, 243, 238));
            using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, hdrH);
            using (var wb = new SolidBrush(Color.White))
                g.DrawString("Rakko (Chiikawa) — 6-View RakkoCapeSword Zero-Clip Audit", titleF, wb, new RectangleF(0, 0, sheet.Width, hdrH), fmtC);

            for (int i = 0; i < 6; i++)
            {
                int c = i % rCols, r = i / rCols;
                int x0 = c * rW, y0 = hdrH + r * rH;
                using (var lb = new SolidBrush(Color.FromArgb(248, 246, 242))) g.FillRectangle(lb, x0, y0, rW / 2, rH - 26);
                using (var db = new SolidBrush(Color.FromArgb(34, 38, 48))) g.FillRectangle(db, x0 + rW / 2, y0, rW / 2, rH - 26);
                using (var pen = new Pen(Color.FromArgb(200, 196, 190), 1f)) g.DrawRectangle(pen, x0, y0, rW, rH);

                Posture pose;
                if (i == 0) { pose = Moves.Idle(0.12); pose.yaw = 0.0; }
                else if (i == 1) { pose = Moves.Locomotion(0.25, 0.25, 45); pose.yaw = -Math.PI * 0.5; }
                else if (i == 2) { pose = Moves.Idle(0.12); pose.yaw = Math.PI; }
                else if (i == 3) { pose = Moves.Sit(0.20, false); pose.yaw = 155.0 * Math.PI / 180.0; }
                else if (i == 4) { pose = Moves.Sleep(0.40); pose.yaw = -0.35; }
                else { pose = Moves.Idle(0.10); pose.yaw = -0.30; Moves.Swat(ref pose, 1, 0.34, -0.30, 0); }

                var st = g.Save();
                g.SetClip(new Rectangle(x0, y0, rW, rH - 26));
                g.TranslateTransform(x0 + rW * 0.5f, y0 + (rH - 26) * 0.77f);
                g.ScaleTransform(1.16f, 1.16f);
                cat.Draw(g, Characters.Rakko, pose, 0.5, false);
                g.Restore(st);

                using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + rH - 26, rW - 2, 25);
                using (var tb = new SolidBrush(Color.FromArgb(36, 32, 30)))
                    g.DrawString(labels[i], lblF, tb, new RectangleF(x0, y0 + rH - 26, rW, 25), fmtC);
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }

    static unsafe void DumpHeroSilhouettesSheet(Cat cat, Locale loc, string path)
    {
        int[] heroes = Characters.GroupMembers[3];
        int sCols = 4, sRows = 3, sW = 224, sH = 220, hdrH = 44;
        PetLookOptions noOutline = PetLookOptions.Create(0, 3, -1, -1);
        using (var sheet = new Bitmap(sCols * sW, sRows * sH + hdrH, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(sheet))
        using (var cellBmp = new Bitmap(sW, sH - 28, PixelFormat.Format32bppPArgb))
        using (var cg = Graphics.FromImage(cellBmp))
        using (var titleF = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var lblF = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.White);
            using (var hdr = new SolidBrush(Color.FromArgb(24, 24, 30))) g.FillRectangle(hdr, 0, 0, sheet.Width, hdrH);
            using (var wb = new SolidBrush(Color.White))
                g.DrawString("12 Superheroes — Black Silhouette Distinctness Test (3/4 View, -35°, No Outline)", titleF, wb, new RectangleF(0, 0, sheet.Width, hdrH), fmtC);

            cg.SmoothingMode = SmoothingMode.AntiAlias;
            cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
            int bodyH = sH - 28;
            for (int i = 0; i < heroes.Length; i++)
            {
                int cid = heroes[i];
                int c = i % sCols, r = i / sCols;
                int x0 = c * sW, y0 = hdrH + r * sH;

                cg.ResetTransform();
                cg.Clear(Color.Transparent);
                Posture pose = Moves.Idle(0.15);
                pose.yaw = -35.0 * Math.PI / 180.0;
                pose.wind = 0.72;
                pose.smile = 0.65;
                cg.TranslateTransform(sW * 0.5f, bodyH * 0.77f);
                cg.ScaleTransform(1.10f, 1.10f);
                cat.Draw(cg, cid, pose, 0.5, false, 0, 0, noOutline);

                BitmapData bd = cellBmp.LockBits(new Rectangle(0, 0, sW, bodyH), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
                try
                {
                    for (int py = 0; py < bodyH; py++)
                    {
                        int* row = (int*)((byte*)bd.Scan0 + py * bd.Stride);
                        for (int px = 0; px < sW; px++)
                            row[px] &= unchecked((int)0xFF000000);
                    }
                }
                finally { cellBmp.UnlockBits(bd); }

                using (var wb = new SolidBrush(Color.White)) g.FillRectangle(wb, x0, y0, sW, bodyH);
                g.DrawImage(cellBmp, x0, y0);
                using (var pen = new Pen(Color.FromArgb(215, 215, 220), 1f)) g.DrawRectangle(pen, x0, y0, sW, sH);
                using (var bar = new SolidBrush(Color.FromArgb(248, 248, 250))) g.FillRectangle(bar, x0 + 1, y0 + bodyH, sW - 2, 27);
                using (var tb = new SolidBrush(Color.FromArgb(24, 24, 30)))
                    g.DrawString(string.Format("{0:D2}. {1}", i + 1, loc.Coats[cid]), lblF, tb, new RectangleF(x0 + 2, y0 + bodyH, sW - 4, 27), fmtC);
            }
            sheet.Save(path, ImageFormat.Png);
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

    static Bitmap RenderV2SnipEditorDemo(int coatId)
    {
        const float dpi = 1.25f;
        const int w = 1120;
        const int halfH = 448;
        const int totalH = halfH * 2;
        var sheet = new Bitmap(w, totalH, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(sheet))
        using (var petBadge = StudioWindow.RenderRoundPortrait(coatId, 56))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            DrawV2SnipDemoHalf(g, new Rectangle(0, 0, w, halfH), false, dpi, petBadge);
            DrawV2SnipDemoHalf(g, new Rectangle(0, halfH, w, halfH), true, dpi, petBadge);

            using (var sep = new Pen(Color.FromArgb(140, 120, 120, 130), 2f))
                g.DrawLine(sep, 0, halfH, w, halfH);
        }
        return sheet;
    }

    static void DrawV2SnipDemoHalf(Graphics g, Rectangle band, bool darkMode, float dpi, Bitmap petBadge)
    {
        SnipThemePalette pal = SnipThemePalette.Create(darkMode, 0);
        Color desktopBg = darkMode ? Color.FromArgb(255, 22, 24, 32) : Color.FromArgb(255, 236, 233, 226);
        using (var bg = new SolidBrush(desktopBg))
            g.FillRectangle(bg, band);

        Rectangle selRect = new Rectangle(band.X + 100, band.Y + 42, band.Width - 200, 250);
        using (var content = new Bitmap(selRect.Width, selRect.Height, PixelFormat.Format32bppArgb))
        using (var eng = new SnipAnnotationEngineV2())
        {
            using (var cg = Graphics.FromImage(content))
            {
                cg.SmoothingMode = SmoothingMode.AntiAlias;
                cg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                cg.Clear(darkMode ? Color.FromArgb(255, 30, 32, 46) : Color.FromArgb(255, 252, 250, 246));
                using (var cardBg = new SolidBrush(darkMode ? Color.FromArgb(255, 39, 42, 58) : Color.FromArgb(255, 242, 245, 250)))
                using (var cardBorder = new Pen(darkMode ? Color.FromArgb(255, 64, 68, 88) : Color.FromArgb(255, 212, 218, 228), 1f))
                {
                    cg.FillRectangle(cardBg, 18, 46, content.Width - 36, 134);
                    cg.DrawRectangle(cardBorder, 18, 46, content.Width - 36, 134);
                }
                using (var fTitle = new Font("Segoe UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var fCode = new Font("Consolas", 13.5f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var brTitle = new SolidBrush(darkMode ? Color.FromArgb(255, 240, 238, 235) : Color.FromArgb(255, 34, 32, 30)))
                using (var brCode = new SolidBrush(darkMode ? Color.FromArgb(255, 206, 214, 232) : Color.FromArgb(255, 36, 42, 56)))
                {
                    string hdr = darkMode
                        ? "MyCursorPet Snip V2 — Dark Mode · Privacy Brush Mosaic + Minimalist 1-Row Toolbar"
                        : "MyCursorPet Snip V2 — Light Mode · Tiếng Việt đủ dấu (ệ, ộ, ữ, ẳ, đ) & 中文";
                    cg.DrawString(hdr, fTitle, brTitle, 20, 14);
                    cg.DrawString("API Token : sk-live-9876543210-SENSITIVE-TOKEN", fCode, brCode, 34, 66);
                    cg.DrawString("Hotline   : 0912-345-678 · Nguyễn Thị Minh Nguyệt (系统测试)", fCode, brCode, 34, 102);
                    cg.DrawString("Status    : Offline Two-Tier OCR · Manual Drop-In Folder (<AppDir>\\ocr\\)", fCode, brCode, 34, 138);
                }
            }

            if (!darkMode)
            {
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.BrushMosaic,
                    Points = new List<PointF> { new PointF(132, 74), new PointF(260, 74), new PointF(405, 74) },
                    BrushRadius = 13f,
                    StrokeWidth = 4f
                }, selRect);
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.RectBlur,
                    Start = new PointF(126, 98),
                    End = new PointF(222, 122),
                    StrokeWidth = 4f
                }, selRect);
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.RoundRect,
                    Start = new PointF(24, 52),
                    End = new PointF(content.Width - 24, 174),
                    Color = SnipThemePalette.AnnotationColors[1],
                    StrokeWidth = 3f
                }, selRect);
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.CurvedArrow,
                    Start = new PointF(765, 206),
                    End = new PointF(572, 114),
                    ControlPoint = new PointF(712, 120),
                    HasCustomControlPoint = true,
                    Color = SnipThemePalette.AnnotationColors[0],
                    StrokeWidth = 3.5f
                }, selRect);
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.StepNumber,
                    Start = new PointF(792, 206),
                    End = new PointF(792, 206),
                    Color = SnipThemePalette.AnnotationColors[0],
                    StrokeWidth = 3f
                }, selRect);
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.TextOutlined,
                    Start = new PointF(26, 192),
                    Color = SnipThemePalette.AnnotationColors[4],
                    FontSize = 16.5f,
                    Text = "Cọ Mosaic · Mũi tên cong · Không nút Chọn thừa"
                }, selRect);
            }
            else
            {
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.RectMosaic,
                    Start = new PointF(126, 62),
                    End = new PointF(430, 86),
                    StrokeWidth = 4f
                }, selRect);
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.Highlighter,
                    Points = new List<PointF> { new PointF(128, 112), new PointF(556, 112) },
                    Color = SnipThemePalette.AnnotationColors[2],
                    StrokeWidth = 4f
                }, selRect);
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.Arrow,
                    Start = new PointF(756, 204),
                    End = new PointF(582, 118),
                    Color = SnipThemePalette.AnnotationColors[3],
                    StrokeWidth = 3.5f
                }, selRect);
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.StepNumber,
                    Start = new PointF(784, 206),
                    End = new PointF(784, 206),
                    Color = SnipThemePalette.AnnotationColors[1],
                    StrokeWidth = 3f
                }, selRect);
                eng.Add(new SnipAnnotationItem
                {
                    Kind = SnipAnnotationKind.TextCard,
                    Start = new PointF(26, 188),
                    Color = SnipThemePalette.AnnotationColors[1],
                    FontSize = 16f,
                    Text = "Dark Mode · 4K Cached Privacy · Live Theme Sync"
                }, selRect);
            }

            using (var comp = eng.RenderComposite(content, null, -1, dpi))
                g.DrawImageUnscaled(comp, selRect.X, selRect.Y);
        }

        // Scrim outside selection region
        using (var scrim = new SolidBrush(pal.Scrim))
        {
            g.FillRectangle(scrim, band.X, band.Y, band.Width, selRect.Top - band.Y);
            g.FillRectangle(scrim, band.X, selRect.Bottom, band.Width, band.Bottom - selRect.Bottom);
            g.FillRectangle(scrim, band.X, selRect.Top, selRect.Left - band.X, selRect.Height);
            g.FillRectangle(scrim, selRect.Right, selRect.Top, band.Right - selRect.Right, selRect.Height);
        }

        // Selection frame, 8 DPI-scaled handles, and clean size caption
        using (var border = new Pen(pal.SelectionBorder, 1.5f * dpi))
            g.DrawRectangle(border, selRect.X, selRect.Y, selRect.Width, selRect.Height);

        float hs = 8f * dpi;
        PointF[] handles =
        {
            new PointF(selRect.Left, selRect.Top), new PointF(selRect.Left + selRect.Width * 0.5f, selRect.Top),
            new PointF(selRect.Right, selRect.Top), new PointF(selRect.Right, selRect.Top + selRect.Height * 0.5f),
            new PointF(selRect.Right, selRect.Bottom), new PointF(selRect.Left + selRect.Width * 0.5f, selRect.Bottom),
            new PointF(selRect.Left, selRect.Bottom), new PointF(selRect.Left, selRect.Top + selRect.Height * 0.5f)
        };
        using (var hf = new SolidBrush(pal.HandleFill))
        using (var hb = new Pen(pal.HandleBorder, 1.75f * dpi))
        {
            for (int i = 0; i < handles.Length; i++)
            {
                var hr = new RectangleF(handles[i].X - hs * 0.5f, handles[i].Y - hs * 0.5f, hs, hs);
                g.FillEllipse(hf, hr);
                g.DrawEllipse(hb, hr);
            }
        }

        using (var dimF = new Font("Segoe UI", 11.5f * dpi, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var dimBr = new SolidBrush(Color.White))
            g.DrawString(string.Format("{0} × {1} px", selRect.Width, selRect.Height), dimF, dimBr, selRect.Left + 2f, selRect.Top - 22f * dpi);

        var st = new SnipToolbarState
        {
            ActiveGroup = darkMode ? SnipPrimaryGroup.Privacy : SnipPrimaryGroup.Shape,
            ShapeVar = SnipShapeVariant.RoundRect,
            PrivacyVar = SnipPrivacyVariant.BrushMosaic,
            StrokeStep = 1,
            ColorIndex = darkMode ? 1 : 0,
            NextStepNumber = 2,
            CanUndo = true,
            CanRedo = false,
            IncludePetInCapture = !darkMode,
            IsDarkTheme = darkMode,
            StudioTheme = 0,
            Dpi = dpi,
            LangId = 0
        };
        SnipToolbarLayout pre = SnipToolbarRenderer.ComputeLayout(st, selRect, band);
        SnipToolbarHit tipHit = new SnipToolbarHit();
        Point hoverPt = Point.Empty;
        for (int i = 0; i < pre.MainItems.Count; i++)
        {
            if (pre.MainItems[i].Kind == SnipToolbarHitKind.Action && pre.MainItems[i].Action == SnipActionId.Ocr)
            {
                tipHit = pre.MainItems[i];
                hoverPt = new Point((int)Math.Round(tipHit.Bounds.X + tipHit.Bounds.Width * 0.5f), (int)Math.Round(tipHit.Bounds.Y + tipHit.Bounds.Height * 0.5f));
                break;
            }
        }
        SnipToolbarLayout layout = SnipToolbarRenderer.Render(g, st, selRect, band, hoverPt, false, petBadge);
        if (!tipHit.IsEmpty)
            SnipToolbarRenderer.DrawTooltip(g, tipHit, st, band, layout);
    }

    static Bitmap RenderV2ScrollPreviewComparison()
    {
        using (var light = ScrollCaptureSessionForm.RenderPreviewDemo(false, 1.25f, ScrollCaptureMode.AutoScroll, 0, 0))
        using (var dark = ScrollCaptureSessionForm.RenderPreviewDemo(true, 1.25f, ScrollCaptureMode.ManualScroll, 0, 0))
        {
            int gap = 24;
            int w = light.Width + dark.Width + gap * 3;
            int h = Math.Max(light.Height, dark.Height) + gap * 2;
            var sheet = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(255, 232, 229, 222));
                g.DrawImageUnscaled(light, gap, gap);
                g.DrawImageUnscaled(dark, gap * 2 + light.Width, gap);
            }
            return sheet;
        }
    }

    static Bitmap RenderV2OcrOverlayComparison()
    {
        using (var light = OcrInteractiveForm.RenderDemoShowcase(false, 1.25f))
        using (var dark = OcrInteractiveForm.RenderDemoShowcase(true, 1.25f))
        {
            int gap = 16;
            int w = Math.Max(light.Width, dark.Width) + gap * 2;
            int h = light.Height + dark.Height + gap * 3;
            var sheet = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(255, 28, 30, 38));
                g.DrawImageUnscaled(light, (w - light.Width) / 2, gap);
                g.DrawImageUnscaled(dark, (w - dark.Width) / 2, gap * 2 + light.Height);
            }
            return sheet;
        }
    }

    // Started through a launcher that exits, so the watchdog has no live parent and survives "End process tree" (taskkill /T).
    static void StartGuard()
    {
        try
        {
            using (var self = Process.GetCurrentProcess())
                SpawnHidden(Application.ExecutablePath, "--guard-launch " + self.Id);
        }
        catch (Exception) { }
    }

    static void SpawnHidden(string exe, string arguments)
    {
        using (Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true })) { }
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
        {
            CursorToys.ForceRestoreSystemCursors();
            CursorToys.CleanAllStaleTempAnis();
        }
        else
            existing.Dispose();
        return 0;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Length >= 1 && args[0] == "--ocr-worker")
                return OcrNeuralWorkerHost.RunWorkerMain(args);

            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); }

            if (args.Length == 2 && args[0] == "--guard-launch")
            {
                SpawnHidden(Application.ExecutablePath, "--guard " + args[1]);
                return 0;
            }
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
                if (!test) StartGuard();

                DailyStats.ReadOnly = test;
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
