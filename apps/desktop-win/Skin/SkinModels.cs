using System.Text.Json.Serialization;
using MyCursorPet.Native;

namespace MyCursorPet.Skin;

public sealed class LocalizedText : Dictionary<string, string>
{
    public LocalizedText() : base(StringComparer.OrdinalIgnoreCase) { }

    public string Resolve(string lang, string fallback = "")
    {
        if (TryGetValue(lang, out var val) && !string.IsNullOrWhiteSpace(val)) return val;
        if (TryGetValue("vi", out var vi) && !string.IsNullOrWhiteSpace(vi)) return vi;
        if (TryGetValue("en", out var en) && !string.IsNullOrWhiteSpace(en)) return en;
        foreach (var v in Values)
        {
            if (!string.IsNullOrWhiteSpace(v)) return v;
        }
        return fallback;
    }
}

public sealed class LocalizedLines : Dictionary<string, List<string>>
{
    public LocalizedLines() : base(StringComparer.OrdinalIgnoreCase) { }

    public IReadOnlyList<string> Resolve(string lang)
    {
        if (TryGetValue(lang, out var list) && list.Count > 0) return list;
        if (TryGetValue("vi", out var vi) && vi.Count > 0) return vi;
        if (TryGetValue("en", out var en) && en.Count > 0) return en;
        foreach (var v in Values)
        {
            if (v.Count > 0) return v;
        }
        return Array.Empty<string>();
    }
}

public sealed class Vec2
{
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
}

public sealed class OutlineTheme
{
    [JsonPropertyName("innerHex")] public string InnerHex { get; set; } = "#2A303C";
    [JsonPropertyName("outerHex")] public string OuterHex { get; set; } = "#FFFFFF";
    [JsonPropertyName("innerWidthPx")] public double InnerWidthPx { get; set; } = 1.5;
    [JsonPropertyName("outerWidthPx")] public double OuterWidthPx { get; set; } = 3.0;
    [JsonPropertyName("shadowRgba")] public string ShadowRgba { get; set; } = "rgba(15, 23, 42, 0.16)";
}

public sealed class PropSpec
{
    [JsonPropertyName("id")] public string Id { get; set; } = "carrot";
    [JsonPropertyName("label")] public LocalizedText Label { get; set; } = new();
    [JsonPropertyName("icon")] public string Icon { get; set; } = "";
    [JsonPropertyName("sprite")] public string Sprite { get; set; } = "";
    [JsonPropertyName("displaySizePx")] public int DisplaySizePx { get; set; } = 36;
    [JsonPropertyName("anchor")] public Vec2? Anchor { get; set; }
}

public sealed class AnimationSpec
{
    [JsonPropertyName("mode")] public string Mode { get; set; } = "sheet";
    [JsonPropertyName("fps")] public double Fps { get; set; } = 16;
    [JsonPropertyName("loop")] public bool Loop { get; set; } = true;
    [JsonPropertyName("frameCount")] public int FrameCount { get; set; } = 1;
    [JsonPropertyName("directional")] public bool Directional { get; set; }
    [JsonPropertyName("directions")] public List<string>? Directions { get; set; }
    [JsonPropertyName("mirrorMap")] public Dictionary<string, string>? MirrorMap { get; set; }
    [JsonPropertyName("expression")] public string? Expression { get; set; }
    [JsonPropertyName("effect")] public string? Effect { get; set; }
    [JsonPropertyName("sound")] public string? Sound { get; set; }
    [JsonPropertyName("sheetPath")] public string? SheetPath { get; set; }
}

