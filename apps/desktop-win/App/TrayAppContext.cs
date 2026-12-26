using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using MyCursorPet.Core;
using MyCursorPet.Native;
using MyCursorPet.Rendering;
using MyCursorPet.Skin;

namespace MyCursorPet.App;

internal enum TrayMenuAction
{
    None,
    TogglePet,
    ToggleFishCursorOnly,
    ModeCompanion,
    ModeReplace,
    ModeCursorOnly,
    SetSize,
    ToggleSound,
    SetVolume,
    TestVoice,
    SetLangVi,
    SetLangEn,
    ImportPetPack,
    OpenStudio,
    ReloadSkins,
    OpenQuickPanel,
    SetOpacity,
    ToggleHideFullscreen,
    ToggleFadeTyping,
    ToggleReactSystem,
    ToggleHideCapture,
    ToggleReducedMotion,
    ToggleAutostart,
    ToggleAllowSleep,
    ToggleLaserTrail,
    ToggleToyReaction,
    SelectPointer,
    ImportCustomPointer,
    PlayAct,
    ToggleToy,
    SelectSkin,
    Exit
}

/// <summary>
/// Single source of truth for Win32 popup menu command IDs and dispatch classification.
/// Every fixed ID and dynamic range is strictly disjoint and validated by `--logictest`.
/// </summary>
internal static class TrayMenuCommands
{
    // 100..109: Control & cursor mode
    public const uint CmdTogglePet = 100;
    public const uint CmdModeCompanion = 101;
    public const uint CmdModeReplace = 102;
    public const uint CmdModeCursorOnly = 103;
    public const uint CmdToggleFishCursorOnly = 104;

    // 110..119: Display size
    public const uint CmdSize48 = 110;
    public const uint CmdSize64 = 111;
    public const uint CmdSize96 = 112;
    public const uint CmdSize128 = 113;

    // 120..129: Sound
    public const uint CmdSoundToggle = 120;
    public const uint CmdVol25 = 121;
    public const uint CmdVol50 = 122;
    public const uint CmdVol75 = 123;
    public const uint CmdVol100 = 124;
    public const uint CmdTestVoice = 125;

    // 130..139: Language
    public const uint CmdLangVi = 130;
    public const uint CmdLangEn = 131;

    // 140..149: Pack / Studio / Reload / Quick Panel
    public const uint CmdImportPetPack = 140;
    public const uint CmdOpenStudio = 141;
    public const uint CmdReloadSkins = 142;
    public const uint CmdOpenQuickPanel = 143;

    // 200..219: Opacity presets (indexed, never overlapping other commands)
    public static readonly int[] OpacityPercents = [100, 80, 60, 40];
    public const uint CmdOpacityBase = 200;

    // 300..319: Behavior toggles
    public const uint CmdHideFullscreen = 300;
    public const uint CmdFadeTyping = 301;
    public const uint CmdReactSystem = 302;
    public const uint CmdHideCapture = 303;
    public const uint CmdReducedMotion = 304;
    public const uint CmdAutostart = 305;
    public const uint CmdAllowSleep = 306;
    public const uint CmdLaserTrail = 307;
    public const uint CmdToyReaction = 308;

    // 320..339: Pointer pictures & custom import
    public const uint CmdPointerBase = 320;
    public const uint CmdImportCustomPointer = 335;

    // 340..359: Extra movements (acts)
    public const uint CmdActBase = 340;

    // 360..369: Throwable toy
    public const uint CmdToy = 360;

    // 900: Exit (strictly isolated from all feature ranges and below CmdSkinBase)
    public const uint CmdExit = 900;

    // 1000+: Dynamic skin entries (unbounded upward)
    public const uint CmdSkinBase = 1000;

    public static (TrayMenuAction Action, int Value) Resolve(uint cmd, int skinCount)
    {
        if (skinCount > 0 && cmd >= CmdSkinBase && cmd < CmdSkinBase + (uint)skinCount)
            return (TrayMenuAction.SelectSkin, (int)(cmd - CmdSkinBase));

        if (cmd >= CmdOpacityBase && cmd < CmdOpacityBase + (uint)OpacityPercents.Length)
            return (TrayMenuAction.SetOpacity, OpacityPercents[cmd - CmdOpacityBase]);

        if (cmd >= CmdPointerBase && cmd < CmdPointerBase + (uint)CursorManager.Pointers.Length)
            return (TrayMenuAction.SelectPointer, (int)(cmd - CmdPointerBase));

        if (cmd >= CmdActBase && cmd < CmdActBase + (uint)PetActIds.All.Length)
            return (TrayMenuAction.PlayAct, (int)(cmd - CmdActBase));

        return cmd switch
        {
            CmdTogglePet => (TrayMenuAction.TogglePet, 0),
            CmdToggleFishCursorOnly => (TrayMenuAction.ToggleFishCursorOnly, 0),
            CmdModeCompanion => (TrayMenuAction.ModeCompanion, 0),
            CmdModeReplace => (TrayMenuAction.ModeReplace, 0),
            CmdModeCursorOnly => (TrayMenuAction.ModeCursorOnly, 0),
            CmdSize48 => (TrayMenuAction.SetSize, 48),
            CmdSize64 => (TrayMenuAction.SetSize, 64),
            CmdSize96 => (TrayMenuAction.SetSize, 96),
            CmdSize128 => (TrayMenuAction.SetSize, 128),
            CmdSoundToggle => (TrayMenuAction.ToggleSound, 0),
            CmdVol25 => (TrayMenuAction.SetVolume, 25),
            CmdVol50 => (TrayMenuAction.SetVolume, 50),
            CmdVol75 => (TrayMenuAction.SetVolume, 75),
            CmdVol100 => (TrayMenuAction.SetVolume, 100),
            CmdTestVoice => (TrayMenuAction.TestVoice, 0),
            CmdLangVi => (TrayMenuAction.SetLangVi, 0),
            CmdLangEn => (TrayMenuAction.SetLangEn, 0),
            CmdImportPetPack => (TrayMenuAction.ImportPetPack, 0),
            CmdOpenStudio => (TrayMenuAction.OpenStudio, 0),
            CmdReloadSkins => (TrayMenuAction.ReloadSkins, 0),
            CmdOpenQuickPanel => (TrayMenuAction.OpenQuickPanel, 0),
            CmdHideFullscreen => (TrayMenuAction.ToggleHideFullscreen, 0),
            CmdFadeTyping => (TrayMenuAction.ToggleFadeTyping, 0),
            CmdReactSystem => (TrayMenuAction.ToggleReactSystem, 0),
            CmdHideCapture => (TrayMenuAction.ToggleHideCapture, 0),
            CmdReducedMotion => (TrayMenuAction.ToggleReducedMotion, 0),
            CmdAutostart => (TrayMenuAction.ToggleAutostart, 0),
            CmdAllowSleep => (TrayMenuAction.ToggleAllowSleep, 0),
            CmdLaserTrail => (TrayMenuAction.ToggleLaserTrail, 0),
            CmdToyReaction => (TrayMenuAction.ToggleToyReaction, 0),
            CmdImportCustomPointer => (TrayMenuAction.ImportCustomPointer, 0),
            CmdToy => (TrayMenuAction.ToggleToy, 0),
            CmdExit => (TrayMenuAction.Exit, 0),
            _ => (TrayMenuAction.None, 0)
        };
    }

