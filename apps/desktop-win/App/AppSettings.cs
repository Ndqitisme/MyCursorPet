using MyCursorPet.Skin;

namespace MyCursorPet.App;

public sealed class AppSettings
{
    public string SkinId { get; set; } = "snowball";
    public bool Enabled { get; set; } = true;
    public string CursorMode { get; set; } = "companion"; // "companion" | "replace" | "cursor_only"
    public bool IsCursorOnlyMode => string.Equals(CursorMode, "cursor_only", StringComparison.OrdinalIgnoreCase);
    public int DisplaySizePx { get; set; } = 64;          // 48 | 64 | 96 | 128
    public bool SoundEnabled { get; set; } = true;
    public double Volume { get; set; } = 0.8;             // 0.0 .. 1.0
    public string Language { get; set; } = "vi";          // "vi" | "en"
    public string Pointer { get; set; } = "default";      // CursorManager.Pointers
    public string CustomPointerPath { get; set; } = "";   // User-imported .cur/.ico/.png
    public bool LaserTrail { get; set; } = true;          // Crimson laser trail overlay when Pointer == "laser"
    public bool ToyReaction { get; set; } = true;         // Hunter alertness / pounce boost for toy pointers
    public double Opacity { get; set; } = 1.0;            // 0.3 .. 1.0
    public bool HideFromCapture { get; set; }
    public bool HideOnFullscreen { get; set; } = true;
    public bool FadeWhileTyping { get; set; } = true;
    public bool ReactToSystem { get; set; } = true;       // hourglass -> loading, volume keys -> voice
    public bool AllowSleep { get; set; } = true;          // Nap when away

    public bool ReducedMotion { get; set; } = Native.DesktopSense.SystemReducedMotion();

    public static string SettingsFilePath
    {
        get
        {
            string appData = Environment.GetEnvironmentVariable("APPDATA")
                ?? Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? AppContext.BaseDirectory, "AppData", "Roaming");
            string dir = Path.Combine(appData, "MyCursorPet");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.json");
        }
    }

    public static AppSettings Load()
    {
        try
        {
            string path = SettingsFilePath;
            if (!File.Exists(path))
                return new AppSettings();

            return SkinJsonParser.ParseSettings(File.ReadAllText(path));
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            Normalize();
            string path = SettingsFilePath;
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, SkinJsonParser.WriteSettings(this));
            File.Move(tmp, path, overwrite: true);
        }
        catch { }
    }

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(SkinId))
            SkinId = "snowball";
        if (CursorMode is not ("companion" or "replace" or "cursor_only"))
            CursorMode = "companion";
        if (DisplaySizePx is not (48 or 64 or 96 or 128))
            DisplaySizePx = 64;
        Volume = Math.Clamp(Volume, 0.0, 1.0);
        Opacity = Math.Clamp(Opacity, 0.3, 1.0);
        if (Array.IndexOf(Native.CursorManager.Pointers, Pointer) < 0)
            Pointer = "default";
        CustomPointerPath ??= "";
        Language = string.Equals(Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi";
    }
}
