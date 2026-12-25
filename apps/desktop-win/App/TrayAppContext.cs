using System.Diagnostics;
using System.Runtime.InteropServices;
using MyCursorPet.Core;
using MyCursorPet.Native;
using MyCursorPet.Rendering;
using MyCursorPet.Skin;

namespace MyCursorPet.App;

/// <summary>
/// Pure Win32 System Tray application host (`Shell_NotifyIconW` + `CreatePopupMenu` + `TrackPopupMenuEx` + `GetOpenFileNameW`).
/// Zero WinForms runtime overhead (~10 MB lighter WorkingSet64 than WinForms NotifyIcon),
/// full bilingual Vietnamese/English Unicode menu, Explorer restart recovery,
/// Emergency Hotkey `Ctrl+Alt+Shift+P`, and 3-layer CursorManager protection.
/// </summary>
public sealed class TrayAppContext : IDisposable
{
    private const uint TrayIconId = 1001;

    // Menu Command IDs
    private const uint CmdTogglePet = 100;
    private const uint CmdModeCompanion = 101;
    private const uint CmdModeReplace = 102;
    private const uint CmdSize48 = 110;
    private const uint CmdSize64 = 111;
    private const uint CmdSize96 = 112;
    private const uint CmdSoundToggle = 120;
    private const uint CmdVol25 = 121;
    private const uint CmdVol50 = 122;
    private const uint CmdVol75 = 123;
    private const uint CmdVol100 = 124;
    private const uint CmdTestVoice = 125;
    private const uint CmdLangVi = 130;
    private const uint CmdLangEn = 131;
    private const uint CmdImportPetPack = 140;
    private const uint CmdOpenStudio = 141;
    private const uint CmdReloadSkins = 142;
    private const uint CmdExit = 199;
    private const uint CmdSkinBase = 1000;

    private readonly AppSettings _settings;
    private readonly SkinLoader _skinLoader = new();
    private readonly SoundEngine _soundEngine = new();
    private readonly CursorManager _cursorManager;
    private readonly RawInputMouseTracker _inputTracker;
    private readonly OverlayWindow _overlay;

    private List<SkinDescriptor> _availableSkins = new();
    private string _activeSkinDisplayName = "Snowball";
    private LocalStudioServer? _studioServer;
    private IntPtr _trayHIcon;
    private bool _trayAdded;
    private bool _exiting;