    /// <summary>Returns all non-skin command descriptors for automated collision verification.</summary>
    public static IReadOnlyList<(string Name, uint Id, TrayMenuAction Action, int Value)> GetAllStaticEntries()
    {
        var entries = new List<(string, uint, TrayMenuAction, int)>
        {
            (nameof(CmdTogglePet), CmdTogglePet, TrayMenuAction.TogglePet, 0),
            (nameof(CmdToggleFishCursorOnly), CmdToggleFishCursorOnly, TrayMenuAction.ToggleFishCursorOnly, 0),
            (nameof(CmdModeCompanion), CmdModeCompanion, TrayMenuAction.ModeCompanion, 0),
            (nameof(CmdModeReplace), CmdModeReplace, TrayMenuAction.ModeReplace, 0),
            (nameof(CmdModeCursorOnly), CmdModeCursorOnly, TrayMenuAction.ModeCursorOnly, 0),
            (nameof(CmdSize48), CmdSize48, TrayMenuAction.SetSize, 48),
            (nameof(CmdSize64), CmdSize64, TrayMenuAction.SetSize, 64),
            (nameof(CmdSize96), CmdSize96, TrayMenuAction.SetSize, 96),
            (nameof(CmdSize128), CmdSize128, TrayMenuAction.SetSize, 128),
            (nameof(CmdSoundToggle), CmdSoundToggle, TrayMenuAction.ToggleSound, 0),
            (nameof(CmdVol25), CmdVol25, TrayMenuAction.SetVolume, 25),
            (nameof(CmdVol50), CmdVol50, TrayMenuAction.SetVolume, 50),
            (nameof(CmdVol75), CmdVol75, TrayMenuAction.SetVolume, 75),
            (nameof(CmdVol100), CmdVol100, TrayMenuAction.SetVolume, 100),
            (nameof(CmdTestVoice), CmdTestVoice, TrayMenuAction.TestVoice, 0),
            (nameof(CmdLangVi), CmdLangVi, TrayMenuAction.SetLangVi, 0),
            (nameof(CmdLangEn), CmdLangEn, TrayMenuAction.SetLangEn, 0),
            (nameof(CmdImportPetPack), CmdImportPetPack, TrayMenuAction.ImportPetPack, 0),
            (nameof(CmdOpenStudio), CmdOpenStudio, TrayMenuAction.OpenStudio, 0),
            (nameof(CmdReloadSkins), CmdReloadSkins, TrayMenuAction.ReloadSkins, 0),
            (nameof(CmdOpenQuickPanel), CmdOpenQuickPanel, TrayMenuAction.OpenQuickPanel, 0),
            (nameof(CmdHideFullscreen), CmdHideFullscreen, TrayMenuAction.ToggleHideFullscreen, 0),
            (nameof(CmdFadeTyping), CmdFadeTyping, TrayMenuAction.ToggleFadeTyping, 0),
            (nameof(CmdReactSystem), CmdReactSystem, TrayMenuAction.ToggleReactSystem, 0),
            (nameof(CmdHideCapture), CmdHideCapture, TrayMenuAction.ToggleHideCapture, 0),
            (nameof(CmdReducedMotion), CmdReducedMotion, TrayMenuAction.ToggleReducedMotion, 0),
            (nameof(CmdAutostart), CmdAutostart, TrayMenuAction.ToggleAutostart, 0),
            (nameof(CmdAllowSleep), CmdAllowSleep, TrayMenuAction.ToggleAllowSleep, 0),
            (nameof(CmdLaserTrail), CmdLaserTrail, TrayMenuAction.ToggleLaserTrail, 0),
            (nameof(CmdToyReaction), CmdToyReaction, TrayMenuAction.ToggleToyReaction, 0),
            (nameof(CmdImportCustomPointer), CmdImportCustomPointer, TrayMenuAction.ImportCustomPointer, 0),
            (nameof(CmdToy), CmdToy, TrayMenuAction.ToggleToy, 0),
            (nameof(CmdExit), CmdExit, TrayMenuAction.Exit, 0),
        };

        for (int i = 0; i < OpacityPercents.Length; i++)
            entries.Add(($"Opacity_{OpacityPercents[i]}", CmdOpacityBase + (uint)i, TrayMenuAction.SetOpacity, OpacityPercents[i]));

        for (int i = 0; i < CursorManager.Pointers.Length; i++)
            entries.Add(($"Pointer_{CursorManager.Pointers[i]}", CmdPointerBase + (uint)i, TrayMenuAction.SelectPointer, i));

        for (int i = 0; i < PetActIds.All.Length; i++)
            entries.Add(($"Act_{PetActIds.All[i]}", CmdActBase + (uint)i, TrayMenuAction.PlayAct, i));

        return entries;
    }
}

/// <summary>
/// Pure Win32 System Tray application host (`Shell_NotifyIconW` + `CreatePopupMenu` + `TrackPopupMenuEx` + `GetOpenFileNameW`).
/// Zero WinForms runtime overhead (~10 MB lighter WorkingSet64 than WinForms NotifyIcon),
/// full bilingual Vietnamese/English Unicode menu, Explorer restart recovery,
/// Emergency Hotkey `Ctrl+Alt+Shift+P`, and 3-layer CursorManager protection.
/// </summary>
public sealed class TrayAppContext : IDisposable
{
    private const uint TrayIconId = 1001;

    private readonly AppSettings _settings;
    private readonly SkinLoader _skinLoader = new();
    private readonly SoundEngine _soundEngine = new();
    private readonly CursorManager _cursorManager;
    private readonly RawInputMouseTracker _inputTracker;
    private readonly OverlayWindow _overlay;

    private List<SkinDescriptor> _availableSkins = new();
    private HashSet<string> _activeActs = new();
    private string _activeSkinDisplayName = "Snowball";
    private LocalStudioServer? _studioServer;
    private QuickPanelWindow? _quickPanel;
    private IntPtr _trayHIconActive;
    private IntPtr _trayHIconPaused;
    private bool _trayAdded;
    private bool _menuOpen;
    private bool _modalDialogOpen;
    private bool _exiting;

    public TrayAppContext(CursorManager cursorManager, bool recoveredStaleCursor)
    {
        _cursorManager = cursorManager;
        _settings = AppSettings.Load();
        _soundEngine.Enabled = _settings.SoundEnabled;
        _soundEngine.MasterVolume = _settings.Volume;

        _availableSkins = _skinLoader.DiscoverSkins();
        _skinLoader.TargetPetPx = TargetPetPx();
        var initialSkin = LoadRequestedOrFallbackSkin(_settings.SkinId);
        _settings.SkinId = initialSkin.Manifest.Id;
        _activeSkinDisplayName = initialSkin.Manifest.Name.Resolve(_settings.Language, initialSkin.Manifest.Id);
        _soundEngine.LoadFromSkin(initialSkin);
        _activeActs = [.. initialSkin.ActDurations.Keys];

        _inputTracker = new RawInputMouseTracker();
        _inputTracker.EmergencyHotkeyPressed += OnEmergencyHotkey;
        _inputTracker.QuickPanelHotkeyPressed += ToggleQuickPanel;
        _inputTracker.SessionEnding += () => _cursorManager.RestoreSystemCursors(force: true);
        _inputTracker.CloseRequested += ExitCleanly;
        _inputTracker.TrayRightClick += ShowContextMenu;
        _inputTracker.TrayLeftClick += ShowContextMenu;
        _inputTracker.TaskbarRecreated += ReAddTrayIcon;

        _overlay = new OverlayWindow(initialSkin, _inputTracker, _soundEngine, _settings);

        RefreshTrayIcons();
        AddOrUpdateTrayIcon(add: true);

        _overlay.SetPaused(!_settings.Enabled || _settings.IsCursorOnlyMode);
        _overlay.Start();

        if (_settings.Enabled)
            ApplyPointer();

        if (recoveredStaleCursor)
        {
            ShowBalloon(Localization.Get(_settings.Language, "notify_cursor_recovered"), Win32Interop.NIIF_INFO);
        }
    }

    /// <summary>Pet size in physical pixels on the primary screen: decides how sharp the atlas is kept.</summary>
    private double TargetPetPx() => _settings.DisplaySizePx * Math.Max(1.0, Win32Interop.GetDpiForSystem() / 96.0);

