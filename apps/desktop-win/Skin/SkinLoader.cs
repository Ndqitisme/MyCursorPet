using System.IO.Compression;
using System.Text;
using MyCursorPet.Core;
using MyCursorPet.Native;

namespace MyCursorPet.Skin;

/// <summary>
/// Discovers, validates, imports (.petpack ZIP), and loads MyCursorPet skins
/// from %APPDATA%\MyCursorPet\skins\, exe-adjacent skins\, and project root skins\.
/// Memory-disciplined: scans lightweight metadata only and loads only one active skin's bitmaps.
/// </summary>
public sealed class SkinLoader : IDisposable
{
    // Atlases are stream-downscaled with ~1.20x linear detail headroom (1.45) via exact area-weighted
    // box resampling, sharing a combined pixel budget across main + acts so every skin at 64/96/128px
    // stays crisp while Peak WorkingSet stays comfortably under 39 MB (even after Segoe UI font load).
    private const double AtlasDetail = 1.45;
    private const long MinAtlasPixels = 450_000L;
    private const long MaxTotalAtlasPixels = 1_520_000L;

    private McpkSkinArchive? _bundledArchive;
    private bool _archiveProbed;

    /// <summary>Largest side of the pet in physical pixels; set before LoadSkin.</summary>
    public double TargetPetPx { get; set; } = 64.0;
    private const int MaxManifestBytes = 2 * 1024 * 1024;       // 2 MB hard cap for manifest.json (anti ZIP-bomb)
    private const long MaxSingleFileBytes = 32L * 1024 * 1024;  // 32 MB hard cap per extracted entry
    private const long MaxArchiveBytes = 128L * 1024 * 1024;    // 128 MB total decompressed cap
    private const int MaxArchiveFiles = 512;

    public static string UserSkinsDirectory
    {
        get
        {
            string appData = Environment.GetEnvironmentVariable("APPDATA")
                ?? Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? AppContext.BaseDirectory, "AppData", "Roaming");
            string dir = Path.Combine(appData, "MyCursorPet", "skins");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static bool IsValidSkinId(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length < 2 || id.Length > 48)
            return false;
        bool prevDash = true;
        foreach (char c in id)
        {
            if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
            {
                prevDash = false;
            }
            else if (c == '-' && !prevDash)
            {
                prevDash = true;
            }
            else
            {
                return false;
            }
        }
        return !prevDash;
    }

