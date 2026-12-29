using System;
using System.Runtime.InteropServices;
using System.Text;

// macOS host of PetFrame, called from App.swift. Signatures must match PetCore.h.
internal static class MacPet
{
    static readonly byte[] text = GC.AllocateArray<byte>(512, true);
    static bool started;
    static string previous = "";
    static double lastPat = -1, lastVoice = -1, lastSleep, sleepStart;

    [UnmanagedCallersOnly(EntryPoint = "pet_frame")]
    static nint Frame(double time, double dt, double x, double y, double width, double height,
        double unit, double dpi, double asideX, double asideY, int press, int scroll, int grab, int coat)
    {
        nint result = PetFrame.Render(new FrameInput
        {
            time = time, dt = dt, x = x, y = y, width = width, height = height, unit = unit, dpi = dpi,
            asideX = asideX, asideY = asideY,
            press = press, scroll = scroll, grab = grab != 0, coat = coat, idleToyMode = IdleToys.Any,
            allowSleep = true, reset = !started
        });
        started = true;
        return result;
    }

    // Same cues and timing as Effects.Step on Windows.
    [UnmanagedCallersOnly(EntryPoint = "pet_sounds")]
    static nint Sounds(double now, int coat)
    {
        string state = PetFrame.Kitten.state, cues = "";
        int hit = PetFrame.Kitten.hit;
        bool voice = PetFrame.Kitten.voice;
        if (state != previous)
        {
            cues = "-";
            if (previous == "stretch" && state != "spinFall") cues += " drop";
            switch (state)
            {
                case "stretch": cues += " rub"; break;
                case "spinFall": cues += " fall"; break;
                case "roll": cues += " roll"; break;
                case "purr360":
                case "pet": cues += " purr"; break;
                case "sleep": sleepStart = now; lastSleep = now - 4; break;
                case "meow": voice = true; break;
            }
            previous = state;
        }
        if (state == "sleep" && now - lastSleep > 3.5 && now - sleepStart < 14) { lastSleep = now; cues += " sleep"; }
        if (hit > 0 && now - lastPat > .105) { lastPat = now; cues += hit == 3 ? " both" : hit == 2 ? " tap" : " pat"; }
        if (voice && now - lastVoice > .52)
        {
            lastVoice = now;
            string cue = Characters.Get(coat).VoiceCue;
            cues += " " + (string.IsNullOrEmpty(cue) ? "meow" : cue);
        }
        return Utf8(cues);
    }

    [UnmanagedCallersOnly(EntryPoint = "pet_count")]
    static int Count() { return Characters.Count; }

    [UnmanagedCallersOnly(EntryPoint = "pet_group")]
    static int Group(int coat) { return Characters.Get(coat).Group; }

    [UnmanagedCallersOnly(EntryPoint = "pet_lang_count")]
    static int LangCount() { return Locale.Count; }

    [UnmanagedCallersOnly(EntryPoint = "pet_text")]
    static nint Text(int kind, int index, int language)
    {
        Locale t = Locale.Get(language);
        return Utf8(kind switch
        {
            0 => t.GroupNames[index],
            1 => t.Coats[index],
            2 => t.Sizes[index],
            3 => Locale.NativeNames[index],
            4 => t.SizeSection,
            5 => t.SoundToggleLabel,
            6 => t.Pause,
            7 => t.Quit,
            8 => t.LanguageSection,
            9 => Characters.Get(index).Key,
            10 => t.AvoidTextLabel,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        });
    }

    static nint Utf8(string value)
    {
        text[Encoding.UTF8.GetBytes(value, text)] = 0;
        return Marshal.UnsafeAddrOfPinnedArrayElement(text, 0);
    }
}

// Table sizes Locale.VerifyAll compares with; the Windows self-test is the one that runs it.
internal static partial class CursorToys { public const int Count = 14; }
internal static class CustomCursorSuite { public const int RoleCount = 6; }