    /// <summary>Put on the pointer the settings ask for; a pointer that cannot be applied falls back to the user's own.</summary>
    private bool ApplyPointer()
    {
        if (_cursorManager.Apply(_settings.CursorMode == "replace", _settings.Pointer, _settings.CustomPointerPath))
            return true;
        if (_settings.CursorMode == "replace")
            _settings.CursorMode = "companion";
        _settings.Pointer = "default";
        _overlay.ApplySettings(_settings);
        return false;
    }

    public void Run()
    {
        _inputTracker.RunMessageLoop();
    }

    private LoadedSkin LoadRequestedOrFallbackSkin(string skinId)
    {
        SkinDescriptor? match = null;
        foreach (var s in _availableSkins)
        {
            if (string.Equals(s.Id, skinId, StringComparison.OrdinalIgnoreCase)) { match = s; break; }
        }
        match ??= _availableSkins.Count > 0 ? _availableSkins[0] : null;

        if (match is not null)
        {
            try { return _skinLoader.LoadSkin(match); }
            catch { }
        }

        return _skinLoader.CreateBuiltInFallbackSkin();
    }

    private void ShowContextMenu()
    {
        if (_exiting || _menuOpen || _modalDialogOpen) return;
        _menuOpen = true;

        IntPtr rootMenu = Win32Interop.CreatePopupMenu();
        if (rootMenu == IntPtr.Zero)
        {
            _menuOpen = false;
            return;
        }

        string lang = _settings.Language;
        IntPtr skinMenu = Win32Interop.CreatePopupMenu();
        IntPtr modeMenu = Win32Interop.CreatePopupMenu();
        IntPtr sizeMenu = Win32Interop.CreatePopupMenu();
        IntPtr soundMenu = Win32Interop.CreatePopupMenu();
        IntPtr opacityMenu = Win32Interop.CreatePopupMenu();
        IntPtr pointerMenu = Win32Interop.CreatePopupMenu();
        IntPtr actMenu = Win32Interop.CreatePopupMenu();
        IntPtr behaviorMenu = Win32Interop.CreatePopupMenu();
        IntPtr langMenu = Win32Interop.CreatePopupMenu();

        uint cmd = 0;
        try
        {
            // Header
            string header = _settings.Enabled && _settings.ReducedMotion
                ? $"{Localization.Get(lang, "app_title")} · {_activeSkinDisplayName} ({Localization.Get(lang, "header_reduced_motion")})"
                : $"{Localization.Get(lang, "app_title")} · {_activeSkinDisplayName}";
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING | Win32Interop.MF_GRAYED | Win32Interop.MF_DISABLED,
                UIntPtr.Zero, header);
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING,
                (UIntPtr)TrayMenuCommands.CmdOpenQuickPanel, Localization.Get(lang, "menu_quick_panel"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);

            // 1. Skins submenu
            if (_availableSkins.Count == 0)
            {
                Win32Interop.AppendMenuW(skinMenu, Win32Interop.MF_STRING | Win32Interop.MF_GRAYED,
                    UIntPtr.Zero, Localization.Get(lang, "menu_no_skins"));
            }
            else
            {
                for (int i = 0; i < _availableSkins.Count; i++)
                {
                    var desc = _availableSkins[i];
                    uint flags = Win32Interop.MF_STRING |
                        (string.Equals(desc.Id, _settings.SkinId, StringComparison.OrdinalIgnoreCase) ? Win32Interop.MF_CHECKED : 0u);
                    Win32Interop.AppendMenuW(skinMenu, flags, (UIntPtr)(TrayMenuCommands.CmdSkinBase + (uint)i), desc.Name.Resolve(lang, desc.Id));
                }
            }
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)skinMenu, Localization.Get(lang, "menu_skin"));

            // 2. Enable / Disable toggle + 1-click Hide Pet (Keep Fish Cursor) mode
            Win32Interop.AppendMenuW(rootMenu,
                Win32Interop.MF_STRING | (_settings.Enabled ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)TrayMenuCommands.CmdTogglePet,
                Localization.Get(lang, "menu_toggle_pet"));
            Win32Interop.AppendMenuW(rootMenu,
                Win32Interop.MF_STRING | (_settings.Enabled && _settings.IsCursorOnlyMode ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)TrayMenuCommands.CmdToggleFishCursorOnly,
                Localization.Get(lang, "menu_toggle_fish_cursor_only"));

            // 3. Cursor Mode submenu
            Win32Interop.AppendMenuW(modeMenu,
                Win32Interop.MF_STRING | (_settings.CursorMode == "companion" ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)TrayMenuCommands.CmdModeCompanion,
                Localization.Get(lang, "menu_mode_companion"));
            Win32Interop.AppendMenuW(modeMenu,
                Win32Interop.MF_STRING | (_settings.CursorMode == "replace" ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)TrayMenuCommands.CmdModeReplace,
                Localization.Get(lang, "menu_mode_replace"));
            Win32Interop.AppendMenuW(modeMenu,
                Win32Interop.MF_STRING | (_settings.IsCursorOnlyMode ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)TrayMenuCommands.CmdModeCursorOnly,
                Localization.Get(lang, "menu_mode_cursor_only"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)modeMenu, Localization.Get(lang, "menu_mode"));

            // 4. Size submenu
            AddItem(sizeMenu, TrayMenuCommands.CmdSize48, "48px", _settings.DisplaySizePx == 48);
            AddItem(sizeMenu, TrayMenuCommands.CmdSize64, "64px", _settings.DisplaySizePx == 64);
            AddItem(sizeMenu, TrayMenuCommands.CmdSize96, "96px", _settings.DisplaySizePx == 96);
            AddItem(sizeMenu, TrayMenuCommands.CmdSize128, "128px", _settings.DisplaySizePx == 128);
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)sizeMenu, Localization.Get(lang, "menu_size"));

            for (int i = 0; i < TrayMenuCommands.OpacityPercents.Length; i++)
            {
                int pct = TrayMenuCommands.OpacityPercents[i];
                AddItem(opacityMenu, TrayMenuCommands.CmdOpacityBase + (uint)i, $"{pct}%", Math.Abs(_settings.Opacity * 100.0 - pct) < 5.0);
            }
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)opacityMenu, Localization.Get(lang, "menu_opacity"));

            for (int i = 0; i < CursorManager.Pointers.Length; i++)
            {
                string pid = CursorManager.Pointers[i];
                if (pid == "custom" && (string.IsNullOrWhiteSpace(_settings.CustomPointerPath) || !File.Exists(_settings.CustomPointerPath)))
                    continue;
                string label = pid == "custom"
                    ? $"{Localization.Get(lang, "pointer_custom")} ({Path.GetFileName(_settings.CustomPointerPath)})"
                    : Localization.Get(lang, "pointer_" + pid);
                AddItem(pointerMenu, TrayMenuCommands.CmdPointerBase + (uint)i, label, _settings.Pointer == pid);
            }
            Win32Interop.AppendMenuW(pointerMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);
            Win32Interop.AppendMenuW(pointerMenu, Win32Interop.MF_STRING, (UIntPtr)TrayMenuCommands.CmdImportCustomPointer,
                Localization.Get(lang, "menu_pointer_import"));
            Win32Interop.AppendMenuW(pointerMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);
            AddItem(pointerMenu, TrayMenuCommands.CmdLaserTrail, Localization.Get(lang, "menu_laser_trail"), _settings.LaserTrail);
            AddItem(pointerMenu, TrayMenuCommands.CmdToyReaction, Localization.Get(lang, "menu_toy_reaction"), _settings.ToyReaction);
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP | (_settings.CursorMode == "replace" ? Win32Interop.MF_GRAYED : 0u),
                (UIntPtr)(ulong)pointerMenu, Localization.Get(lang, "menu_pointer"));

            bool actsEnabled = _settings.Enabled && _settings.CursorMode == "companion" && !_settings.ReducedMotion;
            for (int i = 0; i < PetActIds.All.Length; i++)
            {
                if (_activeActs.Contains(PetActIds.All[i]))
                {
                    Win32Interop.AppendMenuW(actMenu,
                        Win32Interop.MF_STRING | (actsEnabled ? 0u : Win32Interop.MF_GRAYED),
                        (UIntPtr)(TrayMenuCommands.CmdActBase + (uint)i),
                        Localization.Get(lang, "act_" + PetActIds.All[i]));
                }
            }
            if (_activeActs.Count == 0)
                Win32Interop.AppendMenuW(actMenu, Win32Interop.MF_STRING | Win32Interop.MF_GRAYED, UIntPtr.Zero, Localization.Get(lang, "menu_act_none"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)actMenu, Localization.Get(lang, "menu_act"));

            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING | ((_settings.Enabled && !_settings.IsCursorOnlyMode && _overlay.HasToy) || _overlay.ToyIsOut ? 0u : Win32Interop.MF_GRAYED),
                (UIntPtr)TrayMenuCommands.CmdToy, Localization.Get(lang, _overlay.ToyIsOut ? "menu_toy_away" : "menu_toy_throw"));

            AddItem(behaviorMenu, TrayMenuCommands.CmdAllowSleep, Localization.Get(lang, "menu_allow_sleep"), _settings.AllowSleep);
            AddItem(behaviorMenu, TrayMenuCommands.CmdHideFullscreen, Localization.Get(lang, "menu_hide_fullscreen"), _settings.HideOnFullscreen);
            AddItem(behaviorMenu, TrayMenuCommands.CmdFadeTyping, Localization.Get(lang, "menu_fade_typing"), _settings.FadeWhileTyping);
            AddItem(behaviorMenu, TrayMenuCommands.CmdReactSystem, Localization.Get(lang, "menu_react_system"), _settings.ReactToSystem);
            AddItem(behaviorMenu, TrayMenuCommands.CmdHideCapture, Localization.Get(lang, "menu_hide_capture"), _settings.HideFromCapture);
            AddItem(behaviorMenu, TrayMenuCommands.CmdReducedMotion, Localization.Get(lang, "menu_reduced_motion"), _settings.ReducedMotion);
            AddItem(behaviorMenu, TrayMenuCommands.CmdAutostart, Localization.Get(lang, "menu_autostart"), Autostart.IsEnabled);
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)behaviorMenu, Localization.Get(lang, "menu_behavior"));

            // 5. Sound submenu
            Win32Interop.AppendMenuW(soundMenu,
                Win32Interop.MF_STRING | (_settings.SoundEnabled ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)TrayMenuCommands.CmdSoundToggle,
                Localization.Get(lang, "menu_sound_on"));
            Win32Interop.AppendMenuW(soundMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);
            AddVolumeItem(soundMenu, TrayMenuCommands.CmdVol25, 25, lang);
            AddVolumeItem(soundMenu, TrayMenuCommands.CmdVol50, 50, lang);
            AddVolumeItem(soundMenu, TrayMenuCommands.CmdVol75, 75, lang);
            AddVolumeItem(soundMenu, TrayMenuCommands.CmdVol100, 100, lang);
            Win32Interop.AppendMenuW(soundMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);
            Win32Interop.AppendMenuW(soundMenu, Win32Interop.MF_STRING, (UIntPtr)TrayMenuCommands.CmdTestVoice, Localization.Get(lang, "menu_test_voice"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)soundMenu, Localization.Get(lang, "menu_sound"));

            // 6. Language submenu
            Win32Interop.AppendMenuW(langMenu, Win32Interop.MF_STRING | (_settings.Language == "vi" ? Win32Interop.MF_CHECKED : 0u), (UIntPtr)TrayMenuCommands.CmdLangVi, Localization.Get(lang, "menu_lang_vi"));
            Win32Interop.AppendMenuW(langMenu, Win32Interop.MF_STRING | (_settings.Language == "en" ? Win32Interop.MF_CHECKED : 0u), (UIntPtr)TrayMenuCommands.CmdLangEn, Localization.Get(lang, "menu_lang_en"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)langMenu, Localization.Get(lang, "menu_language"));

            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);

            // 7-9. Pack / Studio / Reload
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING, (UIntPtr)TrayMenuCommands.CmdImportPetPack, Localization.Get(lang, "menu_import_petpack"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING, (UIntPtr)TrayMenuCommands.CmdOpenStudio, Localization.Get(lang, "menu_open_studio"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING, (UIntPtr)TrayMenuCommands.CmdReloadSkins, Localization.Get(lang, "menu_reload_skins"));

            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING, (UIntPtr)TrayMenuCommands.CmdExit, Localization.Get(lang, "menu_exit"));

            Win32Interop.GetCursorPos(out var pt);
            Win32Interop.SetForegroundWindow(_inputTracker.Handle);
            cmd = Win32Interop.TrackPopupMenuEx(
                rootMenu,
                Win32Interop.TPM_LEFTALIGN | Win32Interop.TPM_RIGHTBUTTON | Win32Interop.TPM_RETURNCMD | Win32Interop.TPM_NONOTIFY,
                pt.X, pt.Y,
                _inputTracker.Handle,
                IntPtr.Zero);
            Win32Interop.PostMessageW(_inputTracker.Handle, Win32Interop.WM_NULL, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            // Destroying rootMenu recursively destroys attached popup submenus
            Win32Interop.DestroyMenu(rootMenu);
            _menuOpen = false;
        }

        if (cmd != 0 && !_exiting)
            HandleMenuCommand(cmd);
    }

    private static void AddItem(IntPtr menu, uint cmdId, string text, bool isChecked) =>
        Win32Interop.AppendMenuW(menu, Win32Interop.MF_STRING | (isChecked ? Win32Interop.MF_CHECKED : 0u), (UIntPtr)cmdId, text);

    private void AddVolumeItem(IntPtr soundMenu, uint cmdId, int pct, string lang)
    {
        double vol = pct / 100.0;
        uint flags = Win32Interop.MF_STRING | (Math.Abs(_settings.Volume - vol) < 0.06 ? Win32Interop.MF_CHECKED : 0u);
        Win32Interop.AppendMenuW(soundMenu, flags, (UIntPtr)cmdId, $"{Localization.Get(lang, "menu_volume")}: {pct}%");
    }

    private void HandleMenuCommand(uint cmd)
    {
        var (action, value) = TrayMenuCommands.Resolve(cmd, _availableSkins.Count);
        switch (action)
        {
            case TrayMenuAction.SelectSkin:
                SelectSkin(_availableSkins[value].Id);
                break;
            case TrayMenuAction.PlayAct:
                if (_settings.Enabled && _settings.CursorMode == "companion" && !_settings.ReducedMotion)
                    _overlay.PlayAct(PetActIds.All[value]);
                break;
            case TrayMenuAction.SelectPointer:
            {
                string picked = CursorManager.Pointers[value];
                if (picked == "custom" && (string.IsNullOrWhiteSpace(_settings.CustomPointerPath) || !File.Exists(_settings.CustomPointerPath)))
                {
                    ImportCustomPointerDialog();
                    break;
                }
                _settings.Pointer = picked;
                if (_settings.CursorMode == "replace")
                {
                    _settings.CursorMode = "companion";
                    _overlay.ApplySettings(_settings);
                }
                if (_settings.Enabled && !ApplyPointer())
                    ShowBalloon(Localization.Get(_settings.Language, "notify_pointer_failed"), Win32Interop.NIIF_WARNING);
                _settings.Save();
                AddOrUpdateTrayIcon(add: false);
                break;
            }
            case TrayMenuAction.ImportCustomPointer:
                ImportCustomPointerDialog();
                break;
            case TrayMenuAction.ToggleLaserTrail:
                _settings.LaserTrail = !_settings.LaserTrail;
                _settings.Save();
                break;
            case TrayMenuAction.ToggleToyReaction:
                _settings.ToyReaction = !_settings.ToyReaction;
                _settings.Save();
                break;
            case TrayMenuAction.ToggleAllowSleep:
                _settings.AllowSleep = !_settings.AllowSleep;
                _settings.Save();
                break;
            case TrayMenuAction.OpenQuickPanel:
                ToggleQuickPanel();
                break;
            case TrayMenuAction.SetOpacity:
                _settings.Opacity = value / 100.0;
                _settings.Save();
                break;
            case TrayMenuAction.ToggleHideFullscreen:
                _settings.HideOnFullscreen = !_settings.HideOnFullscreen;
                _settings.Save();
                break;
            case TrayMenuAction.ToggleFadeTyping:
                _settings.FadeWhileTyping = !_settings.FadeWhileTyping;
                _settings.Save();
                break;
            case TrayMenuAction.ToggleReactSystem:
                _settings.ReactToSystem = !_settings.ReactToSystem;
                _settings.Save();
                break;
            case TrayMenuAction.ToggleHideCapture:
                _settings.HideFromCapture = !_settings.HideFromCapture;
                _settings.Save();
                break;
            case TrayMenuAction.ToggleReducedMotion:
                _settings.ReducedMotion = !_settings.ReducedMotion;
                _settings.Save();
                AddOrUpdateTrayIcon(add: false);
                break;
            case TrayMenuAction.ToggleAutostart:
                try { Autostart.Set(!Autostart.IsEnabled); }
                catch (Exception ex) { ShowBalloon(Localization.Format(_settings.Language, "notify_autostart_failed", ex.Message), Win32Interop.NIIF_WARNING); }
                break;
            case TrayMenuAction.SetSize:
                SetDisplaySize(value);
                break;
            case TrayMenuAction.ToggleToy:
                _overlay.ToggleToy();
                break;
            case TrayMenuAction.TogglePet:
                SetPetEnabled(!_settings.Enabled, fromEmergencyHotkey: false);
                break;
            case TrayMenuAction.ToggleFishCursorOnly:
                ToggleFishCursorOnlyMode();
                break;
            case TrayMenuAction.ModeCompanion:
                SetCursorMode("companion");
                break;
            case TrayMenuAction.ModeReplace:
                SetCursorMode("replace");
                break;
            case TrayMenuAction.ModeCursorOnly:
                SetCursorMode("cursor_only");
                break;
            case TrayMenuAction.ToggleSound:
                _settings.SoundEnabled = !_settings.SoundEnabled;
                _soundEngine.Enabled = _settings.SoundEnabled;
                if (!_settings.SoundEnabled)
                    _soundEngine.StopAll();
                _settings.Save();
                break;
            case TrayMenuAction.SetVolume:
                SetVolume(value / 100.0);
                break;
            case TrayMenuAction.TestVoice:
                TriggerVoiceDemo();
                break;
            case TrayMenuAction.SetLangVi:
                SetLanguage("vi");
                break;
            case TrayMenuAction.SetLangEn:
                SetLanguage("en");
                break;
            case TrayMenuAction.ImportPetPack:
                ImportPetPackDialog();
                break;
            case TrayMenuAction.OpenStudio:
                OpenStudio();
                break;
            case TrayMenuAction.ReloadSkins:
                ReloadSkins();
                break;
            case TrayMenuAction.Exit:
                ExitCleanly();
                return;
        }

        RefreshQuickPanel();
    }

    private QuickPanelState BuildQuickPanelState() => new(
        _settings,
        _availableSkins,
        _activeActs,
        _activeSkinDisplayName,
        _overlay.HasToy,
        _overlay.ToyIsOut,
        Autostart.IsEnabled);

    private void ToggleQuickPanel()
    {
        if (_exiting || _modalDialogOpen) return;
        _quickPanel ??= new QuickPanelWindow(HandleMenuCommand);
        _quickPanel.Toggle(BuildQuickPanelState());
    }

    private void RefreshQuickPanel()
    {
        if (_quickPanel is { IsVisible: true } && !_exiting)
            _quickPanel.UpdateState(BuildQuickPanelState());
    }

    private void ImportCustomPointerDialog()
    {
        if (_modalDialogOpen) return;
        _modalDialogOpen = true;
        string? selectedFile;
        try
        {
            string title = Localization.Get(_settings.Language, "dialog_pointer_title");
            string filter = Localization.Get(_settings.Language, "dialog_pointer_filter").Replace('|', '\0') + "\0\0";
            selectedFile = Win32Interop.ShowOpenFileDialog(_inputTracker.Handle, title, filter);
        }
        finally
        {
            _modalDialogOpen = false;
        }

        if (string.IsNullOrWhiteSpace(selectedFile) || _exiting)
            return;

        string prevPointer = _settings.Pointer;
        string prevPath = _settings.CustomPointerPath;
        _settings.CustomPointerPath = selectedFile;
        _settings.Pointer = "custom";
        if (_settings.CursorMode == "replace")
        {
            _settings.CursorMode = "companion";
            _overlay.ApplySettings(_settings);
        }

        if (_settings.Enabled && !ApplyPointer())
        {
            _settings.Pointer = prevPointer;
            _settings.CustomPointerPath = prevPath;
            ApplyPointer();
            ShowBalloon(Localization.Get(_settings.Language, "notify_pointer_failed"), Win32Interop.NIIF_WARNING);
            return;
        }

        _settings.Save();
        AddOrUpdateTrayIcon(add: false);
        RefreshQuickPanel();
    }

    private void OnEmergencyHotkey()
    {
        if (_exiting) return;

        if (_cursorManager.IsCustomCursorActive)
            _cursorManager.RestoreSystemCursors(force: true);

        SetPetEnabled(!_settings.Enabled, fromEmergencyHotkey: true);
    }

    private void SetPetEnabled(bool enabled, bool fromEmergencyHotkey)
    {
        _settings.Enabled = enabled;
        _overlay.SetPaused(!enabled || _settings.IsCursorOnlyMode);

        if (!enabled)
        {
            _cursorManager.RestoreSystemCursors(force: false);
            if (fromEmergencyHotkey)
                ShowBalloon(Localization.Get(_settings.Language, "notify_emergency_paused"), Win32Interop.NIIF_INFO);
        }
        else
        {
            ApplyPointer();
            if (fromEmergencyHotkey)
                ShowBalloon(Localization.Get(_settings.Language, "notify_resumed"), Win32Interop.NIIF_INFO);
        }

        _settings.Save();
        AddOrUpdateTrayIcon(add: false);
        RefreshQuickPanel();
    }

    private void ToggleFishCursorOnlyMode()
    {
        if (_settings.Enabled && _settings.IsCursorOnlyMode)
        {
            SetCursorMode("companion");
            return;
        }

        _settings.Enabled = true;
        _settings.Pointer = "fish";
        SetCursorMode("cursor_only");
    }

    private void SetCursorMode(string mode)
    {
        string normalized = mode is "replace" or "cursor_only" ? mode : "companion";
        if (normalized == "cursor_only" && _settings.Pointer == "default")
            _settings.Pointer = "fish";

        _settings.CursorMode = normalized;
        if (normalized == "cursor_only" && !_settings.Enabled)
            _settings.Enabled = true;

        _overlay.ApplySettings(_settings);

        if (normalized == "cursor_only")
            _overlay.PutToyAway();

        _overlay.SetPaused(!_settings.Enabled || _settings.IsCursorOnlyMode);

        if (_settings.Enabled && !ApplyPointer())
            ShowBalloon(Localization.Get(_settings.Language, "notify_pointer_failed"), Win32Interop.NIIF_WARNING);

        _settings.Save();
        AddOrUpdateTrayIcon(add: false);
    }

    private void SetDisplaySize(int sizePx)
    {
        if (_settings.DisplaySizePx == sizePx) return;
        _settings.DisplaySizePx = sizePx;
        _overlay.ApplySettings(_settings);
        _skinLoader.TargetPetPx = TargetPetPx();
        SelectSkin(_settings.SkinId);   // the atlas is kept only as sharp as the size needs
    }

    private void SetVolume(double vol)
    {
        _settings.Volume = vol;
        _settings.SoundEnabled = true;
        _soundEngine.Enabled = true;
        _soundEngine.MasterVolume = vol;
        _settings.Save();
        TriggerVoiceDemo();
    }

    private void SetLanguage(string lang)
    {
        _settings.Language = lang == "en" ? "en" : "vi";
        foreach (var s in _availableSkins)
        {
            if (string.Equals(s.Id, _settings.SkinId, StringComparison.OrdinalIgnoreCase))
            {
                _activeSkinDisplayName = s.Name.Resolve(_settings.Language, s.Id);
                break;
            }
        }

        _overlay.ApplySettings(_settings);
        _settings.Save();
        AddOrUpdateTrayIcon(add: false);
        RefreshQuickPanel();
    }

    private void SelectSkin(string skinId)
    {
        SkinDescriptor? desc = null;
        foreach (var s in _availableSkins)
        {
            if (string.Equals(s.Id, skinId, StringComparison.OrdinalIgnoreCase)) { desc = s; break; }
        }
        if (desc is null)
        {
            _settings.Save();
            return;
        }

        try
        {
            var loaded = _skinLoader.LoadSkin(desc);
            _settings.SkinId = loaded.Manifest.Id;
            _activeSkinDisplayName = loaded.Manifest.Name.Resolve(_settings.Language, loaded.Manifest.Id);
            _soundEngine.LoadFromSkin(loaded);
            _activeActs = [.. loaded.ActDurations.Keys];
            _overlay.SwapSkin(loaded);
            AddOrUpdateTrayIcon(add: false);
            _settings.Save();
        }
        catch (Exception ex)
        {
            ShowBalloon(Localization.Format(_settings.Language, "notify_skin_load_failed", ex.Message), Win32Interop.NIIF_WARNING);
        }
    }

    private void ReloadSkins()
    {
        string prevId = _settings.SkinId;
        _availableSkins = _skinLoader.DiscoverSkins();
        _skinLoader.TargetPetPx = TargetPetPx();
        var loaded = LoadRequestedOrFallbackSkin(_settings.SkinId);
        _settings.SkinId = loaded.Manifest.Id;
        _activeSkinDisplayName = loaded.Manifest.Name.Resolve(_settings.Language, loaded.Manifest.Id);
        _soundEngine.LoadFromSkin(loaded);
        _activeActs = [.. loaded.ActDurations.Keys];
        _overlay.SwapSkin(loaded);
        AddOrUpdateTrayIcon(add: false);
        if (!string.Equals(prevId, _settings.SkinId, StringComparison.OrdinalIgnoreCase))
            _settings.Save();
        ShowBalloon(Localization.Format(_settings.Language, "notify_reloaded", _availableSkins.Count), Win32Interop.NIIF_INFO);
    }

    private void ImportPetPackDialog()
    {
        if (_modalDialogOpen) return;
        _modalDialogOpen = true;
        string? selectedFile;
        try
        {
            string title = Localization.Get(_settings.Language, "dialog_import_title");
            string filter = Localization.Get(_settings.Language, "dialog_import_filter").Replace('|', '\0') + "\0\0";
            selectedFile = Win32Interop.ShowOpenFileDialog(_inputTracker.Handle, title, filter);
        }
        finally
        {
            _modalDialogOpen = false;
        }

        if (string.IsNullOrWhiteSpace(selectedFile) || _exiting)
            return;

        try
        {
            var imported = _skinLoader.ImportPetPack(selectedFile, overwriteExisting: true);
            _availableSkins = _skinLoader.DiscoverSkins();
            SelectSkin(imported.Id);
            ShowBalloon(Localization.Format(_settings.Language, "notify_imported", imported.Name.Resolve(_settings.Language, imported.Id)), Win32Interop.NIIF_INFO);
        }
        catch (Exception ex)
        {
            ShowBalloon(Localization.Format(_settings.Language, "notify_import_failed", ex.Message), Win32Interop.NIIF_ERROR);
        }
    }

    private void OpenStudio()
    {
        try
        {
            string? distDir = LocalStudioServer.FindStudioDistDirectory();
            if (distDir is not null)
            {
                _studioServer ??= LocalStudioServer.Start(distDir);
                Process.Start(new ProcessStartInfo(_studioServer.BaseUrl) { UseShellExecute = true });
                return;
            }

            Process.Start(new ProcessStartInfo("explorer.exe", SkinLoader.UserSkinsDirectory) { UseShellExecute = true });
            ShowBalloon(Localization.Get(_settings.Language, "notify_studio_fallback"), Win32Interop.NIIF_INFO);
        }
        catch (Exception ex)
        {
            ShowBalloon(ex.Message, Win32Interop.NIIF_WARNING);
        }
    }

    private void TriggerVoiceDemo()
    {
        if (!_settings.Enabled) return;
        if (_settings.ReducedMotion || _settings.IsCursorOnlyMode)
        {
            if (_settings.SoundEnabled)
                _soundEngine.Play("voice");
            return;
        }
        double vol = _settings.SoundEnabled ? _settings.Volume : 0.0;
        _overlay.EnqueueStateEvent(StateMachineEvent.VoiceTrigger(16, vol));
    }

    private string BuildTooltipText()
    {
        string text;
        if (!_settings.Enabled)
        {
            text = Localization.Format(_settings.Language, "tray_tooltip_paused", _activeSkinDisplayName);
        }
        else if (_settings.IsCursorOnlyMode)
        {
            string pointerName = Localization.Get(_settings.Language, "pointer_" + _settings.Pointer);
            text = Localization.Format(_settings.Language, "tray_tooltip_cursor_only", pointerName);
        }
        else if (_settings.ReducedMotion)
        {
            text = Localization.Format(_settings.Language, "tray_tooltip_reduced_motion", _activeSkinDisplayName);
        }
        else
        {
            text = Localization.Format(_settings.Language, "tray_tooltip_active", _activeSkinDisplayName);
        }
        return text.Length <= 120 ? text : text[..120];
    }

    private void ReAddTrayIcon()
    {
        RefreshTrayIcons();
        _trayAdded = false;
        AddOrUpdateTrayIcon(add: true);
    }

    private void RefreshTrayIcons()
    {
        const int SM_CXSMICON = 49;
        int traySize = Math.Clamp(Win32Interop.GetSystemMetrics(SM_CXSMICON), 16, 64);
        IntPtr nextActive = BrandIconLoader.CreateBrandHIcon(traySize, paused: false);
        IntPtr nextPaused = BrandIconLoader.CreateBrandHIcon(traySize, paused: true);

        IntPtr prevActive = _trayHIconActive;
        IntPtr prevPaused = _trayHIconPaused;
        _trayHIconActive = nextActive;
        _trayHIconPaused = nextPaused;

        if (prevActive != IntPtr.Zero)
            Win32Interop.DestroyIcon(prevActive);
        if (prevPaused != IntPtr.Zero)
            Win32Interop.DestroyIcon(prevPaused);
    }

    private void AddOrUpdateTrayIcon(bool add)
    {
        if (_inputTracker.Handle == IntPtr.Zero) return;

        IntPtr activeOrPausedIcon = _settings.Enabled ? _trayHIconActive : _trayHIconPaused;
        if (activeOrPausedIcon == IntPtr.Zero)
            activeOrPausedIcon = _trayHIconActive;

        var nid = new Win32Interop.NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.NOTIFYICONDATAW>(),
            hWnd = _inputTracker.Handle,
            uID = TrayIconId,
            uFlags = Win32Interop.NIF_MESSAGE | Win32Interop.NIF_ICON | Win32Interop.NIF_TIP,
            uCallbackMessage = Win32Interop.WM_TRAYICON,
            hIcon = activeOrPausedIcon,
            szTip = BuildTooltipText(),
            szInfo = "",
            szInfoTitle = ""
        };

        uint msg = (add || !_trayAdded) ? Win32Interop.NIM_ADD : Win32Interop.NIM_MODIFY;
        // Explorer also sends TaskbarCreated on a DPI change, when the icon still exists and ADD fails.
        if (Win32Interop.Shell_NotifyIconW(msg, ref nid) ||
            (msg == Win32Interop.NIM_ADD && Win32Interop.Shell_NotifyIconW(Win32Interop.NIM_MODIFY, ref nid)))
            _trayAdded = true;
    }

    private void ShowBalloon(string message, uint infoFlags)
    {
        if (_inputTracker.Handle == IntPtr.Zero || !_trayAdded) return;

        var nid = new Win32Interop.NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.NOTIFYICONDATAW>(),
            hWnd = _inputTracker.Handle,
            uID = TrayIconId,
            uFlags = Win32Interop.NIF_INFO,
            szTip = BuildTooltipText(),
            szInfo = message.Length <= 240 ? message : message[..240],
            szInfoTitle = "MyCursorPet",
            dwInfoFlags = infoFlags
        };
        Win32Interop.Shell_NotifyIconW(Win32Interop.NIM_MODIFY, ref nid);
    }

    public void ExitCleanly()
    {
        if (_exiting) return;
        _exiting = true;

        _cursorManager.RestoreSystemCursors(force: false);
        _quickPanel?.Dispose();
        _quickPanel = null;
        _studioServer?.Dispose();
        _studioServer = null;
        _overlay.Dispose();

        if (_trayAdded && _inputTracker.Handle != IntPtr.Zero)
        {
            var nid = new Win32Interop.NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf<Win32Interop.NOTIFYICONDATAW>(),
                hWnd = _inputTracker.Handle,
                uID = TrayIconId,
                szTip = "",
                szInfo = "",
                szInfoTitle = ""
            };
            Win32Interop.Shell_NotifyIconW(Win32Interop.NIM_DELETE, ref nid);
            _trayAdded = false;
        }

        if (_trayHIconActive != IntPtr.Zero)
        {
            Win32Interop.DestroyIcon(_trayHIconActive);
            _trayHIconActive = IntPtr.Zero;
        }

        if (_trayHIconPaused != IntPtr.Zero)
        {
            Win32Interop.DestroyIcon(_trayHIconPaused);
            _trayHIconPaused = IntPtr.Zero;
        }

        _inputTracker.Dispose();
        _soundEngine.Dispose();
        _skinLoader.Dispose();
        Win32Interop.PostQuitMessage(0);
    }

    public void Dispose()
    {
        if (!_exiting)
            ExitCleanly();
    }
}