public sealed class SkinManifest
{
    [JsonPropertyName("schemaVersion")] public string SchemaVersion { get; set; } = "1.0.0";
    [JsonPropertyName("id")] public string Id { get; set; } = "snowball";
    [JsonPropertyName("version")] public string Version { get; set; } = "1.0.0";
    [JsonPropertyName("author")] public string? Author { get; set; }
    [JsonPropertyName("license")] public string? License { get; set; }
    [JsonPropertyName("name")] public LocalizedText Name { get; set; } = new();
    [JsonPropertyName("description")] public LocalizedText Description { get; set; } = new();
    [JsonPropertyName("accentColorHex")] public string? AccentColorHex { get; set; }
    [JsonPropertyName("avatar")] public string? Avatar { get; set; }
    [JsonPropertyName("defaultMode")] public string DefaultMode { get; set; } = "companion";
    [JsonPropertyName("companionOffsetPx")] public Vec2 CompanionOffsetPx { get; set; } = new() { X = 30, Y = 4 };
    [JsonPropertyName("hotspotAnchor")] public Vec2 HotspotAnchor { get; set; } = new() { X = 0.5, Y = 0.875 };
    [JsonPropertyName("displaySizePx")] public int DisplaySizePx { get; set; } = 64;
    [JsonPropertyName("outlineTheme")] public OutlineTheme OutlineTheme { get; set; } = new();
    [JsonPropertyName("atlasPath")] public string AtlasPath { get; set; } = "atlas/atlas.json";
    [JsonPropertyName("rigPath")] public string RigPath { get; set; } = "rig/rig.json";
    [JsonPropertyName("prop")] public PropSpec? Prop { get; set; }
    [JsonPropertyName("actionLabels")] public Dictionary<string, LocalizedText> ActionLabels { get; set; } = new();
    [JsonPropertyName("speechLines")] public LocalizedLines SpeechLines { get; set; } = new();
    [JsonPropertyName("stateSpeechLines")] public Dictionary<string, LocalizedLines>? StateSpeechLines { get; set; }
    [JsonPropertyName("soundSynthPreset")] public string SoundSynthPreset { get; set; } = "bunny";
    [JsonPropertyName("volumeScale")] public double VolumeScale { get; set; } = 1.0;
    [JsonPropertyName("sounds")] public Dictionary<string, string> Sounds { get; set; } = new();
    [JsonPropertyName("animations")] public Dictionary<string, AnimationSpec> Animations { get; set; } = new();
    /// <summary>Optional extra movements (petting, washing...) and the atlas that holds them.</summary>
    [JsonPropertyName("acts")] public Dictionary<string, AnimationSpec> Acts { get; set; } = new();
    [JsonPropertyName("actsAtlasPath")] public string? ActsAtlasPath { get; set; }
}

// --- Atlas Schema ---

public sealed class AtlasFrameRect
{
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("x")] public int X { get; set; }
    [JsonPropertyName("y")] public int Y { get; set; }
    [JsonPropertyName("w")] public int W { get; set; }
    [JsonPropertyName("h")] public int H { get; set; }
    [JsonPropertyName("anchorX")] public double AnchorX { get; set; }
    [JsonPropertyName("anchorY")] public double AnchorY { get; set; }
    [JsonPropertyName("trimmed")] public bool Trimmed { get; set; }
    [JsonPropertyName("sourceW")] public int? SourceW { get; set; }
    [JsonPropertyName("sourceH")] public int? SourceH { get; set; }
    [JsonPropertyName("offsetX")] public int? OffsetX { get; set; }
    [JsonPropertyName("offsetY")] public int? OffsetY { get; set; }
    [JsonPropertyName("durationMs")] public double? DurationMs { get; set; }
}

public sealed class SkinAtlas
{
    [JsonPropertyName("schemaVersion")] public string SchemaVersion { get; set; } = "1.0.0";
    [JsonPropertyName("skinId")] public string SkinId { get; set; } = "";
    [JsonPropertyName("imageWebp")] public string ImageWebp { get; set; } = "";
    [JsonPropertyName("imagePng")] public string ImagePng { get; set; } = "";
    [JsonPropertyName("atlasWidth")] public int AtlasWidth { get; set; }
    [JsonPropertyName("atlasHeight")] public int AtlasHeight { get; set; }
    [JsonPropertyName("frameWidth")] public int FrameWidth { get; set; } = 256;
    [JsonPropertyName("frameHeight")] public int FrameHeight { get; set; } = 256;
    [JsonPropertyName("baselineY")] public double BaselineY { get; set; } = 224;
    [JsonPropertyName("frames")] public Dictionary<string, Dictionary<string, List<AtlasFrameRect>>> Frames { get; set; } = new();
}

