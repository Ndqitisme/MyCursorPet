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

// Unified MyCursorPet 3D Desktop Host:
// - PawCursor exact 3D coordinates, Pursuit, Footwork IK, 22+ behaviors, Direct-DIB zero-GDI+ renderer
// - cat-cursor dedicated hardware-VSync render thread (timeBeginPeriod(1) + DwmFlush), --guard cursor watchdog,
//   throwable physics yarn ball, typing fade, fullscreen hide, menu shrink, COM master volume listener,
//   3D bones visualization, Start-with-Windows
// - MyCursorPet signature per-character cursors (14 props + Auto-Signature), Hide-Pet / Keep-Cursor mode,
//   and all 24 real-time 3D characters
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

    const string MutexName = @"Local\MyCursorPet3D.Desktop.Lock";
    const string QuitEventName = @"Local\MyCursorPet3D.Desktop.Show";

    public class Input
    {
        public Point pointer;
        public int press, scroll, volume, toy;
        public bool grab, busy, reset, toyReaction;
        public string demo;
        public double time, dt;
    }

    public class Pose
    {
        public Point origin;
        public string state;
        public int hit;
        public bool voice;
        public PointF? ball;
    }

    // Dedicated click-through layered window owned strictly by the VSync render thread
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
    readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    readonly StudioWindow studio = new StudioWindow();
    readonly string config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyCursorPet", "settings3d.txt");
    readonly ConcurrentQueue<Action> renderQueue = new ConcurrentQueue<Action>();
    readonly bool test;

    readonly Icon appIcon;
    Font trayBoldFont;
    bool hkStudio, hkToggle, firstRun, sysEventsHooked;
    volatile bool stopRender;
    Thread renderThread;
    RegisteredWaitHandle showWait;

    // Shared volatile settings read lock-free on the VSync render thread
    volatile bool paused, hidePet, yarn = true, hideFromCapture = true, laserTrail = true, toyReaction = true;
    volatile bool hideWhileTyping = true, hideOnFullscreen = true, shrinkOnMenu = true, showBones;
    volatile bool allowSleep = true, reactSystem = true;
    volatile int coat = Characters.Chiikawa, selected = 2, opacityIdx = 4, lang, cursorToy = CursorToys.Signature;
    volatile bool studioVisibleFlag;
    volatile bool yarnBallOutFlag;
    volatile int studioL, studioT, studioR, studioB;
    string customCursorPath = "";

    // Test verification counters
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
            CustomCursorPath = customCursorPath,
            Paused = paused,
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

    void SelectCoat(int id)
    {
        if (id < 0 || id >= Characters.Count) return;
        coat = id;
        if (cursorToy == CursorToys.Signature)
            ApplyCursorToy();
        SaveOptions();
        SyncStudio();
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
        ApplyCursorToy();
        SaveOptions();
        SyncStudio();
    }

    void TogglePause()
    {
        paused = !paused;
        if (paused) effects.Stop();
        ApplyCursorToy();
        SyncStudio();
    }

    void UpdateTrayCharacterIcon()
    {
        if (test || appIcon == null) return;
        if (tray.Icon != appIcon) tray.Icon = appIcon;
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
            try { BeginInvoke(new Action(studio.RefreshTheme)); }
            catch (Exception) { }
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
                    cursorToy = CursorToys.Custom;
                    ApplyCursorToy();
                    SaveOptions();
                    SyncStudio();
                }
            }
        }
        finally
        {
            if (!studio.IsDisposed) studio.TopMost = wasTop;
        }
    }

    void PopulateTrayMenu()
    {
        Locale loc = Locale.Get(lang);
        trayMenu.Items.Clear();

        if (trayBoldFont == null)
            trayBoldFont = new Font(trayMenu.Font, FontStyle.Bold);

        var openItem = new ToolStripMenuItem(loc.MenuOpen, null, delegate { ToggleStudio(); });
        openItem.Font = trayBoldFont;
        trayMenu.Items.Add(openItem);
        trayMenu.Items.Add(new ToolStripSeparator());

        // Characters submenu grouped cleanly into 3x8
        var charsMenu = new ToolStripMenuItem(loc.MenuCharacters);
        for (int g = 0; g < 3; g++)
        {
            var gItem = new ToolStripMenuItem(loc.GroupNames[g]);
            int s0 = Characters.GroupStart[g], cnt = Characters.GroupCount[g];
            for (int k = 0; k < cnt; k++)
            {
                int cid = s0 + k;
                var ci = new ToolStripMenuItem(loc.Coats[cid], null, delegate { SelectCoat(cid); })
                {
                    Checked = (coat == cid)
                };
                gItem.DropDownItems.Add(ci);
            }
            charsMenu.DropDownItems.Add(gItem);
        }
        trayMenu.Items.Add(charsMenu);

        // 5-level Size submenu (Tiny / Small / Medium / Large / XL)
        var sizeMenu = new ToolStripMenuItem(loc.SizeSection);
        for (int i = 0; i < sizeScales.Length; i++)
        {
            int sid = i;
            sizeMenu.DropDownItems.Add(new ToolStripMenuItem(loc.Sizes[i], null, delegate { selected = sid; SaveOptions(); SyncStudio(); })
            {
                Checked = (selected == sid)
            });
        }
        trayMenu.Items.Add(sizeMenu);

        // 13 Toy & Signature Prop Cursors submenu (put Auto-Signature first!)
        var curMenu = new ToolStripMenuItem(loc.CursorSection);
        int[] trayOrder =
        {
            CursorToys.Signature,
            CursorToys.Default, CursorToys.Fish, CursorToys.Sword, CursorToys.Book, CursorToys.Peach, CursorToys.Carrot,
            CursorToys.Laser, CursorToys.Yarn, CursorToys.Feather, CursorToys.Mouse, CursorToys.Dot, CursorToys.Custom
        };
        for (int idx = 0; idx < trayOrder.Length; idx++)
        {
            int tid = trayOrder[idx];
            string label = loc.Cursors[tid];
            if (tid == CursorToys.Signature)
                label = label + " (" + loc.PropNames[(int)Characters.Get(coat).SignatureProp] + ")";
            curMenu.DropDownItems.Add(new ToolStripMenuItem(label, null, delegate
            {
                if (tid == CursorToys.Custom && String.IsNullOrEmpty(customCursorPath)) PickCustomCursor();
                else
                {
                    cursorToy = tid;
                    if (hidePet && cursorToy == CursorToys.Default) hidePet = false;
                    ApplyCursorToy();
                    SaveOptions();
                    SyncStudio();
                }
            }) { Checked = (cursorToy == tid) });
            if (idx == 0) curMenu.DropDownItems.Add(new ToolStripSeparator());
        }
        trayMenu.Items.Add(curMenu);

        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(new ToolStripMenuItem(loc.MenuCursorOnly, null, delegate { SetHidePetMode(!hidePet); }) { Checked = hidePet });
        trayMenu.Items.Add(new ToolStripMenuItem(yarnBallOutFlag ? loc.MenuPutYarn : loc.MenuThrowYarn, null, delegate { EnqueueToggleYarn(); }) { Enabled = !paused && !hidePet });
        trayMenu.Items.Add(new ToolStripMenuItem(loc.ShowBonesChip, null, delegate { showBones = !showBones; SaveOptions(); SyncStudio(); }) { Checked = showBones, Enabled = !paused && !hidePet });
        trayMenu.Items.Add(new ToolStripMenuItem(paused ? loc.Resume : loc.MenuPause, null, delegate { TogglePause(); }) { Checked = paused });
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(new ToolStripMenuItem(loc.MenuQuit, null, delegate { Close(); }));
    }

    void SyncStudio()
    {
        Locale loc = Locale.Get(lang);
        tray.Text = loc.TrayText;
        UpdateTrayCharacterIcon();

        float monDpi = 1f;
        try
        {
            uint dx, dy;
            IntPtr mon = MonitorFromPoint(Cursor.Position, 2);
            if (GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx > 0) monDpi = dx / 96f;
        }
        catch (Exception) { }
        studio.SyncState(BuildStudioState(monDpi));
    }

    void ToggleStudio()
    {
        if (test || IsDisposed) return;
        if (studio.Visible)
        {
            studio.HidePanel();
            studioVisibleFlag = false;
            return;
        }
        Point pt = Cursor.Position;
        IntPtr mon = MonitorFromPoint(pt, 2);
        uint dx, dy;
        float monDpi = GetDpiForMonitor(mon, 0, out dx, out dy) == 0 ? dx / 96f : 1f;
        Rectangle work = Screen.FromPoint(pt).WorkingArea;
        studio.OpenNear(pt, work, BuildStudioState(monDpi));
        studioVisibleFlag = true;
        UpdateStudioBounds(studio.Bounds);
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
                shrinkOnMenu ? 1 : 0, showBones ? 1 : 0, opacityIdx, allowSleep ? 1 : 0, reactSystem ? 1 : 0
            };
            string[] parts = new string[nums.Length];
            for (int i = 0; i < nums.Length; i++)
                parts[i] = nums[i].ToString(CultureInfo.InvariantCulture);
            string line1 = String.Join(",", parts);
            string body = String.IsNullOrEmpty(customCursorPath) ? line1 : line1 + Environment.NewLine + customCursorPath;
            File.WriteAllText(config, body);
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

                    if (lines.Length >= 2)
                    {
                        string p = lines[1].Trim();
                        if (File.Exists(p)) customCursorPath = p;
                        else if (cursorToy == CursorToys.Custom) cursorToy = CursorToys.Signature;
                    }
                    else if (cursorToy == CursorToys.Custom) cursorToy = CursorToys.Signature;
                }
            }
            catch (Exception) { }
        }
        effects.SetVolume(volume);
        SyncStudio();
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

        trayMenu.Opening += delegate { PopulateTrayMenu(); };
        tray.ContextMenuStrip = trayMenu;
        tray.MouseUp += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ToggleStudio(); };
        tray.DoubleClick += delegate { Close(); };
        studio.VisibleChanged += delegate { studioVisibleFlag = studio.Visible; UpdateStudioBounds(studio.Bounds); };
        studio.Move += delegate { UpdateStudioBounds(studio.Bounds); };
        studio.Resize += delegate { UpdateStudioBounds(studio.Bounds); };

        effects = new Effects(test);
        studio.CoatPicked += id => { SelectCoat(id); };
        studio.CursorPicked += id => { cursorToy = id; if (hidePet && id == CursorToys.Default) hidePet = false; ApplyCursorToy(); SaveOptions(); SyncStudio(); };
        studio.CustomCursorRequested += delegate { PickCustomCursor(); };
        studio.LaserTrailToggled += delegate { laserTrail = !laserTrail; SaveOptions(); SyncStudio(); };
        studio.ToyReactionToggled += delegate { toyReaction = !toyReaction; SaveOptions(); SyncStudio(); };
        studio.HidePetToggled += delegate { SetHidePetMode(!hidePet); };
        studio.ThrowYarnRequested += delegate { EnqueueToggleYarn(); };
        studio.ShowBonesToggled += delegate { showBones = !showBones; SaveOptions(); SyncStudio(); };
        studio.ActionPicked += act => { if (!paused && !hidePet) EnqueueDemo(act); };
        studio.SizePicked += id => { selected = id; SaveOptions(); SyncStudio(); };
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

        LoadOptions();
        tray.Visible = !test;

        Shown += delegate
        {
            Hide();
            if (!test)
            {
                hkStudio = RegisterHotKey(Handle, 1, 0x0001, 0x50); // Alt + P
                hkToggle = RegisterHotKey(Handle, 2, 0x0001 | 0x0002 | 0x0004, 0x43); // Ctrl + Alt + Shift + C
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
                    showWait = ThreadPool.RegisterWaitForSingleObject(showSignal, delegate { BeginInvoke(new Action(ToggleStudio)); }, null, -1, false);
                if (firstRun && !startBackground)
                {
                    SaveOptions();
                    ToggleStudio();
                }
            }
            StartRenderThread();
        };

        FormClosed += delegate
        {
            StopRenderThread();
            CursorToys.Restore();
        };
    }

    // Queue commands cleanly to the VSync render thread
    string queuedDemo = "";
    int queuedPreviewPaw;
    double queuedPreviewAt;
    volatile bool toggleYarnRequested;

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
        renderThread = new Thread(RenderLoop) { IsBackground = true, Name = "MyCursorPet.3DVSync" };
        renderThread.SetApartmentState(ApartmentState.STA);
        renderThread.Start();
    }

    void StopRenderThread()
    {
        stopRender = true;
        if (renderThread != null && renderThread.IsAlive && Thread.CurrentThread != renderThread)
            renderThread.Join(2500);
        renderThread = null;
    }

    static bool Down(int button) { return GetAsyncKeyState(button) < 0; }

    static unsafe void ClearDib(IntPtr bits, int side)
    {
        if (bits == IntPtr.Zero || side <= 0) return;
        int total = side * side;
        long* p = (long*)bits;
        int quads = total >> 1;
        while (quads >= 8)
        {
            p[0] = 0; p[1] = 0; p[2] = 0; p[3] = 0;
            p[4] = 0; p[5] = 0; p[6] = 0; p[7] = 0;
            p += 8; quads -= 8;
        }
        while (quads-- > 0) *p++ = 0;
        if ((total & 1) != 0) *(int*)p = 0;
    }

    // Hardware-VSync dedicated 3D render loop (all overlay HWNDs strictly STA-owned here!)
    void RenderLoop()
    {
        if (!test) DesktopSense.timeBeginPeriod(1);
        IntPtr dc = IntPtr.Zero, dib = IntPtr.Zero, dibPixels = IntPtr.Zero, prevObj = IntPtr.Zero;
        Bitmap bitmap = null;
        Graphics bmpGraphics = null;
        int side = 0;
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
            side = 0;
        };

        try
        {
            using (var win = new OverlayHostWindow())
            using (var laserOverlay = new LaserOverlay())
            using (var stage = new PetStageRenderer())
            using (var yarnBall = new YarnBall())
            {
                win.OnRawInput = delegate(IntPtr lParam)
                {
                    uint offset = (uint)(8 + 2 * IntPtr.Size), len = 64;
                    uint read = GetRawInputData(lParam, 0x10000003, rawBuf, ref len, offset);
                    if (read == UInt32.MaxValue || read < offset + 8 || len > 64 || rawBuf[0] != 0) return;
                    rawMouseEvents++;
                    int pos = (int)offset + 4;
                    ushort flags = BitConverter.ToUInt16(rawBuf, pos);
                    if ((flags & 0x0001) != 0) rawLeftClicks++;   // RI_MOUSE_LEFT_BUTTON_DOWN
                    if ((flags & 0x0004) != 0) rawRightClicks++;  // RI_MOUSE_RIGHT_BUTTON_DOWN
                    if ((flags & 0x0010) != 0) rawMidClicks++;    // RI_MOUSE_MIDDLE_BUTTON_DOWN
                    if ((flags & 0x0400) != 0)
                        wheelAcc -= BitConverter.ToInt16(rawBuf, pos + 2);
                };

                if (!test)
                    RegisterRawInputDevices(new[] { new Device { page = 1, usage = 2, flags = 0x100, target = win.Handle } }, 1, (uint)Marshal.SizeOf(typeof(Device)));

                Stopwatch clock = Stopwatch.StartNew();
                double lastTime = 0, raiseAt = 0, senseAt = 0, lastVolKey = -1;
                int priorButtons = 0, priorVol = 0, frameCount = 0;
                Point dragAnchor = Point.Empty;
                bool dragging = false;
                float? lastMasterVol = test ? (float?)null : DesktopSense.ReadMasterVolume();
                uint lastInputTick = test ? 0u : DesktopSense.GetLastInputTime();
                bool typingNow = false, menuNow = false, fullscreenNow = false;
                double fadeAlpha = 1.0, menuShrink = 1.0;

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
                        else if (!paused && !hidePet)
                        {
                            var cs0 = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
                            if (GetCursorInfo(ref cs0)) yarnBall.Toss(cs0.pos, dpi, hideFromCapture);
                        }
                        yarnBallOutFlag = yarnBall.Present;
                        if (!test && IsHandleCreated) try { BeginInvoke(new Action(SyncStudio)); } catch (Exception) { }
                    }

                    if (paused)
                    {
                        if (visible) { ShowWindow(win.Handle, 0); visible = false; }
                        if (yarnBall.Present) { yarnBall.Remove(); yarnBallOutFlag = false; }
                        laserOverlay.HideOverlay();
                        ready = false;
                        wheelAcc = 0;
                        Thread.Sleep(60);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }

                    var cursor = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
                    bool curVis = GetCursorInfo(ref cursor) && cursor.flags == 1;

                    if (!test && hidePet)
                    {
                        if (visible) { ShowWindow(win.Handle, 0); visible = false; }
                        if (yarnBall.Present) { yarnBall.Remove(); yarnBallOutFlag = false; }
                        ready = false;
                        bool laserOnly = curVis && cursorToy == CursorToys.Laser && laserTrail;
                        if (laserOnly)
                        {
                            uint dxL, dyL;
                            IntPtr mL = MonitorFromPoint(cursor.pos, 2);
                            float dL = GetDpiForMonitor(mL, 0, out dxL, out dyL) == 0 ? dxL / 96f : 1f;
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

                    if (!test && !curVis)
                    {
                        if (visible) { ShowWindow(win.Handle, 0); visible = false; }
                        laserOverlay.HideOverlay();
                        ready = false;
                        effects.Stop();
                        Thread.Sleep(60);
                        lastTime = clock.Elapsed.TotalSeconds;
                        continue;
                    }

                    double now = clock.Elapsed.TotalSeconds;
                    double dt = Math.Max(.001, Math.Min(now - lastTime, .06));
                    lastTime = now;

                    // Desktop awareness polling every ~180ms
                    int volDelta = 0;
                    if (!test && now >= senseAt)
                    {
                        senseAt = now + 0.18;
                        menuNow = shrinkOnMenu && DesktopSense.IsMenuOpen();
                        fullscreenNow = hideOnFullscreen && DesktopSense.IsFullscreenAppActive();
                        float? mv = DesktopSense.ReadMasterVolume();
                        if (mv.HasValue && lastMasterVol.HasValue && Math.Abs(mv.Value - lastMasterVol.Value) > 0.006f)
                            volDelta = mv.Value > lastMasterVol.Value ? 1 : (mv.Value <= 0.001f ? -2 : -1);
                        lastMasterVol = mv;
                    }

                    if (!test)
                    {
                        uint li = DesktopSense.GetLastInputTime();
                        if (li != lastInputTick)
                        {
                            lastInputTick = li;
                            if (rawMouseEvents == 0 && hideWhileTyping) typingNow = true;
                        }
                        if (rawMouseEvents > 0) typingNow = false;
                        rawMouseEvents = 0;
                    }

                    // Build PawCursor Input struct
                    Input input;
                    if (test)
                    {
                        input = BuildTestInput(testCount);
                    }
                    else
                    {
                        input = new Input
                        {
                            pointer = cursor.pos,
                            time = now,
                            dt = dt,
                            demo = queuedDemo,
                            toy = cursorToy,
                            toyReaction = toyReaction
                        };
                        queuedDemo = "";

                        bool swapped = GetSystemMetrics(23) != 0;
                        int vkL = swapped ? 2 : 1, vkR = swapped ? 1 : 2;
                        int buttons = (Down(vkL) ? 1 : 0) | (Down(vkR) ? 2 : 0) | (Down(4) ? 4 : 0);
                        int rawEdge = ((swapped ? rawRightClicks : rawLeftClicks) > 0 ? 1 : 0)
                                    | ((swapped ? rawLeftClicks : rawRightClicks) > 0 ? 2 : 0)
                                    | (rawMidClicks > 0 ? 4 : 0);
                        int edge = (buttons & ~priorButtons) | rawEdge;
                        rawLeftClicks = rawRightClicks = rawMidClicks = 0;
                        priorButtons = buttons;
                        if ((edge & 4) != 0 && Down(0x12))
                        {
                            wheelAcc = 0;
                            if (IsHandleCreated) try { BeginInvoke(new Action(ToggleStudio)); } catch (Exception) { }
                        }
                        else
                        {
                            if ((edge & 1) != 0) dragAnchor = cursor.pos;
                            if ((buttons & 1) == 0) dragging = false;
                            else if (Math.Abs(cursor.pos.X - dragAnchor.X) + Math.Abs(cursor.pos.Y - dragAnchor.Y) > 9 * dpi) dragging = true;

                            bool overStudio = studioVisibleFlag && StudioContains(cursor.pos);
                            if (!overStudio && !yarnBall.Held)
                            {
                                input.press = edge >= 3 ? 3 : edge;
                                input.grab = dragging && yarn && !yarnBall.Present;
                                input.scroll = wheelAcc;
                            }
                        }
                        wheelAcc = 0;
                        input.busy = reactSystem && (cursor.cursor == Cursors.WaitCursor.Handle || cursor.cursor == Cursors.AppStarting.Handle);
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

                        // Step throwable physical yarn ball — and let our 3D pet chase & bat it!
                        if (yarnBall.Present)
                        {
                            yarnBall.Step(dt, cursor.pos, (buttons & 1) != 0, dpi);
                            if (yarnBall.Present)
                            {
                                input.pointer = yarnBall.Position;
                                input.toy = CursorToys.Yarn;
                                if (yarnBall.NudgeFromPet(stage.PetScreenX, stage.PetScreenY))
                                    input.press = (frameCount % 2 == 0) ? 1 : 2;
                            }
                            else
                            {
                                yarnBallOutFlag = false;
                                if (IsHandleCreated) try { BeginInvoke(new Action(SyncStudio)); } catch (Exception) { }
                            }
                        }
                    }

                    IntPtr mon = MonitorFromPoint(input.pointer, 2);
                    input.reset |= !ready || mon != monitor;
                    int szIdx = Math.Max(0, Math.Min(sizeScales.Length - 1, selected));
                    float scale = sizeScales[szIdx];
                    if (input.reset || frameCount % 100 == 0)
                    {
                        monitor = mon;
                        area = SystemInformation.VirtualScreen;
                        uint dxM, dyM;
                        dpi = !test && GetDpiForMonitor(mon, 0, out dxM, out dyM) == 0 ? dxM / 96f : 1f;
                    }
                    int wantSide = Math.Max(140, Math.Min(960, (int)Math.Ceiling(224 * scale * dpi)));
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
                    if (!test && hideFromCapture != lastCapHide)
                    {
                        lastCapHide = hideFromCapture;
                        SetWindowDisplayAffinity(win.Handle, hideFromCapture ? 0x11u : 0x00u);
                        laserOverlay.SetCaptureHide(hideFromCapture);
                        yarnBall.SetCaptureHide(hideFromCapture);
                    }
                    ready = true;

                    // Smooth alpha fade (typing / fullscreen) * user Opacity & menu shrink (62%)
                    double userOpacity = opacityLevels[Math.Max(0, Math.Min(opacityLevels.Length - 1, opacityIdx))] / 100.0;
                    double targetFade = test ? 1.0 : (fullscreenNow ? 0.0 : typingNow ? 0.18 * userOpacity : userOpacity);
                    fadeAlpha += (targetFade - fadeAlpha) * (1.0 - Math.Exp(-10.0 * dt));
                    if (Math.Abs(targetFade - fadeAlpha) < 0.01) fadeAlpha = targetFade;
                    double targetShrink = test ? 1.0 : (menuNow ? 0.62 : 1.0);
                    menuShrink += (targetShrink - menuShrink) * (1.0 - Math.Exp(-12.0 * dt));

                    ClearDib(dibPixels, side);
                    Pose pose;
                    stage.RenderFrame(dibPixels, side, bmpGraphics, area, scale, dpi, (float)menuShrink, coat, showBones, allowSleep, test, input, out pose);

                    if (!fullscreenNow)
                        effects.Step(pose.state, input.time, Characters.Get(coat).VoiceCue, pose.hit, pose.voice);

                    bool laserActive = !test && !paused && cursorToy == CursorToys.Laser && laserTrail && !fullscreenNow;
                    if (!test)
                        laserOverlay.Step(cursor.pos, input.time, dpi, laserActive, hideFromCapture);

                    if (!test && now > raiseAt && !studioVisibleFlag && pose.state != "roll")
                    {
                        SetWindowPos(win.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
                        yarnBall.Raise();
                        raiseAt = now + 3.0;
                    }

                    var sz = new Size(side, side);
                    var srcPt = Point.Empty;
                    byte op = (byte)(test ? 0 : Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, fadeAlpha))));
                    var blend = new Blend { opacity = op, alpha = 1 };
                    if (!UpdateLayeredWindow(win.Handle, IntPtr.Zero, ref pose.origin, ref sz, dc, ref srcPt, 0, ref blend, 2))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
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

                    // Hardware VSync pacing (DwmFlush -> silky 60/120/144Hz!), gentle CPU savings when calm/napping
                    bool calm = (pose.state == "idle" || pose.state == "sit") && input.press == 0 && input.scroll == 0 && !input.grab && !yarnBall.Moving;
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
            if (!test) DesktopSense.timeEndPeriod(1);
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
            if (index % 15 == 2) input.demo = "sit";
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
        if (!seen.Contains("yarn")) throw new InvalidDataException("No yarn");
        if (!seen.Contains("queued")) throw new InvalidDataException("Lost volume event during spinFall");
        if (!seen.Contains("swirlDizzy")) throw new InvalidDataException("Circular mouse swirl failed to trigger dizzy spinFall!");
        foreach (string name in Effects.Names)
            if (!effects.Tested.Contains(name)) throw new InvalidDataException("Missing audio cue: " + name);
        foreach (int level in levels) effects.SetVolume(level);
        Locale.VerifyAll(Characters.Count, 16, sizeScales.Length);

        // Verify HidePet mode forces Fish when coming from Default, AND preserves custom/signature toys like Sword
        cursorToy = CursorToys.Default;
        SetHidePetMode(true);
        if (!hidePet || cursorToy != CursorToys.Fish)
            throw new InvalidDataException("HidePet mode failed to select Fish from Default");
        cursorToy = CursorToys.Sword;
        SetHidePetMode(true);
        if (!hidePet || cursorToy != CursorToys.Sword)
            throw new InvalidDataException("HidePet mode failed to preserve active Sword cursor");
        SetHidePetMode(false);

        // Verify ALL 13 toy cursors (skipping Custom which requires external file)
        for (int toyId = 0; toyId < CursorToys.Count; toyId++)
        {
            if (toyId == CursorToys.Custom) continue;
            int hx, hy;
            using (var cb = CursorToys.RenderCursorBitmap(toyId, Characters.Rakko, 48, out hx, out hy))
            {
                int alphaCount = 0;
                for (int px = 0; px < cb.Width; px += 2)
                    for (int py = 0; py < cb.Height; py += 2)
                        if (cb.GetPixel(px, py).A > 120) alphaCount++;
                if (alphaCount < 10 || hx < 0 || hx >= cb.Width || hy < 0 || hy >= cb.Height)
                    throw new InvalidDataException("Cursor toy bitmap invalid: " + toyId);
            }
        }

        // Verify Auto-Signature across ALL 24 characters (covers all 14 PropKinds!)
        var seenProps = new HashSet<PropKind>();
        for (int cid = 0; cid < Characters.Count; cid++)
        {
            seenProps.Add(Characters.Get(cid).SignatureProp);
            int hx, hy;
            using (var cb = CursorToys.RenderCursorBitmap(CursorToys.Signature, cid, 48, out hx, out hy))
            {
                int alphaCount = 0;
                for (int px = 0; px < cb.Width; px += 2)
                    for (int py = 0; py < cb.Height; py += 2)
                        if (cb.GetPixel(px, py).A > 120) alphaCount++;
                if (alphaCount < 12 || hx < 0 || hx >= cb.Width || hy < 0 || hy >= cb.Height)
                    throw new InvalidDataException("Signature prop cursor invalid for character " + cid);
            }
        }
        if (seenProps.Count != Enum.GetValues(typeof(PropKind)).Length)
            throw new InvalidDataException("Not all PropKinds are exercised by the 24 characters: " + seenProps.Count);

        float[] testDpis = { 1f, 1.25f, 1.5f, 1.75f, 2f };
        for (int id = 0; id < Locale.Count; id++)
        {
            using (var snap = studio.Snapshot(new StudioWindow.State
            {
                Coat = (id * 4) % Characters.Count,
                Size = id % sizeScales.Length, VolumeIndex = 2, OpacityIndex = 4, Lang = id,
                CursorToy = id == 0 ? CursorToys.Signature : (id + 1) % CursorToys.Custom,
                Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true,
                HidePet = (id == 0), HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true,
                AllowSleep = true, ReactSystem = true,
                ShowBones = (id == 1), Dpi = testDpis[id % testDpis.Length]
            }, id % 4, id % 2 == 1))
            {
                if (snap.Width < 700 || snap.GetPixel(snap.Width / 2, snap.Height / 2).A < 200)
                    throw new InvalidDataException("StudioWindow snapshot failed for locale " + id);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopRenderThread();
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
            if (hkStudio && IsHandleCreated) { UnregisterHotKey(Handle, 1); hkStudio = false; }
            if (hkToggle && IsHandleCreated) { UnregisterHotKey(Handle, 2); hkToggle = false; }
            effects.Dispose();
            tray.Visible = false;
            tray.Dispose();
            trayMenu.Dispose();
            if (trayBoldFont != null) { trayBoldFont.Dispose(); trayBoldFont = null; }
            if (appIcon != null) appIcon.Dispose();
            studio.Dispose();
        }
        base.Dispose(disposing);
    }

    static void DumpVisualGallery(string outDir)
    {
        Directory.CreateDirectory(outDir);
        Locale loc = Locale.Get(0);
        using (var cat = new Cat(2))
        {
            // 1. All 24 3D characters contact sheet (6 cols x 4 rows, split light/dark background)
            int cols = 6, rows = 4, cellW = 216, cellH = 216;
            using (var sheet = new Bitmap(cols * cellW, rows * cellH + 48, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var titleF = new Font("Segoe UI", 20f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lblF = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.FromArgb(245, 243, 238));
                using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 48);
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString("MyCursorPet 3D — All 24 Real-Time 3D Characters (PawCursor + cat-cursor Unified Core)", titleF, wb, new RectangleF(0, 0, sheet.Width, 48), fmtC);

                for (int i = 0; i < Characters.Count; i++)
                {
                    int c = i % cols, r = i / cols;
                    int x0 = c * cellW, y0 = 48 + r * cellH;
                    using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, cellW / 2, cellH - 28);
                    using (var db = new SolidBrush(Color.FromArgb(32, 34, 42))) g.FillRectangle(db, x0 + cellW / 2, y0, cellW / 2, cellH - 28);
                    using (var pen = new Pen(Color.FromArgb(210, 206, 200), 1f)) g.DrawRectangle(pen, x0, y0, cellW, cellH);

                    Posture pose = Moves.Idle(0.15);
                    pose.yaw = -0.32;
                    pose.smile = 0.65;
                    pose.blush = 0.45;
                    pose.spark = 0.5;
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
                sheet.Save(Path.Combine(outDir, "gallery_24_characters.png"), ImageFormat.Png);
            }

            // 2. All 8 Chiikawa characters x 5 dynamic 3D poses/angles (Front, Side, Back, Swat, Bones)
            int aCols = 5, aRows = 8, aW = 190, aH = 180;
            string[] poseNames = { "Front (0°)", "Side (90°)", "Back (180°)", "Paw Swat", "3D Skeleton" };
            using (var sheet = new Bitmap(aCols * aW + 130, aRows * aH + 40, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(sheet))
            using (var lblF = new Font("Segoe UI", 14f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(248, 246, 242));
                using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 40);
                using (var wb = new SolidBrush(Color.White))
                    for (int c = 0; c < aCols; c++)
                        g.DrawString(poseNames[c], lblF, wb, new RectangleF(130 + c * aW, 0, aW, 40), fmtC);

                for (int r = 0; r < 8; r++)
                {
                    int id = Characters.Chiikawa + r;
                    int y0 = 40 + r * aH;
                    using (var b = new SolidBrush(r % 2 == 0 ? Color.FromArgb(252, 250, 246) : Color.FromArgb(240, 237, 232)))
                        g.FillRectangle(b, 0, y0, sheet.Width, aH);
                    using (var tb = new SolidBrush(Color.FromArgb(36, 32, 30)))
                        g.DrawString(loc.Coats[id], lblF, tb, new RectangleF(4, y0, 122, aH), fmtC);

                    for (int c = 0; c < aCols; c++)
                    {
                        int x0 = 130 + c * aW;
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
                sheet.Save(Path.Combine(outDir, "gallery_chiikawa_3d_poses.png"), ImageFormat.Png);
            }

            // 3. Snowball ("Thỏ đại ca") dedicated close-up 8-pose verification sheet
            string[] sbNames = { "Front (0°)", "3/4 View", "Side (90°)", "Back (180°)", "Sit Cute", "Boss Swat!", "Boss Shout!", "3D Skeleton" };
            int sbW = 220, sbH = 220;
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
                    g.DrawString("Snowball (Thỏ đại ca) 3D Close-Up Audit — Pear Cheeks, Curled V-Ears, Sclera Eyes, Buck Teeth", titleF, wb, new RectangleF(0, 0, sheet.Width, 44), fmtC);

                for (int i = 0; i < 8; i++)
                {
                    int c = i % 4, r = i / 4;
                    int x0 = c * sbW, y0 = 44 + r * sbH;
                    using (var lb = new SolidBrush(Color.FromArgb(248, 246, 242))) g.FillRectangle(lb, x0, y0, sbW / 2, sbH - 26);
                    using (var db = new SolidBrush(Color.FromArgb(34, 38, 48))) g.FillRectangle(db, x0 + sbW / 2, y0, sbW / 2, sbH - 26);
                    using (var pen = new Pen(Color.FromArgb(200, 196, 190), 1f)) g.DrawRectangle(pen, x0, y0, sbW, sbH);

                    Posture pose = Moves.Idle(0.15);
                    bool bones = false;
                    if (i == 0) { pose.yaw = 0; pose.smile = 0.7; }
                    else if (i == 1) { pose.yaw = -0.35; pose.smile = 0.7; }
                    else if (i == 2) { pose = Moves.Locomotion(0.2, 0.2, 45); pose.yaw = -Math.PI * 0.5; }
                    else if (i == 3) { pose.yaw = Math.PI; }
                    else if (i == 4) { pose = Moves.Sit(0.2, false); pose.yaw = -0.18; pose.smile = 0.8; }
                    else if (i == 5) { pose.yaw = -0.25; Moves.Swat(ref pose, 1, 0.34, -0.25, 0); pose.spark = 1.0; }
                    else if (i == 6) { pose.yaw = -0.12; Moves.Call(ref pose, 0.35, 1.0); pose.spark = 0.9; }
                    else { pose.yaw = -0.35; bones = true; }

                    var st = g.Save();
                    g.SetClip(new Rectangle(x0, y0, sbW, sbH - 26));
                    g.TranslateTransform(x0 + sbW * .5f, y0 + (sbH - 26) * .78f);
                    g.ScaleTransform(1.25f, 1.25f);
                    cat.Draw(g, Characters.Snowball, pose, 0.5, bones);
                    g.Restore(st);

                    using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + sbH - 26, sbW - 2, 25);
                    using (var tb = new SolidBrush(Color.FromArgb(36, 32, 30)))
                        g.DrawString(sbNames[i], lblF, tb, new RectangleF(x0, y0 + sbH - 26, sbW, 25), fmtC);
                }
                sheet.Save(Path.Combine(outDir, "snowball_closeup_3d.png"), ImageFormat.Png);
            }
        }

        // 4. All 14 Signature Prop Cursors + 7 Classic Toy Cursors contact sheet (7 cols x 3 rows)
        int[] propSampleChars =
        {
            Characters.PawBlack, Characters.SantaPaws, Characters.Chiikawa, Characters.Hachiware,
            Characters.Usagi, Characters.Momonga, Characters.Rakko, Characters.Kurimanju,
            Characters.Shisa, Characters.Furuhonya, Characters.Snowball, Characters.Dau,
            Characters.Khoai, Characters.Que
        };
        int[] classicToys = { CursorToys.Default, CursorToys.Laser, CursorToys.Yarn, CursorToys.Feather, CursorToys.Mouse, CursorToys.Dot, CursorToys.Custom };
        int pCols = 7, pRows = 3, pW = 164, pH = 152;
        using (var sheet = new Bitmap(pCols * pW, pRows * pH + 44, PixelFormat.Format32bppPArgb))
        using (var g = Graphics.FromImage(sheet))
        using (var titleF = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var lblF = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var subF = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var fmtC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(246, 244, 240));
            using (var hdr = new SolidBrush(Color.FromArgb(30, 29, 36))) g.FillRectangle(hdr, 0, 0, sheet.Width, 44);
            using (var wb = new SolidBrush(Color.White))
                g.DrawString("All 14 Signature Prop Cursors + 7 Classic Toy Cursors (Red Cross = Click Hotspot)", titleF, wb, new RectangleF(0, 0, sheet.Width, 44), fmtC);

            for (int i = 0; i < 21; i++)
            {
                int c = i % pCols, r = i / pCols;
                int x0 = c * pW, y0 = 44 + r * pH;
                using (var lb = new SolidBrush(Color.FromArgb(250, 248, 244))) g.FillRectangle(lb, x0, y0, pW / 2, pH - 42);
                using (var db = new SolidBrush(Color.FromArgb(34, 36, 46))) g.FillRectangle(db, x0 + pW / 2, y0, pW / 2, pH - 42);
                using (var pen = new Pen(Color.FromArgb(206, 202, 196), 1f)) g.DrawRectangle(pen, x0, y0, pW, pH);

                int toyId = i < 14 ? CursorToys.Signature : classicToys[i - 14];
                int charId = i < 14 ? propSampleChars[i] : Characters.Chiikawa;
                int hx, hy;
                int curPx = 72;
                using (var cb = CursorToys.RenderCursorBitmap(toyId, charId, curPx, out hx, out hy))
                {
                    int dx = x0 + (pW - curPx) / 2;
                    int dy = y0 + (pH - 42 - curPx) / 2;
                    g.DrawImage(cb, dx, dy, curPx, curPx);
                    using (var hp = new Pen(Color.FromArgb(220, 245, 45, 65), 1.4f))
                    {
                        g.DrawLine(hp, dx + hx - 5, dy + hy, dx + hx + 5, dy + hy);
                        g.DrawLine(hp, dx + hx, dy + hy - 5, dx + hx, dy + hy + 5);
                    }
                }
                using (var bar = new SolidBrush(Color.FromArgb(255, 253, 250))) g.FillRectangle(bar, x0 + 1, y0 + pH - 42, pW - 2, 41);
                string topTxt = i < 14 ? loc.PropNames[i] : loc.Cursors[toyId];
                string botTxt = i < 14 ? loc.Coats[charId] : "Đồ chơi cơ bản";
                using (var tb = new SolidBrush(Color.FromArgb(34, 30, 28)))
                    g.DrawString(topTxt, lblF, tb, new RectangleF(x0 + 2, y0 + pH - 40, pW - 4, 20), fmtC);
                using (var sb = new SolidBrush(Color.FromArgb(118, 108, 100)))
                    g.DrawString(botTxt, subF, sb, new RectangleF(x0 + 2, y0 + pH - 21, pW - 4, 18), fmtC);
            }
            sheet.Save(Path.Combine(outDir, "gallery_cursors_14_props.png"), ImageFormat.Png);
        }

        // 5. Studio UI snapshots (all 4 tabs + both Light & Dark cursor tab)
        using (var stWin = new StudioWindow())
        {
            using (var s1 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Snowball, Size = 0, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, ShowBones = false, Dpi = 1.25f }, 0, false))
                s1.Save(Path.Combine(outDir, "studio_tab0_snowball_light.png"), ImageFormat.Png);
            using (var s2 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Rakko, Size = 2, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HidePet = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 1, true))
                s2.Save(Path.Combine(outDir, "studio_tab1_cursor_dark.png"), ImageFormat.Png);
            using (var s2l = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Furuhonya, Size = 2, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Book, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HidePet = false, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, Dpi = 1.25f }, 1, false))
                s2l.Save(Path.Combine(outDir, "studio_tab1_cursor_light.png"), ImageFormat.Png);
            using (var s3 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.Chiikawa, Size = 2, VolumeIndex = 2, OpacityIndex = 4, Lang = 0, CursorToy = CursorToys.Signature, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, ShowBones = true, Dpi = 1.25f }, 2, false))
                s3.Save(Path.Combine(outDir, "studio_tab2_actions_light.png"), ImageFormat.Png);
            using (var s4 = stWin.Snapshot(new StudioWindow.State { Coat = Characters.SantaPaws, Size = 2, VolumeIndex = 2, OpacityIndex = 3, Lang = 0, CursorToy = CursorToys.Signature, Yarn = true, HideFromCapture = true, LaserTrail = true, ToyReaction = true, HideWhileTyping = true, HideOnFullscreen = true, ShrinkOnMenu = true, AllowSleep = true, ReactSystem = true, StartAtLogin = false, Dpi = 1.25f }, 3, false))
                s4.Save(Path.Combine(outDir, "studio_tab3_settings_light.png"), ImageFormat.Png);
        }
    }

    // Watchdog process: guarantees system cursor restores even if killed via Task Manager!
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
            CursorToys.Restore();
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
                        Process.Start(new ProcessStartInfo(exe, "--guard " + Process.GetCurrentProcess().Id)
                        {
                            UseShellExecute = false,
                            CreateNoWindow = true
                        });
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
