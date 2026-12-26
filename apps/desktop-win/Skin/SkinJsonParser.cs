using System.Text;
using System.Text.Json;
using MyCursorPet.App;

namespace MyCursorPet.Skin;

public sealed record CursorLockPayload(int Pid, string SessionId, string CreatedUtc);

/// <summary>
/// Lean, reflection-free `JsonDocument` / `Utf8JsonWriter` parser for skin contracts,
/// settings, and lock files. Avoids heavy `JsonSerializer` metadata/IL overhead (~4-5 MB WorkingSet64 saved).
/// </summary>
internal static class SkinJsonParser
{
    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static SkinManifest ParseManifest(string json)
    {
        using var doc = JsonDocument.Parse(json, DocOptions);
        var r = doc.RootElement;

        var m = new SkinManifest
        {
            SchemaVersion = GetStr(r, "schemaVersion", "1.0.0"),
            Id = GetStr(r, "id", ""),
            Version = GetStr(r, "version", "1.0.0"),
            Author = GetStrOrNull(r, "author"),
            License = GetStrOrNull(r, "license"),
            AccentColorHex = GetStrOrNull(r, "accentColorHex"),
            Avatar = GetStrOrNull(r, "avatar"),
            DefaultMode = GetStr(r, "defaultMode", "companion"),
            DisplaySizePx = GetInt(r, "displaySizePx", 64),
            AtlasPath = GetStr(r, "atlasPath", "atlas/atlas.json"),
            RigPath = GetStr(r, "rigPath", "rig/rig.json"),
            SoundSynthPreset = GetStr(r, "soundSynthPreset", "bunny"),
            VolumeScale = GetDouble(r, "volumeScale", 1.0)
        };

        if (r.TryGetProperty("name", out var nameEl)) m.Name = ParseLocalizedText(nameEl);
        if (r.TryGetProperty("description", out var descEl)) m.Description = ParseLocalizedText(descEl);
        if (r.TryGetProperty("companionOffsetPx", out var coEl)) m.CompanionOffsetPx = ParseVec2(coEl, 30, 4);
        if (r.TryGetProperty("hotspotAnchor", out var haEl)) m.HotspotAnchor = ParseVec2(haEl, 0.5, 0.875);
        if (r.TryGetProperty("speechLines", out var slEl)) m.SpeechLines = ParseLocalizedLines(slEl);

        if (r.TryGetProperty("stateSpeechLines", out var sslEl) && sslEl.ValueKind == JsonValueKind.Object)
        {
            m.StateSpeechLines = new Dictionary<string, LocalizedLines>(StringComparer.Ordinal);
            foreach (var p in sslEl.EnumerateObject())
                m.StateSpeechLines[p.Name] = ParseLocalizedLines(p.Value);
        }

        if (r.TryGetProperty("prop", out var propEl) && propEl.ValueKind == JsonValueKind.Object)
        {
            m.Prop = new PropSpec
            {
                Id = GetStr(propEl, "id", "prop"),
                Icon = GetStr(propEl, "icon", ""),
                Sprite = GetStr(propEl, "sprite", ""),
                DisplaySizePx = GetInt(propEl, "displaySizePx", 36),
                Label = propEl.TryGetProperty("label", out var pl) ? ParseLocalizedText(pl) : new LocalizedText(),
                Anchor = propEl.TryGetProperty("anchor", out var pa) ? ParseVec2(pa, 0.5, 0.5) : null
            };
        }

        if (r.TryGetProperty("sounds", out var sndEl) && sndEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in sndEl.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.String)
                    m.Sounds[p.Name] = p.Value.GetString() ?? "";
            }
        }

        if (r.TryGetProperty("animations", out var animEl) && animEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in animEl.EnumerateObject())
            {
                var a = p.Value;
                if (a.ValueKind != JsonValueKind.Object) continue;
                m.Animations[p.Name] = ParseAnimationSpec(a);
            }
        }

        if (r.TryGetProperty("acts", out var actsEl) && actsEl.ValueKind == JsonValueKind.Object &&
            actsEl.TryGetProperty("clips", out var clipsEl) && clipsEl.ValueKind == JsonValueKind.Object)
        {
            m.ActsAtlasPath = GetStrOrNull(actsEl, "atlasPath");
            foreach (var p in clipsEl.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.Object && Array.IndexOf(Core.PetActIds.All, p.Name) >= 0)
                    m.Acts[p.Name] = ParseAnimationSpec(p.Value);
            }
        }

        return m;
    }

    private static AnimationSpec ParseAnimationSpec(JsonElement a)
    {
        var spec = new AnimationSpec
        {
            Mode = GetStr(a, "mode", "sheet"),
            Fps = GetDouble(a, "fps", 16),
            Loop = GetBool(a, "loop", true),
            FrameCount = GetInt(a, "frameCount", 1),
            Directional = GetBool(a, "directional", false),
            Expression = GetStrOrNull(a, "expression"),
            Effect = GetStrOrNull(a, "effect"),
            Sound = GetStrOrNull(a, "sound"),
            SheetPath = GetStrOrNull(a, "sheetPath")
        };
        if (a.TryGetProperty("mirrorMap", out var mmEl) && mmEl.ValueKind == JsonValueKind.Object)
        {
            spec.MirrorMap = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var mp in mmEl.EnumerateObject())
            {
                if (mp.Value.ValueKind == JsonValueKind.String)
                    spec.MirrorMap[mp.Name] = mp.Value.GetString() ?? "";
            }
        }
        return spec;
    }

    public static SkinDescriptor? ParseManifestSummary(string manifestPath, string dirPath)
    {
        using var fs = File.OpenRead(manifestPath);
        using var doc = JsonDocument.Parse(fs, DocOptions);
        var r = doc.RootElement;
        string id = GetStr(r, "id", "");
        if (!SkinLoader.IsValidSkinId(id)) return null;

        var name = r.TryGetProperty("name", out var nEl) ? ParseLocalizedText(nEl) : new LocalizedText { ["vi"] = id, ["en"] = id };
        var desc = r.TryGetProperty("description", out var dEl) ? ParseLocalizedText(dEl) : new LocalizedText();
        return new SkinDescriptor(id, dirPath, name, desc, IsPhase0Fallback: false);
    }

    public static SkinAtlas ParseAtlas(Stream stream)
    {
        using var doc = JsonDocument.Parse(stream, DocOptions);
        var r = doc.RootElement;
        var atlas = new SkinAtlas
        {
            SchemaVersion = GetStr(r, "schemaVersion", "1.0.0"),
            SkinId = GetStr(r, "skinId", ""),
            ImageWebp = GetStr(r, "imageWebp", ""),
            ImagePng = GetStr(r, "imagePng", ""),
            AtlasWidth = GetInt(r, "atlasWidth", 0),
            AtlasHeight = GetInt(r, "atlasHeight", 0),
            FrameWidth = GetInt(r, "frameWidth", 256),
            FrameHeight = GetInt(r, "frameHeight", 256),
            BaselineY = GetDouble(r, "baselineY", 224)
        };

        if (r.TryGetProperty("frames", out var framesEl) && framesEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var animProp in framesEl.EnumerateObject())
            {
                if (animProp.Value.ValueKind != JsonValueKind.Object) continue;
                var dirDict = new Dictionary<string, List<AtlasFrameRect>>(StringComparer.Ordinal);
                foreach (var dirProp in animProp.Value.EnumerateObject())
                {
                    if (dirProp.Value.ValueKind != JsonValueKind.Array) continue;
                    var list = new List<AtlasFrameRect>(dirProp.Value.GetArrayLength());
                    foreach (var f in dirProp.Value.EnumerateArray())
                    {
                        list.Add(new AtlasFrameRect
                        {
                            Index = GetInt(f, "index", list.Count),
                            X = GetInt(f, "x", 0),
                            Y = GetInt(f, "y", 0),
                            W = GetInt(f, "w", atlas.FrameWidth),
                            H = GetInt(f, "h", atlas.FrameHeight),
                            AnchorX = GetDouble(f, "anchorX", atlas.FrameWidth * 0.5),
                            AnchorY = GetDouble(f, "anchorY", atlas.BaselineY),
                            Trimmed = GetBool(f, "trimmed", false),
                            SourceW = GetNullableInt(f, "sourceW"),
                            SourceH = GetNullableInt(f, "sourceH"),
                            OffsetX = GetNullableInt(f, "offsetX"),
                            OffsetY = GetNullableInt(f, "offsetY"),
                            DurationMs = GetNullableDouble(f, "durationMs")
                        });
                    }
                    dirDict[dirProp.Name] = list;
                }
                atlas.Frames[animProp.Name] = dirDict;
            }
        }

        return atlas;
    }

    public static SkinRig ParseRig(Stream stream)
    {
        using var doc = JsonDocument.Parse(stream, DocOptions);
        var r = doc.RootElement;
        var rig = new SkinRig
        {
            SchemaVersion = GetStr(r, "schemaVersion", "1.0.0"),
            SkinId = GetStr(r, "skinId", "")
        };

        if (r.TryGetProperty("canvasSize", out var cs) && cs.ValueKind == JsonValueKind.Object)
        {
            rig.CanvasSize = new RigCanvasSize
            {
                Width = GetInt(cs, "width", 256),
                Height = GetInt(cs, "height", 256),
                BaselineY = GetDouble(cs, "baselineY", 224)
            };
        }

        if (r.TryGetProperty("bones", out var bonesEl) && bonesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var b in bonesEl.EnumerateArray())
            {
                rig.Bones.Add(new RigBoneDef
                {
                    Id = GetStr(b, "id", ""),
                    Parent = GetStrOrNull(b, "parent"),
                    X = GetDouble(b, "x", 0),
                    Y = GetDouble(b, "y", 0),
                    Length = GetDouble(b, "length", 0),
                    RotationDeg = GetDouble(b, "rotationDeg", 0),
                    ScaleX = GetDouble(b, "scaleX", 1.0),
                    ScaleY = GetDouble(b, "scaleY", 1.0),
                    ColorHex = GetStr(b, "colorHex", "#F5B731")
                });
            }
        }

        if (r.TryGetProperty("springs", out var spEl) && spEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in spEl.EnumerateArray())
            {
                rig.Springs.Add(new RigSpringParam
                {
                    BoneId = GetStr(s, "boneId", ""),
                    Stiffness = GetDouble(s, "stiffness", 180),
                    Damping = GetDouble(s, "damping", 14),
                    Mass = GetDouble(s, "mass", 1.0),
                    GravityScale = GetDouble(s, "gravityScale", 0.3),
                    VelocityInfluence = GetDouble(s, "velocityInfluence", 0.25),
                    MinAngleDeg = Math.Min(GetDouble(s, "minAngleDeg", -45), GetDouble(s, "maxAngleDeg", 45)),
                    MaxAngleDeg = Math.Max(GetDouble(s, "minAngleDeg", -45), GetDouble(s, "maxAngleDeg", 45))
                });
            }
        }

        if (r.TryGetProperty("expressions", out var exprEl) && exprEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var ep in exprEl.EnumerateObject())
            {
                var e = ep.Value;
                rig.Expressions[ep.Name] = new RigExpressionDef
                {
                    OverlayImage = GetStrOrNull(e, "overlayImage"),
                    EyeScaleY = GetDouble(e, "eyeScaleY", 1.0),
                    BrowAngleDeg = GetDouble(e, "browAngleDeg", 0),
                    MouthShape = GetStr(e, "mouthShape", "smile"),
                    BlinkEnabled = GetBool(e, "blinkEnabled", true),
                    BlushAlpha = GetDouble(e, "blushAlpha", 0)
                };
            }
        }

        if (r.TryGetProperty("parts", out var partsEl) && partsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in partsEl.EnumerateArray())
            {
                var part = new RigPartDef
                {
                    Id = GetStr(p, "id", ""),
                    BoneId = GetStr(p, "boneId", ""),
                    Image = GetStrOrNull(p, "image"),
                    Width = GetDouble(p, "width", 64),
                    Height = GetDouble(p, "height", 64),
                    PivotX = GetDouble(p, "pivotX", 0.5),
                    PivotY = GetDouble(p, "pivotY", 0.5),
                    OffsetX = GetDouble(p, "offsetX", 0),
                    OffsetY = GetDouble(p, "offsetY", 0)
                };
                if (p.TryGetProperty("imagesByView", out var ibv) && ibv.ValueKind == JsonValueKind.Object)
                {
                    part.ImagesByView = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var vp in ibv.EnumerateObject())
                    {
                        if (vp.Value.ValueKind == JsonValueKind.String)
                            part.ImagesByView[vp.Name] = vp.Value.GetString() ?? "";
                    }
                }
                rig.Parts.Add(part);
            }
        }

        if (r.TryGetProperty("zOrderByView", out var zEl) && zEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var zp in zEl.EnumerateObject())
            {
                if (zp.Value.ValueKind != JsonValueKind.Array) continue;
                var list = new List<string>();
                foreach (var item in zp.Value.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                        list.Add(item.GetString() ?? "");
                }
                rig.ZOrderByView[zp.Name] = list;
            }
        }

        if (r.TryGetProperty("animations", out var animEl) && animEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var ap in animEl.EnumerateObject())
            {
                var a = ap.Value;
                var ra = new RigAnimation
                {
                    Fps = GetDouble(a, "fps", 60),
                    Loop = GetBool(a, "loop", true),
                    DurationMs = GetDouble(a, "durationMs", 600),
                    Expression = GetStr(a, "expression", "neutral"),
                    Interpolation = GetStr(a, "interpolation", "easeInOut")
                };
                if (a.TryGetProperty("keyframes", out var kfEl))
                    ra.Keyframes = ParseKeyframes(kfEl);

                if (a.TryGetProperty("viewOverrides", out var voEl) && voEl.ValueKind == JsonValueKind.Object)
                {
                    ra.ViewOverrides = new Dictionary<string, RigViewOverride>(StringComparer.Ordinal);
                    foreach (var vp in voEl.EnumerateObject())
                    {
                        if (vp.Value.TryGetProperty("keyframes", out var vkf))
                            ra.ViewOverrides[vp.Name] = new RigViewOverride { Keyframes = ParseKeyframes(vkf) };
                    }
                }
                rig.Animations[ap.Name] = ra;
            }
        }

        return rig;
    }

    private static List<RigKeyframe> ParseKeyframes(JsonElement kfArray)
    {
        var list = new List<RigKeyframe>();
        if (kfArray.ValueKind != JsonValueKind.Array) return list;
        foreach (var k in kfArray.EnumerateArray())
        {
            var kf = new RigKeyframe
            {
                T = GetDouble(k, "t", 0),
                Expression = GetStrOrNull(k, "expression")
            };
            if (k.TryGetProperty("bones", out var bEl) && bEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var bp in bEl.EnumerateObject())
                {
                    var d = bp.Value;
                    kf.Bones[bp.Name] = new BonePoseDelta
                    {
                        X = GetNullableDouble(d, "x"),
                        Y = GetNullableDouble(d, "y"),
                        RotationDeg = GetNullableDouble(d, "rotationDeg"),
                        ScaleX = GetNullableDouble(d, "scaleX"),
                        ScaleY = GetNullableDouble(d, "scaleY")
                    };
                }
            }
            list.Add(kf);
        }
        return list;
    }

    public static AppSettings ParseSettings(string json)
    {
        using var doc = JsonDocument.Parse(json, DocOptions);
        var r = doc.RootElement;
        var s = new AppSettings
        {
            SkinId = GetStr(r, "skinId", "snowball"),
            Enabled = GetBool(r, "enabled", true),
            CursorMode = GetStr(r, "cursorMode", "companion"),
            DisplaySizePx = GetInt(r, "displaySizePx", 64),
            SoundEnabled = GetBool(r, "soundEnabled", true),
            Volume = GetDouble(r, "volume", 0.8),
            Language = GetStr(r, "language", "vi"),
            Pointer = GetStr(r, "pointer", "default"),
            CustomPointerPath = GetStr(r, "customPointerPath", ""),
            LaserTrail = GetBool(r, "laserTrail", true),
            ToyReaction = GetBool(r, "toyReaction", true),
            Opacity = GetDouble(r, "opacity", 1.0),
            HideFromCapture = GetBool(r, "hideFromCapture", false),
            HideOnFullscreen = GetBool(r, "hideOnFullscreen", true),
            FadeWhileTyping = GetBool(r, "fadeWhileTyping", true),
            ReactToSystem = GetBool(r, "reactToSystem", true),
            AllowSleep = GetBool(r, "allowSleep", true),
            ReducedMotion = GetBool(r, "reducedMotion", Native.DesktopSense.SystemReducedMotion())
        };
        s.Normalize();
        return s;
    }

    public static string WriteSettings(AppSettings s)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("skinId", s.SkinId);
            w.WriteBoolean("enabled", s.Enabled);
            w.WriteString("cursorMode", s.CursorMode);
            w.WriteNumber("displaySizePx", s.DisplaySizePx);
            w.WriteBoolean("soundEnabled", s.SoundEnabled);
            w.WriteNumber("volume", s.Volume);
            w.WriteString("language", s.Language);
            w.WriteString("pointer", s.Pointer);
            w.WriteString("customPointerPath", s.CustomPointerPath);
            w.WriteBoolean("laserTrail", s.LaserTrail);
            w.WriteBoolean("toyReaction", s.ToyReaction);
            w.WriteNumber("opacity", s.Opacity);
            w.WriteBoolean("hideFromCapture", s.HideFromCapture);
            w.WriteBoolean("hideOnFullscreen", s.HideOnFullscreen);
            w.WriteBoolean("fadeWhileTyping", s.FadeWhileTyping);
            w.WriteBoolean("reactToSystem", s.ReactToSystem);
            w.WriteBoolean("allowSleep", s.AllowSleep);
            w.WriteBoolean("reducedMotion", s.ReducedMotion);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public static CursorLockPayload? ParseLock(string json)
    {
        using var doc = JsonDocument.Parse(json, DocOptions);
        var r = doc.RootElement;
        int pid = GetInt(r, "pid", 0);
        string sid = GetStr(r, "sessionId", "");
        string created = GetStr(r, "createdUtc", "");
        return pid > 0 ? new CursorLockPayload(pid, sid, created) : null;
    }

    public static string WriteLock(CursorLockPayload payload)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteNumber("pid", payload.Pid);
            w.WriteString("sessionId", payload.SessionId);
            w.WriteString("createdUtc", payload.CreatedUtc);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static LocalizedText ParseLocalizedText(JsonElement el)
    {
        var map = new LocalizedText();
        if (el.ValueKind != JsonValueKind.Object) return map;
        foreach (var p in el.EnumerateObject())
        {
            if (p.Value.ValueKind == JsonValueKind.String)
                map[p.Name] = p.Value.GetString() ?? "";
        }
        return map;
    }

    private static LocalizedLines ParseLocalizedLines(JsonElement el)
    {
        var map = new LocalizedLines();
        if (el.ValueKind != JsonValueKind.Object) return map;
        foreach (var p in el.EnumerateObject())
        {
            if (p.Value.ValueKind != JsonValueKind.Array) continue;
            var list = new List<string>();
            foreach (var item in p.Value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                    list.Add(item.GetString() ?? "");
            }
            map[p.Name] = list;
        }
        return map;
    }

    private static Vec2 ParseVec2(JsonElement el, double defX, double defY) => new()
    {
        X = GetDouble(el, "x", defX),
        Y = GetDouble(el, "y", defY)
    };

    private static string GetStr(JsonElement el, string prop, string def) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? def) : def;

    private static string? GetStrOrNull(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int GetInt(JsonElement el, string prop, int def) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : def;

    private static int? GetNullableInt(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

    private static double GetDouble(JsonElement el, string prop, double def) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : def;

    private static double? GetNullableDouble(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static bool GetBool(JsonElement el, string prop, bool def) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : def;
}