// --- Rig Schema ---

public sealed class RigCanvasSize
{
    [JsonPropertyName("width")] public int Width { get; set; } = 256;
    [JsonPropertyName("height")] public int Height { get; set; } = 256;
    [JsonPropertyName("baselineY")] public double BaselineY { get; set; } = 224;
}

public sealed class RigBoneDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("parent")] public string? Parent { get; set; }
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
    [JsonPropertyName("length")] public double Length { get; set; }
    [JsonPropertyName("rotationDeg")] public double RotationDeg { get; set; }
    [JsonPropertyName("scaleX")] public double ScaleX { get; set; } = 1.0;
    [JsonPropertyName("scaleY")] public double ScaleY { get; set; } = 1.0;
    [JsonPropertyName("colorHex")] public string ColorHex { get; set; } = "#F5B731";
}

public sealed class RigSpringParam
{
    [JsonPropertyName("boneId")] public string BoneId { get; set; } = "";
    [JsonPropertyName("stiffness")] public double Stiffness { get; set; } = 180;
    [JsonPropertyName("damping")] public double Damping { get; set; } = 14;
    [JsonPropertyName("mass")] public double Mass { get; set; } = 1.0;
    [JsonPropertyName("gravityScale")] public double GravityScale { get; set; } = 0.3;
    [JsonPropertyName("velocityInfluence")] public double VelocityInfluence { get; set; } = 0.25;
    [JsonPropertyName("minAngleDeg")] public double MinAngleDeg { get; set; } = -45;
    [JsonPropertyName("maxAngleDeg")] public double MaxAngleDeg { get; set; } = 45;
}

public sealed class RigExpressionDef
{
    [JsonPropertyName("label")] public LocalizedText Label { get; set; } = new();
    [JsonPropertyName("overlayImage")] public string? OverlayImage { get; set; }
    [JsonPropertyName("eyeScaleY")] public double EyeScaleY { get; set; } = 1.0;
    [JsonPropertyName("browAngleDeg")] public double BrowAngleDeg { get; set; }
    [JsonPropertyName("mouthShape")] public string MouthShape { get; set; } = "smile";
    [JsonPropertyName("blinkEnabled")] public bool BlinkEnabled { get; set; } = true;
    [JsonPropertyName("blushAlpha")] public double BlushAlpha { get; set; }
}

public sealed class RigPartDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("boneId")] public string BoneId { get; set; } = "";
    [JsonPropertyName("image")] public string? Image { get; set; }
    [JsonPropertyName("imagesByView")] public Dictionary<string, string>? ImagesByView { get; set; }
    [JsonPropertyName("width")] public double Width { get; set; }
    [JsonPropertyName("height")] public double Height { get; set; }
    [JsonPropertyName("pivotX")] public double PivotX { get; set; } = 0.5;
    [JsonPropertyName("pivotY")] public double PivotY { get; set; } = 0.5;
    [JsonPropertyName("offsetX")] public double OffsetX { get; set; }
    [JsonPropertyName("offsetY")] public double OffsetY { get; set; }
}

public sealed class BonePoseDelta
{
    [JsonPropertyName("x")] public double? X { get; set; }
    [JsonPropertyName("y")] public double? Y { get; set; }
    [JsonPropertyName("rotationDeg")] public double? RotationDeg { get; set; }
    [JsonPropertyName("scaleX")] public double? ScaleX { get; set; }
    [JsonPropertyName("scaleY")] public double? ScaleY { get; set; }
}