/// <summary>
/// Loads the embedded unified MyCursorPet brand icon PNGs directly into zero-copy `PArgbImage`
/// or native Win32 `HICON` handles with smooth desaturated paused dimming and zero handle leaks.
/// </summary>
internal static unsafe class BrandIconLoader
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static PArgbImage? LoadEmbeddedPng(int targetSizePx, bool paused = false)
    {
        string resName = targetSizePx <= 18
            ? "MyCursorPet.BrandIcon16.png"
            : targetSizePx <= 36
                ? "MyCursorPet.BrandIcon32.png"
                : "MyCursorPet.BrandIcon64.png";

        using var stream = typeof(BrandIconLoader).Assembly.GetManifestResourceStream(resName);
        if (stream is null) return null;

        try
        {
            var (w, h, pixels) = DecodeEmbeddedRgbaPng(stream);
            if (paused)
                ApplyPausedDim(pixels);
            return new PArgbImage(w, h, pixels);
        }
        catch
        {
            return null;
        }
    }

    public static IntPtr CreateBrandHIcon(int sizePx, bool paused)
    {
        int size = Math.Clamp(sizePx, 16, 64);
        GdiPlusFlat.EnsureInitialized();

        IntPtr screenDc = Win32Interop.GetDC(IntPtr.Zero);
        IntPtr hColor = IntPtr.Zero;
        IntPtr hMask = IntPtr.Zero;
        IntPtr gpBmp = IntPtr.Zero;
        IntPtr gp = IntPtr.Zero;

        try
        {
            var bmi = new Win32Interop.BITMAPINFO
            {
                bmiHeader = new Win32Interop.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<Win32Interop.BITMAPINFOHEADER>(),
                    biWidth = size,
                    biHeight = -size,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = Win32Interop.BI_RGB
                }
            };

            hColor = Win32Interop.CreateDIBSection(screenDc, ref bmi, Win32Interop.DIB_RGB_COLORS, out IntPtr bits, IntPtr.Zero, 0);
            if (hColor == IntPtr.Zero || bits == IntPtr.Zero) return IntPtr.Zero;

            if (GdiPlusFlat.GdipCreateBitmapFromScan0(size, size, size * 4, GdiPlusFlat.PixelFormat32bppPARGB, bits, out gpBmp) == 0 &&
                GdiPlusFlat.GdipGetImageGraphicsContext(gpBmp, out gp) == 0)
            {
                GdiPlusFlat.GdipGraphicsClear(gp, 0);
                GdiPlusFlat.GdipSetSmoothingMode(gp, GdiPlusFlat.SmoothingModeAntiAlias);
                GdiPlusFlat.GdipSetInterpolationMode(gp, GdiPlusFlat.InterpolationModeHighQualityBicubic);
                GdiPlusFlat.GdipSetPixelOffsetMode(gp, GdiPlusFlat.PixelOffsetModeHighQuality);

                using PArgbImage? embedded = LoadEmbeddedPng(size, paused: false);
                if (embedded is not null)
                {
                    GdiPlusFlat.GdipDrawImageRect(gp, embedded.NativeBitmap, 0, 0, size, size);
                }
                else
                {
                    DrawFallbackBrandVector(gp, size);
                }
                GdiPlusFlat.GdipFlush(gp, GdiPlusFlat.FlushIntentionSync);
            }

            if (paused)
                ApplyPausedDim((byte*)bits, size * size * 4);

            hMask = Win32Interop.CreateBitmap(size, size, 1, 1, IntPtr.Zero);
            var info = new Win32Interop.ICONINFO
            {
                fIcon = true,
                xHotspot = 0,
                yHotspot = 0,
                hbmMask = hMask,
                hbmColor = hColor
            };
            return Win32Interop.CreateIconIndirect(ref info);
        }
        finally
        {
            if (gp != IntPtr.Zero) GdiPlusFlat.GdipDeleteGraphics(gp);
            if (gpBmp != IntPtr.Zero) GdiPlusFlat.GdipDisposeImage(gpBmp);
            if (hColor != IntPtr.Zero) Win32Interop.DeleteObject(hColor);
            if (hMask != IntPtr.Zero) Win32Interop.DeleteObject(hMask);
            if (screenDc != IntPtr.Zero) Win32Interop.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static void ApplyPausedDim(byte[] premulBgra)
    {
        fixed (byte* p = premulBgra)
            ApplyPausedDim(p, premulBgra.Length);
    }

    private static void ApplyPausedDim(byte* premulBgra, int byteLen)
    {
        for (int i = 0; i + 3 < byteLen; i += 4)
        {
            byte a = premulBgra[i + 3];
            if (a == 0) continue;

            float b = premulBgra[i];
            float g = premulBgra[i + 1];
            float r = premulBgra[i + 2];
            float lum = 0.299f * r + 0.587f * g + 0.114f * b;

            byte na = (byte)Math.Clamp((int)MathF.Round(a * 0.52f), 0, 255);
            premulBgra[i] = (byte)Math.Clamp((int)MathF.Round((b * 0.42f + lum * 0.58f) * 0.52f), 0, na);
            premulBgra[i + 1] = (byte)Math.Clamp((int)MathF.Round((g * 0.42f + lum * 0.58f) * 0.52f), 0, na);
            premulBgra[i + 2] = (byte)Math.Clamp((int)MathF.Round((r * 0.42f + lum * 0.58f) * 0.52f), 0, na);
            premulBgra[i + 3] = na;
        }
    }

    private static void DrawFallbackBrandVector(IntPtr gp, float s)
    {
        float k = s / 32f;
        IntPtr gold = IntPtr.Zero, ink = IntPtr.Zero, white = IntPtr.Zero, pen = IntPtr.Zero, path = IntPtr.Zero;
        try
        {
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 245, 176, 37), out gold);
            GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 255, 255, 255), out white);
            GdiPlusFlat.GdipCreatePen1(GdiPlusFlat.Argb(255, 32, 36, 48), MathF.Max(1.2f, 1.5f * k), GdiPlusFlat.UnitPixel, out pen);
            GdiPlusFlat.GdipSetPenLineJoin(pen, GdiPlusFlat.LineJoinRound);

            if (GdiPlusFlat.GdipCreatePath(GdiPlusFlat.FillModeAlternate, out path) == 0)
            {
                float m = 1f * k, w = 30f * k, d = 12f * k;
                GdiPlusFlat.GdipAddPathArc(path, m, m, d, d, 180, 90);
                GdiPlusFlat.GdipAddPathArc(path, m + w - d, m, d, d, 270, 90);
                GdiPlusFlat.GdipAddPathArc(path, m + w - d, m + w - d, d, d, 0, 90);
                GdiPlusFlat.GdipAddPathArc(path, m, m + w - d, d, d, 90, 90);
                GdiPlusFlat.GdipClosePathFigure(path);
                GdiPlusFlat.GdipFillPath(gp, gold, path);
            }

            GdiPlusFlat.GdipFillEllipse(gp, white, 12.5f * k, 5.0f * k, 5.2f * k, 9.5f * k);
            GdiPlusFlat.GdipDrawEllipse(gp, pen, 12.5f * k, 5.0f * k, 5.2f * k, 9.5f * k);
            GdiPlusFlat.GdipFillEllipse(gp, white, 17.6f * k, 7.2f * k, 6.4f * k, 8.2f * k);
            GdiPlusFlat.GdipDrawEllipse(gp, pen, 17.6f * k, 7.2f * k, 6.4f * k, 8.2f * k);

            GdiPlusFlat.PointF* pts = stackalloc GdiPlusFlat.PointF[7];
            pts[0] = new(6.4f * k, 6.8f * k);
            pts[1] = new(23.8f * k, 15.2f * k);
            pts[2] = new(17.6f * k, 17.2f * k);
            pts[3] = new(20.6f * k, 23.8f * k);
            pts[4] = new(17.0f * k, 25.4f * k);
            pts[5] = new(13.9f * k, 19.0f * k);
            pts[6] = new(9.2f * k, 23.6f * k);
            GdiPlusFlat.GdipFillPolygon(gp, white, pts, 7, GdiPlusFlat.FillModeAlternate);
            GdiPlusFlat.GdipDrawPolygon(gp, pen, pts, 7);
        }
        finally
        {
            if (path != IntPtr.Zero) GdiPlusFlat.GdipDeletePath(path);
            if (pen != IntPtr.Zero) GdiPlusFlat.GdipDeletePen(pen);
            if (white != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(white);
            if (ink != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(ink);
            if (gold != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(gold);
        }
    }

    private static (int Width, int Height, byte[] PremulBgra) DecodeEmbeddedRgbaPng(Stream s)
    {
        Span<byte> sig = stackalloc byte[8];
        if (!ReadExact(s, sig) || !sig.SequenceEqual(PngSignature))
            throw new InvalidDataException("Invalid PNG signature.");

        int w = 0, h = 0;
        byte bitDepth = 0, colorType = 0;
        using var idat = new MemoryStream();
        Span<byte> chunkHdr = stackalloc byte[8];
        Span<byte> crc = stackalloc byte[4];

        while (ReadExact(s, chunkHdr))
        {
            int len = BinaryPrimitives.ReadInt32BigEndian(chunkHdr[..4]);
            uint type = BinaryPrimitives.ReadUInt32BigEndian(chunkHdr[4..8]);
            byte[] payload = len > 0 ? new byte[len] : [];
            if (len > 0 && !ReadExact(s, payload))
                throw new EndOfStreamException("Truncated PNG chunk.");
            if (!ReadExact(s, crc))
                throw new EndOfStreamException("Truncated PNG CRC.");

            if (type == 0x49484452u && len >= 13) // IHDR
            {
                w = BinaryPrimitives.ReadInt32BigEndian(payload.AsSpan(0, 4));
                h = BinaryPrimitives.ReadInt32BigEndian(payload.AsSpan(4, 4));
                bitDepth = payload[8];
                colorType = payload[9];
            }
            else if (type == 0x49444154u) // IDAT
            {
                idat.Write(payload, 0, payload.Length);
            }
            else if (type == 0x49454E44u) // IEND
            {
                break;
            }
        }

        if (w <= 0 || h <= 0 || bitDepth != 8 || colorType != 6)
            throw new InvalidDataException($"Unsupported embedded PNG format ({w}x{h}, depth={bitDepth}, color={colorType}).");

        idat.Position = 0;
        using var zlib = new ZLibStream(idat, CompressionMode.Decompress);
        int stride = w * 4;
        byte[] prev = new byte[stride];
        byte[] curr = new byte[stride];
        byte[] outBgra = new byte[w * h * 4];
        Span<byte> filterByte = stackalloc byte[1];

        for (int y = 0; y < h; y++)
        {
            if (!ReadExact(zlib, filterByte) || !ReadExact(zlib, curr))
                throw new EndOfStreamException("Truncated PNG scanline.");
            Unfilter(filterByte[0], curr, prev, 4);

            int dstRow = y * stride;
            for (int x = 0; x < w; x++)
            {
                int o = x * 4;
                byte r = curr[o], g = curr[o + 1], b = curr[o + 2], a = curr[o + 3];
                if (a == 255)
                {
                    outBgra[dstRow + o] = b;
                    outBgra[dstRow + o + 1] = g;
                    outBgra[dstRow + o + 2] = r;
                    outBgra[dstRow + o + 3] = 255;
                }
                else if (a > 0)
                {
                    outBgra[dstRow + o] = (byte)((b * a + 127) / 255);
                    outBgra[dstRow + o + 1] = (byte)((g * a + 127) / 255);
                    outBgra[dstRow + o + 2] = (byte)((r * a + 127) / 255);
                    outBgra[dstRow + o + 3] = a;
                }
            }
            (prev, curr) = (curr, prev);
        }

        return (w, h, outBgra);
    }

    private static void Unfilter(byte filterType, byte[] curr, byte[] prev, int bpp)
    {
        switch (filterType)
        {
            case 0: break;
            case 1:
                for (int i = bpp; i < curr.Length; i++) curr[i] = (byte)(curr[i] + curr[i - bpp]);
                break;
            case 2:
                for (int i = 0; i < curr.Length; i++) curr[i] = (byte)(curr[i] + prev[i]);
                break;
            case 3:
                for (int i = 0; i < bpp; i++) curr[i] = (byte)(curr[i] + (prev[i] >> 1));
                for (int i = bpp; i < curr.Length; i++) curr[i] = (byte)(curr[i] + ((curr[i - bpp] + prev[i]) >> 1));
                break;
            case 4:
                for (int i = 0; i < bpp; i++) curr[i] = (byte)(curr[i] + prev[i]);
                for (int i = bpp; i < curr.Length; i++)
                {
                    int a = curr[i - bpp], b = prev[i], c = prev[i - bpp];
                    int p = a + b - c;
                    int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                    curr[i] = (byte)(curr[i] + ((pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c)));
                }
                break;
            default:
                throw new InvalidDataException($"Unsupported PNG filter {filterType}");
        }
    }

    private static bool ReadExact(Stream s, Span<byte> buf)
    {
        int read = 0;
        while (read < buf.Length)
        {
            int n = s.Read(buf[read..]);
            if (n <= 0) return false;
            read += n;
        }
        return true;
    }
}
