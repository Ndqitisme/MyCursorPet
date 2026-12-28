using System;
using System.Globalization;
using System.Text;

// Global hotkeys, indexed by their WM_HOTKEY id. Read and written on the UI thread only.
static class Hotkeys
{
    public const int Studio = 1, Pause = 2, Snip = 3, Pin = 4, Ocr = 5, Color = 6, Ruler = 7, Clipboard = 8,
        LiveDraw = 9, Spotlight = 10, Magnifier = 11, Note = 12, Zoom = 13, Last = 13;
    const int Alt = 1, CtrlAlt = 3;

    // Avoids Alt+Shift (Windows switches the input language), Alt+Z (UniKey) and the Alt keys of Claude Code: P, T, O, D
    // and M take Ctrl as well, and the clipboard history has none until the user picks one.
    static readonly string defaultKeys = "\0PXSTOCR\0DLMNK";
    static readonly int[] mods = new int[Last + 1], keys = new int[Last + 1];
    // Set when Windows refuses a combination because another program holds it.
    public static readonly bool[] Taken = new bool[Last + 1];

    static Hotkeys() { ResetAll(); }

    public static void ResetAll() { for (int id = 1; id <= Last; id++) Set(id, DefaultMods(id), DefaultKey(id)); }
    public static int DefaultMods(int id) { return id == Studio || id == Pin || id == Ocr || id == LiveDraw || id == Magnifier ? CtrlAlt : Alt; }
    public static int DefaultKey(int id) { return defaultKeys[id]; }
    public static bool IsDefault(int id) { return mods[id] == DefaultMods(id) && keys[id] == DefaultKey(id); }
    public static int Mods(int id) { return mods[id]; }
    public static int Key(int id) { return keys[id]; }
    public static void Set(int id, int newMods, int newKey) { mods[id] = newMods; keys[id] = newKey; }

    public static bool CanAssign(int id, int newMods, int newKey)
    {
        if (newKey == 0) return DefaultKey(id) == 0;
        if ((newMods & ~7) != 0 || (newMods & 3) == 0) return false; // Ctrl or Alt is required
        bool okKey = (newKey >= 0x30 && newKey <= 0x39) || (newKey >= 0x41 && newKey <= 0x5A) || (newKey >= 0x70 && newKey <= 0x7B);
        if (!okKey || (newMods == Alt && newKey == 0x73)) return false; // Alt+F4 belongs to Windows
        for (int other = 1; other <= Last; other++)
            if (other != id && mods[other] == newMods && keys[other] == newKey) return false;
        return true;
    }

    public static string Text(int id)
    {
        int k = keys[id];
        if (k == 0) return "\u2014";
        return ((mods[id] & 2) != 0 ? "Ctrl + " : "") + ((mods[id] & 1) != 0 ? "Alt + " : "") + ((mods[id] & 4) != 0 ? "Shift + " : "") +
            (k >= 0x70 ? "F" + (k - 0x6F) : ((char)k).ToString());
    }

    // Button captions have room for the key alone, next to an "Alt + key" hint.
    public static string Caption(string label, int id) { return mods[id] == Alt && keys[id] != 0 ? label + " (" + Text(id).Substring(6) + ")" : label; }

    // "hotkeys=3:1:83,..." lists the changed ones; empty when all are default.
    public static string Serialize()
    {
        var sb = new StringBuilder();
        for (int id = 1; id <= Last; id++)
            if (!IsDefault(id))
                sb.Append(sb.Length == 0 ? "hotkeys=" : ",").AppendFormat(CultureInfo.InvariantCulture, "{0}:{1}:{2}", id, mods[id], keys[id]);
        return sb.ToString();
    }

    public static bool TryParseLine(string line)
    {
        if (!line.StartsWith("hotkeys=", StringComparison.Ordinal)) return false;
        string[] items = line.Substring(8).Split(',');
        var parsed = new int[Last + 1][];
        foreach (string item in items)
        {
            string[] p = item.Split(':');
            int id, m, k;
            if (p.Length == 3 && int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out id) && id >= 1 && id <= Last &&
                int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out m) && int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out k))
                parsed[id] = new[] { m, k };
        }
        // Cleared first so that two hotkeys that traded combinations do not block each other.
        for (int id = 1; id <= Last; id++) if (parsed[id] != null) Set(id, 0, 0);
        for (int id = 1; id <= Last; id++)
            if (parsed[id] != null && CanAssign(id, parsed[id][0], parsed[id][1])) Set(id, parsed[id][0], parsed[id][1]);
        // A damaged entry falls back to its default, or to the first free F key when that is in use.
        for (int id = 1; id <= Last; id++)
            if (keys[id] == 0)
            {
                Set(id, DefaultMods(id), DefaultKey(id));
                for (int f = 0x70; !CanAssign(id, mods[id], keys[id]); f++) Set(id, Alt | 2, f);
            }
        return true;
    }

    public static void RunSelfTest()
    {
        int[] m = (int[])mods.Clone(), k = (int[])keys.Clone();
        try
        {
            ResetAll();
            for (int id = 1; id <= Last; id++)
                if (!CanAssign(id, mods[id], keys[id])) throw new InvalidOperationException("Default hotkey clash: " + Text(id));
            if (Serialize() != "" || CanAssign(Snip, 0, 'S') || CanAssign(Snip, 4, 'S') || CanAssign(Snip, 1, 0x73) || CanAssign(Snip, 1, 'X') || !CanAssign(Snip, 3, 'S'))
                throw new InvalidOperationException("Hotkey rules mismatch");
            Set(Snip, 1, 'T'); Set(Pin, 1, 'S'); Set(Pause, 7, 'C');
            string line = Serialize();
            ResetAll();
            if (!TryParseLine(line) || Serialize() != line || Text(Snip) != "Alt + T" || Text(Pause) != "Ctrl + Alt + Shift + C")
                throw new InvalidOperationException("Hotkey round-trip failed: " + line);
            ResetAll();
            TryParseLine("hotkeys=3:0:0,4:1:88,99:1:65,x");
            if (Serialize() != "") throw new InvalidOperationException("Damaged hotkeys were not replaced: " + Serialize());
        }
        finally { m.CopyTo(mods, 0); k.CopyTo(keys, 0); }
    }
}