    public TrayAppContext(CursorManager cursorManager, bool recoveredStaleCursor)
    {
        _cursorManager = cursorManager;
        _settings = AppSettings.Load();
        _soundEngine.Enabled = _settings.SoundEnabled;
        _soundEngine.MasterVolume = _settings.Volume;

        _availableSkins = _skinLoader.DiscoverSkins();
        var initialSkin = LoadRequestedOrFallbackSkin(_settings.SkinId);
        _settings.SkinId = initialSkin.Manifest.Id;
        _activeSkinDisplayName = initialSkin.Manifest.Name.Resolve(_settings.Language, initialSkin.Manifest.Id);
        _soundEngine.LoadFromSkin(initialSkin);

        _inputTracker = new RawInputMouseTracker();
        _inputTracker.EmergencyHotkeyPressed += OnEmergencyHotkey;
        _inputTracker.SessionEnding += () => _cursorManager.RestoreSystemCursors(force: true);
        _inputTracker.TrayRightClick += ShowContextMenu;
        _inputTracker.TrayDoubleClick += TriggerVoiceDemo;
        _inputTracker.TaskbarRecreated += ReAddTrayIcon;

        _overlay = new OverlayWindow(initialSkin, _inputTracker, _soundEngine, _settings);

        _trayHIcon = CreateTrayHIcon(initialSkin);
        AddOrUpdateTrayIcon(add: true);

        _overlay.SetPaused(!_settings.Enabled);
        _overlay.Start();

        if (_settings.Enabled && _settings.CursorMode == "replace")
        {
            if (!_cursorManager.EnableReplaceMode())
            {
                _settings.CursorMode = "companion";
                _overlay.ApplySettings(_settings);
            }
        }

        if (recoveredStaleCursor)
        {
            ShowBalloon(Localization.Get(_settings.Language, "notify_cursor_recovered"), Win32Interop.NIIF_INFO);
        }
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
        string lang = _settings.Language;
        IntPtr rootMenu = Win32Interop.CreatePopupMenu();
        IntPtr skinMenu = Win32Interop.CreatePopupMenu();
        IntPtr modeMenu = Win32Interop.CreatePopupMenu();
        IntPtr sizeMenu = Win32Interop.CreatePopupMenu();
        IntPtr soundMenu = Win32Interop.CreatePopupMenu();
        IntPtr langMenu = Win32Interop.CreatePopupMenu();

        if (rootMenu == IntPtr.Zero) return;

        try
        {
            // Header
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING | Win32Interop.MF_GRAYED | Win32Interop.MF_DISABLED,
                UIntPtr.Zero, $"{Localization.Get(lang, "app_title")} · {_activeSkinDisplayName}");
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
                    Win32Interop.AppendMenuW(skinMenu, flags, (UIntPtr)(CmdSkinBase + (uint)i), desc.Name.Resolve(lang, desc.Id));
                }
            }
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)skinMenu, Localization.Get(lang, "menu_skin"));

            // 2. Enable / Disable toggle
            Win32Interop.AppendMenuW(rootMenu,
                Win32Interop.MF_STRING | (_settings.Enabled ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)CmdTogglePet,
                Localization.Get(lang, "menu_toggle_pet"));

            // 3. Cursor Mode submenu
            Win32Interop.AppendMenuW(modeMenu,
                Win32Interop.MF_STRING | (_settings.CursorMode == "companion" ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)CmdModeCompanion,
                Localization.Get(lang, "menu_mode_companion"));
            Win32Interop.AppendMenuW(modeMenu,
                Win32Interop.MF_STRING | (_settings.CursorMode == "replace" ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)CmdModeReplace,
                Localization.Get(lang, "menu_mode_replace"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)modeMenu, Localization.Get(lang, "menu_mode"));

            // 4. Size submenu
            Win32Interop.AppendMenuW(sizeMenu, Win32Interop.MF_STRING | (_settings.DisplaySizePx == 48 ? Win32Interop.MF_CHECKED : 0u), (UIntPtr)CmdSize48, "48px");
            Win32Interop.AppendMenuW(sizeMenu, Win32Interop.MF_STRING | (_settings.DisplaySizePx == 64 ? Win32Interop.MF_CHECKED : 0u), (UIntPtr)CmdSize64, "64px");
            Win32Interop.AppendMenuW(sizeMenu, Win32Interop.MF_STRING | (_settings.DisplaySizePx == 96 ? Win32Interop.MF_CHECKED : 0u), (UIntPtr)CmdSize96, "96px");
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)sizeMenu, Localization.Get(lang, "menu_size"));

            // 5. Sound submenu
            Win32Interop.AppendMenuW(soundMenu,
                Win32Interop.MF_STRING | (_settings.SoundEnabled ? Win32Interop.MF_CHECKED : 0u),
                (UIntPtr)CmdSoundToggle,
                Localization.Get(lang, "menu_sound_on"));
            Win32Interop.AppendMenuW(soundMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);
            AddVolumeItem(soundMenu, CmdVol25, 25, lang);
            AddVolumeItem(soundMenu, CmdVol50, 50, lang);
            AddVolumeItem(soundMenu, CmdVol75, 75, lang);
            AddVolumeItem(soundMenu, CmdVol100, 100, lang);
            Win32Interop.AppendMenuW(soundMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);
            Win32Interop.AppendMenuW(soundMenu, Win32Interop.MF_STRING, (UIntPtr)CmdTestVoice, Localization.Get(lang, "menu_test_voice"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)soundMenu, Localization.Get(lang, "menu_sound"));

            // 6. Language submenu
            Win32Interop.AppendMenuW(langMenu, Win32Interop.MF_STRING | (_settings.Language == "vi" ? Win32Interop.MF_CHECKED : 0u), (UIntPtr)CmdLangVi, Localization.Get(lang, "menu_lang_vi"));
            Win32Interop.AppendMenuW(langMenu, Win32Interop.MF_STRING | (_settings.Language == "en" ? Win32Interop.MF_CHECKED : 0u), (UIntPtr)CmdLangEn, Localization.Get(lang, "menu_lang_en"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_POPUP, (UIntPtr)(ulong)langMenu, Localization.Get(lang, "menu_language"));

            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);

            // 7-9. Pack / Studio / Reload
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING, (UIntPtr)CmdImportPetPack, Localization.Get(lang, "menu_import_petpack"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING, (UIntPtr)CmdOpenStudio, Localization.Get(lang, "menu_open_studio"));
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING, (UIntPtr)CmdReloadSkins, Localization.Get(lang, "menu_reload_skins"));

            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_SEPARATOR, UIntPtr.Zero, null);
            Win32Interop.AppendMenuW(rootMenu, Win32Interop.MF_STRING, (UIntPtr)CmdExit, Localization.Get(lang, "menu_exit"));

            Win32Interop.GetCursorPos(out var pt);
            Win32Interop.SetForegroundWindow(_inputTracker.Handle);
            uint cmd = Win32Interop.TrackPopupMenuEx(
                rootMenu,
                Win32Interop.TPM_LEFTALIGN | Win32Interop.TPM_RIGHTBUTTON | Win32Interop.TPM_RETURNCMD | Win32Interop.TPM_NONOTIFY,
                pt.X, pt.Y,
                _inputTracker.Handle,
                IntPtr.Zero);
            Win32Interop.PostMessageW(_inputTracker.Handle, Win32Interop.WM_NULL, IntPtr.Zero, IntPtr.Zero);

            if (cmd != 0)
                HandleMenuCommand(cmd);
        }
        finally
        {
            // Destroying rootMenu recursively destroys attached popup submenus
            Win32Interop.DestroyMenu(rootMenu);
        }
    }

    private void AddVolumeItem(IntPtr soundMenu, uint cmdId, int pct, string lang)
    {
        double vol = pct / 100.0;
        uint flags = Win32Interop.MF_STRING | (Math.Abs(_settings.Volume - vol) < 0.06 ? Win32Interop.MF_CHECKED : 0u);
        Win32Interop.AppendMenuW(soundMenu, flags, (UIntPtr)cmdId, $"{Localization.Get(lang, "menu_volume")}: {pct}%");
    }

    private void HandleMenuCommand(uint cmd)
    {
        if (cmd >= CmdSkinBase && cmd < CmdSkinBase + (uint)_availableSkins.Count)
        {
            SelectSkin(_availableSkins[(int)(cmd - CmdSkinBase)].Id);
            return;
        }

        switch (cmd)
        {
            case CmdTogglePet:
                SetPetEnabled(!_settings.Enabled, fromEmergencyHotkey: false);
                break;
            case CmdModeCompanion:
                SetCursorMode("companion");
                break;
            case CmdModeReplace:
                SetCursorMode("replace");
                break;
            case CmdSize48:
                SetDisplaySize(48);
                break;
            case CmdSize64:
                SetDisplaySize(64);
                break;
            case CmdSize96:
                SetDisplaySize(96);
                break;
            case CmdSoundToggle:
                _settings.SoundEnabled = !_settings.SoundEnabled;
                _soundEngine.Enabled = _settings.SoundEnabled;
                _settings.Save();
                break;
            case CmdVol25: SetVolume(0.25); break;
            case CmdVol50: SetVolume(0.50); break;
            case CmdVol75: SetVolume(0.75); break;
            case CmdVol100: SetVolume(1.00); break;
            case CmdTestVoice:
                TriggerVoiceDemo();
                break;
            case CmdLangVi:
                SetLanguage("vi");
                break;
            case CmdLangEn:
                SetLanguage("en");
                break;
            case CmdImportPetPack:
                ImportPetPackDialog();
                break;
            case CmdOpenStudio:
                OpenStudio();
                break;
            case CmdReloadSkins:
                ReloadSkins();
                break;
            case CmdExit:
                ExitCleanly();
                break;
        }
    }

    private void OnEmergencyHotkey()
    {
        if (_exiting) return;

        if (_cursorManager.IsReplaceModeActive)
            _cursorManager.RestoreSystemCursors(force: true);

        SetPetEnabled(!_settings.Enabled, fromEmergencyHotkey: true);
    }

    private void SetPetEnabled(bool enabled, bool fromEmergencyHotkey)
    {
        _settings.Enabled = enabled;
        _overlay.SetPaused(!enabled);

        if (!enabled)
        {
            _cursorManager.RestoreSystemCursors(force: false);
            if (fromEmergencyHotkey)
                ShowBalloon(Localization.Get(_settings.Language, "notify_emergency_paused"), Win32Interop.NIIF_INFO);
        }
        else
        {
            if (_settings.CursorMode == "replace")
                _cursorManager.EnableReplaceMode();
            if (fromEmergencyHotkey)
                ShowBalloon(Localization.Get(_settings.Language, "notify_resumed"), Win32Interop.NIIF_INFO);
        }

        _settings.Save();
        AddOrUpdateTrayIcon(add: false);
    }

    private void SetCursorMode(string mode)
    {
        _settings.CursorMode = mode == "replace" ? "replace" : "companion";
        _overlay.ApplySettings(_settings);

        if (_settings.CursorMode == "replace" && _settings.Enabled)
        {
            if (!_cursorManager.EnableReplaceMode())
            {
                _settings.CursorMode = "companion";
                _overlay.ApplySettings(_settings);
            }
        }
        else
        {
            _cursorManager.RestoreSystemCursors(force: false);
        }

        _settings.Save();
    }

    private void SetDisplaySize(int sizePx)
    {
        _settings.DisplaySizePx = sizePx;
        _overlay.ApplySettings(_settings);
        _settings.Save();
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
    }

    private void SelectSkin(string skinId)
    {
        SkinDescriptor? desc = null;
        foreach (var s in _availableSkins)
        {
            if (string.Equals(s.Id, skinId, StringComparison.OrdinalIgnoreCase)) { desc = s; break; }
        }
        if (desc is null) return;

        try
        {
            var loaded = _skinLoader.LoadSkin(desc);
            _settings.SkinId = loaded.Manifest.Id;
            _activeSkinDisplayName = loaded.Manifest.Name.Resolve(_settings.Language, loaded.Manifest.Id);
            _soundEngine.LoadFromSkin(loaded);
            _overlay.SwapSkin(loaded);
            UpdateTrayIconBitmap(loaded);
            _settings.Save();
        }
        catch (Exception ex)
        {
            ShowBalloon(Localization.Format(_settings.Language, "notify_import_failed", ex.Message), Win32Interop.NIIF_WARNING);
        }
    }

    private void ReloadSkins()
    {
        _availableSkins = _skinLoader.DiscoverSkins();
        var loaded = LoadRequestedOrFallbackSkin(_settings.SkinId);
        _settings.SkinId = loaded.Manifest.Id;
        _activeSkinDisplayName = loaded.Manifest.Name.Resolve(_settings.Language, loaded.Manifest.Id);
        _soundEngine.LoadFromSkin(loaded);
        _overlay.SwapSkin(loaded);
        UpdateTrayIconBitmap(loaded);
        ShowBalloon(Localization.Format(_settings.Language, "notify_reloaded", _availableSkins.Count), Win32Interop.NIIF_INFO);
    }

    private void ImportPetPackDialog()
    {
        string title = Localization.Get(_settings.Language, "dialog_import_title");
        string filter = Localization.Get(_settings.Language, "dialog_import_filter").Replace('|', '\0') + "\0\0";

        string? selectedFile = Win32Interop.ShowOpenFileDialog(_inputTracker.Handle, title, filter);
        if (string.IsNullOrWhiteSpace(selectedFile))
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
        double vol = _settings.SoundEnabled ? _settings.Volume : 0.0;
        _overlay.EnqueueStateEvent(StateMachineEvent.VoiceTrigger(16, vol));
    }

    private string BuildTooltipText()
    {
        string key = _settings.Enabled ? "tray_tooltip_active" : "tray_tooltip_paused";
        string text = Localization.Format(_settings.Language, key, _activeSkinDisplayName);
        return text.Length <= 120 ? text : text[..120];
    }

    private void ReAddTrayIcon()
    {
        _trayAdded = false;
        AddOrUpdateTrayIcon(add: true);
    }

    private void AddOrUpdateTrayIcon(bool add)
    {
        if (_inputTracker.Handle == IntPtr.Zero) return;

        var nid = new Win32Interop.NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.NOTIFYICONDATAW>(),
            hWnd = _inputTracker.Handle,
            uID = TrayIconId,
            uFlags = Win32Interop.NIF_MESSAGE | Win32Interop.NIF_ICON | Win32Interop.NIF_TIP,
            uCallbackMessage = Win32Interop.WM_TRAYICON,
            hIcon = _trayHIcon,
            szTip = BuildTooltipText(),
            szInfo = "",
            szInfoTitle = ""
        };

        uint msg = (add || !_trayAdded) ? Win32Interop.NIM_ADD : Win32Interop.NIM_MODIFY;
        if (Win32Interop.Shell_NotifyIconW(msg, ref nid))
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

    private void UpdateTrayIconBitmap(LoadedSkin skin)
    {
        IntPtr next = CreateTrayHIcon(skin);
        IntPtr prev = _trayHIcon;
        _trayHIcon = next;
        AddOrUpdateTrayIcon(add: false);
        if (prev != IntPtr.Zero)
            Win32Interop.DestroyIcon(prev);
    }

    private static IntPtr CreateTrayHIcon(LoadedSkin skin)
    {
        const int size = 32;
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

                PArgbImage? avatar = null;
                if (!string.IsNullOrWhiteSpace(skin.Manifest.Avatar) &&
                    SkinLoader.TryResolveSafePath(skin.DirectoryPath, skin.Manifest.Avatar, out string avatarPath) &&
                    File.Exists(avatarPath))
                {
                    try { (avatar, _) = StreamingPngLoader.LoadPremultiplied(avatarPath, 64L * 64L); }
                    catch { }
                }

                if (avatar is not null)
                {
                    using (avatar)
                        GdiPlusFlat.GdipDrawImageRect(gp, avatar.NativeBitmap, 1, 1, 30, 30);
                }
                else if (skin.Phase0Bitmaps.TryGetValue("master_idle", out var idleBmp))
                {
                    GdiPlusFlat.GdipDrawImageRect(gp, idleBmp.NativeBitmap, 0, 0, 32, 32);
                }
                else
                {
                    GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 42, 48, 60), out IntPtr bg);
                    GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 255, 255, 255), out IntPtr white);
                    GdiPlusFlat.GdipCreateSolidFill(GdiPlusFlat.Argb(255, 249, 168, 212), out IntPtr pink);
                    try
                    {
                        GdiPlusFlat.GdipFillEllipse(gp, bg, 1, 1, 30, 30);
                        GdiPlusFlat.GdipFillEllipse(gp, white, 8, 4, 6, 13);
                        GdiPlusFlat.GdipFillEllipse(gp, white, 18, 4, 6, 13);
                        GdiPlusFlat.GdipFillEllipse(gp, pink, 10, 6, 2.5f, 8);
                        GdiPlusFlat.GdipFillEllipse(gp, pink, 20, 6, 2.5f, 8);
                        GdiPlusFlat.GdipFillEllipse(gp, white, 6, 12, 20, 16);
                        GdiPlusFlat.GdipFillEllipse(gp, bg, 11, 17, 3.2f, 3.8f);
                        GdiPlusFlat.GdipFillEllipse(gp, bg, 18, 17, 3.2f, 3.8f);
                        GdiPlusFlat.GdipFillEllipse(gp, pink, 14.5f, 21, 3, 2.2f);
                    }
                    finally
                    {
                        if (bg != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(bg);
                        if (white != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(white);
                        if (pink != IntPtr.Zero) GdiPlusFlat.GdipDeleteBrush(pink);
                    }
                }
                GdiPlusFlat.GdipFlush(gp, GdiPlusFlat.FlushIntentionSync);
            }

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

    public void ExitCleanly()
    {
        if (_exiting) return;
        _exiting = true;

        _cursorManager.RestoreSystemCursors(force: false);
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

        if (_trayHIcon != IntPtr.Zero)
        {
            Win32Interop.DestroyIcon(_trayHIcon);
            _trayHIcon = IntPtr.Zero;
        }

        _inputTracker.Dispose();
        _soundEngine.Dispose();
        Win32Interop.PostQuitMessage(0);
    }

    public void Dispose()
    {
        if (!_exiting)
            ExitCleanly();
    }
}
