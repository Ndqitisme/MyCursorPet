using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// Two jobs for the build of the web embed.
//   parts <src folder> <file>   takes the classes and methods the web needs out of files that also hold Windows dialogs
//   words <folder>              writes the words of the playground, one file for each language of src/Locale.cs
static class Program
{
    static void Main(string[] args)
    {
        if (args[0] == "parts") Parts(args[1], args[2]); else Words(args[1]);
    }

    static void Parts(string src, string file)
    {
        string Take(string name, string start, string end)
        {
            string text = File.ReadAllText(Path.Combine(src, name)).Replace("\r", "");
            Match found = Regex.Match(text, "^" + Regex.Escape(start) + @"[\s\S]*?^" + Regex.Escape(end) + "$", RegexOptions.Multiline);
            return found.Success ? found.Value + "\n" : throw new Exception($"'{start}' is no longer in {name}.");
        }
        string parts = "// Taken from src/ by web/words/Program.cs.\nusing System;\nusing System.Drawing;\nusing System.Drawing.Drawing2D;\nusing System.Drawing.Imaging;\nusing System.Globalization;\nusing System.IO;\n"
            + Take("CursorSuite.cs", "internal static class CursorRoleRenderer", "}")
            + Take("CompanionTools.cs", "enum PomodoroPhase", "sealed class PomodoroManager").Replace("sealed class PomodoroManager\n", "")
            + Take("CompanionTools.cs", "sealed class PomodoroManager", "}")
            + "internal static partial class Locale\n{\n"
            + Take("Locale.cs", "    public static string LocalizeCallWord(", "    }").Replace("All.Length", "6")
            + Take("LocaleExtended.cs", "    static string LocalizeExtendedCallWord(", "    }")
            + "}\ninternal static class PetPackWords\n{\n"
            + Take("PetPack.cs", "    static string PackErr(", "    }").Replace("static string", "public static string")
            + "}\n";
        if (!File.Exists(file) || File.ReadAllText(file) != parts) File.WriteAllText(file, parts);
    }

    static readonly string[] taken =
    {
        "TabLook", "TabActions", "TabTools", "TabSupport", "ActionTabTriggers", "SoundToggleLabel", "LanguageSection", "ShowcaseBtn", "ThrowYarnBtn", "PutYarnBtn",
        "RandomCoat", "SizeSection", "SquadSettingLabel", "OpacitySection", "LookPatternLabel", "LookFurLabel", "LookMarkLabel", "LookEyeLabel", "LookResetBtn",
        "CursorSection", "FullCursorPackLabel", "CursorImportShort", "MarkerStyleLabel", "CursorEditorErrSize", "CursorEditorErrDecode", "PowerSection", "IdleToySection", "AllowSleepLabel", "SafeClearanceLabel",
        "ToolMusicDance", "ToolContextAware", "ToolEyeRest", "ToolHydration", "ToolPomodoro", "ToolExportPack", "ToolImportPack", "DropPackOverlay",
        "AvoidTextLabel", "FindSpaceLabel", "BongoOnTypeLabel", "HotkeyHint", "ToggleHotkeyLabel", "CursorOnlyToggle", "ReactionsResetBtn", "DonateCopyAll", "DonateCopied",
        "Sizes", "Cursors", "PowerNames", "IdleToyNames", "ShadingNames", "OutlineNames", "CoatVariantNames", "ReactionNames", "StudioActions", "QuickChips",
    };

    static void Words(string folder)
    {
        Directory.CreateDirectory(folder);
        JsonNode extra = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "extra.json")));
        var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        for (int i = 0; i < Locale.Codes.Length; i++)
        {
            string code = Locale.Codes[i];
            Locale locale = Locale.Get(i);
            var words = new JsonObject();
            foreach (string name in taken) words[name] = JsonSerializer.SerializeToNode(typeof(Locale).GetField(name).GetValue(locale));
            var pets = new JsonObject();
            // The names of the third-party characters stay out along with them: see excludedGroups in WebPet.cs.
            foreach (CharacterSpec spec in Characters.All) if (spec.Group != 1 && spec.Group != 2) pets[spec.Key] = locale.Coats[spec.Id];
            words["pets"] = pets;
            foreach (KeyValuePair<string, JsonNode> entry in extra["everywhere"].AsObject())
                words[entry.Key] = (entry.Value[code] ?? throw new Exception($"extra.json has no {code} for {entry.Key}.")).DeepClone();
            // Longer texts are in Vietnamese and in English; the other languages show the English one or none.
            foreach (KeyValuePair<string, JsonNode> entry in extra["vi and en"].AsObject())
                words[entry.Key] = (entry.Value[code] ?? entry.Value["en"]).DeepClone();
            words["detailed"] = code == "vi" || code == "en";
            File.WriteAllText(Path.Combine(folder, code + ".json"), words.ToJsonString(options));
        }
        var names = new JsonObject();
        for (int i = 0; i < Locale.Codes.Length; i++) names[Locale.Codes[i]] = Locale.NativeNames[i];
        File.WriteAllText(Path.Combine(folder, "languages.json"), names.ToJsonString(options));
    }
}

// Locale.cs checks itself against these.
static class IdleToys { public const int Count = 6; }
static class CursorToys { public const int Count = 14; }
static class CustomCursorSuite { public const int RoleCount = 6; }