public sealed class RigKeyframe
{
    [JsonPropertyName("t")] public double T { get; set; }
    [JsonPropertyName("bones")] public Dictionary<string, BonePoseDelta> Bones { get; set; } = new();
    [JsonPropertyName("expression")] public string? Expression { get; set; }
}

public sealed class RigViewOverride
{
    [JsonPropertyName("keyframes")] public List<RigKeyframe> Keyframes { get; set; } = new();
}

public sealed class RigAnimation
{
    [JsonPropertyName("fps")] public double Fps { get; set; } = 60;
    [JsonPropertyName("loop")] public bool Loop { get; set; } = true;
    [JsonPropertyName("durationMs")] public double DurationMs { get; set; } = 600;
    [JsonPropertyName("expression")] public string Expression { get; set; } = "neutral";
    [JsonPropertyName("interpolation")] public string Interpolation { get; set; } = "easeInOut";
    [JsonPropertyName("keyframes")] public List<RigKeyframe> Keyframes { get; set; } = new();
    [JsonPropertyName("viewOverrides")] public Dictionary<string, RigViewOverride>? ViewOverrides { get; set; }
}

public sealed class SkinRig
{
    [JsonPropertyName("schemaVersion")] public string SchemaVersion { get; set; } = "1.0.0";
    [JsonPropertyName("skinId")] public string SkinId { get; set; } = "";
    [JsonPropertyName("canvasSize")] public RigCanvasSize CanvasSize { get; set; } = new();
    [JsonPropertyName("bones")] public List<RigBoneDef> Bones { get; set; } = new();
    [JsonPropertyName("springs")] public List<RigSpringParam> Springs { get; set; } = new();
    [JsonPropertyName("expressions")] public Dictionary<string, RigExpressionDef> Expressions { get; set; } = new();
    [JsonPropertyName("parts")] public List<RigPartDef> Parts { get; set; } = new();
    [JsonPropertyName("zOrderByView")] public Dictionary<string, List<string>> ZOrderByView { get; set; } = new();
    [JsonPropertyName("animations")] public Dictionary<string, RigAnimation> Animations { get; set; } = new();
}

// --- Runtime Skin Handles ---

public sealed record SkinDescriptor(
    string Id,
    string DirectoryPath,
    LocalizedText Name,
    LocalizedText Description,
    bool IsPhase0Fallback);

public sealed class LoadedSkin : IDisposable
{
    public required SkinManifest Manifest { get; init; }
    public required string DirectoryPath { get; init; }
    public bool IsFallbackVectorOnly { get; init; }
    public bool IsPhase0Fallback { get; init; }

    public SkinAtlas? Atlas { get; init; }
    public PArgbImage? AtlasBitmap { get; init; }
    public double AtlasImageScaleX { get; init; } = 1.0;
    public double AtlasImageScaleY { get; init; } = 1.0;

    public SkinAtlas? ActsAtlas { get; init; }
    public PArgbImage? ActsBitmap { get; init; }
    public double ActsImageScaleX { get; init; } = 1.0;
    public double ActsImageScaleY { get; init; } = 1.0;
    /// <summary>Length in ms of each act this skin can really draw.</summary>
    public Dictionary<string, double> ActDurations { get; init; } = new(StringComparer.Ordinal);

    public SkinRig? Rig { get; init; }
    public Dictionary<string, PArgbImage> RigImages { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public PArgbImage? PropBitmap { get; init; }
    public Dictionary<string, PArgbImage> Phase0Bitmaps { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ResolvedSoundPaths { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, byte[]> ResolvedSoundBytes { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public void Dispose()
    {
        AtlasBitmap?.Dispose();
        ActsBitmap?.Dispose();
        PropBitmap?.Dispose();
        foreach (var bmp in RigImages.Values) bmp.Dispose();
        RigImages.Clear();
        foreach (var bmp in Phase0Bitmaps.Values) bmp.Dispose();
        Phase0Bitmaps.Clear();
        ResolvedSoundBytes.Clear();
    }
}