    private McpkSkinArchive? EnsureBundledArchive()
    {
        if (_archiveProbed)
            return _bundledArchive;
        _archiveProbed = true;

        string? exeDir = Path.GetDirectoryName(Environment.ProcessPath);
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "skins.mcpk"),
            string.IsNullOrEmpty(exeDir) ? "" : Path.Combine(exeDir, "skins.mcpk")
        ];
        foreach (string path in candidates)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
            var opened = McpkSkinArchive.TryOpen(path);
            if (opened is not null)
            {
                _bundledArchive = opened;
                return _bundledArchive;
            }
        }
        return null;
    }

    public IReadOnlyList<string> GetSearchDirectories(bool includeDevAncestors = true)
    {
        var dirs = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string full = Path.GetFullPath(path);
                if (Directory.Exists(full) && seen.Add(full))
                    dirs.Add(full);
            }
            catch { }
        }

        // 1. User AppData skins (imported .petpack and overrides)
        TryAdd(UserSkinsDirectory);

        // 2. Adjacent to executable (and single-file base dir)
        TryAdd(Path.Combine(AppContext.BaseDirectory, "skins"));
        string? exeDir = Path.GetDirectoryName(Environment.ProcessPath);
        if (!string.IsNullOrEmpty(exeDir))
            TryAdd(Path.Combine(exeDir, "skins"));

        // 3. Walk up from current directory and executable directory (dev repo layout)
        if (includeDevAncestors)
        {
            string[] roots = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
            foreach (var start in roots)
            {
                var cur = new DirectoryInfo(start);
                for (int depth = 0; depth < 7 && cur is not null; depth++)
                {
                    TryAdd(Path.Combine(cur.FullName, "skins"));
                    cur = cur.Parent;
                }
            }
        }

        return dirs;
    }

    public List<SkinDescriptor> DiscoverSkins()
    {
        var byId = new Dictionary<string, SkinDescriptor>(StringComparer.OrdinalIgnoreCase);
        var archive = EnsureBundledArchive();

        // Priority 1 & 2: User AppData skins & exe-adjacent skins (always override bundled pack)
        ScanDirectories(GetSearchDirectories(includeDevAncestors: archive is null), byId);

        // Priority 3: Built-in bundled skins.mcpk (zero manual copy required)
        if (archive is not null)
        {
            foreach (var desc in archive.Descriptors)
            {
                if (!byId.ContainsKey(desc.Id))
                    byId[desc.Id] = desc;
            }
        }

        // Order: snowball first, then alphabetical (avoid System.Linq load)
        var list = new List<SkinDescriptor>(byId.Values);
        list.Sort((a, b) =>
        {
            bool aSnow = string.Equals(a.Id, "snowball", StringComparison.OrdinalIgnoreCase);
            bool bSnow = string.Equals(b.Id, "snowball", StringComparison.OrdinalIgnoreCase);
            if (aSnow != bSnow) return aSnow ? -1 : 1;
            return StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id);
        });
        return list;
    }

    private void ScanDirectories(IReadOnlyList<string> dirs, Dictionary<string, SkinDescriptor> byId)
    {
        foreach (string root in dirs)
        {
            // Auto-extract any .petpack files placed in a skins/ folder into UserSkinsDirectory
            try
            {
                foreach (string packFile in Directory.EnumerateFiles(root, "*.petpack", SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        ImportPetPack(packFile, overwriteExisting: false);
                    }
                    catch
                    {
                        // Ignore invalid pack during passive discovery
                    }
                }
            }
            catch { }

            // Scan skin subfolders
            IEnumerable<string> subDirs;
            try
            {
                subDirs = Directory.EnumerateDirectories(root);
            }
            catch
            {
                continue;
            }

            foreach (string subDir in subDirs)
            {
                string folderName = Path.GetFileName(subDir);
                if (folderName.StartsWith('.')) continue;

                string manifestPath = Path.Combine(subDir, "manifest.json");
                if (File.Exists(manifestPath))
                {
                    try
                    {
                        var summary = SkinJsonParser.ParseManifestSummary(manifestPath, subDir);
                        if (summary is not null && !byId.ContainsKey(summary.Id))
                            byId[summary.Id] = summary;
                    }
                    catch
                    {
                        // Skip malformed manifest
                    }
                }
                else if (HasPhase0Assets(subDir) && IsValidSkinId(folderName) && !byId.ContainsKey(folderName))
                {
                    // Phase 0 compatibility (real processed Snowball images & sounds before full manifest lands)
                    var name = new LocalizedText
                    {
                        ["vi"] = folderName == "snowball" ? "Snowball (Thỏ Đại Ca)" : folderName,
                        ["en"] = folderName == "snowball" ? "Snowball" : folderName
                    };
                    var desc = new LocalizedText
                    {
                        ["vi"] = "Gói skin Snowball (tài sản Phase 0)",
                        ["en"] = "Snowball skin pack (Phase 0 assets)"
                    };
                    byId[folderName] = new SkinDescriptor(folderName, subDir, name, desc, IsPhase0Fallback: true);
                }
            }
        }
    }

    /// <summary>
    /// Safely validates and extracts a `.petpack` ZIP archive into `%APPDATA%\MyCursorPet\skins\&lt;id&gt;\`
    /// with strict Zip-Slip path traversal prevention.
    /// </summary>
    public SkinDescriptor ImportPetPack(string petpackPath, bool overwriteExisting = true)
    {
        if (!File.Exists(petpackPath))
            throw new FileNotFoundException("Skin pack file not found.", petpackPath);

        using var archive = ZipFile.OpenRead(petpackPath);

        // Locate manifest.json either at archive root or 1 folder deep
        ZipArchiveEntry? manifestEntry = null;
        string stripPrefix = "";

        foreach (var entry in archive.Entries)
        {
            string norm = entry.FullName.Replace('\\', '/');
            ValidateZipEntryPath(norm);

            if (norm.Equals("manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                manifestEntry = entry;
                stripPrefix = "";
                break;
            }
            if (norm.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                int slashIdx = norm.IndexOf('/');
                if (slashIdx > 0 && norm.IndexOf('/', slashIdx + 1) < 0)
                {
                    manifestEntry = entry;
                    stripPrefix = norm[..(slashIdx + 1)];
                }
            }
        }

        if (manifestEntry is null)
            throw new InvalidDataException("Invalid .petpack: missing manifest.json.");

        SkinManifest manifest;
        using (var manifestStream = manifestEntry.Open())
        {
            string manifestJson = ReadUtf8Bounded(manifestStream, MaxManifestBytes);
            manifest = SkinJsonParser.ParseManifest(manifestJson);
        }

        if (!IsValidSkinId(manifest.Id))
            throw new InvalidDataException("Invalid .petpack: manifest.json missing valid kebab-case 'id'.");

        string destDir = Path.Combine(UserSkinsDirectory, manifest.Id);
        if (Directory.Exists(destDir) && !overwriteExisting)
        {
            return new SkinDescriptor(manifest.Id, destDir, manifest.Name, manifest.Description, false);
        }

        string stagingDir = Path.Combine(UserSkinsDirectory, $".staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDir);

        try
        {
            string stagingFullRoot = Path.GetFullPath(stagingDir) + Path.DirectorySeparatorChar;
            long totalExtractedBytes = 0;
            int extractedFiles = 0;
            byte[] copyBuf = new byte[16384];

            foreach (var entry in archive.Entries)
            {
                string norm = entry.FullName.Replace('\\', '/');
                ValidateZipEntryPath(norm);

                if (!string.IsNullOrEmpty(stripPrefix))
                {
                    if (!norm.StartsWith(stripPrefix, StringComparison.OrdinalIgnoreCase))
                        continue;
                    norm = norm[stripPrefix.Length..];
                }

                if (string.IsNullOrWhiteSpace(norm) || norm.EndsWith('/'))
                    continue;

                if (++extractedFiles > MaxArchiveFiles)
                    throw new InvalidDataException($"Archive exceeds safe file count limit ({MaxArchiveFiles}).");

                string relOsPath = norm.Replace('/', Path.DirectorySeparatorChar);
                string targetFullPath = Path.GetFullPath(Path.Combine(stagingDir, relOsPath));
                if (!targetFullPath.StartsWith(stagingFullRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Zip-Slip path traversal blocked: {entry.FullName}");

                string? targetParent = Path.GetDirectoryName(targetFullPath);
                if (!string.IsNullOrEmpty(targetParent))
                    Directory.CreateDirectory(targetParent);

                // Count ACTUAL bytes decompressed from the stream (never trust spoofable ZIP header entry.Length)
                long entryBytes = 0;
                long entryLimit = norm.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)
                    ? MaxManifestBytes
                    : MaxSingleFileBytes;

                using var src = entry.Open();
                using var dst = File.Create(targetFullPath);
                int read;
                while ((read = src.Read(copyBuf, 0, copyBuf.Length)) > 0)
                {
                    entryBytes += read;
                    totalExtractedBytes += read;
                    if (entryBytes > entryLimit)
                        throw new InvalidDataException($"Archive entry '{norm}' exceeds safe decompressed size limit ({entryLimit} bytes).");
                    if (totalExtractedBytes > MaxArchiveBytes)
                        throw new InvalidDataException("Archive exceeds safe decompressed size limit (128 MB).");
                    dst.Write(copyBuf, 0, read);
                }
            }

            // A pack whose pictures cannot be read must not replace a working one.
            using (var probe = LoadSkin(new SkinDescriptor(manifest.Id, stagingDir, manifest.Name, manifest.Description, false)))
            {
                bool hasAtlas = TryResolveSafePath(stagingDir, manifest.AtlasPath, out string atlasJson) && File.Exists(atlasJson);
                if (probe.IsFallbackVectorOnly || (hasAtlas && probe.AtlasBitmap is null))
                    throw new InvalidDataException("Invalid .petpack: the atlas picture is missing or damaged.");
            }

            // Atomic rollback-safe swap: move old -> .bak, move staging -> dest, only then delete .bak
            string? backupDir = null;
            if (Directory.Exists(destDir))
            {
                backupDir = Path.Combine(UserSkinsDirectory, $".bak-{manifest.Id}-{Guid.NewGuid():N}");
                Directory.Move(destDir, backupDir);
            }

            try
            {
                Directory.Move(stagingDir, destDir);
            }
            catch
            {
                if (backupDir is not null && Directory.Exists(backupDir) && !Directory.Exists(destDir))
                {
                    try { Directory.Move(backupDir, destDir); } catch { }
                }
                throw;
            }

            if (backupDir is not null && Directory.Exists(backupDir))
            {
                try { Directory.Delete(backupDir, recursive: true); } catch { }
            }

            return new SkinDescriptor(manifest.Id, destDir, manifest.Name, manifest.Description, false);
        }
        catch
        {
            try
            {
                if (Directory.Exists(stagingDir))
                    Directory.Delete(stagingDir, recursive: true);
            }
            catch { }
            throw;
        }
    }

    public LoadedSkin LoadSkin(SkinDescriptor descriptor)
    {
        if (descriptor.DirectoryPath.StartsWith(McpkSkinArchive.ArchivePrefix, StringComparison.Ordinal))
            return LoadArchivedSkin(descriptor);

        if (descriptor.IsPhase0Fallback)
            return LoadPhase0Skin(descriptor);

        string manifestPath = Path.Combine(descriptor.DirectoryPath, "manifest.json");
        var manifest = SkinJsonParser.ParseManifest(File.ReadAllText(manifestPath));

        // 1. Load Atlas & Acts Atlas under a shared total pixel budget so combined RAM stays < 40 MB
        string atlasRel = string.IsNullOrWhiteSpace(manifest.AtlasPath) ? "atlas/atlas.json" : manifest.AtlasPath;
        var (atlas, atlasPngPath) = TryParseAtlasMetadata(descriptor.DirectoryPath, atlasRel);
        var (actsAtlas, actsPngPath) = atlasPngPath is not null && !string.IsNullOrWhiteSpace(manifest.ActsAtlasPath)
            ? TryParseAtlasMetadata(descriptor.DirectoryPath, manifest.ActsAtlasPath)
            : (null, null);

        long mainWanted = ComputeDesiredAtlasPixels(atlas);
        long actsWanted = actsPngPath is not null ? ComputeDesiredAtlasPixels(actsAtlas) : 0;
        long totalWanted = mainWanted + actsWanted;
        long mainBudget = mainWanted;
        long actsBudget = actsWanted;
        if (totalWanted > MaxTotalAtlasPixels)
        {
            double ratio = (double)MaxTotalAtlasPixels / totalWanted;
            mainBudget = Math.Max(MinAtlasPixels / 2, (long)(mainWanted * ratio));
            actsBudget = actsWanted > 0 ? Math.Max(MinAtlasPixels / 2, MaxTotalAtlasPixels - mainBudget) : 0;
        }

        var (atlasBmp, atlasScaleX, atlasScaleY) = DecodeAtlasImage(atlasPngPath, mainBudget);
        var (actsBmp, actsScaleX, actsScaleY) = atlasBmp is not null
            ? DecodeAtlasImage(actsPngPath, actsBudget)
            : (null, 1.0, 1.0);

        var actDurations = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (id, clip) in manifest.Acts)
        {
            if (clip.Fps > 0 && actsBmp is not null && actsAtlas!.Frames.TryGetValue(id, out var views) &&
                views.TryGetValue(Core.PetDirections.S, out var front) && front.Count > 0)
                actDurations[id] = clip.FrameCount / clip.Fps * 1000.0;
        }

        // 2. Load Rig ONLY if atlas is missing or doesn't cover all manifest animations
        bool atlasCoversAllStates = atlas is not null && atlasBmp is not null;
        if (atlasCoversAllStates)
        {
            foreach (string st in manifest.Animations.Keys)
            {
                if (!atlas!.Frames.ContainsKey(st))
                {
                    atlasCoversAllStates = false;
                    break;
                }
            }
        }

        SkinRig? rig = null;
        var rigImages = new Dictionary<string, PArgbImage>(StringComparer.OrdinalIgnoreCase);
        string rigRel = string.IsNullOrWhiteSpace(manifest.RigPath) ? "rig/rig.json" : manifest.RigPath;
        if (!atlasCoversAllStates && TryResolveSafePath(descriptor.DirectoryPath, rigRel, out string rigJsonPath) && File.Exists(rigJsonPath))
        {
            try
            {
                using (var fs = File.OpenRead(rigJsonPath))
                    rig = SkinJsonParser.ParseRig(fs);
                if (rig is not null)
                {
                    string rigDir = Path.GetDirectoryName(rigJsonPath) ?? descriptor.DirectoryPath;
                    LoadRigPartImages(descriptor.DirectoryPath, rigDir, rig, rigImages);
                }
            }
            catch
            {
                rig = null;
                foreach (var b in rigImages.Values) b.Dispose();
                rigImages.Clear();
            }
        }

        // 3. Load Prop sprite
        PArgbImage? propBmp = null;
        if (manifest.Prop is not null && !string.IsNullOrWhiteSpace(manifest.Prop.Sprite) &&
            TryResolveSafePath(descriptor.DirectoryPath, manifest.Prop.Sprite, out string propPath) &&
            File.Exists(propPath))
        {
            try
            {
                (propBmp, _) = LoadPremultipliedBitmap(propPath, 128L * 128L);
            }
            catch { }
        }

        // 4. Resolve Sound paths
        var resolvedSounds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (cue, relSound) in manifest.Sounds)
        {
            if (TryResolveSafePath(descriptor.DirectoryPath, relSound, out string soundPath) && File.Exists(soundPath))
                resolvedSounds[cue] = soundPath;
        }

        var loaded = new LoadedSkin
        {
            Manifest = manifest,
            DirectoryPath = descriptor.DirectoryPath,
            IsFallbackVectorOnly = atlasBmp is null && rigImages.Count == 0,
            IsPhase0Fallback = false,
            Atlas = atlas,
            AtlasBitmap = atlasBmp,
            AtlasImageScaleX = atlasScaleX,
            AtlasImageScaleY = atlasScaleY,
            ActsAtlas = actsAtlas,
            ActsBitmap = actsBmp,
            ActsImageScaleX = actsScaleX,
            ActsImageScaleY = actsScaleY,
            ActDurations = actDurations,
            Rig = rig,
            RigImages = rigImages,
            PropBitmap = propBmp,
            ResolvedSoundPaths = resolvedSounds
        };

        // Reclaim short-lived PNG decompression & JSON parsing buffers immediately after skin load
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        return loaded;
    }

    private LoadedSkin LoadArchivedSkin(SkinDescriptor descriptor)
    {
        var archive = EnsureBundledArchive()
            ?? throw new FileNotFoundException("Built-in skin archive skins.mcpk is unavailable.");

        string skinId = descriptor.Id;
        string manifestJson = archive.ReadUtf8Text(skinId, "manifest.json")
            ?? throw new InvalidDataException($"Bundled skin '{skinId}' is missing manifest.json.");
        var manifest = SkinJsonParser.ParseManifest(manifestJson);

        static string CombineRel(string baseJsonRel, string fileName)
        {
            string norm = baseJsonRel.Replace('\\', '/');
            int slash = norm.LastIndexOf('/');
            return slash >= 0 ? norm[..(slash + 1)] + fileName : fileName;
        }

        SkinAtlas? atlas = null;
        PArgbImage? atlasBmp = null;
        double atlasScaleX = 1.0, atlasScaleY = 1.0;

        string atlasRel = string.IsNullOrWhiteSpace(manifest.AtlasPath) ? "atlas/atlas.json" : manifest.AtlasPath;
        if (archive.TryGetEntryBytes(skinId, atlasRel, out var atlasJsonBytes, out _))
        {
            using var ms = new MemoryStream(atlasJsonBytes, writable: false);
            atlas = SkinJsonParser.ParseAtlas(ms);
            if (!string.IsNullOrWhiteSpace(atlas.ImagePng))
            {
                string imgRel = CombineRel(atlasRel, atlas.ImagePng);
                atlasBmp = archive.LoadImage(skinId, imgRel);
                if (atlasBmp is not null && atlas.AtlasWidth > 0 && atlas.AtlasHeight > 0)
                {
                    atlasScaleX = (double)atlasBmp.Width / atlas.AtlasWidth;
                    atlasScaleY = (double)atlasBmp.Height / atlas.AtlasHeight;
                }
            }
        }

        SkinAtlas? actsAtlas = null;
        PArgbImage? actsBmp = null;
        double actsScaleX = 1.0, actsScaleY = 1.0;
        if (atlasBmp is not null && !string.IsNullOrWhiteSpace(manifest.ActsAtlasPath) &&
            archive.TryGetEntryBytes(skinId, manifest.ActsAtlasPath, out var actsJsonBytes, out _))
        {
            using var ms = new MemoryStream(actsJsonBytes, writable: false);
            actsAtlas = SkinJsonParser.ParseAtlas(ms);
            if (!string.IsNullOrWhiteSpace(actsAtlas.ImagePng))
            {
                string actsImgRel = CombineRel(manifest.ActsAtlasPath, actsAtlas.ImagePng);
                actsBmp = archive.LoadImage(skinId, actsImgRel);
                if (actsBmp is not null && actsAtlas.AtlasWidth > 0 && actsAtlas.AtlasHeight > 0)
                {
                    actsScaleX = (double)actsBmp.Width / actsAtlas.AtlasWidth;
                    actsScaleY = (double)actsBmp.Height / actsAtlas.AtlasHeight;
                }
            }
        }

        var actDurations = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (id, clip) in manifest.Acts)
        {
            if (clip.Fps > 0 && actsBmp is not null && actsAtlas!.Frames.TryGetValue(id, out var views) &&
                views.TryGetValue(Core.PetDirections.S, out var front) && front.Count > 0)
                actDurations[id] = clip.FrameCount / clip.Fps * 1000.0;
        }

        PArgbImage? propBmp = null;
        if (manifest.Prop is not null && !string.IsNullOrWhiteSpace(manifest.Prop.Sprite))
        {
            try { propBmp = archive.LoadImage(skinId, manifest.Prop.Sprite); }
            catch { }
        }

        var resolvedSoundBytes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (cue, relSound) in manifest.Sounds)
        {
            try
            {
                byte[]? wav = archive.LoadWavBytes(skinId, relSound);
                if (wav is not null)
                    resolvedSoundBytes[cue] = wav;
            }
            catch { }
        }

        var loaded = new LoadedSkin
        {
            Manifest = manifest,
            DirectoryPath = descriptor.DirectoryPath,
            IsFallbackVectorOnly = atlasBmp is null,
            IsPhase0Fallback = false,
            Atlas = atlas,
            AtlasBitmap = atlasBmp,
            AtlasImageScaleX = atlasScaleX,
            AtlasImageScaleY = atlasScaleY,
            ActsAtlas = actsAtlas,
            ActsBitmap = actsBmp,
            ActsImageScaleX = actsScaleX,
            ActsImageScaleY = actsScaleY,
            ActDurations = actDurations,
            PropBitmap = propBmp,
            ResolvedSoundBytes = resolvedSoundBytes
        };

        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        return loaded;
    }

    public void Dispose()
    {
        _bundledArchive?.Dispose();
        _bundledArchive = null;
    }

    private static (SkinAtlas? Atlas, string? PngPath) TryParseAtlasMetadata(string skinDir, string jsonRel)
    {
        if (!TryResolveSafePath(skinDir, jsonRel, out string jsonPath) || !File.Exists(jsonPath))
            return (null, null);
        try
        {
            SkinAtlas atlas;
            using (var fs = File.OpenRead(jsonPath))
                atlas = SkinJsonParser.ParseAtlas(fs);
            string atlasDir = Path.GetDirectoryName(jsonPath) ?? skinDir;
            if (string.IsNullOrWhiteSpace(atlas.ImagePng) ||
                !TryResolveSafePath(atlasDir, atlas.ImagePng, out string pngPath) || !File.Exists(pngPath))
                return (atlas, null);
            return (atlas, pngPath);
        }
        catch
        {
            return (null, null);
        }
    }

    private long ComputeDesiredAtlasPixels(SkinAtlas? atlas)
    {
        if (atlas is null || atlas.AtlasWidth <= 0 || atlas.AtlasHeight <= 0)
            return 0;
        long nativePixels = (long)atlas.AtlasWidth * atlas.AtlasHeight;
        double shrink = TargetPetPx / Math.Max(1, Math.Max(atlas.FrameWidth, atlas.FrameHeight));
        long wanted = (long)(nativePixels * shrink * shrink * AtlasDetail);
        return Math.Min(nativePixels, Math.Max(MinAtlasPixels, wanted));
    }

    private static (PArgbImage? Image, double ScaleX, double ScaleY) DecodeAtlasImage(string? pngPath, long maxPixels)
    {
        if (string.IsNullOrWhiteSpace(pngPath) || maxPixels <= 0)
            return (null, 1.0, 1.0);
        try
        {
            var (image, sx, sy) = StreamingPngLoader.LoadPremultipliedXY(pngPath, maxPixels);
            return (image, sx, sy);
        }
        catch
        {
            return (null, 1.0, 1.0);
        }
    }

    public LoadedSkin CreateBuiltInFallbackSkin()
    {
        var manifest = CreateDefaultSnowballManifest();
        return new LoadedSkin
        {
            Manifest = manifest,
            DirectoryPath = AppContext.BaseDirectory,
            IsFallbackVectorOnly = true,
            IsPhase0Fallback = false
        };
    }

    private static LoadedSkin LoadPhase0Skin(SkinDescriptor descriptor)
    {
        var manifest = CreateDefaultSnowballManifest();
        manifest.Id = descriptor.Id;
        manifest.Name = descriptor.Name;
        manifest.Description = descriptor.Description;

        var phase0Bitmaps = new Dictionary<string, PArgbImage>(StringComparer.OrdinalIgnoreCase);
        string processedDir = Path.Combine(descriptor.DirectoryPath, "processed");
        if (Directory.Exists(processedDir))
        {
            foreach (string key in new[] { "master_idle", "rage_left_paw", "loading_dumbbell", "carrot_prop" })
            {
                string file = Path.Combine(processedDir, key + ".png");
                if (File.Exists(file))
                {
                    try
                    {
                        var (bmp, _) = LoadPremultipliedBitmap(file, 256L * 256L);
                        phase0Bitmaps[key] = bmp;
                    }
                    catch { }
                }
            }
        }

        PArgbImage? propBmp = null;
        if (phase0Bitmaps.TryGetValue("carrot_prop", out var carrot))
        {
            propBmp = carrot.Clone();
        }

        // Map Phase 0 WAV sounds cleanly
        var soundCandidates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["voice"] = "sounds/voice_fluffy.wav",
            ["left_paw"] = "sounds/paw_tap.wav",
            ["right_paw"] = "sounds/paw_tap.wav",
            ["both_paws"] = "sounds/voice_rage.wav",
            ["purr_turn"] = "sounds/voice_fluffy.wav",
            ["spin_fall"] = "sounds/spin_dizzy.wav",
            ["roll"] = "sounds/hop.wav",
            ["sleep"] = "sounds/sleep_zzz.wav",
            ["wake_up"] = "sounds/hop.wav",
            ["drag_toy"] = "sounds/carrot_crunch.wav",
            ["loading"] = "sounds/dumbbell_clink.wav",
            ["step"] = "sounds/hop.wav"
        };

        var resolvedSounds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (cue, rel) in soundCandidates)
        {
            if (TryResolveSafePath(descriptor.DirectoryPath, rel, out string full) && File.Exists(full))
                resolvedSounds[cue] = full;
        }

        return new LoadedSkin
        {
            Manifest = manifest,
            DirectoryPath = descriptor.DirectoryPath,
            IsFallbackVectorOnly = phase0Bitmaps.Count == 0,
            IsPhase0Fallback = true,
            Phase0Bitmaps = phase0Bitmaps,
            PropBitmap = propBmp,
            ResolvedSoundPaths = resolvedSounds
        };
    }

    private static void LoadRigPartImages(string skinDir, string rigDir, SkinRig rig, Dictionary<string, PArgbImage> cache)
    {
        void TryLoad(string? relPath)
        {
            if (string.IsNullOrWhiteSpace(relPath) || cache.ContainsKey(relPath))
                return;

            string? resolved = null;
            if (TryResolveSafePath(rigDir, relPath, out string p1) && File.Exists(p1))
                resolved = p1;
            else if (TryResolveSafePath(skinDir, relPath, out string p2) && File.Exists(p2))
                resolved = p2;

            if (resolved is not null)
            {
                try
                {
                    var (bmp, _) = LoadPremultipliedBitmap(resolved, 256L * 256L);
                    cache[relPath] = bmp;
                }
                catch { }
            }
        }

        foreach (var part in rig.Parts)
        {
            TryLoad(part.Image);
            if (part.ImagesByView is not null)
            {
                foreach (var img in part.ImagesByView.Values)
                    TryLoad(img);
            }
        }

        foreach (var expr in rig.Expressions.Values)
        {
            TryLoad(expr.OverlayImage);
        }
    }

    private static (PArgbImage Image, double Scale) LoadPremultipliedBitmap(string filePath, long maxPixels)
    {
        return StreamingPngLoader.LoadPremultiplied(filePath, maxPixels);
    }

    private static bool HasPhase0Assets(string dir) =>
        File.Exists(Path.Combine(dir, "processed", "master_idle.png")) ||
        File.Exists(Path.Combine(dir, "atlas", "phase0_atlas.png"));

    public static bool TryResolveSafePath(string rootDir, string relativePath, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(relativePath))
            return false;

        string norm = relativePath.Replace('\\', '/');
        if (norm.StartsWith('/') || norm.Contains(':') || HasParentSegment(norm))
            return false;

        try
        {
            string rootFull = Path.GetFullPath(rootDir);
            if (!rootFull.EndsWith(Path.DirectorySeparatorChar))
                rootFull += Path.DirectorySeparatorChar;

            string candidate = Path.GetFullPath(Path.Combine(rootFull, norm.Replace('/', Path.DirectorySeparatorChar)));
            if (!candidate.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                return false;

            fullPath = candidate;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void ValidateZipEntryPath(string normalizedEntry)
    {
        if (string.IsNullOrEmpty(normalizedEntry)) return;
        if (normalizedEntry.StartsWith('/') || normalizedEntry.Contains(':'))
            throw new InvalidDataException($"Absolute path not allowed in .petpack: {normalizedEntry}");
        if (HasParentSegment(normalizedEntry))
            throw new InvalidDataException($"Path traversal '..' not allowed in .petpack: {normalizedEntry}");
    }

    private static string ReadUtf8Bounded(Stream stream, int maxBytes)
    {
        byte[] chunk = new byte[8192];
        using var ms = new MemoryStream(Math.Min(maxBytes, 16384));
        int totalRead = 0;
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            totalRead += read;
            if (totalRead > maxBytes)
                throw new InvalidDataException($"manifest.json exceeds safe decompressed size limit ({maxBytes} bytes).");
            ms.Write(chunk, 0, read);
        }
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    private static bool HasParentSegment(string normPath)
    {
        foreach (string seg in normPath.Split('/'))
        {
            if (seg == "..") return true;
        }
        return false;
    }

    private static SkinManifest CreateDefaultSnowballManifest()
    {
        var manifest = new SkinManifest
        {
            Id = "snowball",
            Version = "1.0.0",
            Name = new LocalizedText { ["vi"] = "Snowball (Thỏ Đại Ca)", ["en"] = "Snowball" },
            Description = new LocalizedText
            {
                ["vi"] = "Thỏ trắng xù hai mặt: ngây thơ long lanh và đại ca gầm rú.",
                ["en"] = "Fluffy white bunny with innocent charm and chaotic boss energy."
            },
            DefaultMode = "companion",
            CompanionOffsetPx = new Vec2 { X = 30, Y = 4 },
            HotspotAnchor = new Vec2 { X = 0.5, Y = 0.875 },
            DisplaySizePx = 64,
            VolumeScale = 0.85,
            SpeechLines = new LocalizedLines
            {
                ["vi"] = ["XÙ BÔNG ĐÂY!", "GRRR!", "CÀ RỐT ĐÂU!"],
                ["en"] = ["FLUFFY!", "GRRR!", "CARROT!"]
            }
        };

        foreach (string st in PetStateIds.All)
        {
            manifest.Animations[st] = new AnimationSpec
            {
                Mode = "sheet",
                Fps = 16,
                Loop = st is PetStateIds.Idle or PetStateIds.Walk or PetStateIds.Run or PetStateIds.Sit
                    or PetStateIds.Loading or PetStateIds.LieDown or PetStateIds.Sleep or PetStateIds.DragToy or PetStateIds.Roll,
                FrameCount = 1,
                Directional = st is PetStateIds.Idle or PetStateIds.Walk or PetStateIds.Run or PetStateIds.DragToy
            };
        }

        return manifest;
    }
}
