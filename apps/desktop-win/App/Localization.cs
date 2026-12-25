namespace MyCursorPet.App;

/// <summary>
/// Complete Vietnamese (default) and English UI text table for the Windows system tray.
/// </summary>
public static class Localization
{
    public static string Get(string lang, string key)
    {
        bool en = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase);
        return key switch
        {
            "app_title" => "MyCursorPet",
            "tray_tooltip_active" => en ? "MyCursorPet — Active ({0})" : "MyCursorPet — Đang chạy ({0})",
            "tray_tooltip_paused" => en ? "MyCursorPet — Paused ({0})" : "MyCursorPet — Đang tạm dừng ({0})",

            "menu_skin" => en ? "Skin" : "Chọn Skin",
            "menu_no_skins" => en ? "(Built-in fallback)" : "(Dùng mẫu dự phòng)",
            "menu_toggle_pet" => en ? "Enable Pet (Ctrl+Alt+Shift+P)" : "Bật thú cưng (Ctrl+Alt+Shift+P)",

            "menu_mode" => en ? "Cursor Mode" : "Chế độ con trỏ",
            "menu_mode_companion" => en ? "Companion (Keep OS Cursor)" : "Đồng hành (Giữ con trỏ gốc)",
            "menu_mode_replace" => en ? "Replace Cursor" : "Thay con trỏ",

            "menu_size" => en ? "Size" : "Kích thước",
            "menu_opacity" => en ? "Opacity" : "Độ đậm",
            "menu_pointer" => en ? "Pointer Picture (Companion Mode)" : "Hình con trỏ (chế độ đồng hành)",
            "pointer_default" => en ? "Windows Pointer" : "Con trỏ Windows",
            "pointer_laser" => en ? "Laser Dot" : "Chấm laser",
            "pointer_fish" => en ? "Fish" : "Con cá",
            "pointer_yarn" => en ? "Yarn Ball" : "Cuộn len",
            "pointer_feather" => en ? "Feather" : "Lông vũ",
            "pointer_mouse" => en ? "Toy Mouse" : "Chuột đồ chơi",
            "menu_act" => en ? "Play Movement" : "Diễn động tác",
            "menu_act_none" => en ? "(Not available in this skin)" : "(Skin này không có động tác phụ)",
            "act_pet" => en ? "Being Petted" : "Được vuốt ve",
            "act_wash" => en ? "Wash Face" : "Rửa mặt",
            "act_knead" => en ? "Knead" : "Nhồi chân",
            "act_ear_scratch" => en ? "Scratch Ear" : "Gãi tai",
            "act_peek_bug" => en ? "Watch a Bug" : "Ngó con bọ",
            "act_pounce" => en ? "Pounce" : "Nhảy vồ",
            "act_startle" => en ? "Startle" : "Giật mình",
            "menu_behavior" => en ? "Behavior" : "Hành vi",
            "menu_hide_fullscreen" => en ? "Hide on Full-Screen Apps" : "Ẩn khi ứng dụng chạy toàn màn hình",
            "menu_fade_typing" => en ? "Fade While Typing" : "Làm mờ khi gõ phím",
            "menu_react_system" => en ? "React to Hourglass and Volume Keys" : "Phản ứng với con trỏ chờ và phím âm lượng",
            "menu_hide_capture" => en ? "Hide from Screenshots and Screen Sharing" : "Ẩn khỏi ảnh chụp và chia sẻ màn hình",
            "menu_reduced_motion" => en ? "Reduce Motion" : "Giảm chuyển động",
            "menu_autostart" => en ? "Start with Windows" : "Khởi động cùng Windows",
            "menu_sound" => en ? "Sound" : "Âm thanh",
            "menu_sound_on" => en ? "Sound Enabled" : "Bật âm thanh",
            "menu_volume" => en ? "Volume" : "Âm lượng",
            "menu_test_voice" => en ? "Test Voice" : "Thử tiếng kêu",

            "menu_language" => en ? "Language" : "Ngôn ngữ",
            "menu_lang_vi" => "Tiếng Việt",
            "menu_lang_en" => "English",

            "menu_import_petpack" => en ? "Import .petpack..." : "Nạp gói .petpack...",
            "menu_open_studio" => en ? "Open Studio..." : "Mở Studio...",
            "menu_reload_skins" => en ? "Reload Skins" : "Tải lại Skin",
            "menu_exit" => en ? "Exit" : "Thoát",

            "dialog_import_title" => en ? "Select MyCursorPet Skin Pack (.petpack)" : "Chọn gói giao diện MyCursorPet (.petpack)",
            "dialog_import_filter" => en ? "PetPack Archive (*.petpack;*.zip)|*.petpack;*.zip" : "Gói PetPack (*.petpack;*.zip)|*.petpack;*.zip",

            "notify_imported" => en ? "Imported and activated skin: {0}" : "Đã nạp và kích hoạt skin: {0}",
            "notify_import_failed" => en ? "Cannot import .petpack: {0}" : "Không thể nạp gói .petpack: {0}",
            "notify_autostart_failed" => en ? "Cannot change the startup setting: {0}" : "Không thể đổi thiết lập khởi động: {0}",
            "notify_pointer_failed" => en ? "Cannot apply this pointer picture." : "Không thể áp dụng hình con trỏ này.",
            "notify_reloaded" => en ? "Reloaded {0} skin(s)." : "Đã tải lại {0} gói skin.",
            "notify_emergency_paused" => en ? "Pet paused and OS cursor restored (Ctrl+Alt+Shift+P)." : "Đã tạm dừng thú cưng và khôi phục con trỏ gốc (Ctrl+Alt+Shift+P).",
            "notify_resumed" => en ? "Pet resumed." : "Đã bật lại thú cưng.",
            "notify_studio_fallback" => en ? "Opened local skins folder (Studio dev server not built)." : "Đã mở thư mục skin (Studio chưa được build sẵn).",
            "notify_cursor_recovered" => en ? "Recovered system cursor from previous interrupted session." : "Đã tự khôi phục con trỏ hệ thống từ phiên tắt đột ngột trước đó.",
            _ => key
        };
    }

    public static string Format(string lang, string key, params object[] args) =>
        string.Format(Get(lang, key), args);
}
