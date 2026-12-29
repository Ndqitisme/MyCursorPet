using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// Tier 2 Offline Neural OCR (Manual Drop-In Companion Pack):
// - Zero compile-time external DLL dependencies; keeps MyCursorPet.exe ~2 MB lightweight.
// - Zero automatic background downloads; scans <AppDir>\ocr\ then %LocalAppData%\MyCursorPet\ocr\.
// - Supports Layout A (ONNX Runtime C-API + DBNet + Dual Recognizer) and Layout B (Tesseract 5 Native).
// - Runs native inference out-of-process (--ocr-worker) over local Named Pipe with parent-PID watchdog
//   and 300s idle exit so host UI stays isolated and RAM returns to 0 when idle.

// ===================== 1. MANUAL DROP-IN PACK LOCATOR & INTEGRITY =====================

public sealed class OcrPackLocator : IOcrPackLocator
{
    public const string FileOnnxRuntimeDll = "onnxruntime.dll";
    public const string FileDbNetDet = "ch_PP-OCRv4_det_infer.onnx";
    public const string FileDbNetDetAlt = "det.onnx";
    public const string FileLatinRecPrimary = "latin_g2.onnx";
    public const string FileLatinRecAlt = "itext-EasyOCR-latin_g2.onnx";
    public const string FileLatinRecShort = "rec_latin.onnx";
    public const string FileLatinDict = "latin_g2_dict.txt";
    public const string FileLatinDictAlt = "latin_dict.txt";
    public const string FileChineseRec = "ch_PP-OCRv4_rec_infer.onnx";
    public const string FileChineseRecAlt = "rec_ch.onnx";
    public const string FileChineseDict = "ppocr_keys_v1.txt";

    public const string FileTesseractPrimary = "tesseract50.dll";
    public const string FileTesseractAlt = "libtesseract-5.dll";
    public const string DirTessdata = "tessdata";
    public const string FileTessVie = "vie.traineddata";
    public const string FileTessChiSim = "chi_sim.traineddata";
    public const string FileTessChiTra = "chi_tra.traineddata";
    public const string FileTessEng = "eng.traineddata";

    public const string FileManifestJson = "manifest.json";
    public const string FileSha256Sums = "sha256sums.txt";

    readonly object sync = new object();
    readonly string portableFolder;
    readonly string localAppDataFolder;
    OcrPackStatus cachedStatus;
    bool hasScanned;

    public OcrPackLocator()
        : this(OcrPackStatus.GetPortableFolderPath(), OcrPackStatus.GetLocalAppDataFolderPath())
    {
    }

    public OcrPackLocator(string portableFolderPath, string localAppDataFolderPath)
    {
        portableFolder = string.IsNullOrWhiteSpace(portableFolderPath)
            ? OcrPackStatus.GetPortableFolderPath()
            : portableFolderPath;
        localAppDataFolder = string.IsNullOrWhiteSpace(localAppDataFolderPath)
            ? OcrPackStatus.GetLocalAppDataFolderPath()
            : localAppDataFolderPath;
    }

    public string PortableFolderPath
    {
        get { return portableFolder; }
    }

    public string LocalAppDataFolderPath
    {
        get { return localAppDataFolder; }
    }

    public OcrPackStatus GetStatus()
    {
        lock (sync)
        {
            if (!hasScanned || cachedStatus == null)
            {
                cachedStatus = ScanInternal();
                hasScanned = true;
            }
            return cachedStatus.Clone();
        }
    }

    public OcrPackStatus Rescan()
    {
        lock (sync)
        {
            cachedStatus = ScanInternal();
            hasScanned = true;
            return cachedStatus.Clone();
        }
    }

    public string EnsureWritableDropFolder()
    {
        if (TryEnsureWritableDirectory(portableFolder))
            return portableFolder;

        if (TryEnsureWritableDirectory(localAppDataFolder))
            return localAppDataFolder;

        return Directory.Exists(portableFolder) ? portableFolder : localAppDataFolder;
    }

    public string OpenOcrFolder()
    {
        string target = EnsureWritableDropFolder();
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + target + "\"");
            psi.UseShellExecute = true;
            using (Process.Start(psi)) { }
        }
        catch (Exception)
        {
            // Explorer launch failure must not crash the caller; return the resolved path.
        }
        return target;
    }

    OcrPackStatus ScanInternal()
    {
        OcrPackInspection portable = InspectDirectory(portableFolder, portableFolder, localAppDataFolder);
        if (portable.Status.IsInstalled)
            return portable.Status;
        if (!string.IsNullOrEmpty(portable.Status.IntegrityError))
            return portable.Status;

        OcrPackInspection local = InspectDirectory(localAppDataFolder, portableFolder, localAppDataFolder);
        if (local.Status.IsInstalled)
            return local.Status;
        if (!string.IsNullOrEmpty(local.Status.IntegrityError))
            return local.Status;

        if (portable.Status.PresentFiles.Count > 0 && portable.Status.PresentFiles.Count >= local.Status.PresentFiles.Count)
            return portable.Status;
        if (local.Status.PresentFiles.Count > 0)
            return local.Status;

        return portable.Status;
    }

    static bool TryEnsureWritableDirectory(string dirPath)
    {
        if (string.IsNullOrWhiteSpace(dirPath)) return false;
        try
        {
            Directory.CreateDirectory(dirPath);
            string probe = Path.Combine(
                dirPath,
                ".ocr_probe_" + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture)
                + "_" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + ".tmp");
            File.WriteAllBytes(probe, new byte[0]);
            File.Delete(probe);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    static bool IsLikelyProtectedInstallPath(string dirPath)
    {
        if (string.IsNullOrWhiteSpace(dirPath)) return true;
        try
        {
            string full = Path.GetFullPath(dirPath);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(pf) && full.StartsWith(pf, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(pf86) && full.StartsWith(pf86, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(win) && full.StartsWith(win, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }

    static bool NonEmptyFileExists(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            FileInfo fi = new FileInfo(path);
            return fi.Length > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal static OcrPackInspection InspectDirectory(string dir, string portablePath, string localAppDataPath)
    {
        OcrPackInspection info = new OcrPackInspection();
        OcrPackStatus st = new OcrPackStatus();
        st.PortableFolderPath = portablePath;
        st.LocalAppDataFolderPath = localAppDataPath;
        st.PreferredDropFolderPath = DeterminePreferredDropPath(portablePath, localAppDataPath);
        st.ActiveBackendName = "Windows OCR (Tier 1)";
        st.SupportsEnglish = true;
        st.LastScannedUtc = DateTime.UtcNow;
        st.HumanGuide = BuildHumanGuide(portablePath, localAppDataPath);
        info.Status = st;
        info.DirectoryPath = dir ?? "";

        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            PopulateDefaultMissingFiles(st);
            return info;
        }

        // Probe Layout A (ONNX Dual Pipeline — canonical names + short aliases)
        string ortDll = Path.Combine(dir, FileOnnxRuntimeDll);
        string detPrimary = Path.Combine(dir, FileDbNetDet);
        string detAlt = Path.Combine(dir, FileDbNetDetAlt);
        string detModel = NonEmptyFileExists(detPrimary) ? detPrimary : (NonEmptyFileExists(detAlt) ? detAlt : "");
        string latinPrimary = Path.Combine(dir, FileLatinRecPrimary);
        string latinAlt = Path.Combine(dir, FileLatinRecAlt);
        string latinShort = Path.Combine(dir, FileLatinRecShort);
        string latinDictPrimary = Path.Combine(dir, FileLatinDict);
        string latinDictAlt = Path.Combine(dir, FileLatinDictAlt);
        string latinDict = NonEmptyFileExists(latinDictPrimary) ? latinDictPrimary : (NonEmptyFileExists(latinDictAlt) ? latinDictAlt : "");
        string chRecPrimary = Path.Combine(dir, FileChineseRec);
        string chRecAlt = Path.Combine(dir, FileChineseRecAlt);
        string chRec = NonEmptyFileExists(chRecPrimary) ? chRecPrimary : (NonEmptyFileExists(chRecAlt) ? chRecAlt : "");
        string chDict = Path.Combine(dir, FileChineseDict);

        bool hasOrt = NonEmptyFileExists(ortDll);
        bool hasDet = !string.IsNullOrEmpty(detModel);
        string resolvedLatinModel = NonEmptyFileExists(latinPrimary)
            ? latinPrimary
            : (NonEmptyFileExists(latinAlt) ? latinAlt : (NonEmptyFileExists(latinShort) ? latinShort : ""));
        bool hasLatinModel = !string.IsNullOrEmpty(resolvedLatinModel);
        bool hasLatinDict = !string.IsNullOrEmpty(latinDict);
        bool hasLatinRec = hasLatinModel && hasLatinDict;

        bool hasChModel = !string.IsNullOrEmpty(chRec);
        bool hasChDict = NonEmptyFileExists(chDict);
        bool hasChRec = hasChModel && hasChDict;

        // Probe Layout B (Tesseract 5 Native)
        string tessPrimary = Path.Combine(dir, FileTesseractPrimary);
        string tessAlt = Path.Combine(dir, FileTesseractAlt);
        string tessDataDir = Path.Combine(dir, DirTessdata);
        string tessVie = Path.Combine(tessDataDir, FileTessVie);
        string tessChiSim = Path.Combine(tessDataDir, FileTessChiSim);
        string tessChiTra = Path.Combine(tessDataDir, FileTessChiTra);
        string tessEng = Path.Combine(tessDataDir, FileTessEng);

        bool hasTessDll = NonEmptyFileExists(tessPrimary) || NonEmptyFileExists(tessAlt);
        string resolvedTessDll = NonEmptyFileExists(tessPrimary) ? tessPrimary : (NonEmptyFileExists(tessAlt) ? tessAlt : "");
        bool hasTessVie = NonEmptyFileExists(tessVie);
        bool hasTessChiSim = NonEmptyFileExists(tessChiSim);
        bool hasTessChiTra = NonEmptyFileExists(tessChiTra);
        bool hasTessEng = NonEmptyFileExists(tessEng);

        // Collect all recognized present files
        if (hasOrt) st.PresentFiles.Add(FileOnnxRuntimeDll);
        if (hasDet) st.PresentFiles.Add(Path.GetFileName(detModel));
        if (hasLatinModel) st.PresentFiles.Add(Path.GetFileName(resolvedLatinModel));
        if (hasLatinDict) st.PresentFiles.Add(Path.GetFileName(latinDict));
        if (hasChModel) st.PresentFiles.Add(Path.GetFileName(chRec));
        if (hasChDict) st.PresentFiles.Add(FileChineseDict);

        if (NonEmptyFileExists(tessPrimary)) st.PresentFiles.Add(FileTesseractPrimary);
        else if (NonEmptyFileExists(tessAlt)) st.PresentFiles.Add(FileTesseractAlt);
        if (hasTessVie) st.PresentFiles.Add(Path.Combine(DirTessdata, FileTessVie));
        if (hasTessChiSim) st.PresentFiles.Add(Path.Combine(DirTessdata, FileTessChiSim));
        if (hasTessChiTra) st.PresentFiles.Add(Path.Combine(DirTessdata, FileTessChiTra));
        if (hasTessEng) st.PresentFiles.Add(Path.Combine(DirTessdata, FileTessEng));

        bool onnxReady = hasOrt && hasDet && (hasLatinRec || hasChRec);
        bool tessReady = hasTessDll && hasTessVie;
        string requiredRuntimeDll = onnxReady
            ? FileOnnxRuntimeDll
            : (tessReady ? Path.GetFileName(resolvedTessDll) : (hasOrt ? FileOnnxRuntimeDll : (hasTessDll ? Path.GetFileName(resolvedTessDll) : "")));

        // Optional strict integrity verification BEFORE marking ready or loading any DLL
        string integrityErr = VerifyDirectoryIntegrity(dir, requiredRuntimeDll);
        if (!string.IsNullOrEmpty(integrityErr))
        {
            st.IntegrityError = integrityErr;
            st.IsInstalled = false;
            st.BackendKind = OcrPackBackendKind.None;
            st.InstalledPath = "";
            return info;
        }

        if (onnxReady)
        {
            st.IsInstalled = true;
            st.BackendKind = OcrPackBackendKind.OnnxDualPipeline;
            st.InstalledPath = dir;
            st.PreferredDropFolderPath = dir;
            st.SupportsVietnamese = hasLatinRec;
            st.SupportsChinese = hasChRec;
            st.SupportsEnglish = hasLatinRec || hasChRec;
            st.ActiveBackendName = BuildOnnxBackendName(hasLatinRec, hasChRec);

            info.OnnxRuntimeDllPath = ortDll;
            info.DetModelPath = detModel;
            info.LatinRecModelPath = hasLatinRec ? resolvedLatinModel : "";
            info.LatinDictPath = hasLatinRec ? latinDict : "";
            info.ChineseRecModelPath = hasChRec ? chRec : "";
            info.ChineseDictPath = hasChRec ? chDict : "";
            return info;
        }

        if (tessReady)
        {
            st.IsInstalled = true;
            st.BackendKind = OcrPackBackendKind.Tesseract5Native;
            st.InstalledPath = dir;
            st.PreferredDropFolderPath = dir;
            st.SupportsVietnamese = true;
            st.SupportsChinese = hasTessChiSim || hasTessChiTra;
            st.SupportsEnglish = true;
            st.ActiveBackendName = BuildTessBackendName(hasTessVie, hasTessChiSim, hasTessChiTra, hasTessEng);

            info.TesseractDllPath = resolvedTessDll;
            info.TessdataDirPath = tessDataDir;
            info.HasTessVie = hasTessVie;
            info.HasTessChiSim = hasTessChiSim;
            info.HasTessChiTra = hasTessChiTra;
            info.HasTessEng = hasTessEng;
            return info;
        }

        // Not ready: report precise missing files for whichever layout the user started placing
        bool startedTess = hasTessDll || hasTessVie || hasTessChiSim || hasTessChiTra || hasTessEng;
        bool startedOnnx = hasOrt || hasDet || hasLatinModel || hasLatinDict || hasChModel || hasChDict;

        if (startedTess && !startedOnnx)
        {
            if (!hasTessDll) st.MissingFiles.Add(FileTesseractPrimary + " (or " + FileTesseractAlt + ")");
            if (!hasTessVie) st.MissingFiles.Add(Path.Combine(DirTessdata, FileTessVie));
        }
        else
        {
            if (!hasOrt) st.MissingFiles.Add(FileOnnxRuntimeDll);
            if (!hasDet) st.MissingFiles.Add(FileDbNetDet);
            if (!hasLatinRec && !hasChRec)
            {
                if (!hasLatinModel) st.MissingFiles.Add(FileLatinRecPrimary + " (or " + FileLatinRecAlt + ")");
                if (!hasLatinDict) st.MissingFiles.Add(FileLatinDict);
                if (hasChModel && !hasChDict) st.MissingFiles.Add(FileChineseDict);
                if (!hasChModel && hasChDict) st.MissingFiles.Add(FileChineseRec);
            }
        }
        return info;
    }

    static string DeterminePreferredDropPath(string portablePath, string localAppDataPath)
    {
        if (Directory.Exists(portablePath)) return portablePath;
        if (!IsLikelyProtectedInstallPath(portablePath)) return portablePath;
        return localAppDataPath;
    }

    static void PopulateDefaultMissingFiles(OcrPackStatus st)
    {
        st.MissingFiles.Add(FileOnnxRuntimeDll);
        st.MissingFiles.Add(FileDbNetDet);
        st.MissingFiles.Add(FileLatinRecPrimary + " (or " + FileLatinRecAlt + ")");
        st.MissingFiles.Add(FileLatinDict);
    }

    static string BuildOnnxBackendName(bool hasVi, bool hasZh)
    {
        if (hasVi && hasZh) return "ONNX Neural OCR (Vi + ZH + EN)";
        if (hasVi) return "ONNX Neural OCR (Vi + EN)";
        return "ONNX Neural OCR (ZH + EN)";
    }

    static string BuildTessBackendName(bool hasVie, bool hasChiSim, bool hasChiTra, bool hasEng)
    {
        List<string> langs = new List<string>(4);
        if (hasVie) langs.Add("vie");
        if (hasChiSim) langs.Add("chi_sim");
        if (hasChiTra) langs.Add("chi_tra");
        if (hasEng) langs.Add("eng");
        return "Tesseract 5 Native (" + string.Join("+", langs.ToArray()) + ")";
    }

    static string BuildHumanGuide(string portablePath, string localAppDataPath)
    {
        StringBuilder sb = new StringBuilder(512);
        sb.AppendLine("Manual Tier 2 Offline OCR Pack Folders (lookup order):");
        sb.AppendLine("  1. Portable (beside MyCursorPet.exe): " + portablePath);
        sb.AppendLine("  2. Per-user persistent folder: " + localAppDataPath);
        sb.AppendLine();
        sb.AppendLine("Layout A (Recommended — ONNX Dual Pipeline):");
        sb.AppendLine("  - onnxruntime.dll (x64)");
        sb.AppendLine("  - ch_PP-OCRv4_det_infer.onnx");
        sb.AppendLine("  - Vietnamese/Latin: latin_g2.onnx (or itext-EasyOCR-latin_g2.onnx) + latin_g2_dict.txt");
        sb.AppendLine("  - Chinese/English:  ch_PP-OCRv4_rec_infer.onnx + ppocr_keys_v1.txt");
        sb.AppendLine();
        sb.AppendLine("Layout B (Fallback — Tesseract 5 Native):");
        sb.AppendLine("  - tesseract50.dll (or libtesseract-5.dll)");
        sb.AppendLine("  - tessdata\\vie.traineddata (optional: chi_sim.traineddata, chi_tra.traineddata, eng.traineddata)");
        sb.AppendLine();
        sb.Append("Optional integrity check: manifest.json or sha256sums.txt. Click Rescan Pack to reload live.");
        return sb.ToString();
    }

    internal static string VerifyDirectoryIntegrity(string dir, string requiredRuntimeDll = "")
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            return "";

        string manifestPath = Path.Combine(dir, FileManifestJson);
        if (File.Exists(manifestPath))
        {
            string err = VerifyManifestJson(dir, manifestPath, requiredRuntimeDll);
            if (!string.IsNullOrEmpty(err)) return err;
        }

        string sumsPath = Path.Combine(dir, FileSha256Sums);
        if (File.Exists(sumsPath))
        {
            string err = VerifySha256Sums(dir, sumsPath, requiredRuntimeDll);
            if (!string.IsNullOrEmpty(err)) return err;
        }

        return "";
    }

    static string VerifyManifestJson(string rootDir, string manifestPath, string requiredRuntimeDll)
    {
        try
        {
            string jsonText = File.ReadAllText(manifestPath, Encoding.UTF8);
            object rootObj = SimpleJsonParser.Parse(jsonText);
            Dictionary<string, object> root = rootObj as Dictionary<string, object>;
            if (root == null) return "Invalid manifest.json: root must be a JSON object.";

            object filesObj;
            if (!root.TryGetValue("files", out filesObj) || filesObj == null)
                return "Invalid manifest.json: missing 'files' section.";

            int verifiedCount = 0;
            HashSet<string> verifiedRelPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            List<object> fileList = filesObj as List<object>;
            if (fileList != null)
            {
                if (fileList.Count == 0) return "Invalid manifest.json: 'files' list is empty.";
                for (int i = 0; i < fileList.Count; i++)
                {
                    Dictionary<string, object> entry = fileList[i] as Dictionary<string, object>;
                    if (entry == null) return "Invalid manifest.json: file entry #" + i.ToString(CultureInfo.InvariantCulture) + " is not an object.";

                    string relPath = GetJsonString(entry, "path");
                    if (string.IsNullOrEmpty(relPath)) relPath = GetJsonString(entry, "file");
                    if (string.IsNullOrEmpty(relPath)) relPath = GetJsonString(entry, "name");
                    if (string.IsNullOrEmpty(relPath)) return "Invalid manifest.json: missing file path in entry #" + i.ToString(CultureInfo.InvariantCulture) + ".";

                    long expectedSize = GetJsonLong(entry, "size", -1L);
                    if (expectedSize < 0) expectedSize = GetJsonLong(entry, "bytes", -1L);
                    if (expectedSize < 0) expectedSize = GetJsonLong(entry, "length", -1L);

                    string expectedSha = GetJsonString(entry, "sha256");
                    string err = VerifyOneManifestFile(rootDir, relPath, expectedSize, expectedSha);
                    if (!string.IsNullOrEmpty(err)) return err;
                    verifiedRelPaths.Add(NormalizeRelForLookup(relPath));
                    verifiedCount++;
                }
            }
            else
            {
                Dictionary<string, object> fileMap = filesObj as Dictionary<string, object>;
                if (fileMap == null || fileMap.Count == 0)
                    return "Invalid manifest.json: 'files' must be a non-empty array or object.";

                foreach (KeyValuePair<string, object> kv in fileMap)
                {
                    string relPath = kv.Key;
                    long expectedSize = -1L;
                    string expectedSha = "";

                    string shaDirect = kv.Value as string;
                    if (shaDirect != null)
                    {
                        expectedSha = shaDirect;
                    }
                    else
                    {
                        Dictionary<string, object> entry = kv.Value as Dictionary<string, object>;
                        if (entry == null) return "Invalid manifest.json: unsupported value for '" + relPath + "'.";
                        expectedSize = GetJsonLong(entry, "size", -1L);
                        if (expectedSize < 0) expectedSize = GetJsonLong(entry, "bytes", -1L);
                        expectedSha = GetJsonString(entry, "sha256");
                    }

                    string err = VerifyOneManifestFile(rootDir, relPath, expectedSize, expectedSha);
                    if (!string.IsNullOrEmpty(err)) return err;
                    verifiedRelPaths.Add(NormalizeRelForLookup(relPath));
                    verifiedCount++;
                }
            }

            if (verifiedCount <= 0)
                return "Invalid manifest.json: zero files declared.";
            if (!string.IsNullOrEmpty(requiredRuntimeDll) && !verifiedRelPaths.Contains(NormalizeRelForLookup(requiredRuntimeDll)))
                return "Invalid manifest.json: must include active runtime DLL '" + requiredRuntimeDll + "'.";
            return "";
        }
        catch (Exception ex)
        {
            return "Failed to parse manifest.json: " + ex.Message;
        }
    }

    static string VerifySha256Sums(string rootDir, string sumsPath, string requiredRuntimeDll)
    {
        try
        {
            string[] lines = File.ReadAllLines(sumsPath, Encoding.UTF8);
            int verifiedCount = 0;
            HashSet<string> verifiedRelPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#') continue;

                int splitIdx = -1;
                for (int c = 0; c < line.Length; c++)
                {
                    if (line[c] == ' ' || line[c] == '\t') { splitIdx = c; break; }
                }
                if (splitIdx <= 0)
                    return "Malformed line #" + (i + 1).ToString(CultureInfo.InvariantCulture) + " in sha256sums.txt.";

                string expectedSha = line.Substring(0, splitIdx).Trim();
                string relPath = line.Substring(splitIdx).Trim();
                if (relPath.StartsWith("*", StringComparison.Ordinal))
                    relPath = relPath.Substring(1).Trim();
                if (relPath.StartsWith("./", StringComparison.Ordinal) || relPath.StartsWith(".\\", StringComparison.Ordinal))
                    relPath = relPath.Substring(2);

                string err = VerifyOneManifestFile(rootDir, relPath, -1L, expectedSha);
                if (!string.IsNullOrEmpty(err)) return err;
                verifiedRelPaths.Add(NormalizeRelForLookup(relPath));
                verifiedCount++;
            }

            if (verifiedCount <= 0)
                return "Invalid sha256sums.txt: no file checksums found.";
            if (!string.IsNullOrEmpty(requiredRuntimeDll) && !verifiedRelPaths.Contains(NormalizeRelForLookup(requiredRuntimeDll)))
                return "Invalid sha256sums.txt: must include active runtime DLL '" + requiredRuntimeDll + "'.";
            return "";
        }
        catch (Exception ex)
        {
            return "Failed to read sha256sums.txt: " + ex.Message;
        }
    }

    static string NormalizeRelForLookup(string relPath)
    {
        if (string.IsNullOrEmpty(relPath)) return "";
        string s = relPath.Trim().Replace('/', '\\');
        while (s.StartsWith(".\\", StringComparison.Ordinal)) s = s.Substring(2);
        return s;
    }

    static string VerifyOneManifestFile(string rootDir, string relPath, long expectedSize, string expectedSha256)
    {
        if (string.IsNullOrWhiteSpace(relPath))
            return "Integrity check failed: empty relative file path.";

        string normalizedRel = relPath.Replace('/', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(normalizedRel) || normalizedRel.IndexOf("..", StringComparison.Ordinal) >= 0)
            return "Integrity check rejected unsafe path: " + relPath;

        string rootFull = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string targetFull = Path.GetFullPath(Path.Combine(rootDir, normalizedRel));
        if (!targetFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            return "Integrity check rejected path outside OCR folder: " + relPath;

        if (!File.Exists(targetFull))
            return "Missing file listed in integrity manifest: " + relPath;

        FileInfo fi = new FileInfo(targetFull);
        if (expectedSize >= 0 && fi.Length != expectedSize)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "File size mismatch for {0} (expected {1} bytes, found {2} bytes).",
                relPath, expectedSize, fi.Length);
        }

        if (!string.IsNullOrEmpty(expectedSha256))
        {
            string cleanExpected = expectedSha256.Trim();
            if (!IsHex64(cleanExpected))
                return "Invalid SHA-256 format in manifest for " + relPath;

            string actual = ComputeFileSha256Hex(targetFull);
            if (!string.Equals(actual, cleanExpected, StringComparison.OrdinalIgnoreCase))
            {
                return "SHA-256 checksum mismatch for " + relPath + " (file may be corrupted or tampered).";
            }
        }
        else if (expectedSize < 0)
        {
            return "Manifest entry for " + relPath + " must specify size or sha256.";
        }

        return "";
    }

    static bool IsHex64(string s)
    {
        if (s == null || s.Length != 64) return false;
        for (int i = 0; i < 64; i++)
        {
            char c = s[i];
            bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!ok) return false;
        }
        return true;
    }

    internal static string ComputeFileSha256Hex(string filePath)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            byte[] hash = sha.ComputeHash(fs);
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }

    static string GetJsonString(Dictionary<string, object> dict, string key)
    {
        object v;
        if (dict != null && dict.TryGetValue(key, out v) && v is string)
            return (string)v;
        return "";
    }

    static long GetJsonLong(Dictionary<string, object> dict, string key, long fallback)
    {
        object v;
        if (dict == null || !dict.TryGetValue(key, out v) || v == null) return fallback;
        if (v is long) return (long)v;
        if (v is double) return (long)Math.Round((double)v);
        return fallback;
    }

    // Minimal strict JSON parser (C# 5, zero external assembly dependencies, bounded recursion depth).
    sealed class SimpleJsonParser
    {
        const int MaxDepth = 32;
        readonly string text;
        int pos;

        SimpleJsonParser(string s)
        {
            text = s ?? "";
            pos = 0;
        }

        public static object Parse(string json)
        {
            SimpleJsonParser p = new SimpleJsonParser(json);
            object val = p.ParseValue(0);
            p.SkipWs();
            if (p.pos != p.text.Length)
                throw new FormatException("Unexpected trailing JSON content at position " + p.pos.ToString(CultureInfo.InvariantCulture));
            return val;
        }

        void SkipWs()
        {
            while (pos < text.Length)
            {
                char c = text[pos];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\uFEFF') pos++;
                else break;
            }
        }

        object ParseValue(int depth)
        {
            if (depth > MaxDepth)
                throw new FormatException("JSON nesting exceeds maximum depth of " + MaxDepth.ToString(CultureInfo.InvariantCulture) + ".");
            SkipWs();
            if (pos >= text.Length) throw new FormatException("Unexpected end of JSON.");
            char c = text[pos];
            if (c == '{') return ParseObject(depth + 1);
            if (c == '[') return ParseArray(depth + 1);
            if (c == '"') return ParseString();
            if (c == 't') { ExpectLiteral("true"); return true; }
            if (c == 'f') { ExpectLiteral("false"); return false; }
            if (c == 'n') { ExpectLiteral("null"); return null; }
            if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();
            throw new FormatException("Unexpected JSON token '" + c + "' at position " + pos.ToString(CultureInfo.InvariantCulture));
        }

        Dictionary<string, object> ParseObject(int depth)
        {
            pos++; // '{'
            Dictionary<string, object> map = new Dictionary<string, object>(StringComparer.Ordinal);
            SkipWs();
            if (pos < text.Length && text[pos] == '}') { pos++; return map; }
            while (true)
            {
                SkipWs();
                if (pos >= text.Length || text[pos] != '"')
                    throw new FormatException("Expected string key in JSON object.");
                string key = ParseString();
                SkipWs();
                if (pos >= text.Length || text[pos] != ':')
                    throw new FormatException("Expected ':' after JSON key.");
                pos++;
                object val = ParseValue(depth);
                map[key] = val;
                SkipWs();
                if (pos >= text.Length) throw new FormatException("Unterminated JSON object.");
                if (text[pos] == '}') { pos++; return map; }
                if (text[pos] != ',') throw new FormatException("Expected ',' or '}' in JSON object.");
                pos++;
            }
        }

        List<object> ParseArray(int depth)
        {
            pos++; // '['
            List<object> list = new List<object>();
            SkipWs();
            if (pos < text.Length && text[pos] == ']') { pos++; return list; }
            while (true)
            {
                list.Add(ParseValue(depth));
                SkipWs();
                if (pos >= text.Length) throw new FormatException("Unterminated JSON array.");
                if (text[pos] == ']') { pos++; return list; }
                if (text[pos] != ',') throw new FormatException("Expected ',' or ']' in JSON array.");
                pos++;
            }
        }

        string ParseString()
        {
            pos++; // '"'
            StringBuilder sb = new StringBuilder();
            while (pos < text.Length)
            {
                char c = text[pos++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (pos >= text.Length) throw new FormatException("Unterminated escape in JSON string.");
                    char e = text[pos++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (pos + 4 > text.Length) throw new FormatException("Invalid \\u escape in JSON string.");
                            int code = int.Parse(text.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                            sb.Append((char)code);
                            pos += 4;
                            break;
                        default:
                            throw new FormatException("Unknown escape '\\" + e + "' in JSON string.");
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            throw new FormatException("Unterminated JSON string.");
        }

        object ParseNumber()
        {
            int start = pos;
            if (text[pos] == '-') pos++;
            bool isFloat = false;
            while (pos < text.Length)
            {
                char c = text[pos];
                if (c >= '0' && c <= '9') { pos++; }
                else if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') { isFloat = true; pos++; }
                else break;
            }
            string raw = text.Substring(start, pos - start);
            if (!isFloat)
            {
                long lv;
                if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv))
                    return lv;
            }
            return double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        void ExpectLiteral(string lit)
        {
            if (pos + lit.Length > text.Length || string.Compare(text, pos, lit, 0, lit.Length, StringComparison.Ordinal) != 0)
                throw new FormatException("Expected literal '" + lit + "'.");
            pos += lit.Length;
        }
    }
}

internal sealed class OcrPackInspection
{
    public OcrPackStatus Status;
    public string DirectoryPath;

    public string OnnxRuntimeDllPath;
    public string DetModelPath;
    public string LatinRecModelPath;
    public string LatinDictPath;
    public string ChineseRecModelPath;
    public string ChineseDictPath;

    public string TesseractDllPath;
    public string TessdataDirPath;
    public bool HasTessVie;
    public bool HasTessChiSim;
    public bool HasTessChiTra;
    public bool HasTessEng;
}

// ===================== 2. BINARY FRAMED IPC PROTOCOL =====================

internal static class OcrIpcProtocol
{
    public const uint FrameMagic = 0x4D435032u; // "MCP2"
    public const byte ProtocolVersion = 1;
    public const int MaxPayloadBytes = 64 * 1024 * 1024;

    public const byte OpPing = 1;
    public const byte OpRecognize = 2;
    public const byte OpShutdown = 3;
    public const byte OpPong = 101;
    public const byte OpRecognizeResult = 102;
    public const byte OpAck = 103;
    public const byte OpError = 255;

    public static void WriteFrame(Stream stream, byte opCode, byte[] payload)
    {
        int len = payload != null ? payload.Length : 0;
        if (len > MaxPayloadBytes)
            throw new InvalidDataException("IPC payload exceeds maximum size.");

        byte[] header = new byte[10];
        WriteUInt32LE(header, 0, FrameMagic);
        header[4] = ProtocolVersion;
        header[5] = opCode;
        WriteInt32LE(header, 6, len);

        stream.Write(header, 0, header.Length);
        if (len > 0)
            stream.Write(payload, 0, len);
        stream.Flush();
    }

    public static bool TryReadFrame(Stream stream, out byte opCode, out byte[] payload)
    {
        return TryReadFrameInternal(stream, null, 0L, 0L, out opCode, out payload);
    }

    public static bool TryReadFrameCancellable(
        Stream stream,
        WaitHandle shutdownEvent,
        long idleDeadlineTicks,
        out byte opCode,
        out byte[] payload,
        out bool timedOutOrCancelled)
    {
        timedOutOrCancelled = false;
        return TryReadFrameInternal(stream, shutdownEvent, idleDeadlineTicks, 1L, out opCode, out payload, out timedOutOrCancelled);
    }

    static bool TryReadFrameInternal(
        Stream stream,
        WaitHandle shutdownEvent,
        long idleDeadlineTicks,
        long useCancellable,
        out byte opCode,
        out byte[] payload)
    {
        bool ignored;
        return TryReadFrameInternal(stream, shutdownEvent, idleDeadlineTicks, useCancellable, out opCode, out payload, out ignored);
    }

    static bool TryReadFrameInternal(
        Stream stream,
        WaitHandle shutdownEvent,
        long idleDeadlineTicks,
        long useCancellable,
        out byte opCode,
        out byte[] payload,
        out bool timedOutOrCancelled)
    {
        opCode = 0;
        payload = null;
        timedOutOrCancelled = false;

        byte[] header = new byte[10];
        int got = useCancellable != 0
            ? ReadExactCancellable(stream, header, 0, header.Length, shutdownEvent, idleDeadlineTicks, out timedOutOrCancelled)
            : ReadExact(stream, header, 0, header.Length);
        if (timedOutOrCancelled) return false;
        if (got == 0) return false; // Clean EOF
        if (got < header.Length)
            throw new EndOfStreamException("Truncated IPC frame header.");

        uint magic = ReadUInt32LE(header, 0);
        if (magic != FrameMagic)
            throw new InvalidDataException("Invalid IPC frame magic.");
        if (header[4] != ProtocolVersion)
            throw new InvalidDataException("Unsupported IPC protocol version: " + header[4].ToString(CultureInfo.InvariantCulture));

        opCode = header[5];
        int len = ReadInt32LE(header, 6);
        if (len < 0 || len > MaxPayloadBytes)
            throw new InvalidDataException("Invalid IPC payload length: " + len.ToString(CultureInfo.InvariantCulture));

        payload = len > 0 ? new byte[len] : new byte[0];
        if (len > 0)
        {
            int bodyGot = useCancellable != 0
                ? ReadExactCancellable(stream, payload, 0, len, shutdownEvent, idleDeadlineTicks, out timedOutOrCancelled)
                : ReadExact(stream, payload, 0, len);
            if (timedOutOrCancelled) return false;
            if (bodyGot < len)
                throw new EndOfStreamException("Truncated IPC frame body.");
        }
        return true;
    }

    static int ReadExactCancellable(
        Stream stream,
        byte[] buffer,
        int offset,
        int count,
        WaitHandle shutdownEvent,
        long idleDeadlineTicks,
        out bool timedOutOrCancelled)
    {
        timedOutOrCancelled = false;
        int total = 0;
        while (total < count)
        {
            IAsyncResult ar = stream.BeginRead(buffer, offset + total, count - total, null, null);
            WaitHandle[] handles = shutdownEvent != null
                ? new WaitHandle[] { ar.AsyncWaitHandle, shutdownEvent }
                : new WaitHandle[] { ar.AsyncWaitHandle };

            while (true)
            {
                long remTicks = idleDeadlineTicks - DateTime.UtcNow.Ticks;
                if (remTicks <= 0)
                {
                    timedOutOrCancelled = true;
                    return total;
                }
                int sliceMs = (int)Math.Min(500L, Math.Max(50L, remTicks / TimeSpan.TicksPerMillisecond));
                int signaled = WaitHandle.WaitAny(handles, sliceMs);
                if (signaled == 0)
                {
                    int n = stream.EndRead(ar);
                    if (n <= 0) return total;
                    total += n;
                    break;
                }
                if (signaled == 1)
                {
                    timedOutOrCancelled = true;
                    return total;
                }
            }
        }
        return total;
    }

    static int ReadExact(Stream stream, byte[] buffer, int offset, int count)
    {
        int total = 0;
        while (total < count)
        {
            int n = stream.Read(buffer, offset + total, count - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    public static byte[] SerializeRecognizeRequest(int requestId, OcrLangMode mode, byte[] pngBytes)
    {
        using (MemoryStream ms = new MemoryStream(16 + (pngBytes != null ? pngBytes.Length : 0)))
        using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
        {
            bw.Write(requestId);
            bw.Write((int)mode);
            int len = pngBytes != null ? pngBytes.Length : 0;
            bw.Write(len);
            if (len > 0) bw.Write(pngBytes, 0, len);
            bw.Flush();
            return ms.ToArray();
        }
    }

    public static void DeserializeRecognizeRequest(byte[] payload, out int requestId, out OcrLangMode mode, out byte[] pngBytes)
    {
        using (MemoryStream ms = new MemoryStream(payload, false))
        using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
        {
            requestId = br.ReadInt32();
            mode = (OcrLangMode)br.ReadInt32();
            int len = br.ReadInt32();
            if (len < 0 || len > MaxPayloadBytes || len > payload.Length - 12)
                throw new InvalidDataException("Invalid PNG length in OCR request.");
            pngBytes = br.ReadBytes(len);
        }
    }

    public static byte[] SerializePong(OcrPackBackendKind kind, string backendName)
    {
        using (MemoryStream ms = new MemoryStream(64))
        using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
        {
            bw.Write((byte)kind);
            WriteUtf8(bw, backendName);
            bw.Flush();
            return ms.ToArray();
        }
    }

    public static void DeserializePong(byte[] payload, out OcrPackBackendKind kind, out string backendName)
    {
        using (MemoryStream ms = new MemoryStream(payload, false))
        using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
        {
            kind = (OcrPackBackendKind)br.ReadByte();
            backendName = ReadUtf8(br);
        }
    }

    public static byte[] SerializeDocumentResult(OcrDocumentResult doc)
    {
        if (doc == null) doc = new OcrDocumentResult();
        using (MemoryStream ms = new MemoryStream(512))
        using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
        {
            bw.Write(doc.RequestId);
            bw.Write((byte)doc.TierUsed);
            bw.Write((byte)doc.BackendKind);
            WriteUtf8(bw, doc.BackendDisplayName);
            bw.Write((int)doc.LanguageMode);
            WriteUtf8(bw, doc.DetectedLanguageTag);
            WriteUtf8(bw, doc.FullText);
            WriteUtf8(bw, doc.TranslatedFullText);
            WriteUtf8(bw, doc.WarningBanner);
            bw.Write(doc.SuggestTier2Pack);
            WriteUtf8(bw, doc.ErrorMessage);
            bw.Write(doc.ElapsedMs);
            bw.Write(doc.SourceWidth);
            bw.Write(doc.SourceHeight);

            int lineCount = doc.Lines != null ? doc.Lines.Count : 0;
            bw.Write(lineCount);
            for (int i = 0; i < lineCount; i++)
            {
                OcrLineBox line = doc.Lines[i];
                WriteUtf8(bw, line.Text);
                WriteUtf8(bw, line.TranslatedText);
                bw.Write(line.ImageRect.X);
                bw.Write(line.ImageRect.Y);
                bw.Write(line.ImageRect.Width);
                bw.Write(line.ImageRect.Height);
                bw.Write(line.Confidence);

                int wordCount = line.Words != null ? line.Words.Count : 0;
                bw.Write(wordCount);
                for (int w = 0; w < wordCount; w++)
                {
                    OcrWordBox wb = line.Words[w];
                    WriteUtf8(bw, wb.Text);
                    bw.Write(wb.ImageRect.X);
                    bw.Write(wb.ImageRect.Y);
                    bw.Write(wb.ImageRect.Width);
                    bw.Write(wb.ImageRect.Height);
                    bw.Write(wb.Confidence);
                }
            }
            bw.Flush();
            return ms.ToArray();
        }
    }

    public static OcrDocumentResult DeserializeDocumentResult(byte[] payload)
    {
        OcrDocumentResult doc = new OcrDocumentResult();
        using (MemoryStream ms = new MemoryStream(payload, false))
        using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
        {
            doc.RequestId = br.ReadInt32();
            doc.TierUsed = (OcrTierKind)br.ReadByte();
            doc.BackendKind = (OcrPackBackendKind)br.ReadByte();
            doc.BackendDisplayName = ReadUtf8(br);
            doc.LanguageMode = (OcrLangMode)br.ReadInt32();
            doc.DetectedLanguageTag = ReadUtf8(br);
            doc.FullText = ReadUtf8(br);
            doc.TranslatedFullText = ReadUtf8(br);
            doc.WarningBanner = ReadUtf8(br);
            doc.SuggestTier2Pack = br.ReadBoolean();
            doc.ErrorMessage = ReadUtf8(br);
            doc.ElapsedMs = br.ReadInt64();
            doc.SourceWidth = br.ReadInt32();
            doc.SourceHeight = br.ReadInt32();

            int lineCount = br.ReadInt32();
            if (lineCount < 0 || lineCount > 100000)
                throw new InvalidDataException("Invalid OCR line count.");

            doc.Lines = new List<OcrLineBox>(lineCount);
            for (int i = 0; i < lineCount; i++)
            {
                OcrLineBox line = new OcrLineBox();
                line.Text = ReadUtf8(br);
                line.TranslatedText = ReadUtf8(br);
                float lx = br.ReadSingle();
                float ly = br.ReadSingle();
                float lw = br.ReadSingle();
                float lh = br.ReadSingle();
                line.ImageRect = new RectangleF(lx, ly, lw, lh);
                line.Confidence = br.ReadSingle();

                int wordCount = br.ReadInt32();
                if (wordCount < 0 || wordCount > 100000)
                    throw new InvalidDataException("Invalid OCR word count.");

                line.Words = new List<OcrWordBox>(wordCount);
                for (int w = 0; w < wordCount; w++)
                {
                    OcrWordBox wb = new OcrWordBox();
                    wb.Text = ReadUtf8(br);
                    float wx = br.ReadSingle();
                    float wy = br.ReadSingle();
                    float ww = br.ReadSingle();
                    float wh = br.ReadSingle();
                    wb.ImageRect = new RectangleF(wx, wy, ww, wh);
                    wb.Confidence = br.ReadSingle();
                    line.Words.Add(wb);
                }
                doc.Lines.Add(line);
            }
        }
        return doc;
    }

    static void WriteUtf8(BinaryWriter bw, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            bw.Write(0);
            return;
        }
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        bw.Write(bytes.Length);
        bw.Write(bytes, 0, bytes.Length);
    }

    static string ReadUtf8(BinaryReader br)
    {
        int len = br.ReadInt32();
        if (len <= 0) return "";
        if (len > MaxPayloadBytes)
            throw new InvalidDataException("Invalid UTF-8 string length in IPC payload.");
        byte[] bytes = br.ReadBytes(len);
        return Encoding.UTF8.GetString(bytes);
    }

    static void WriteUInt32LE(byte[] buf, int offset, uint val)
    {
        buf[offset] = (byte)(val & 0xFF);
        buf[offset + 1] = (byte)((val >> 8) & 0xFF);
        buf[offset + 2] = (byte)((val >> 16) & 0xFF);
        buf[offset + 3] = (byte)((val >> 24) & 0xFF);
    }

    static uint ReadUInt32LE(byte[] buf, int offset)
    {
        return (uint)buf[offset]
            | ((uint)buf[offset + 1] << 8)
            | ((uint)buf[offset + 2] << 16)
            | ((uint)buf[offset + 3] << 24);
    }

    static void WriteInt32LE(byte[] buf, int offset, int val)
    {
        WriteUInt32LE(buf, offset, (uint)val);
    }

    static int ReadInt32LE(byte[] buf, int offset)
    {
        return (int)ReadUInt32LE(buf, offset);
    }
}

// ===================== 3. PURE C# UNSAFE DBNET POST-PROCESSOR =====================

internal static unsafe class DbNetPostProcessor
{
    public const float DefaultBinThreshold = 0.30f;
    public const float DefaultBoxScoreThreshold = 0.55f;
    public const float DefaultUnclipRatio = 1.60f;
    public const int MaxExtractedBoxes = 1000;

    public static List<RectangleF> ExtractTextBoxes(
        float[] probMap,
        int mapW,
        int mapH,
        int srcW,
        int srcH,
        float binThreshold,
        float boxScoreThreshold,
        float unclipRatio)
    {
        List<RectangleF> boxes = new List<RectangleF>();
        if (probMap == null || mapW <= 0 || mapH <= 0 || srcW <= 0 || srcH <= 0)
            return boxes;
        int total = mapW * mapH;
        if (probMap.Length < total)
            return boxes;

        byte[] mask = new byte[total];
        fixed (float* pProb = probMap)
        fixed (byte* pMask = mask)
        {
            for (int i = 0; i < total; i++)
                pMask[i] = pProb[i] >= binThreshold ? (byte)1 : (byte)0;

            int[] queue = new int[total];
            float scaleX = (float)srcW / (float)mapW;
            float scaleY = (float)srcH / (float)mapH;

            for (int y = 0; y < mapH; y++)
            {
                int rowOff = y * mapW;
                for (int x = 0; x < mapW; x++)
                {
                    int startIdx = rowOff + x;
                    if (pMask[startIdx] != 1) continue;

                    // Iterative 4-connected BFS to prevent stack overflow on large components.
                    int qHead = 0;
                    int qTail = 0;
                    queue[qTail++] = startIdx;
                    pMask[startIdx] = 2;

                    int minX = x, maxX = x, minY = y, maxY = y;
                    int pixelCount = 0;

                    while (qHead < qTail)
                    {
                        int cur = queue[qHead++];
                        int cy = cur / mapW;
                        int cx = cur - cy * mapW;
                        pixelCount++;

                        if (cx < minX) minX = cx;
                        if (cx > maxX) maxX = cx;
                        if (cy < minY) minY = cy;
                        if (cy > maxY) maxY = cy;

                        if (cx > 0 && pMask[cur - 1] == 1)
                        {
                            pMask[cur - 1] = 2;
                            queue[qTail++] = cur - 1;
                        }
                        if (cx + 1 < mapW && pMask[cur + 1] == 1)
                        {
                            pMask[cur + 1] = 2;
                            queue[qTail++] = cur + 1;
                        }
                        if (cy > 0 && pMask[cur - mapW] == 1)
                        {
                            pMask[cur - mapW] = 2;
                            queue[qTail++] = cur - mapW;
                        }
                        if (cy + 1 < mapH && pMask[cur + mapW] == 1)
                        {
                            pMask[cur + mapW] = 2;
                            queue[qTail++] = cur + mapW;
                        }
                    }

                    int bw = maxX - minX + 1;
                    int bh = maxY - minY + 1;
                    if (pixelCount < 4 || (bw < 3 && bh < 3))
                        continue;

                    // Standard DBNet fast box score: mean probability inside component bounding box.
                    float probSum = 0f;
                    for (int by = minY; by <= maxY; by++)
                    {
                        float* pRow = pProb + by * mapW;
                        for (int bx = minX; bx <= maxX; bx++)
                            probSum += pRow[bx];
                    }
                    float boxScore = probSum / (float)(bw * bh);
                    if (boxScore < boxScoreThreshold)
                        continue;

                    // Axis-aligned unclip expansion: d = (area * unclipRatio) / perimeter.
                    float area = (float)bw * (float)bh;
                    float perimeter = 2f * ((float)bw + (float)bh);
                    float expand = perimeter > 0f ? (area * unclipRatio / perimeter) : 0f;

                    float x0 = ((float)minX - expand) * scaleX;
                    float y0 = ((float)minY - expand) * scaleY;
                    float x1 = ((float)(maxX + 1) + expand) * scaleX;
                    float y1 = ((float)(maxY + 1) + expand) * scaleY;

                    if (x0 < 0f) x0 = 0f;
                    if (y0 < 0f) y0 = 0f;
                    if (x1 > srcW) x1 = srcW;
                    if (y1 > srcH) y1 = srcH;

                    float rw = x1 - x0;
                    float rh = y1 - y0;
                    if (rw >= 4f && rh >= 4f)
                    {
                        boxes.Add(new RectangleF(x0, y0, rw, rh));
                        if (boxes.Count >= MaxExtractedBoxes)
                            break;
                    }
                }
                if (boxes.Count >= MaxExtractedBoxes)
                    break;
            }
        }

        return SortBoxesReadingOrder(boxes);
    }

    internal static List<RectangleF> SortBoxesReadingOrder(List<RectangleF> boxes)
    {
        if (boxes == null || boxes.Count <= 1)
            return boxes ?? new List<RectangleF>();

        // Strictly transitive initial sort by vertical center avoids non-transitive IComparer failures.
        List<RectangleF> sorted = new List<RectangleF>(boxes);
        sorted.Sort(CompareByCenterYThenX);

        List<List<RectangleF>> rows = new List<List<RectangleF>>();
        List<float> rowAvgY = new List<float>();
        List<float> rowAvgH = new List<float>();

        for (int i = 0; i < sorted.Count; i++)
        {
            RectangleF b = sorted[i];
            float cy = b.Y + b.Height * 0.5f;
            int matchedRow = -1;
            for (int r = rows.Count - 1; r >= 0; r--)
            {
                float tol = 0.5f * Math.Min(b.Height, rowAvgH[r]);
                if (Math.Abs(cy - rowAvgY[r]) <= tol)
                {
                    matchedRow = r;
                    break;
                }
                if (cy - rowAvgY[r] > Math.Max(b.Height, rowAvgH[r]) * 1.5f)
                    break;
            }

            if (matchedRow >= 0)
            {
                List<RectangleF> row = rows[matchedRow];
                row.Add(b);
                int n = row.Count;
                rowAvgY[matchedRow] = (rowAvgY[matchedRow] * (n - 1) + cy) / n;
                rowAvgH[matchedRow] = (rowAvgH[matchedRow] * (n - 1) + b.Height) / n;
            }
            else
            {
                List<RectangleF> newRow = new List<RectangleF>();
                newRow.Add(b);
                rows.Add(newRow);
                rowAvgY.Add(cy);
                rowAvgH.Add(b.Height);
            }
        }

        List<RectangleF> result = new List<RectangleF>(sorted.Count);
        for (int r = 0; r < rows.Count; r++)
        {
            rows[r].Sort(CompareByXThenY);
            for (int c = 0; c < rows[r].Count; c++)
                result.Add(rows[r][c]);
        }
        return result;
    }

    static int CompareByCenterYThenX(RectangleF a, RectangleF b)
    {
        float ay = a.Y + a.Height * 0.5f;
        float by = b.Y + b.Height * 0.5f;
        int cmp = ay.CompareTo(by);
        if (cmp != 0) return cmp;
        return a.X.CompareTo(b.X);
    }

    static int CompareByXThenY(RectangleF a, RectangleF b)
    {
        int cmp = a.X.CompareTo(b.X);
        if (cmp != 0) return cmp;
        return a.Y.CompareTo(b.Y);
    }
}

// ===================== 4. CTC GREEDY DECODER & LONG-LINE SPLITTER =====================

internal sealed class CtcDecodedLine
{
    public string Text;
    public float MeanConfidence;
    public List<OcrWordBox> Words;

    public CtcDecodedLine()
    {
        Text = "";
        Words = new List<OcrWordBox>();
    }
}

internal struct LineCropChunk
{
    public int StartX;
    public int Width;
    public int OverlapLeftPx;
}

internal static class CtcDecoder
{
    static readonly string VietnameseDiacriticChars =
        "ăâđêôơưĂÂĐÊÔƠƯ"
        + "àáảãạằắẳẵặầấẩẫậèéẻẽẹềếểễệìíỉĩịòóỏõọồốổỗộờớởỡợùúủũụừứửữựỳýỷỹỵ"
        + "ÀÁẢÃẠẰẮẲẴẶẦẤẨẪẬÈÉẺẼẸỀẾỂỄỆÌÍỈĨỊÒÓỎÕỌỒỐỔỖỘỜỚỞỠỢÙÚỦŨỤỪỨỬỮỰỲÝỶỸỴ";

    public static List<string> LoadDictionary(string filePath)
    {
        List<string> tokens = new List<string>(512);
        string raw = File.ReadAllText(filePath, Encoding.UTF8);
        if (raw.Length > 0 && raw[0] == '\uFEFF')
            raw = raw.Substring(1);

        // Preserve exact space lines (" ") by splitting strictly on line endings without trimming spaces.
        int i = 0;
        while (i < raw.Length)
        {
            int start = i;
            while (i < raw.Length && raw[i] != '\r' && raw[i] != '\n')
                i++;

            string token = raw.Substring(start, i - start);
            if (i < raw.Length && raw[i] == '\r') i++;
            if (i < raw.Length && raw[i] == '\n') i++;

            // Skip only a trailing final empty line after the last newline; keep interior single-space lines.
            if (token.Length == 0 && i >= raw.Length)
                break;

            tokens.Add(token.Length == 0 ? " " : token);
        }

        // Support single-line EasyOCR character-string files in addition to one-token-per-line dicts.
        if (tokens.Count == 1 && tokens[0].Length >= 32)
        {
            string line = tokens[0];
            List<string> chars = new List<string>(line.Length);
            for (int c = 0; c < line.Length; c++)
                chars.Add(line[c].ToString());
            return chars;
        }
        return tokens;
    }

    public static CtcDecodedLine DecodeGreedy(
        float[] scores,
        int timeSteps,
        int numClasses,
        IList<string> dictionary,
        int blankIndex,
        RectangleF lineRect)
    {
        CtcDecodedLine result = new CtcDecodedLine();
        if (scores == null || timeSteps <= 0 || numClasses <= 1 || dictionary == null || dictionary.Count == 0)
            return result;
        if (scores.Length < timeSteps * numClasses)
            return result;

        // PaddleOCR appends an implicit trailing space token when numClasses == dictionary.Count + 2.
        bool appendTrailingSpace = (blankIndex == 0 && numClasses == dictionary.Count + 2);
        bool dictIncludesBlank = (numClasses == dictionary.Count);

        List<string> emittedTokens = new List<string>(timeSteps);
        List<int> emittedStartT = new List<int>(timeSteps);
        List<int> emittedEndT = new List<int>(timeSteps);
        List<float> emittedConfs = new List<float>(timeSteps);

        int prevIdx = -1;
        float confSum = 0f;

        for (int t = 0; t < timeSteps; t++)
        {
            int rowOff = t * numClasses;
            int bestIdx = 0;
            float bestVal = scores[rowOff];
            float minVal = bestVal;
            double sumVal = bestVal;

            for (int c = 1; c < numClasses; c++)
            {
                float v = scores[rowOff + c];
                if (v > bestVal) { bestVal = v; bestIdx = c; }
                if (v < minVal) minVal = v;
                sumVal += v;
            }

            if (bestIdx != blankIndex && bestIdx != prevIdx)
            {
                string tok = MapClassIndexToToken(bestIdx, blankIndex, dictionary, dictIncludesBlank, appendTrailingSpace);
                if (!string.IsNullOrEmpty(tok))
                {
                    float prob = ComputeWinningProbability(scores, rowOff, numClasses, bestVal, minVal, sumVal);
                    emittedTokens.Add(tok);
                    emittedStartT.Add(t);
                    emittedEndT.Add(t + 1);
                    emittedConfs.Add(prob);
                    confSum += prob;
                }
            }
            else if (bestIdx != blankIndex && bestIdx == prevIdx && emittedEndT.Count > 0)
            {
                // Extend the active character's time-step span while the same token repeats.
                emittedEndT[emittedEndT.Count - 1] = t + 1;
            }

            prevIdx = bestIdx;
        }

        if (emittedTokens.Count == 0)
            return result;

        result.MeanConfidence = confSum / emittedTokens.Count;
        BuildWordsAndLineText(emittedTokens, emittedStartT, emittedEndT, emittedConfs, timeSteps, lineRect, result);
        return result;
    }

    static string MapClassIndexToToken(
        int classIdx,
        int blankIndex,
        IList<string> dictionary,
        bool dictIncludesBlank,
        bool appendTrailingSpace)
    {
        if (dictIncludesBlank)
        {
            return (classIdx >= 0 && classIdx < dictionary.Count) ? dictionary[classIdx] : "";
        }

        int dictIdx = classIdx > blankIndex ? (classIdx - 1) : classIdx;
        if (dictIdx >= 0 && dictIdx < dictionary.Count)
            return dictionary[dictIdx];
        if (appendTrailingSpace && dictIdx == dictionary.Count)
            return " ";
        return "";
    }

    static float ComputeWinningProbability(float[] scores, int rowOff, int numClasses, float maxVal, float minVal, double sumVal)
    {
        // Already softmaxed probability row: values in [0, 1] and sum ~ 1.0.
        if (minVal >= -1e-4f && maxVal <= 1.0001f && sumVal >= 0.98 && sumVal <= 1.02)
            return Clamp01(maxVal);

        // Numerically stable softmax probability for the argmax class: 1 / sum(exp(x_c - maxVal)).
        double expSum = 0.0;
        for (int c = 0; c < numClasses; c++)
        {
            double diff = (double)scores[rowOff + c] - (double)maxVal;
            if (diff > -40.0)
                expSum += Math.Exp(diff);
        }
        if (expSum <= 0.0) return 0f;
        return Clamp01((float)(1.0 / expSum));
    }

    static void BuildWordsAndLineText(
        List<string> tokens,
        List<int> startTs,
        List<int> endTs,
        List<float> confs,
        int totalTimeSteps,
        RectangleF lineRect,
        CtcDecodedLine target)
    {
        StringBuilder wordSb = new StringBuilder();
        int curStartT = -1;
        int curEndT = -1;
        float wordConfSum = 0f;
        int wordTokCount = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            string tok = tokens[i];
            bool isSpace = tok == " " || tok == "\t";

            if (isSpace)
            {
                FlushWord(wordSb, curStartT, curEndT, wordConfSum, wordTokCount, totalTimeSteps, lineRect, target.Words);
                curStartT = -1;
                curEndT = -1;
                wordConfSum = 0f;
                wordTokCount = 0;
            }
            else
            {
                if (curStartT < 0) curStartT = startTs[i];
                curEndT = endTs[i];
                wordSb.Append(tok);
                wordConfSum += confs[i];
                wordTokCount++;
            }
        }
        FlushWord(wordSb, curStartT, curEndT, wordConfSum, wordTokCount, totalTimeSteps, lineRect, target.Words);

        target.Text = JoinWordsCleanly(target.Words).Normalize(NormalizationForm.FormC);
    }

    static void FlushWord(
        StringBuilder sb,
        int startT,
        int endT,
        float confSum,
        int tokCount,
        int totalT,
        RectangleF lineRect,
        List<OcrWordBox> outWords)
    {
        if (sb.Length == 0 || tokCount <= 0) return;
        // The Latin model sometimes adds a stray combining dot after "i"; it stays invisible but breaks search.
        string wText = CleanCjkSpaces(sb.ToString().Replace("\u0307", "")).Normalize(NormalizationForm.FormC);
        sb.Length = 0;
        if (string.IsNullOrWhiteSpace(wText)) return;

        float t0 = totalT > 0 ? ((float)startT / (float)totalT) : 0f;
        float t1 = totalT > 0 ? ((float)endT / (float)totalT) : 1f;
        if (t1 <= t0) t1 = Math.Min(1f, t0 + (1f / Math.Max(1, totalT)));

        float wx = lineRect.X + t0 * lineRect.Width;
        float ww = Math.Max(2f, (t1 - t0) * lineRect.Width);
        OcrWordBox wb = new OcrWordBox
        {
            Text = wText,
            ImageRect = new RectangleF(wx, lineRect.Y, ww, lineRect.Height),
            Confidence = Clamp01(confSum / tokCount)
        };
        outWords.Add(wb);
    }

    // Splits a wide line crop along vertical whitespace valleys so fixed-width models never clip long sentences.
    public static unsafe List<LineCropChunk> SplitWideLineCrop(Bitmap lineCrop, int maxChunkWidth)
    {
        List<LineCropChunk> chunks = new List<LineCropChunk>();
        if (lineCrop == null || lineCrop.Width <= 0 || lineCrop.Height <= 0)
            return chunks;

        int w = lineCrop.Width;
        int h = lineCrop.Height;
        if (maxChunkWidth <= 16 || w <= maxChunkWidth)
        {
            chunks.Add(new LineCropChunk { StartX = 0, Width = w, OverlapLeftPx = 0 });
            return chunks;
        }

        // Compute per-column ink energy relative to border background luma.
        float[] colEnergy = new float[w];
        BitmapData bd = lineCrop.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;

            long borderSum = 0;
            int borderCount = 0;
            for (int x = 0; x < w; x++)
            {
                byte* pTop = scan0 + x * 4;
                byte* pBot = scan0 + (h - 1) * stride + x * 4;
                borderSum += (77 * pTop[2] + 150 * pTop[1] + 29 * pTop[0]) >> 8;
                borderSum += (77 * pBot[2] + 150 * pBot[1] + 29 * pBot[0]) >> 8;
                borderCount += 2;
            }
            float bgLuma = borderCount > 0 ? ((float)borderSum / (float)borderCount) : 255f;

            for (int y = 0; y < h; y++)
            {
                byte* row = scan0 + y * stride;
                for (int x = 0; x < w; x++)
                {
                    int off = x * 4;
                    float luma = (77 * row[off + 2] + 150 * row[off + 1] + 29 * row[off]) / 256f;
                    colEnergy[x] += Math.Abs(luma - bgLuma);
                }
            }
            for (int x = 0; x < w; x++)
                colEnergy[x] /= (float)h;
        }
        finally
        {
            lineCrop.UnlockBits(bd);
        }

        // Smooth column energy slightly (3-column window) to locate genuine inter-word whitespace gaps.
        float[] smooth = new float[w];
        float maxEnergy = 0f;
        for (int x = 0; x < w; x++)
        {
            float s = colEnergy[x];
            int c = 1;
            if (x > 0) { s += colEnergy[x - 1]; c++; }
            if (x + 1 < w) { s += colEnergy[x + 1]; c++; }
            smooth[x] = s / c;
            if (smooth[x] > maxEnergy) maxEnergy = smooth[x];
        }
        float valleyThreshold = Math.Max(4f, maxEnergy * 0.14f);

        int curX = 0;
        int minAdvance = Math.Max(16, maxChunkWidth / 2);
        int fallbackOverlap = Math.Max(8, Math.Min(28, maxChunkWidth / 6));

        while (curX < w)
        {
            if (w - curX <= maxChunkWidth)
            {
                chunks.Add(new LineCropChunk
                {
                    StartX = curX,
                    Width = w - curX,
                    OverlapLeftPx = chunks.Count > 0 ? Math.Max(0, (chunks[chunks.Count - 1].StartX + chunks[chunks.Count - 1].Width) - curX) : 0
                });
                break;
            }

            int searchStart = curX + minAdvance;
            int searchEnd = curX + maxChunkWidth - 2;
            int bestValleyX = -1;
            float bestValleyScore = float.MaxValue;

            // Find the widest/lowest-energy whitespace valley in the upper half of the window.
            int runStart = -1;
            for (int x = searchStart; x <= searchEnd; x++)
            {
                if (smooth[x] <= valleyThreshold)
                {
                    if (runStart < 0) runStart = x;
                }
                else
                {
                    if (runStart >= 0)
                    {
                        int runMid = (runStart + x - 1) / 2;
                        float score = smooth[runMid] - (x - runStart) * 0.25f;
                        if (score < bestValleyScore)
                        {
                            bestValleyScore = score;
                            bestValleyX = runMid;
                        }
                        runStart = -1;
                    }
                }
            }
            if (runStart >= 0)
            {
                int runMid = (runStart + searchEnd) / 2;
                float score = smooth[runMid] - (searchEnd - runStart + 1) * 0.25f;
                if (score < bestValleyScore)
                {
                    bestValleyScore = score;
                    bestValleyX = runMid;
                }
            }

            if (bestValleyX > curX + 8)
            {
                int chunkW = bestValleyX - curX;
                chunks.Add(new LineCropChunk
                {
                    StartX = curX,
                    Width = chunkW,
                    OverlapLeftPx = chunks.Count > 0 ? Math.Max(0, (chunks[chunks.Count - 1].StartX + chunks[chunks.Count - 1].Width) - curX) : 0
                });
                curX = bestValleyX;
            }
            else
            {
                // Dense continuous script without whitespace valley: advance with controlled overlap.
                chunks.Add(new LineCropChunk
                {
                    StartX = curX,
                    Width = maxChunkWidth,
                    OverlapLeftPx = chunks.Count > 0 ? Math.Max(0, (chunks[chunks.Count - 1].StartX + chunks[chunks.Count - 1].Width) - curX) : 0
                });
                int nextX = curX + maxChunkWidth - fallbackOverlap;
                if (nextX <= curX) nextX = curX + Math.Max(1, maxChunkWidth / 2);
                curX = nextX;
            }
        }

        return chunks;
    }

    public static CtcDecodedLine MergeChunkResults(
        List<CtcDecodedLine> decodedChunks,
        List<LineCropChunk> cropChunks)
    {
        CtcDecodedLine merged = new CtcDecodedLine();
        if (decodedChunks == null || decodedChunks.Count == 0)
            return merged;

        float confSum = 0f;
        int confCount = 0;

        for (int i = 0; i < decodedChunks.Count; i++)
        {
            CtcDecodedLine part = decodedChunks[i];
            if (part == null || part.Words.Count == 0) continue;

            bool hasOverlap = (cropChunks != null && i < cropChunks.Count && cropChunks[i].OverlapLeftPx > 0);
            int startWord = 0;
            if (hasOverlap && merged.Words.Count > 0)
            {
                // Deduplicate 1-2 overlapping words when chunks overlapped horizontally.
                string lastWord = merged.Words[merged.Words.Count - 1].Text;
                if (string.Equals(lastWord, part.Words[0].Text, StringComparison.OrdinalIgnoreCase))
                {
                    startWord = 1;
                }
                else if (part.Words.Count >= 2 && merged.Words.Count >= 2
                    && string.Equals(merged.Words[merged.Words.Count - 2].Text, part.Words[0].Text, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(lastWord, part.Words[1].Text, StringComparison.OrdinalIgnoreCase))
                {
                    startWord = 2;
                }
                else if (part.Words[0].Text.Length >= 2 && lastWord.EndsWith(part.Words[0].Text, StringComparison.OrdinalIgnoreCase))
                {
                    startWord = 1;
                }
            }

            for (int w = startWord; w < part.Words.Count; w++)
            {
                merged.Words.Add(part.Words[w]);
                confSum += part.Words[w].Confidence;
                confCount++;
            }
        }

        merged.MeanConfidence = confCount > 0 ? (confSum / confCount) : 0f;
        merged.Text = JoinWordsCleanly(merged.Words).Normalize(NormalizationForm.FormC);
        return merged;
    }

    public static string JoinWordsCleanly(IList<OcrWordBox> words)
    {
        if (words == null || words.Count == 0) return "";
        StringBuilder sb = new StringBuilder(64);
        for (int i = 0; i < words.Count; i++)
        {
            string w = words[i].Text;
            if (string.IsNullOrEmpty(w)) continue;
            if (sb.Length > 0)
            {
                char prev = sb[sb.Length - 1];
                char next = w[0];
                bool bothCjk = IsCjkOrFullwidth(prev) && IsCjkOrFullwidth(next);
                bool fullwidthPunct = IsFullwidthPunctuation(prev) || IsFullwidthPunctuation(next);
                if (!bothCjk && !fullwidthPunct)
                    sb.Append(' ');
            }
            sb.Append(w);
        }
        return sb.ToString();
    }

    public static string CleanCjkSpaces(string input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        StringBuilder sb = new StringBuilder(input.Length);
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c == ' ' && sb.Length > 0 && i + 1 < input.Length)
            {
                char prev = sb[sb.Length - 1];
                char next = input[i + 1];
                if ((IsCjkOrFullwidth(prev) && IsCjkOrFullwidth(next))
                    || IsFullwidthPunctuation(prev)
                    || IsFullwidthPunctuation(next))
                {
                    continue;
                }
            }
            sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    public static bool IsCjkOrFullwidth(char c)
    {
        return (c >= '\u4E00' && c <= '\u9FFF')
            || (c >= '\u3400' && c <= '\u4DBF')
            || (c >= '\u3040' && c <= '\u30FF')
            || (c >= '\uAC00' && c <= '\uD7AF')
            || (c >= '\u3000' && c <= '\u303F')
            || (c >= '\uFF01' && c <= '\uFF60');
    }

    static bool IsFullwidthPunctuation(char c)
    {
        return (c >= '\u3000' && c <= '\u303F') || (c >= '\uFF01' && c <= '\uFF60');
    }

    public static int CountCjkChars(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        int count = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if ((c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF'))
                count++;
        }
        return count;
    }

    public static bool HasValidVietnameseDiacriticWord(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        string nfc = s.Normalize(NormalizationForm.FormC);
        int vnChars = 0;
        int letters = 0;
        for (int i = 0; i < nfc.Length; i++)
        {
            char c = nfc[i];
            if (char.IsLetter(c)) letters++;
            if (VietnameseDiacriticChars.IndexOf(c) >= 0) vnChars++;
        }
        return vnChars > 0 && letters >= 2;
    }

    static float Clamp01(float v)
    {
        if (v < 0f) return 0f;
        if (v > 1f) return 1f;
        return v;
    }
}

// ===================== 5. PURE C# 5 UNSAFE ONNX RUNTIME C-API WRAPPER =====================

internal sealed unsafe class OnnxRuntimeCapi : IDisposable
{
    const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008u;
    const int ORT_LOGGING_LEVEL_ERROR = 3;
    const int ORT_ENABLE_ALL = 99;
    const int OrtArenaAllocator = 1;
    const int OrtMemTypeDefault = 0;
    const int ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT = 1;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryExW(string lpFileName, IntPtr hFile, uint dwFlags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryW(string lpFileName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FreeLibrary(IntPtr hModule);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr OrtGetApiBaseFn();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr OrtGetApiFn(uint version);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr OrtGetVersionStringFn();

    // Exact OrtApi vtable delegates verified against onnxruntime_c_api.h (indices 0..100).
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr GetErrorMessageFn(IntPtr status);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr CreateEnvFn(int logLevel, IntPtr logIdUtf8, out IntPtr env);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr CreateSessionFn(IntPtr env, [MarshalAs(UnmanagedType.LPWStr)] string modelPath, IntPtr sessionOptions, out IntPtr session);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr RunFn(
        IntPtr session,
        IntPtr runOptions,
        IntPtr* inputNames,
        IntPtr* inputs,
        UIntPtr inputLen,
        IntPtr* outputNames,
        UIntPtr outputNamesLen,
        IntPtr* outputs);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr CreateSessionOptionsFn(out IntPtr options);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr SetSessionGraphOptimizationLevelFn(IntPtr options, int level);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr SetIntraOpNumThreadsFn(IntPtr options, int intraOpNumThreads);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr SetInterOpNumThreadsFn(IntPtr options, int interOpNumThreads);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr SessionGetCountFn(IntPtr session, out UIntPtr count);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr SessionGetTypeInfoFn(IntPtr session, UIntPtr index, out IntPtr typeInfo);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr SessionGetNameFn(IntPtr session, UIntPtr index, IntPtr allocator, out IntPtr namePtr);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr CreateTensorWithDataAsOrtValueFn(
        IntPtr memoryInfo,
        IntPtr pData,
        UIntPtr pDataLen,
        long* shape,
        UIntPtr shapeLen,
        int elementType,
        out IntPtr value);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr GetTensorMutableDataFn(IntPtr value, out IntPtr dataPtr);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr CastTypeInfoToTensorInfoFn(IntPtr typeInfo, out IntPtr tensorInfo);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr GetTensorElementTypeFn(IntPtr tensorInfo, out int elementType);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr GetDimensionsCountFn(IntPtr tensorInfo, out UIntPtr count);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr GetDimensionsFn(IntPtr tensorInfo, long* dimValues, UIntPtr dimValuesLen);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr GetTensorShapeElementCountFn(IntPtr tensorInfo, out UIntPtr count);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr GetTensorTypeAndShapeFn(IntPtr value, out IntPtr tensorInfo);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr CreateCpuMemoryInfoFn(int allocatorType, int memType, out IntPtr memoryInfo);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr AllocatorFreeFn(IntPtr allocator, IntPtr ptr);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate IntPtr GetAllocatorWithDefaultOptionsFn(out IntPtr allocator);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate void ReleaseHandleFn(IntPtr handle);

    IntPtr hModule;
    IntPtr ortEnv;
    IntPtr cpuMemInfo;
    IntPtr defaultAllocator;
    bool disposed;

    GetErrorMessageFn fnGetErrorMessage;
    CreateEnvFn fnCreateEnv;
    CreateSessionFn fnCreateSession;
    RunFn fnRun;
    CreateSessionOptionsFn fnCreateSessionOptions;
    SetSessionGraphOptimizationLevelFn fnSetOptLevel;
    SetIntraOpNumThreadsFn fnSetIntraThreads;
    SetInterOpNumThreadsFn fnSetInterThreads;
    SessionGetCountFn fnSessionGetInputCount;
    SessionGetCountFn fnSessionGetOutputCount;
    SessionGetTypeInfoFn fnSessionGetInputTypeInfo;
    SessionGetNameFn fnSessionGetInputName;
    SessionGetNameFn fnSessionGetOutputName;
    CreateTensorWithDataAsOrtValueFn fnCreateTensorWithData;
    GetTensorMutableDataFn fnGetTensorMutableData;
    CastTypeInfoToTensorInfoFn fnCastTypeInfoToTensorInfo;
    GetTensorElementTypeFn fnGetTensorElementType;
    GetDimensionsCountFn fnGetDimensionsCount;
    GetDimensionsFn fnGetDimensions;
    GetTensorShapeElementCountFn fnGetTensorShapeElementCount;
    GetTensorTypeAndShapeFn fnGetTensorTypeAndShape;
    CreateCpuMemoryInfoFn fnCreateCpuMemoryInfo;
    AllocatorFreeFn fnAllocatorFree;
    GetAllocatorWithDefaultOptionsFn fnGetDefaultAllocator;
    ReleaseHandleFn fnReleaseEnv;
    ReleaseHandleFn fnReleaseStatus;
    ReleaseHandleFn fnReleaseMemoryInfo;
    ReleaseHandleFn fnReleaseSession;
    ReleaseHandleFn fnReleaseValue;
    ReleaseHandleFn fnReleaseTypeInfo;
    ReleaseHandleFn fnReleaseTensorTypeAndShapeInfo;
    ReleaseHandleFn fnReleaseSessionOptions;

    public string RuntimeVersion { get; private set; }
    public uint NegotiatedApiVersion { get; private set; }

    public OnnxRuntimeCapi(string onnxRuntimeDllPath)
    {
        if (string.IsNullOrWhiteSpace(onnxRuntimeDllPath) || !File.Exists(onnxRuntimeDllPath))
            throw new FileNotFoundException("onnxruntime.dll not found.", onnxRuntimeDllPath);

        string fullPath = Path.GetFullPath(onnxRuntimeDllPath);
        hModule = LoadLibraryExW(fullPath, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
        if (hModule == IntPtr.Zero)
            hModule = LoadLibraryW(fullPath);
        if (hModule == IntPtr.Zero)
            throw new InvalidOperationException("Failed to load onnxruntime.dll (Win32 error " + Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture) + ").");

        try
        {
            IntPtr pGetApiBase = GetProcAddress(hModule, "OrtGetApiBase");
            if (pGetApiBase == IntPtr.Zero)
                throw new EntryPointNotFoundException("OrtGetApiBase export missing in onnxruntime.dll.");

            OrtGetApiBaseFn getApiBase = (OrtGetApiBaseFn)Marshal.GetDelegateForFunctionPointer(pGetApiBase, typeof(OrtGetApiBaseFn));
            IntPtr apiBasePtr = getApiBase();
            if (apiBasePtr == IntPtr.Zero)
                throw new InvalidOperationException("OrtGetApiBase returned null.");

            IntPtr* baseTable = (IntPtr*)apiBasePtr;
            OrtGetApiFn getApi = (OrtGetApiFn)Marshal.GetDelegateForFunctionPointer(baseTable[0], typeof(OrtGetApiFn));
            if (baseTable[1] != IntPtr.Zero)
            {
                OrtGetVersionStringFn getVer = (OrtGetVersionStringFn)Marshal.GetDelegateForFunctionPointer(baseTable[1], typeof(OrtGetVersionStringFn));
                RuntimeVersion = ReadUtf8NullTerminated(getVer());
            }
            else
            {
                RuntimeVersion = "unknown";
            }

            IntPtr apiPtr = IntPtr.Zero;
            uint[] probeVersions = { 20u, 19u, 18u, 17u, 16u, 15u, 14u, 13u, 12u, 11u, 10u };
            for (int i = 0; i < probeVersions.Length; i++)
            {
                apiPtr = getApi(probeVersions[i]);
                if (apiPtr != IntPtr.Zero)
                {
                    NegotiatedApiVersion = probeVersions[i];
                    break;
                }
            }
            if (apiPtr == IntPtr.Zero)
                throw new NotSupportedException("Unsupported onnxruntime.dll C-API version (expected ORT API >= 10).");

            BindApiTable((IntPtr*)apiPtr);

            IntPtr logIdPtr = AllocUtf8("MyCursorPetOcr");
            try
            {
                CheckStatus(fnCreateEnv(ORT_LOGGING_LEVEL_ERROR, logIdPtr, out ortEnv), "CreateEnv");
            }
            finally
            {
                Marshal.FreeHGlobal(logIdPtr);
            }

            CheckStatus(fnCreateCpuMemoryInfo(OrtArenaAllocator, OrtMemTypeDefault, out cpuMemInfo), "CreateCpuMemoryInfo");
            CheckStatus(fnGetDefaultAllocator(out defaultAllocator), "GetAllocatorWithDefaultOptions");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    void BindApiTable(IntPtr* t)
    {
        fnGetErrorMessage = Bind<GetErrorMessageFn>(t, 2);
        fnCreateEnv = Bind<CreateEnvFn>(t, 3);
        fnCreateSession = Bind<CreateSessionFn>(t, 7);
        fnRun = Bind<RunFn>(t, 9);
        fnCreateSessionOptions = Bind<CreateSessionOptionsFn>(t, 10);
        fnSetOptLevel = Bind<SetSessionGraphOptimizationLevelFn>(t, 23);
        fnSetIntraThreads = Bind<SetIntraOpNumThreadsFn>(t, 24);
        fnSetInterThreads = Bind<SetInterOpNumThreadsFn>(t, 25);
        fnSessionGetInputCount = Bind<SessionGetCountFn>(t, 30);
        fnSessionGetOutputCount = Bind<SessionGetCountFn>(t, 31);
        fnSessionGetInputTypeInfo = Bind<SessionGetTypeInfoFn>(t, 33);
        fnSessionGetInputName = Bind<SessionGetNameFn>(t, 36);
        fnSessionGetOutputName = Bind<SessionGetNameFn>(t, 37);
        fnCreateTensorWithData = Bind<CreateTensorWithDataAsOrtValueFn>(t, 49);
        fnGetTensorMutableData = Bind<GetTensorMutableDataFn>(t, 51);
        fnCastTypeInfoToTensorInfo = Bind<CastTypeInfoToTensorInfoFn>(t, 55);
        fnGetTensorElementType = Bind<GetTensorElementTypeFn>(t, 60);
        fnGetDimensionsCount = Bind<GetDimensionsCountFn>(t, 61);
        fnGetDimensions = Bind<GetDimensionsFn>(t, 62);
        fnGetTensorShapeElementCount = Bind<GetTensorShapeElementCountFn>(t, 64);
        fnGetTensorTypeAndShape = Bind<GetTensorTypeAndShapeFn>(t, 65);
        fnCreateCpuMemoryInfo = Bind<CreateCpuMemoryInfoFn>(t, 69);
        fnAllocatorFree = Bind<AllocatorFreeFn>(t, 76);
        fnGetDefaultAllocator = Bind<GetAllocatorWithDefaultOptionsFn>(t, 78);
        fnReleaseEnv = Bind<ReleaseHandleFn>(t, 92);
        fnReleaseStatus = Bind<ReleaseHandleFn>(t, 93);
        fnReleaseMemoryInfo = Bind<ReleaseHandleFn>(t, 94);
        fnReleaseSession = Bind<ReleaseHandleFn>(t, 95);
        fnReleaseValue = Bind<ReleaseHandleFn>(t, 96);
        fnReleaseTypeInfo = Bind<ReleaseHandleFn>(t, 98);
        fnReleaseTensorTypeAndShapeInfo = Bind<ReleaseHandleFn>(t, 99);
        fnReleaseSessionOptions = Bind<ReleaseHandleFn>(t, 100);
    }

    static T Bind<T>(IntPtr* table, int index) where T : class
    {
        IntPtr fnPtr = table[index];
        if (fnPtr == IntPtr.Zero)
            throw new EntryPointNotFoundException("OrtApi slot #" + index.ToString(CultureInfo.InvariantCulture) + " is null.");
        return Marshal.GetDelegateForFunctionPointer(fnPtr, typeof(T)) as T;
    }

    void CheckStatus(IntPtr status, string opName)
    {
        if (status == IntPtr.Zero) return;
        string msg = "unknown error";
        try
        {
            IntPtr msgPtr = fnGetErrorMessage(status);
            if (msgPtr != IntPtr.Zero)
                msg = ReadUtf8NullTerminated(msgPtr);
        }
        finally
        {
            fnReleaseStatus(status);
        }
        throw new InvalidOperationException("ONNX Runtime " + opName + " failed: " + msg);
    }

    public OnnxSessionInfo CreateSession(string modelPath, int intraOpThreads)
    {
        IntPtr opts = IntPtr.Zero;
        IntPtr session = IntPtr.Zero;
        try
        {
            CheckStatus(fnCreateSessionOptions(out opts), "CreateSessionOptions");
            CheckStatus(fnSetOptLevel(opts, ORT_ENABLE_ALL), "SetSessionGraphOptimizationLevel");
            CheckStatus(fnSetIntraThreads(opts, Math.Max(1, intraOpThreads)), "SetIntraOpNumThreads");
            CheckStatus(fnSetInterThreads(opts, 1), "SetInterOpNumThreads");
            CheckStatus(fnCreateSession(ortEnv, Path.GetFullPath(modelPath), opts, out session), "CreateSession");

            UIntPtr inCount, outCount;
            CheckStatus(fnSessionGetInputCount(session, out inCount), "SessionGetInputCount");
            CheckStatus(fnSessionGetOutputCount(session, out outCount), "SessionGetOutputCount");
            if (inCount.ToUInt64() < 1 || outCount.ToUInt64() < 1)
                throw new InvalidOperationException("ONNX model must have at least 1 input and 1 output.");

            string inputName = QuerySessionName(session, true, 0);
            string outputName = QuerySessionName(session, false, 0);
            long[] inputDims = QueryInputDims(session, 0);

            OnnxSessionInfo info = new OnnxSessionInfo();
            info.SessionPtr = session;
            info.InputName = inputName;
            info.OutputName = outputName;
            info.InputDims = inputDims;
            session = IntPtr.Zero; // Ownership transferred
            return info;
        }
        finally
        {
            if (session != IntPtr.Zero) fnReleaseSession(session);
            if (opts != IntPtr.Zero) fnReleaseSessionOptions(opts);
        }
    }

    public void ReleaseSession(OnnxSessionInfo info)
    {
        if (info == null || info.SessionPtr == IntPtr.Zero) return;
        IntPtr ptr = info.SessionPtr;
        info.SessionPtr = IntPtr.Zero;
        if (fnReleaseSession != null)
            fnReleaseSession(ptr);
    }

    string QuerySessionName(IntPtr session, bool isInput, int index)
    {
        IntPtr namePtr = IntPtr.Zero;
        try
        {
            IntPtr st = isInput
                ? fnSessionGetInputName(session, (UIntPtr)index, defaultAllocator, out namePtr)
                : fnSessionGetOutputName(session, (UIntPtr)index, defaultAllocator, out namePtr);
            CheckStatus(st, isInput ? "SessionGetInputName" : "SessionGetOutputName");
            return ReadUtf8NullTerminated(namePtr);
        }
        finally
        {
            if (namePtr != IntPtr.Zero)
            {
                IntPtr freeSt = fnAllocatorFree(defaultAllocator, namePtr);
                if (freeSt != IntPtr.Zero) fnReleaseStatus(freeSt);
            }
        }
    }

    long[] QueryInputDims(IntPtr session, int index)
    {
        IntPtr typeInfo = IntPtr.Zero;
        try
        {
            CheckStatus(fnSessionGetInputTypeInfo(session, (UIntPtr)index, out typeInfo), "SessionGetInputTypeInfo");
            IntPtr tensorInfoConst;
            CheckStatus(fnCastTypeInfoToTensorInfo(typeInfo, out tensorInfoConst), "CastTypeInfoToTensorInfo");
            if (tensorInfoConst == IntPtr.Zero) return new long[0];

            UIntPtr dimCountPtr;
            CheckStatus(fnGetDimensionsCount(tensorInfoConst, out dimCountPtr), "GetDimensionsCount");
            int dimCount = (int)dimCountPtr.ToUInt64();
            if (dimCount <= 0 || dimCount > 16) return new long[0];

            long[] dims = new long[dimCount];
            fixed (long* pDims = dims)
            {
                CheckStatus(fnGetDimensions(tensorInfoConst, pDims, dimCountPtr), "GetDimensions");
            }
            return dims;
        }
        finally
        {
            if (typeInfo != IntPtr.Zero)
                fnReleaseTypeInfo(typeInfo);
        }
    }

    public float[] RunFloat(OnnxSessionInfo session, float[] inputData, long[] inputShape, out long[] outputShape)
    {
        if (session == null || session.SessionPtr == IntPtr.Zero)
            throw new ObjectDisposedException("OnnxSessionInfo");

        IntPtr inTensor = IntPtr.Zero;
        IntPtr outTensor = IntPtr.Zero;
        IntPtr outShapeInfo = IntPtr.Zero;
        IntPtr inNamePtr = AllocUtf8(session.InputName);
        IntPtr outNamePtr = AllocUtf8(session.OutputName);

        try
        {
            fixed (float* pInput = inputData)
            fixed (long* pShape = inputShape)
            {
                UIntPtr byteLen = (UIntPtr)((ulong)inputData.Length * sizeof(float));
                CheckStatus(
                    fnCreateTensorWithData(
                        cpuMemInfo,
                        (IntPtr)pInput,
                        byteLen,
                        pShape,
                        (UIntPtr)inputShape.Length,
                        ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT,
                        out inTensor),
                    "CreateTensorWithDataAsOrtValue");

                IntPtr* inNames = stackalloc IntPtr[1];
                IntPtr* inValues = stackalloc IntPtr[1];
                IntPtr* outNames = stackalloc IntPtr[1];
                IntPtr* outValues = stackalloc IntPtr[1];
                inNames[0] = inNamePtr;
                inValues[0] = inTensor;
                outNames[0] = outNamePtr;
                outValues[0] = IntPtr.Zero;

                CheckStatus(
                    fnRun(
                        session.SessionPtr,
                        IntPtr.Zero,
                        inNames,
                        inValues,
                        (UIntPtr)1,
                        outNames,
                        (UIntPtr)1,
                        outValues),
                    "Run");

                outTensor = outValues[0];
                if (inTensor != IntPtr.Zero)
                {
                    fnReleaseValue(inTensor);
                    inTensor = IntPtr.Zero;
                }
            }

            if (outTensor == IntPtr.Zero)
                throw new InvalidOperationException("ONNX Runtime Run returned null output tensor.");

            CheckStatus(fnGetTensorTypeAndShape(outTensor, out outShapeInfo), "GetTensorTypeAndShape");
            int outElemType;
            CheckStatus(fnGetTensorElementType(outShapeInfo, out outElemType), "GetTensorElementType");
            if (outElemType != 1) // ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT == 1
                throw new InvalidOperationException("ONNX output tensor has unsupported element type " + outElemType.ToString(CultureInfo.InvariantCulture) + " (expected FLOAT=1).");
            UIntPtr dimCountPtr;
            CheckStatus(fnGetDimensionsCount(outShapeInfo, out dimCountPtr), "GetDimensionsCount");
            int dimCount = (int)dimCountPtr.ToUInt64();
            outputShape = new long[dimCount];
            if (dimCount > 0)
            {
                fixed (long* pOutDims = outputShape)
                {
                    CheckStatus(fnGetDimensions(outShapeInfo, pOutDims, dimCountPtr), "GetDimensions");
                }
            }

            UIntPtr elemCountPtr;
            CheckStatus(fnGetTensorShapeElementCount(outShapeInfo, out elemCountPtr), "GetTensorShapeElementCount");
            ulong elemCount = elemCountPtr.ToUInt64();
            if (elemCount > 64UL * 1024UL * 1024UL)
                throw new InvalidOperationException("ONNX output tensor unexpectedly large.");

            IntPtr outDataPtr;
            CheckStatus(fnGetTensorMutableData(outTensor, out outDataPtr), "GetTensorMutableData");

            float[] output = new float[(int)elemCount];
            if (elemCount > 0)
                Marshal.Copy(outDataPtr, output, 0, (int)elemCount);
            return output;
        }
        finally
        {
            if (outShapeInfo != IntPtr.Zero) fnReleaseTensorTypeAndShapeInfo(outShapeInfo);
            if (outTensor != IntPtr.Zero) fnReleaseValue(outTensor);
            if (inTensor != IntPtr.Zero) fnReleaseValue(inTensor);
            if (inNamePtr != IntPtr.Zero) Marshal.FreeHGlobal(inNamePtr);
            if (outNamePtr != IntPtr.Zero) Marshal.FreeHGlobal(outNamePtr);
        }
    }

    static IntPtr AllocUtf8(string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text ?? "");
        IntPtr ptr = Marshal.AllocHGlobal(utf8.Length + 1);
        if (utf8.Length > 0) Marshal.Copy(utf8, 0, ptr, utf8.Length);
        Marshal.WriteByte(ptr, utf8.Length, 0);
        return ptr;
    }

    internal static string ReadUtf8NullTerminated(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return "";
        int len = 0;
        while (Marshal.ReadByte(ptr, len) != 0 && len < 65536)
            len++;
        if (len == 0) return "";
        byte[] buf = new byte[len];
        Marshal.Copy(ptr, buf, 0, len);
        return Encoding.UTF8.GetString(buf);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (cpuMemInfo != IntPtr.Zero && fnReleaseMemoryInfo != null)
        {
            fnReleaseMemoryInfo(cpuMemInfo);
            cpuMemInfo = IntPtr.Zero;
        }
        if (ortEnv != IntPtr.Zero && fnReleaseEnv != null)
        {
            fnReleaseEnv(ortEnv);
            ortEnv = IntPtr.Zero;
        }
        if (hModule != IntPtr.Zero)
        {
            FreeLibrary(hModule);
            hModule = IntPtr.Zero;
        }
    }
}

internal sealed class OnnxSessionInfo
{
    public IntPtr SessionPtr;
    public string InputName;
    public string OutputName;
    public long[] InputDims;
}

// ===================== 6. ONNX DUAL-RECOGNIZER ENGINE (DBNET + LATIN_G2 + CH_REC) =====================

internal interface IWorkerOcrEngine : IDisposable
{
    OcrPackBackendKind BackendKind { get; }
    string DisplayName { get; }
    OcrDocumentResult Recognize(Bitmap bitmap, OcrLangMode mode, int requestId);
}

internal sealed unsafe class OnnxDualOcrEngine : IWorkerOcrEngine
{
    const int DetMaxSide = 1280;
    const int DynamicRecMaxChunkWidth = 960;

    readonly OnnxRuntimeCapi ort;
    readonly OnnxSessionInfo detSession;
    readonly OnnxSessionInfo latinSession;
    readonly List<string> latinDict;
    readonly OnnxSessionInfo chineseSession;
    readonly List<string> chineseDict;
    readonly string displayName;
    bool disposed;

    public OcrPackBackendKind BackendKind
    {
        get { return OcrPackBackendKind.OnnxDualPipeline; }
    }

    public string DisplayName
    {
        get { return displayName; }
    }

    public OnnxDualOcrEngine(OcrPackInspection pack)
    {
        int threads = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));
        ort = new OnnxRuntimeCapi(pack.OnnxRuntimeDllPath);
        try
        {
            detSession = ort.CreateSession(pack.DetModelPath, threads);
            if (!string.IsNullOrEmpty(pack.LatinRecModelPath) && !string.IsNullOrEmpty(pack.LatinDictPath))
            {
                latinSession = ort.CreateSession(pack.LatinRecModelPath, threads);
                latinDict = CtcDecoder.LoadDictionary(pack.LatinDictPath);
            }
            if (!string.IsNullOrEmpty(pack.ChineseRecModelPath) && !string.IsNullOrEmpty(pack.ChineseDictPath))
            {
                chineseSession = ort.CreateSession(pack.ChineseRecModelPath, threads);
                chineseDict = CtcDecoder.LoadDictionary(pack.ChineseDictPath);
            }
            displayName = pack.Status.ActiveBackendName;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public OcrDocumentResult Recognize(Bitmap bitmap, OcrLangMode mode, int requestId)
    {
        Stopwatch sw = Stopwatch.StartNew();
        OcrDocumentResult doc = new OcrDocumentResult
        {
            RequestId = requestId,
            TierUsed = OcrTierKind.Tier2NeuralOffline,
            BackendKind = OcrPackBackendKind.OnnxDualPipeline,
            BackendDisplayName = displayName,
            LanguageMode = mode,
            SourceWidth = bitmap.Width,
            SourceHeight = bitmap.Height
        };

        List<RectangleF> lineBoxes = DetectLines(bitmap);
        // Tiny single-line snippet fallback when DBNet shrinks away narrow crops.
        if (lineBoxes.Count == 0 && bitmap.Height <= 96 && bitmap.Width >= 16)
        {
            lineBoxes.Add(new RectangleF(0f, 0f, bitmap.Width, bitmap.Height));
        }

        int vnLineHits = 0;
        int cjkLineHits = 0;
        StringBuilder fullText = new StringBuilder(256);

        for (int i = 0; i < lineBoxes.Count; i++)
        {
            RectangleF rect = ClampRect(lineBoxes[i], bitmap.Width, bitmap.Height);
            if (rect.Width < 3f || rect.Height < 3f) continue;

            CtcDecodedLine decoded = RecognizeSingleLine(bitmap, rect, mode);
            if (decoded == null || string.IsNullOrWhiteSpace(decoded.Text))
                continue;
            if (lineBoxes.Count == 1 && rect.X == 0f && rect.Y == 0f && decoded.MeanConfidence < 0.50f)
                continue;

            if (CtcDecoder.HasValidVietnameseDiacriticWord(decoded.Text)) vnLineHits++;
            if (CtcDecoder.CountCjkChars(decoded.Text) > 0) cjkLineHits++;

            OcrLineBox line = new OcrLineBox
            {
                Text = decoded.Text,
                ImageRect = rect,
                Confidence = decoded.MeanConfidence,
                Words = decoded.Words
            };
            doc.Lines.Add(line);
            if (fullText.Length > 0) fullText.Append("\r\n");
            fullText.Append(decoded.Text);
        }

        doc.FullText = fullText.ToString().Normalize(NormalizationForm.FormC);
        if (vnLineHits > 0 && cjkLineHits > 0) doc.DetectedLanguageTag = "vi+zh";
        else if (vnLineHits > 0) doc.DetectedLanguageTag = "vi-VN";
        else if (cjkLineHits > 0) doc.DetectedLanguageTag = "zh-CN";
        else doc.DetectedLanguageTag = mode == OcrLangMode.Vietnamese ? "vi-VN" : (mode == OcrLangMode.Chinese ? "zh-CN" : "en-US");

        sw.Stop();
        doc.ElapsedMs = sw.ElapsedMilliseconds;
        return doc;
    }

    // The detector shrinks its input to DetMaxSide, which makes the text of a long scrolling capture unreadably
    // small. Tall images are read in overlapping slices instead; the overlap holds any line cut by a slice edge.
    List<RectangleF> DetectLines(Bitmap src)
    {
        const int Overlap = 160;
        int sliceH = Math.Max(DetMaxSide, src.Width);
        if (src.Height <= sliceH + Overlap) return DetectLinesInSlice(src);

        var all = new List<RectangleF>();
        for (int top = 0; ; top += sliceH - Overlap)
        {
            int h = Math.Min(sliceH, src.Height - top);
            bool last = top + h >= src.Height;
            using (var slice = src.Clone(new Rectangle(0, top, src.Width, h), PixelFormat.Format32bppArgb))
            {
                foreach (RectangleF found in DetectLinesInSlice(slice))
                {
                    if (top > 0 && found.Top < 2f || !last && found.Bottom > h - 2f) continue;
                    var box = new RectangleF(found.X, found.Y + top, found.Width, found.Height);
                    bool known = false;
                    for (int i = all.Count - 1; i >= 0 && !known; i--)
                    {
                        RectangleF both = RectangleF.Intersect(all[i], box);
                        known = both.Width * both.Height > 0.5f * Math.Min(all[i].Width * all[i].Height, box.Width * box.Height);
                    }
                    if (!known) all.Add(box);
                }
            }
            if (last) return all;
        }
    }

    List<RectangleF> DetectLinesInSlice(Bitmap src)
    {
        int srcW = src.Width;
        int srcH = src.Height;
        float ratio = 1f;
        int maxDim = Math.Max(srcW, srcH);
        if (maxDim > DetMaxSide)
            ratio = (float)DetMaxSide / (float)maxDim;

        int detW = Math.Max(32, ((int)Math.Round(srcW * ratio) + 31) / 32 * 32);
        int detH = Math.Max(32, ((int)Math.Round(srcH * ratio) + 31) / 32 * 32);

        float[] input = PrepareDetTensor(src, detW, detH);
        long[] inShape = { 1L, 3L, detH, detW };
        long[] outShape;
        float[] probMap = ort.RunFloat(detSession, input, inShape, out outShape);

        int mapH = detH;
        int mapW = detW;
        if (outShape != null && outShape.Length >= 2)
        {
            mapH = (int)outShape[outShape.Length - 2];
            mapW = (int)outShape[outShape.Length - 1];
        }

        return DbNetPostProcessor.ExtractTextBoxes(
            probMap,
            mapW,
            mapH,
            srcW,
            srcH,
            DbNetPostProcessor.DefaultBinThreshold,
            DbNetPostProcessor.DefaultBoxScoreThreshold,
            DbNetPostProcessor.DefaultUnclipRatio);
    }

    CtcDecodedLine RecognizeSingleLine(Bitmap fullImage, RectangleF rect, OcrLangMode mode)
    {
        Rectangle cropRect = new Rectangle(
            Math.Max(0, (int)Math.Floor(rect.X)),
            Math.Max(0, (int)Math.Floor(rect.Y)),
            Math.Max(1, Math.Min(fullImage.Width - Math.Max(0, (int)Math.Floor(rect.X)), (int)Math.Ceiling(rect.Width))),
            Math.Max(1, Math.Min(fullImage.Height - Math.Max(0, (int)Math.Floor(rect.Y)), (int)Math.Ceiling(rect.Height))));

        using (Bitmap lineCrop = new Bitmap(cropRect.Width, cropRect.Height, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(lineCrop))
                g.DrawImage(fullImage, new Rectangle(0, 0, cropRect.Width, cropRect.Height), cropRect, GraphicsUnit.Pixel);

            bool hasLatin = latinSession != null && latinDict != null;
            bool hasCh = chineseSession != null && chineseDict != null;

            if (mode == OcrLangMode.Vietnamese)
                return hasLatin ? RunRecognizerOnLine(latinSession, latinDict, lineCrop, rect, 64, 1) : RunRecognizerOnLine(chineseSession, chineseDict, lineCrop, rect, 48, 3);

            if (mode == OcrLangMode.Chinese)
                return hasCh ? RunRecognizerOnLine(chineseSession, chineseDict, lineCrop, rect, 48, 3) : RunRecognizerOnLine(latinSession, latinDict, lineCrop, rect, 64, 1);

            if (!hasLatin)
                return RunRecognizerOnLine(chineseSession, chineseDict, lineCrop, rect, 48, 3);
            if (!hasCh)
                return RunRecognizerOnLine(latinSession, latinDict, lineCrop, rect, 64, 1);

            // Auto / English with dual recognizers: run Latin first; cross-check CJK if confidence < 0.88.
            CtcDecodedLine latinRes = RunRecognizerOnLine(latinSession, latinDict, lineCrop, rect, 64, 1);
            if (mode == OcrLangMode.English && latinRes.MeanConfidence >= 0.85f && !string.IsNullOrWhiteSpace(latinRes.Text))
                return latinRes;
            if (latinRes.MeanConfidence >= 0.88f && CtcDecoder.HasValidVietnameseDiacriticWord(latinRes.Text))
                return latinRes;

            CtcDecodedLine chRes = RunRecognizerOnLine(chineseSession, chineseDict, lineCrop, rect, 48, 3);
            return SelectBestLineCandidate(latinRes, chRes);
        }
    }

    static CtcDecodedLine SelectBestLineCandidate(CtcDecodedLine latinRes, CtcDecodedLine chRes)
    {
        bool hasLatinText = latinRes != null && !string.IsNullOrWhiteSpace(latinRes.Text);
        bool hasChText = chRes != null && !string.IsNullOrWhiteSpace(chRes.Text);
        if (!hasLatinText) return chRes;
        if (!hasChText) return latinRes;

        float latinScore = latinRes.MeanConfidence;
        float chScore = chRes.MeanConfidence;

        if (CtcDecoder.HasValidVietnameseDiacriticWord(latinRes.Text) && latinRes.MeanConfidence >= 0.72f)
            latinScore += 0.14f;

        int cjkCount = CtcDecoder.CountCjkChars(chRes.Text);
        if (cjkCount >= 2 && chRes.MeanConfidence >= 0.72f)
            chScore += 0.14f;
        else if (cjkCount == 1 && chRes.MeanConfidence >= 0.80f)
            chScore += 0.08f;

        return chScore > latinScore ? chRes : latinRes;
    }

    CtcDecodedLine RunRecognizerOnLine(
        OnnxSessionInfo session,
        List<string> dict,
        Bitmap lineCrop,
        RectangleF lineRect,
        int defaultHeight,
        int defaultChannels)
    {
        if (session == null || dict == null) return new CtcDecodedLine();

        int targetC = defaultChannels;
        int targetH = defaultHeight;
        int fixedW = -1;

        if (session.InputDims != null && session.InputDims.Length == 4)
        {
            if (session.InputDims[1] == 1 || session.InputDims[1] == 3) targetC = (int)session.InputDims[1];
            if (session.InputDims[2] > 0 && session.InputDims[2] <= 256) targetH = (int)session.InputDims[2];
            if (session.InputDims[3] > 0) fixedW = (int)session.InputDims[3];
        }

        // Scale the crop to model target height first so valley splitting matches model width capacity.
        int scaledW = Math.Max(8, (int)Math.Round((double)lineCrop.Width * targetH / Math.Max(1, lineCrop.Height)));
        int maxChunkScaledW = fixedW > 0 ? fixedW : DynamicRecMaxChunkWidth;

        if (scaledW <= maxChunkScaledW)
        {
            int tensorW = fixedW > 0 ? fixedW : Math.Max(16, ((scaledW + 3) / 4) * 4);
            return RunRecognizerOnChunk(session, dict, lineCrop, lineRect, targetC, targetH, tensorW, scaledW);
        }

        // Convert maxChunkScaledW back to original lineCrop pixels and split along whitespace valleys.
        int maxCropChunkW = Math.Max(16, (int)Math.Floor((double)maxChunkScaledW * lineCrop.Height / Math.Max(1, targetH)));
        List<LineCropChunk> cropChunks = CtcDecoder.SplitWideLineCrop(lineCrop, maxCropChunkW);
        List<CtcDecodedLine> decodedParts = new List<CtcDecodedLine>(cropChunks.Count);

        for (int i = 0; i < cropChunks.Count; i++)
        {
            LineCropChunk ck = cropChunks[i];
            if (ck.Width <= 0) continue;

            using (Bitmap sub = new Bitmap(ck.Width, lineCrop.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(sub))
                {
                    g.DrawImage(
                        lineCrop,
                        new Rectangle(0, 0, ck.Width, lineCrop.Height),
                        new Rectangle(ck.StartX, 0, ck.Width, lineCrop.Height),
                        GraphicsUnit.Pixel);
                }

                float fracX0 = (float)ck.StartX / (float)lineCrop.Width;
                float fracW = (float)ck.Width / (float)lineCrop.Width;
                RectangleF subRect = new RectangleF(
                    lineRect.X + fracX0 * lineRect.Width,
                    lineRect.Y,
                    fracW * lineRect.Width,
                    lineRect.Height);

                int subScaledW = Math.Max(8, (int)Math.Round((double)ck.Width * targetH / Math.Max(1, lineCrop.Height)));
                int tensorW = fixedW > 0 ? fixedW : Math.Max(16, ((Math.Min(subScaledW, maxChunkScaledW) + 3) / 4) * 4);
                decodedParts.Add(RunRecognizerOnChunk(session, dict, sub, subRect, targetC, targetH, tensorW, Math.Min(subScaledW, tensorW)));
            }
        }

        return CtcDecoder.MergeChunkResults(decodedParts, cropChunks);
    }

    CtcDecodedLine RunRecognizerOnChunk(
        OnnxSessionInfo session,
        List<string> dict,
        Bitmap chunkBmp,
        RectangleF chunkRect,
        int targetC,
        int targetH,
        int tensorW,
        int validContentW)
    {
        float[] input = PrepareRecTensor(chunkBmp, targetC, targetH, tensorW, Math.Min(validContentW, tensorW));
        long[] inShape = { 1L, targetC, targetH, tensorW };
        long[] outShape;
        float[] logits = ort.RunFloat(session, input, inShape, out outShape);

        int timeSteps = 0;
        int numClasses = 0;
        bool needTranspose = false;
        if (outShape != null && outShape.Length == 3)
        {
            if (outShape[0] == 1)
            {
                int d1 = (int)outShape[1];
                int d2 = (int)outShape[2];
                int expectedMin = dict.Count;
                int expectedMax = dict.Count + 2;
                if (d1 >= expectedMin && d1 <= expectedMax && (d2 < expectedMin || d2 > expectedMax))
                {
                    numClasses = d1;
                    timeSteps = d2;
                    needTranspose = true;
                }
                else
                {
                    timeSteps = d1;
                    numClasses = d2;
                }
            }
            else if (outShape[1] == 1)
            {
                timeSteps = (int)outShape[0];
                numClasses = (int)outShape[2];
            }
        }
        else if (outShape != null && outShape.Length == 2)
        {
            timeSteps = (int)outShape[0];
            numClasses = (int)outShape[1];
        }

        if (timeSteps <= 0 || numClasses <= 1)
            return new CtcDecodedLine();

        if (needTranspose && logits.Length >= timeSteps * numClasses)
        {
            float[] transposed = new float[timeSteps * numClasses];
            for (int c = 0; c < numClasses; c++)
            {
                int srcOff = c * timeSteps;
                for (int t = 0; t < timeSteps; t++)
                    transposed[t * numClasses + c] = logits[srcOff + t];
            }
            logits = transposed;
        }

        // Scale word horizontal spans to the non-padded portion when right-padded into fixed width.
        float contentRatio = tensorW > 0 ? Math.Min(1f, (float)validContentW / (float)tensorW) : 1f;
        RectangleF effectiveRect = contentRatio > 0.05f && contentRatio < 0.99f
            ? new RectangleF(chunkRect.X, chunkRect.Y, chunkRect.Width / contentRatio, chunkRect.Height)
            : chunkRect;

        CtcDecodedLine decoded = CtcDecoder.DecodeGreedy(logits, timeSteps, numClasses, dict, 0, effectiveRect);
        for (int i = 0; i < decoded.Words.Count; i++)
        {
            RectangleF wr = decoded.Words[i].ImageRect;
            float right = Math.Min(chunkRect.Right, wr.Right);
            float left = Math.Max(chunkRect.Left, Math.Min(wr.Left, right - 1f));
            decoded.Words[i].ImageRect = new RectangleF(left, chunkRect.Y, Math.Max(1f, right - left), chunkRect.Height);
        }
        return decoded;
    }

    static float[] PrepareDetTensor(Bitmap src, int detW, int detH)
    {
        using (Bitmap resized = new Bitmap(detW, detH, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(resized))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                g.DrawImage(src, 0, 0, detW, detH);
            }

            int plane = detW * detH;
            float[] data = new float[3 * plane];
            BitmapData bd = resized.LockBits(new Rectangle(0, 0, detW, detH), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte* scan0 = (byte*)bd.Scan0;
                int stride = bd.Stride;
                const float inv255 = 1f / 255f;
                const float meanR = 0.485f, meanG = 0.456f, meanB = 0.406f;
                const float invStdR = 1f / 0.229f, invStdG = 1f / 0.224f, invStdB = 1f / 0.225f;

                fixed (float* pOut = data)
                {
                    float* pR = pOut;
                    float* pG = pOut + plane;
                    float* pB = pOut + 2 * plane;
                    for (int y = 0; y < detH; y++)
                    {
                        byte* row = scan0 + y * stride;
                        int rowBase = y * detW;
                        for (int x = 0; x < detW; x++)
                        {
                            int off = x * 4;
                            int idx = rowBase + x;
                            pR[idx] = (row[off + 2] * inv255 - meanR) * invStdR;
                            pG[idx] = (row[off + 1] * inv255 - meanG) * invStdG;
                            pB[idx] = (row[off] * inv255 - meanB) * invStdB;
                        }
                    }
                }
            }
            finally
            {
                resized.UnlockBits(bd);
            }
            return data;
        }
    }

    static float[] PrepareRecTensor(Bitmap crop, int channels, int targetH, int tensorW, int contentW)
    {
        int drawW = Math.Max(1, Math.Min(contentW, tensorW));
        using (Bitmap canvas = new Bitmap(tensorW, targetH, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.FromArgb(128, 128, 128));
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(crop, 0, 0, drawW, targetH);
            }

            int plane = tensorW * targetH;
            float[] data = new float[channels * plane];
            BitmapData bd = canvas.LockBits(new Rectangle(0, 0, tensorW, targetH), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte* scan0 = (byte*)bd.Scan0;
                int stride = bd.Stride;
                const float scale = 2f / 255f;

                fixed (float* pOut = data)
                {
                    if (channels == 1)
                    {
                        for (int y = 0; y < targetH; y++)
                        {
                            byte* row = scan0 + y * stride;
                            int rowBase = y * tensorW;
                            for (int x = 0; x < tensorW; x++)
                            {
                                int off = x * 4;
                                float gray = 0.299f * row[off + 2] + 0.587f * row[off + 1] + 0.114f * row[off];
                                pOut[rowBase + x] = gray * scale - 1f;
                            }
                        }
                    }
                    else
                    {
                        float* pC0 = pOut;
                        float* pC1 = pOut + plane;
                        float* pC2 = pOut + 2 * plane;
                        for (int y = 0; y < targetH; y++)
                        {
                            byte* row = scan0 + y * stride;
                            int rowBase = y * tensorW;
                            for (int x = 0; x < tensorW; x++)
                            {
                                int off = x * 4;
                                int idx = rowBase + x;
                                pC0[idx] = row[off] * scale - 1f;
                                pC1[idx] = row[off + 1] * scale - 1f;
                                pC2[idx] = row[off + 2] * scale - 1f;
                            }
                        }
                    }
                }
            }
            finally
            {
                canvas.UnlockBits(bd);
            }
            return data;
        }
    }

    static RectangleF ClampRect(RectangleF r, int w, int h)
    {
        float x0 = Math.Max(0f, Math.Min(r.X, w - 1));
        float y0 = Math.Max(0f, Math.Min(r.Y, h - 1));
        float x1 = Math.Max(x0 + 1f, Math.Min(r.Right, w));
        float y1 = Math.Max(y0 + 1f, Math.Min(r.Bottom, h));
        return new RectangleF(x0, y0, x1 - x0, y1 - y0);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (ort != null)
        {
            ort.ReleaseSession(detSession);
            ort.ReleaseSession(latinSession);
            ort.ReleaseSession(chineseSession);
            ort.Dispose();
        }
    }
}

// ===================== 7. TESSERACT 5 NATIVE C-API FALLBACK ENGINE =====================

internal sealed unsafe class Tesseract5NativeEngine : IWorkerOcrEngine
{
    const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x00000008u;
    const int RIL_TEXTLINE = 2;
    const int RIL_WORD = 3;
    const int PSM_AUTO = 3;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryExW(string lpFileName, IntPtr hFile, uint dwFlags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryW(string lpFileName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FreeLibrary(IntPtr hModule);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate IntPtr TessBaseAPICreateFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int TessBaseAPIInit3Fn(IntPtr handle, IntPtr datapathUtf8, IntPtr languageUtf8);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void TessBaseAPISetImageFn(IntPtr handle, IntPtr imageData, int width, int height, int bytesPerPixel, int bytesPerLine);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void TessBaseAPISetSourceResolutionFn(IntPtr handle, int ppi);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void TessBaseAPISetPageSegModeFn(IntPtr handle, int mode);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int TessBaseAPIRecognizeFn(IntPtr handle, IntPtr monitor);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate IntPtr TessBaseAPIGetIteratorFn(IntPtr handle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate IntPtr TessResultIteratorGetPageIteratorFn(IntPtr resultIter);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int TessResultIteratorNextFn(IntPtr resultIter, int level);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate IntPtr TessResultIteratorGetUTF8TextFn(IntPtr resultIter, int level);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int TessBoundingBoxFn(IntPtr iter, int level, out int left, out int top, out int right, out int bottom);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int TessPageIteratorIsAtBeginningOfFn(IntPtr pageIter, int level);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate float TessResultIteratorConfidenceFn(IntPtr resultIter, int level);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void TessResultIteratorDeleteFn(IntPtr resultIter);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void TessDeleteTextFn(IntPtr text);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void TessBaseAPIEndFn(IntPtr handle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void TessBaseAPIDeleteFn(IntPtr handle);

    readonly OcrPackInspection pack;
    readonly string displayName;
    readonly Dictionary<string, IntPtr> handleCache = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
    IntPtr hModule;
    bool disposed;

    TessBaseAPICreateFn fnCreate;
    TessBaseAPIInit3Fn fnInit3;
    TessBaseAPISetImageFn fnSetImage;
    TessBaseAPISetSourceResolutionFn fnSetPpi;
    TessBaseAPISetPageSegModeFn fnSetPsm;
    TessBaseAPIRecognizeFn fnRecognize;
    TessBaseAPIGetIteratorFn fnGetIterator;
    TessResultIteratorGetPageIteratorFn fnGetPageIterator;
    TessResultIteratorNextFn fnNext;
    TessResultIteratorGetUTF8TextFn fnGetUtf8Text;
    TessBoundingBoxFn fnPageBoundingBox;
    TessBoundingBoxFn fnResultBoundingBox;
    TessPageIteratorIsAtBeginningOfFn fnIsAtBeginningOf;
    TessResultIteratorConfidenceFn fnConfidence;
    TessResultIteratorDeleteFn fnDeleteIterator;
    TessDeleteTextFn fnDeleteText;
    TessBaseAPIEndFn fnEnd;
    TessBaseAPIDeleteFn fnDelete;

    public OcrPackBackendKind BackendKind
    {
        get { return OcrPackBackendKind.Tesseract5Native; }
    }

    public string DisplayName
    {
        get { return displayName; }
    }

    public Tesseract5NativeEngine(OcrPackInspection inspection)
    {
        pack = inspection;
        displayName = inspection.Status.ActiveBackendName;

        string fullPath = Path.GetFullPath(inspection.TesseractDllPath);
        hModule = LoadLibraryExW(fullPath, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
        if (hModule == IntPtr.Zero)
            hModule = LoadLibraryW(fullPath);
        if (hModule == IntPtr.Zero)
            throw new InvalidOperationException("Failed to load Tesseract DLL (Win32 error " + Marshal.GetLastWin32Error().ToString(CultureInfo.InvariantCulture) + ").");

        try
        {
            fnCreate = BindRequired<TessBaseAPICreateFn>("TessBaseAPICreate");
            fnInit3 = BindRequired<TessBaseAPIInit3Fn>("TessBaseAPIInit3");
            fnSetImage = BindRequired<TessBaseAPISetImageFn>("TessBaseAPISetImage");
            fnRecognize = BindRequired<TessBaseAPIRecognizeFn>("TessBaseAPIRecognize");
            fnGetIterator = BindRequired<TessBaseAPIGetIteratorFn>("TessBaseAPIGetIterator");
            fnNext = BindRequired<TessResultIteratorNextFn>("TessResultIteratorNext");
            fnGetUtf8Text = BindRequired<TessResultIteratorGetUTF8TextFn>("TessResultIteratorGetUTF8Text");
            fnConfidence = BindRequired<TessResultIteratorConfidenceFn>("TessResultIteratorConfidence");
            fnDeleteText = BindRequired<TessDeleteTextFn>("TessDeleteText");
            fnDelete = BindRequired<TessBaseAPIDeleteFn>("TessBaseAPIDelete");

            // Standard Tesseract 5 exports TessPageIteratorBoundingBox + TessResultIteratorGetPageIterator;
            // also probe TessResultIteratorBoundingBox for custom wrappers.
            fnGetPageIterator = BindOptional<TessResultIteratorGetPageIteratorFn>("TessResultIteratorGetPageIterator");
            if (fnGetPageIterator == null)
                fnGetPageIterator = BindOptional<TessResultIteratorGetPageIteratorFn>("TessResultIteratorGetPageIteratorConst");
            fnPageBoundingBox = BindOptional<TessBoundingBoxFn>("TessPageIteratorBoundingBox");
            fnResultBoundingBox = BindOptional<TessBoundingBoxFn>("TessResultIteratorBoundingBox");
            if (fnPageBoundingBox == null && fnResultBoundingBox == null)
                throw new EntryPointNotFoundException("Neither TessPageIteratorBoundingBox nor TessResultIteratorBoundingBox found.");

            fnIsAtBeginningOf = BindOptional<TessPageIteratorIsAtBeginningOfFn>("TessPageIteratorIsAtBeginningOf");
            fnSetPpi = BindOptional<TessBaseAPISetSourceResolutionFn>("TessBaseAPISetSourceResolution");
            fnSetPsm = BindOptional<TessBaseAPISetPageSegModeFn>("TessBaseAPISetPageSegMode");
            fnDeleteIterator = BindOptional<TessResultIteratorDeleteFn>("TessResultIteratorDelete");
            fnEnd = BindOptional<TessBaseAPIEndFn>("TessBaseAPIEnd");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    T BindRequired<T>(string symbol) where T : class
    {
        T del = BindOptional<T>(symbol);
        if (del == null)
            throw new EntryPointNotFoundException("Missing Tesseract export: " + symbol);
        return del;
    }

    T BindOptional<T>(string symbol) where T : class
    {
        IntPtr p = GetProcAddress(hModule, symbol);
        if (p == IntPtr.Zero) return null;
        return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
    }

    string ResolveLangSpec(OcrLangMode mode)
    {
        if (mode == OcrLangMode.Vietnamese)
            return pack.HasTessEng ? "vie+eng" : "vie";

        if (mode == OcrLangMode.Chinese)
        {
            List<string> c = new List<string>(3);
            if (pack.HasTessChiSim) c.Add("chi_sim");
            if (pack.HasTessChiTra) c.Add("chi_tra");
            if (pack.HasTessEng) c.Add("eng");
            if (c.Count > 0) return string.Join("+", c.ToArray());
            return "vie";
        }

        if (mode == OcrLangMode.English)
            return pack.HasTessEng ? "eng" : "vie";

        // Auto: prefer vie + eng (+ chi_sim if present)
        List<string> auto = new List<string>(3);
        if (pack.HasTessVie) auto.Add("vie");
        if (pack.HasTessEng) auto.Add("eng");
        if (pack.HasTessChiSim) auto.Add("chi_sim");
        else if (pack.HasTessChiTra) auto.Add("chi_tra");
        return auto.Count > 0 ? string.Join("+", auto.ToArray()) : "vie";
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetShortPathNameW(string longPath, StringBuilder shortPath, uint bufferLength);

    static string ResolveTesseractSafePath(string fullPath)
    {
        if (string.IsNullOrEmpty(fullPath)) return "";
        bool hasNonAscii = false;
        for (int i = 0; i < fullPath.Length; i++)
            if (fullPath[i] > 127) { hasNonAscii = true; break; }
        if (!hasNonAscii) return fullPath;

        try
        {
            StringBuilder sb = new StringBuilder(1024);
            uint n = GetShortPathNameW(fullPath, sb, (uint)sb.Capacity);
            if (n > 0 && n < sb.Capacity)
            {
                string shortP = sb.ToString();
                if (!string.IsNullOrEmpty(shortP) && Directory.Exists(shortP))
                    return shortP;
            }
        }
        catch (Exception) { }
        return fullPath;
    }

    IntPtr GetOrCreateHandle(string langSpec)
    {
        IntPtr existing;
        if (handleCache.TryGetValue(langSpec, out existing) && existing != IntPtr.Zero)
            return existing;

        IntPtr api = fnCreate();
        if (api == IntPtr.Zero)
            throw new InvalidOperationException("TessBaseAPICreate returned null.");

        string safeTessdata = ResolveTesseractSafePath(Path.GetFullPath(pack.TessdataDirPath));
        IntPtr dataPtr = AllocUtf8(safeTessdata);
        IntPtr langPtr = AllocUtf8(langSpec);
        try
        {
            int rc = fnInit3(api, dataPtr, langPtr);
            if (rc != 0)
            {
                fnDelete(api);
                throw new InvalidOperationException("TessBaseAPIInit3 failed for language '" + langSpec + "' (rc=" + rc.ToString(CultureInfo.InvariantCulture) + ").");
            }
            if (fnSetPsm != null) fnSetPsm(api, PSM_AUTO);
            handleCache[langSpec] = api;
            return api;
        }
        finally
        {
            Marshal.FreeHGlobal(dataPtr);
            Marshal.FreeHGlobal(langPtr);
        }
    }

    public OcrDocumentResult Recognize(Bitmap bitmap, OcrLangMode mode, int requestId)
    {
        Stopwatch sw = Stopwatch.StartNew();
        string langSpec = ResolveLangSpec(mode);
        IntPtr api = GetOrCreateHandle(langSpec);

        OcrDocumentResult doc = new OcrDocumentResult
        {
            RequestId = requestId,
            TierUsed = OcrTierKind.Tier2NeuralOffline,
            BackendKind = OcrPackBackendKind.Tesseract5Native,
            BackendDisplayName = displayName,
            LanguageMode = mode,
            DetectedLanguageTag = langSpec,
            SourceWidth = bitmap.Width,
            SourceHeight = bitmap.Height
        };

        int w = bitmap.Width;
        int h = bitmap.Height;
        int strideRgb = w * 3;
        byte[] rgb = ExtractRgbBuffer(bitmap, w, h);

        fixed (byte* pRgb = rgb)
        {
            fnSetImage(api, (IntPtr)pRgb, w, h, 3, strideRgb);
            if (fnSetPpi != null) fnSetPpi(api, 300);
            int recRc = fnRecognize(api, IntPtr.Zero);
            if (recRc != 0)
                throw new InvalidOperationException("TessBaseAPIRecognize failed (rc=" + recRc.ToString(CultureInfo.InvariantCulture) + ").");
        }

        IntPtr iter = fnGetIterator(api);
        if (iter != IntPtr.Zero)
        {
            try
            {
                ExtractLinesFromIterator(iter, doc);
            }
            finally
            {
                if (fnDeleteIterator != null) fnDeleteIterator(iter);
            }
        }

        sw.Stop();
        doc.ElapsedMs = sw.ElapsedMilliseconds;
        return doc;
    }

    void ExtractLinesFromIterator(IntPtr resultIter, OcrDocumentResult doc)
    {
        IntPtr pageIter = fnGetPageIterator != null ? fnGetPageIterator(resultIter) : resultIter;
        OcrLineBox currentLine = null;
        float lastLineMidY = -1000f;
        float lastLineH = 0f;

        do
        {
            IntPtr textPtr = fnGetUtf8Text(resultIter, RIL_WORD);
            string wordText = "";
            if (textPtr != IntPtr.Zero)
            {
                try
                {
                    wordText = OnnxRuntimeCapi.ReadUtf8NullTerminated(textPtr).Trim().Normalize(NormalizationForm.FormC);
                }
                finally
                {
                    fnDeleteText(textPtr);
                }
            }

            if (string.IsNullOrEmpty(wordText))
                continue;

            int l = 0, t = 0, r = 0, b = 0;
            bool gotBox = false;
            if (fnPageBoundingBox != null && pageIter != IntPtr.Zero)
                gotBox = fnPageBoundingBox(pageIter, RIL_WORD, out l, out t, out r, out b) != 0;
            else if (fnResultBoundingBox != null)
                gotBox = fnResultBoundingBox(resultIter, RIL_WORD, out l, out t, out r, out b) != 0;

            RectangleF rect = gotBox && r > l && b > t
                ? new RectangleF(l, t, r - l, b - t)
                : new RectangleF(0f, 0f, 1f, 1f);

            float conf = fnConfidence(resultIter, RIL_WORD) / 100f;
            if (conf < 0f) conf = 0f;
            if (conf > 1f) conf = 1f;

            bool newLine = currentLine == null;
            if (!newLine && fnIsAtBeginningOf != null && pageIter != IntPtr.Zero)
            {
                newLine = fnIsAtBeginningOf(pageIter, RIL_TEXTLINE) != 0;
            }
            else if (!newLine)
            {
                float midY = rect.Y + rect.Height * 0.5f;
                float tol = Math.Max(8f, Math.Min(rect.Height, lastLineH) * 0.6f);
                if (Math.Abs(midY - lastLineMidY) > tol)
                    newLine = true;
            }

            if (newLine)
            {
                FinalizeTesseractLine(currentLine, doc);
                currentLine = new OcrLineBox();
                currentLine.ImageRect = rect;
                lastLineMidY = rect.Y + rect.Height * 0.5f;
                lastLineH = rect.Height;
            }
            else
            {
                currentLine.ImageRect = RectangleF.Union(currentLine.ImageRect, rect);
            }

            currentLine.Words.Add(new OcrWordBox
            {
                Text = wordText,
                ImageRect = rect,
                Confidence = conf
            });
        }
        while (fnNext(resultIter, RIL_WORD) != 0);

        FinalizeTesseractLine(currentLine, doc);

        StringBuilder full = new StringBuilder(256);
        for (int i = 0; i < doc.Lines.Count; i++)
        {
            if (full.Length > 0) full.Append("\r\n");
            full.Append(doc.Lines[i].Text);
        }
        doc.FullText = full.ToString().Normalize(NormalizationForm.FormC);
    }

    static void FinalizeTesseractLine(OcrLineBox line, OcrDocumentResult doc)
    {
        if (line == null || line.Words.Count == 0) return;
        float confSum = 0f;
        for (int i = 0; i < line.Words.Count; i++)
            confSum += line.Words[i].Confidence;
        line.Confidence = confSum / line.Words.Count;
        line.Text = CtcDecoder.JoinWordsCleanly(line.Words).Normalize(NormalizationForm.FormC);
        if (!string.IsNullOrWhiteSpace(line.Text))
            doc.Lines.Add(line);
    }

    static byte[] ExtractRgbBuffer(Bitmap bmp, int w, int h)
    {
        byte[] rgb = new byte[w * h * 3];
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;
            int dst = 0;
            for (int y = 0; y < h; y++)
            {
                byte* row = scan0 + y * stride;
                for (int x = 0; x < w; x++)
                {
                    int off = x * 4;
                    rgb[dst++] = row[off + 2]; // R
                    rgb[dst++] = row[off + 1]; // G
                    rgb[dst++] = row[off];     // B
                }
            }
        }
        finally
        {
            bmp.UnlockBits(bd);
        }
        return rgb;
    }

    static IntPtr AllocUtf8(string s)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(s ?? "");
        IntPtr ptr = Marshal.AllocHGlobal(bytes.Length + 1);
        if (bytes.Length > 0) Marshal.Copy(bytes, 0, ptr, bytes.Length);
        Marshal.WriteByte(ptr, bytes.Length, 0);
        return ptr;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (KeyValuePair<string, IntPtr> kv in handleCache)
        {
            if (kv.Value != IntPtr.Zero)
            {
                try
                {
                    if (fnEnd != null) fnEnd(kv.Value);
                    if (fnDelete != null) fnDelete(kv.Value);
                }
                catch (Exception) { }
            }
        }
        handleCache.Clear();
        if (hModule != IntPtr.Zero)
        {
            FreeLibrary(hModule);
            hModule = IntPtr.Zero;
        }
    }
}

// ===================== 8. OUT-OF-PROCESS WORKER HOST (--ocr-worker) =====================

public static class OcrNeuralWorkerHost
{
    public const int DefaultIdleTimeoutSeconds = 300;

    public static int RunWorkerMain(string[] args)
    {
        int parentPid = -1;
        string pipeName = "";
        string ocrDir = "";
        int idleSeconds = DefaultIdleTimeoutSeconds;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "--parent-pid" && i + 1 < args.Length)
                int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out parentPid);
            else if (a == "--pipe" && i + 1 < args.Length)
                pipeName = args[++i];
            else if (a == "--ocr-dir" && i + 1 < args.Length)
                ocrDir = args[++i];
            else if (a == "--idle-sec" && i + 1 < args.Length)
                int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out idleSeconds);
        }

        if (string.IsNullOrWhiteSpace(pipeName) || string.IsNullOrWhiteSpace(ocrDir))
            return 2;
        if (idleSeconds < 5) idleSeconds = 5;
        if (idleSeconds > 3600) idleSeconds = 3600;

        // Re-verify integrity inside the worker process before loading any native DLL.
        OcrPackInspection pack = OcrPackLocator.InspectDirectory(ocrDir, ocrDir, ocrDir);
        if (!pack.Status.IsInstalled || !string.IsNullOrEmpty(pack.Status.IntegrityError))
            return 3;

        IWorkerOcrEngine engine = null;
        try
        {
            if (pack.Status.BackendKind == OcrPackBackendKind.OnnxDualPipeline)
                engine = new OnnxDualOcrEngine(pack);
            else if (pack.Status.BackendKind == OcrPackBackendKind.Tesseract5Native)
                engine = new Tesseract5NativeEngine(pack);
            else
                return 4;

            return RunPipeServerLoop(pipeName, parentPid, idleSeconds, engine);
        }
        catch (Exception)
        {
            return 5;
        }
        finally
        {
            if (engine != null)
            {
                try { engine.Dispose(); }
                catch (Exception) { }
            }
        }
    }

    internal static int RunPipeServerLoop(string pipeName, int parentPid, int idleSeconds, IWorkerOcrEngine engine)
    {
        using (ManualResetEvent shutdownEvent = new ManualResetEvent(false))
        {
            long lastActivityTicks = DateTime.UtcNow.Ticks;
            long idleLimitTicks = TimeSpan.FromSeconds(idleSeconds).Ticks;

            if (parentPid > 0)
            {
                Thread watchdog = new Thread(delegate()
                {
                    WatchParentProcess(parentPid, shutdownEvent);
                });
                watchdog.IsBackground = true;
                watchdog.Name = "OcrWorkerParentWatchdog";
                watchdog.Start();
            }

            while (!shutdownEvent.WaitOne(0))
            {
                long elapsedTicks = DateTime.UtcNow.Ticks - Interlocked.Read(ref lastActivityTicks);
                if (elapsedTicks >= idleLimitTicks)
                    break;

                using (NamedPipeServerStream server = new NamedPipeServerStream(
                    pipeName,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous))
                {
                    if (!WaitForClientWithTimeout(server, shutdownEvent, ref lastActivityTicks, idleLimitTicks))
                        break;

                    Interlocked.Exchange(ref lastActivityTicks, DateTime.UtcNow.Ticks);
                    bool requestedShutdown = HandleClientSession(server, engine, shutdownEvent, ref lastActivityTicks, idleLimitTicks);
                    if (requestedShutdown)
                        break;
                }
            }
        }
        return 0;
    }

    static void WatchParentProcess(int parentPid, ManualResetEvent shutdownEvent)
    {
        try
        {
            using (Process parent = Process.GetProcessById(parentPid))
            {
                parent.WaitForExit();
            }
        }
        catch (Exception)
        {
            // Parent already exited or inaccessible.
        }
        try { shutdownEvent.Set(); }
        catch (ObjectDisposedException) { }
    }

    static bool WaitForClientWithTimeout(
        NamedPipeServerStream server,
        ManualResetEvent shutdownEvent,
        ref long lastActivityTicks,
        long idleLimitTicks)
    {
        IAsyncResult ar = server.BeginWaitForConnection(null, null);
        WaitHandle[] handles = { ar.AsyncWaitHandle, shutdownEvent };

        while (true)
        {
            long remainingTicks = idleLimitTicks - (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastActivityTicks));
            if (remainingTicks <= 0)
                return false;

            int sliceMs = (int)Math.Min(500L, Math.Max(50L, remainingTicks / TimeSpan.TicksPerMillisecond));
            int signaled = WaitHandle.WaitAny(handles, sliceMs);
            if (signaled == 0)
            {
                try
                {
                    server.EndWaitForConnection(ar);
                    return true;
                }
                catch (Exception)
                {
                    return false;
                }
            }
            if (signaled == 1)
                return false;
        }
    }

    static bool HandleClientSession(
        NamedPipeServerStream server,
        IWorkerOcrEngine engine,
        ManualResetEvent shutdownEvent,
        ref long lastActivityTicks,
        long idleLimitTicks)
    {
        try
        {
            while (server.IsConnected && !shutdownEvent.WaitOne(0))
            {
                long deadlineTicks = Interlocked.Read(ref lastActivityTicks) + idleLimitTicks;
                byte opCode;
                byte[] payload;
                bool timedOutOrCancelled;
                if (!OcrIpcProtocol.TryReadFrameCancellable(
                    server,
                    shutdownEvent,
                    deadlineTicks,
                    out opCode,
                    out payload,
                    out timedOutOrCancelled))
                {
                    return timedOutOrCancelled;
                }

                Interlocked.Exchange(ref lastActivityTicks, DateTime.UtcNow.Ticks);

                if (opCode == OcrIpcProtocol.OpShutdown)
                {
                    OcrIpcProtocol.WriteFrame(server, OcrIpcProtocol.OpAck, null);
                    return true;
                }

                if (opCode == OcrIpcProtocol.OpPing)
                {
                    byte[] pong = OcrIpcProtocol.SerializePong(engine.BackendKind, engine.DisplayName);
                    OcrIpcProtocol.WriteFrame(server, OcrIpcProtocol.OpPong, pong);
                    continue;
                }

                if (opCode == OcrIpcProtocol.OpRecognize)
                {
                    OcrDocumentResult res = ExecuteRecognizePayload(engine, payload);
                    byte[] resBytes = OcrIpcProtocol.SerializeDocumentResult(res);
                    OcrIpcProtocol.WriteFrame(server, OcrIpcProtocol.OpRecognizeResult, resBytes);
                    Interlocked.Exchange(ref lastActivityTicks, DateTime.UtcNow.Ticks);
                    continue;
                }

                byte[] errBytes = Encoding.UTF8.GetBytes("Unsupported OCR IPC opcode: " + opCode.ToString(CultureInfo.InvariantCulture));
                OcrIpcProtocol.WriteFrame(server, OcrIpcProtocol.OpError, errBytes);
            }
        }
        catch (IOException)
        {
            // Client disconnected between requests; keep warm until idle timeout or next connect.
        }
        catch (Exception)
        {
            // Recover cleanly back to accept loop unless shutdown was requested.
        }
        return false;
    }

    static OcrDocumentResult ExecuteRecognizePayload(IWorkerOcrEngine engine, byte[] payload)
    {
        int reqId = 0;
        OcrLangMode mode = OcrLangMode.Auto;
        try
        {
            byte[] pngBytes;
            OcrIpcProtocol.DeserializeRecognizeRequest(payload, out reqId, out mode, out pngBytes);
            if (pngBytes == null || pngBytes.Length == 0)
            {
                return new OcrDocumentResult
                {
                    RequestId = reqId,
                    TierUsed = OcrTierKind.Tier2NeuralOffline,
                    BackendKind = engine.BackendKind,
                    BackendDisplayName = engine.DisplayName,
                    LanguageMode = mode,
                    ErrorMessage = "Empty image payload."
                };
            }

            using (MemoryStream ms = new MemoryStream(pngBytes, false))
            using (Bitmap bmp = new Bitmap(ms))
            {
                return engine.Recognize(bmp, mode, reqId);
            }
        }
        catch (Exception ex)
        {
            return new OcrDocumentResult
            {
                RequestId = reqId,
                TierUsed = OcrTierKind.Tier2NeuralOffline,
                BackendKind = engine.BackendKind,
                BackendDisplayName = engine.DisplayName,
                LanguageMode = mode,
                ErrorMessage = ex.Message
            };
        }
    }
}

// ===================== 9. TIER 2 NEURAL BACKEND CLIENT (IOcrBackend) =====================

public sealed class OcrNeuralBackend : IOcrBackend, IDisposable
{
    readonly object sync = new object();
    readonly IOcrPackLocator locator;
    readonly string workerExePath;

    OcrPackStatus cachedStatus;
    Process workerProcess;
    int ownedWorkerPid;
    string activePipeName;
    string activeOcrDir;
    NamedPipeClientStream pipeClient;
    volatile bool disposed;
    int abortCount;
    const int RecognitionTimeoutMs = 180000;

    public OcrNeuralBackend()
        : this(new OcrPackLocator(), null)
    {
    }

    public OcrNeuralBackend(IOcrPackLocator packLocator)
        : this(packLocator, null)
    {
    }

    public OcrNeuralBackend(IOcrPackLocator packLocator, string executablePath)
    {
        locator = packLocator != null ? packLocator : new OcrPackLocator();
        workerExePath = string.IsNullOrWhiteSpace(executablePath)
            ? ResolveCurrentExecutablePath()
            : executablePath;
        cachedStatus = locator.GetStatus();
    }

    public IOcrPackLocator Locator
    {
        get { return locator; }
    }

    public OcrTierKind Tier
    {
        get { return OcrTierKind.Tier2NeuralOffline; }
    }

    public OcrPackBackendKind BackendKind
    {
        get
        {
            OcrPackStatus st = cachedStatus;
            return st != null ? st.BackendKind : OcrPackBackendKind.None;
        }
    }

    public string DisplayName
    {
        get
        {
            OcrPackStatus st = cachedStatus;
            if (st != null && st.IsInstalled && !string.IsNullOrEmpty(st.ActiveBackendName))
                return st.ActiveBackendName;
            return "Offline Neural OCR (Tier 2)";
        }
    }

    public bool IsAvailable
    {
        get
        {
            if (disposed) return false;
            OcrPackStatus st = cachedStatus;
            return st != null && st.IsInstalled && string.IsNullOrEmpty(st.IntegrityError);
        }
    }

    public OcrPackStatus GetPackStatus()
    {
        // Called on the UI thread: must not wait for the lock a running recognition holds.
        OcrPackStatus st = cachedStatus;
        return st != null ? st.Clone() : locator.GetStatus();
    }

    // Ends the recognition in progress so its lock is released at once.
    void AbortRunningRecognition()
    {
        Interlocked.Increment(ref abortCount);
        Process running = workerProcess;
        try { if (running != null) running.Kill(); } catch (Exception) { }
    }

    public OcrPackStatus Rescan()
    {
        AbortRunningRecognition();
        lock (sync)
        {
            OcrPackStatus next = locator.Rescan();
            cachedStatus = next;

            // Always recycle any warm worker on explicit Rescan so newly added/replaced ONNX/Tesseract models activate immediately.
            StopOwnedWorkerLocked();

            return next.Clone();
        }
    }

    public string OpenOcrFolder()
    {
        return locator.OpenOcrFolder();
    }

    public OcrDocumentResult Recognize(Bitmap sourceImage, OcrLangMode mode, int requestId)
    {
        Stopwatch sw = Stopwatch.StartNew();
        if (sourceImage == null || sourceImage.Width <= 0 || sourceImage.Height <= 0)
        {
            return new OcrDocumentResult
            {
                RequestId = requestId,
                TierUsed = OcrTierKind.Tier2NeuralOffline,
                LanguageMode = mode,
                ErrorMessage = "Source image is empty."
            };
        }

        OcrPackStatus st = cachedStatus;
        if (disposed || st == null || !st.IsInstalled || !string.IsNullOrEmpty(st.IntegrityError))
        {
            string err = (st != null && !string.IsNullOrEmpty(st.IntegrityError))
                ? st.IntegrityError
                : "Tier 2 offline OCR pack is not installed.";
            return new OcrDocumentResult
            {
                RequestId = requestId,
                TierUsed = OcrTierKind.Tier2NeuralOffline,
                BackendKind = OcrPackBackendKind.None,
                BackendDisplayName = DisplayName,
                LanguageMode = mode,
                SuggestTier2Pack = true,
                ErrorMessage = err
            };
        }

        byte[] pngBytes = EncodePngToMemory(sourceImage);
        byte[] reqPayload = OcrIpcProtocol.SerializeRecognizeRequest(requestId, mode, pngBytes);

        lock (sync)
        {
            if (disposed)
            {
                return new OcrDocumentResult
                {
                    RequestId = requestId,
                    TierUsed = OcrTierKind.Tier2NeuralOffline,
                    LanguageMode = mode,
                    ErrorMessage = "OCR backend has been disposed."
                };
            }

            // Retry once ONLY on transient post-connect pipe EOF/idle timeout; abort immediately on fatal worker startup/load failure.
            Exception lastEx = null;
            int abortsBefore = Thread.VolatileRead(ref abortCount);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool connected = false;
                Timer stuck = null;
                try
                {
                    EnsureWorkerConnectedLocked(st);
                    connected = true;
                    stuck = new Timer(delegate { AbortRunningRecognition(); }, null, RecognitionTimeoutMs, Timeout.Infinite);
                    OcrIpcProtocol.WriteFrame(pipeClient, OcrIpcProtocol.OpRecognize, reqPayload);

                    byte opCode;
                    byte[] respPayload;
                    if (!OcrIpcProtocol.TryReadFrame(pipeClient, out opCode, out respPayload))
                        throw new EndOfStreamException("OCR worker closed pipe unexpectedly.");

                    if (opCode == OcrIpcProtocol.OpRecognizeResult)
                    {
                        OcrDocumentResult res = OcrIpcProtocol.DeserializeDocumentResult(respPayload);
                        sw.Stop();
                        if (res.ElapsedMs <= 0) res.ElapsedMs = sw.ElapsedMilliseconds;
                        if (res.SourceWidth <= 0) res.SourceWidth = sourceImage.Width;
                        if (res.SourceHeight <= 0) res.SourceHeight = sourceImage.Height;
                        return res;
                    }

                    string workerErr = (opCode == OcrIpcProtocol.OpError && respPayload != null)
                        ? Encoding.UTF8.GetString(respPayload)
                        : "Unexpected OCR worker response opcode: " + opCode.ToString(CultureInfo.InvariantCulture);
                    throw new InvalidOperationException(workerErr);
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    int exitCode = -1;
                    try
                    {
                        if (workerProcess != null && workerProcess.HasExited)
                            exitCode = workerProcess.ExitCode;
                    }
                    catch (Exception) { }
                    StopOwnedWorkerLocked();
                    // Never waste time retrying fatal DLL/model/integrity load failures (exit codes 3, 4, 5) or pre-connect crashes.
                    if (!connected || exitCode == 3 || exitCode == 4 || exitCode == 5
                        || Thread.VolatileRead(ref abortCount) != abortsBefore)
                        break;
                }
                finally { if (stuck != null) stuck.Dispose(); }
            }

            sw.Stop();
            return new OcrDocumentResult
            {
                RequestId = requestId,
                TierUsed = OcrTierKind.Tier2NeuralOffline,
                BackendKind = st.BackendKind,
                BackendDisplayName = st.ActiveBackendName,
                LanguageMode = mode,
                ElapsedMs = sw.ElapsedMilliseconds,
                SourceWidth = sourceImage.Width,
                SourceHeight = sourceImage.Height,
                ErrorMessage = "Tier 2 OCR worker failed: " + (lastEx != null ? lastEx.Message : "unknown error")
            };
        }
    }

    void EnsureWorkerConnectedLocked(OcrPackStatus st)
    {
        bool workerAlive = workerProcess != null && !workerProcess.HasExited;
        bool sameDir = string.Equals(activeOcrDir, st.InstalledPath, StringComparison.OrdinalIgnoreCase);

        if (workerAlive && sameDir && pipeClient != null && pipeClient.IsConnected)
            return;

        if (!workerAlive || !sameDir)
        {
            StopOwnedWorkerLocked();
            StartWorkerLocked(st.InstalledPath);
        }

        if (pipeClient != null)
        {
            try { pipeClient.Dispose(); }
            catch (Exception) { }
            pipeClient = null;
        }

        NamedPipeClientStream client = new NamedPipeClientStream(".", activePipeName, PipeDirection.InOut, PipeOptions.None);
        try
        {
            Stopwatch waitSw = Stopwatch.StartNew();
            const int maxWaitMs = 15000;
            while (true)
            {
                if (workerProcess != null && workerProcess.HasExited)
                {
                    int code = workerProcess.ExitCode;
                    throw new InvalidOperationException("OCR worker exited during startup (exit code " + code.ToString(CultureInfo.InvariantCulture) + " — verify DLL/model files in OCR folder).");
                }
                int remain = maxWaitMs - (int)waitSw.ElapsedMilliseconds;
                if (remain <= 0)
                    throw new TimeoutException("Timed out waiting for OCR worker pipe.");
                try
                {
                    client.Connect(Math.Min(200, remain));
                    break;
                }
                catch (TimeoutException)
                {
                    // Loop and re-check workerProcess.HasExited immediately.
                }
            }
            pipeClient = client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    void StartWorkerLocked(string ocrDir)
    {
        if (string.IsNullOrWhiteSpace(workerExePath) || !File.Exists(workerExePath))
            throw new FileNotFoundException("Worker executable not found.", workerExePath);

        int myPid = Process.GetCurrentProcess().Id;
        string pipeName = "MyCursorPet.Ocr." + myPid.ToString(CultureInfo.InvariantCulture) + "." + Guid.NewGuid().ToString("N");
        string normalizedDir = Path.GetFullPath(ocrDir);
        if (normalizedDir.Length > 3)
            normalizedDir = normalizedDir.TrimEnd('\\');
        string args = string.Format(
            CultureInfo.InvariantCulture,
            "--ocr-worker --parent-pid {0} --pipe \"{1}\" --ocr-dir \"{2}\"",
            myPid,
            pipeName,
            normalizedDir);

        ProcessStartInfo psi = new ProcessStartInfo(workerExePath, args);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.WindowStyle = ProcessWindowStyle.Hidden;

        Process p = Process.Start(psi);
        if (p == null)
            throw new InvalidOperationException("Failed to launch --ocr-worker process.");

        workerProcess = p;
        ownedWorkerPid = p.Id;
        activePipeName = pipeName;
        activeOcrDir = ocrDir;
    }

    void StopOwnedWorkerLocked()
    {
        if (pipeClient != null)
        {
            try
            {
                if (pipeClient.IsConnected)
                {
                    OcrIpcProtocol.WriteFrame(pipeClient, OcrIpcProtocol.OpShutdown, null);
                }
            }
            catch (Exception) { }
            try { pipeClient.Dispose(); }
            catch (Exception) { }
            pipeClient = null;
        }

        // Kill ONLY the exact child process instance/PID spawned by this backend (never by process name).
        if (workerProcess != null)
        {
            try
            {
                if (!workerProcess.HasExited)
                {
                    if (!workerProcess.WaitForExit(300))
                    {
                        if (workerProcess.Id == ownedWorkerPid)
                        {
                            workerProcess.Kill();
                            workerProcess.WaitForExit(1500);
                        }
                    }
                }
            }
            catch (Exception) { }
            try { workerProcess.Dispose(); }
            catch (Exception) { }
            workerProcess = null;
        }

        ownedWorkerPid = 0;
        activePipeName = null;
        activeOcrDir = null;
    }

    static byte[] EncodePngToMemory(Bitmap bmp)
    {
        using (MemoryStream ms = new MemoryStream(32768))
        {
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    static string ResolveCurrentExecutablePath()
    {
        try
        {
            using (Process cur = Process.GetCurrentProcess())
            {
                if (cur.MainModule != null && !string.IsNullOrEmpty(cur.MainModule.FileName))
                    return cur.MainModule.FileName;
            }
        }
        catch (Exception) { }
        return typeof(OcrNeuralBackend).Assembly.Location;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        AbortRunningRecognition();
        lock (sync)
        {
            StopOwnedWorkerLocked();
        }
    }

    // ===================== 10. SELF-TEST SUITE =====================

    public static void RunSelfTest()
    {
        TestPackLocator();
        TestDbNetPostProcessor();
        TestCtcDecoderAndWideSplit();
        TestBinaryIpcRoundTripAndPipe();
        TestUnavailableFastPath();
    }

    static void TestPackLocator()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "MyCursorPet_OcrPackTest_" + Guid.NewGuid().ToString("N"));
        string portable = Path.Combine(tempRoot, "portable_ocr");
        string local = Path.Combine(tempRoot, "local_ocr");
        try
        {
            // 1. Empty directory -> not installed, accurate MissingFiles & HumanGuide
            OcrPackLocator loc = new OcrPackLocator(portable, local);
            OcrPackStatus emptyStatus = loc.GetStatus();
            if (emptyStatus.IsInstalled)
                throw new InvalidOperationException("Empty OCR folder reported IsInstalled=true.");
            if (emptyStatus.BackendKind != OcrPackBackendKind.None)
                throw new InvalidOperationException("Empty OCR folder reported non-None BackendKind.");
            if (emptyStatus.MissingFiles.Count < 4)
                throw new InvalidOperationException("Empty OCR folder MissingFiles count too small.");
            if (emptyStatus.HumanGuide.IndexOf(portable, StringComparison.Ordinal) < 0
                || emptyStatus.HumanGuide.IndexOf(local, StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("HumanGuide missing lookup folder paths.");

            // 2. Partial ONNX directory -> not installed, lists present & remaining missing files
            Directory.CreateDirectory(portable);
            File.WriteAllBytes(Path.Combine(portable, OcrPackLocator.FileOnnxRuntimeDll), new byte[] { 0x4D, 0x5A, 0x90, 0x00 });
            File.WriteAllBytes(Path.Combine(portable, OcrPackLocator.FileDbNetDet), new byte[] { 0x08, 0x01, 0x12, 0x02 });
            OcrPackStatus partialStatus = loc.Rescan();
            if (partialStatus.IsInstalled)
                throw new InvalidOperationException("Partial ONNX folder reported IsInstalled=true.");
            if (partialStatus.PresentFiles.Count != 2)
                throw new InvalidOperationException("Partial ONNX folder expected 2 PresentFiles, got " + partialStatus.PresentFiles.Count.ToString(CultureInfo.InvariantCulture));
            if (partialStatus.MissingFiles.Count < 2)
                throw new InvalidOperationException("Partial ONNX folder did not report missing recognizer files.");

            // 3. Complete ONNX Dual Pipeline + valid SHA-256 manifest.json -> ready!
            string latinPath = Path.Combine(portable, OcrPackLocator.FileLatinRecPrimary);
            string latinDictPath = Path.Combine(portable, OcrPackLocator.FileLatinDict);
            string chPath = Path.Combine(portable, OcrPackLocator.FileChineseRec);
            string chDictPath = Path.Combine(portable, OcrPackLocator.FileChineseDict);
            File.WriteAllBytes(latinPath, new byte[] { 1, 2, 3, 4, 5, 6 });
            File.WriteAllText(latinDictPath, "a\nb\n \nệ\n", Encoding.UTF8);
            File.WriteAllBytes(chPath, new byte[] { 9, 8, 7, 6 });
            File.WriteAllText(chDictPath, "你\n好\n", Encoding.UTF8);

            string ortHash = OcrPackLocator.ComputeFileSha256Hex(Path.Combine(portable, OcrPackLocator.FileOnnxRuntimeDll));
            string detHash = OcrPackLocator.ComputeFileSha256Hex(Path.Combine(portable, OcrPackLocator.FileDbNetDet));
            string manifestValid = string.Format(
                CultureInfo.InvariantCulture,
                "{{ \"files\": [ {{ \"path\": \"onnxruntime.dll\", \"size\": 4, \"sha256\": \"{0}\" }}, {{ \"path\": \"ch_PP-OCRv4_det_infer.onnx\", \"size\": 4, \"sha256\": \"{1}\" }} ] }}",
                ortHash, detHash);
            string manifestPath = Path.Combine(portable, OcrPackLocator.FileManifestJson);
            File.WriteAllText(manifestPath, manifestValid, Encoding.UTF8);

            OcrPackStatus readyOnnx = loc.Rescan();
            if (!readyOnnx.IsInstalled || readyOnnx.BackendKind != OcrPackBackendKind.OnnxDualPipeline)
                throw new InvalidOperationException("Valid ONNX pack failed to detect as ready: " + readyOnnx.IntegrityError);
            if (!readyOnnx.SupportsVietnamese || !readyOnnx.SupportsChinese || !readyOnnx.SupportsEnglish)
                throw new InvalidOperationException("Valid ONNX dual pack missing language capability flags.");
            if (!string.IsNullOrEmpty(readyOnnx.IntegrityError))
                throw new InvalidOperationException("Valid manifest reported IntegrityError: " + readyOnnx.IntegrityError);

            // 4. Corrupted SHA-256 manifest (tamper 1 byte in onnxruntime.dll) -> IntegrityError set, IsInstalled=false
            File.WriteAllBytes(Path.Combine(portable, OcrPackLocator.FileOnnxRuntimeDll), new byte[] { 0x4D, 0x5A, 0x90, 0xFF });
            OcrPackStatus corruptStatus = loc.Rescan();
            if (corruptStatus.IsInstalled || string.IsNullOrEmpty(corruptStatus.IntegrityError))
                throw new InvalidOperationException("Corrupted SHA-256 pack was not rejected.");

            // 5. Path traversal attempt inside manifest.json -> strictly rejected
            File.WriteAllText(manifestPath, "{ \"files\": [ { \"path\": \"../escape.dll\", \"size\": 1 } ] }", Encoding.UTF8);
            OcrPackStatus traversalStatus = loc.Rescan();
            if (traversalStatus.IsInstalled || string.IsNullOrEmpty(traversalStatus.IntegrityError))
                throw new InvalidOperationException("Manifest path traversal was not rejected.");

            // 5b. Decoy manifest omitting active runtime DLL (onnxruntime.dll) -> strictly rejected
            File.WriteAllBytes(Path.Combine(portable, OcrPackLocator.FileOnnxRuntimeDll), new byte[] { 0x4D, 0x5A, 0x90, 0x00 });
            string decoyManifest = string.Format(
                CultureInfo.InvariantCulture,
                "{{ \"files\": [ {{ \"path\": \"ch_PP-OCRv4_det_infer.onnx\", \"size\": 4, \"sha256\": \"{0}\" }} ] }}",
                detHash);
            File.WriteAllText(manifestPath, decoyManifest, Encoding.UTF8);
            OcrPackStatus decoyStatus = loc.Rescan();
            if (decoyStatus.IsInstalled || string.IsNullOrEmpty(decoyStatus.IntegrityError))
                throw new InvalidOperationException("Decoy manifest omitting runtime DLL was not rejected.");

            // 5c. Deeply nested JSON (>32 levels) -> rejected safely without StackOverflowException
            StringBuilder deepJson = new StringBuilder(128);
            for (int d = 0; d < 40; d++) deepJson.Append("{\"a\":");
            deepJson.Append("1");
            for (int d = 0; d < 40; d++) deepJson.Append('}');
            File.WriteAllText(manifestPath, deepJson.ToString(), Encoding.UTF8);
            OcrPackStatus deepStatus = loc.Rescan();
            if (deepStatus.IsInstalled || string.IsNullOrEmpty(deepStatus.IntegrityError))
                throw new InvalidOperationException("Deeply nested manifest.json was not rejected.");

            // 6. Clean portable, test Tesseract 5 fallback in localAppData + sha256sums.txt
            Directory.Delete(portable, true);
            Directory.CreateDirectory(Path.Combine(local, OcrPackLocator.DirTessdata));
            string tessDll = Path.Combine(local, OcrPackLocator.FileTesseractPrimary);
            string vieData = Path.Combine(local, OcrPackLocator.DirTessdata, OcrPackLocator.FileTessVie);
            string chiData = Path.Combine(local, OcrPackLocator.DirTessdata, OcrPackLocator.FileTessChiSim);
            File.WriteAllBytes(tessDll, new byte[] { 0x4D, 0x5A, 0x01, 0x02 });
            File.WriteAllBytes(vieData, new byte[] { 0x54, 0x45, 0x53, 0x53 });
            File.WriteAllBytes(chiData, new byte[] { 0x43, 0x48, 0x49, 0x53 });

            string sumsPath = Path.Combine(local, OcrPackLocator.FileSha256Sums);
            File.WriteAllText(
                sumsPath,
                OcrPackLocator.ComputeFileSha256Hex(tessDll) + "  tesseract50.dll\n"
                + OcrPackLocator.ComputeFileSha256Hex(vieData) + "  tessdata/vie.traineddata\n",
                Encoding.UTF8);

            OcrPackStatus tessReady = loc.Rescan();
            if (!tessReady.IsInstalled || tessReady.BackendKind != OcrPackBackendKind.Tesseract5Native)
                throw new InvalidOperationException("Valid Tesseract 5 fallback pack failed detection: " + tessReady.IntegrityError);
            if (!tessReady.SupportsVietnamese || !tessReady.SupportsChinese)
                throw new InvalidOperationException("Tesseract 5 capability flags mismatch.");

            // Corrupt sha256sums.txt -> must fail integrity check
            File.WriteAllText(sumsPath, new string('0', 64) + "  tesseract50.dll\n", Encoding.UTF8);
            OcrPackStatus badSums = loc.Rescan();
            if (badSums.IsInstalled || string.IsNullOrEmpty(badSums.IntegrityError))
                throw new InvalidOperationException("Corrupted sha256sums.txt was not rejected.");

            // 7. Writable folder probe without spawning Explorer
            string ensured = loc.EnsureWritableDropFolder();
            if (!Directory.Exists(ensured))
                throw new InvalidOperationException("EnsureWritableDropFolder failed to create target directory.");
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, true);
            }
            catch (Exception) { }
        }
    }

    static void TestDbNetPostProcessor()
    {
        int mapW = 128;
        int mapH = 64;
        float[] prob = new float[mapW * mapH];

        // Line 1: x=[10..70], y=[10..17] (w=61, h=8), strong prob 0.90
        FillRect(prob, mapW, 10, 10, 70, 17, 0.90f);
        // Line 2: x=[14..94], y=[38..45] (w=81, h=8), strong prob 0.88
        FillRect(prob, mapW, 14, 38, 94, 45, 0.88f);
        // Noise blob: x=[95..110], y=[10..16], weak prob 0.40 (< 0.55 score threshold -> must drop)
        FillRect(prob, mapW, 95, 10, 110, 16, 0.40f);

        List<RectangleF> boxes = DbNetPostProcessor.ExtractTextBoxes(prob, mapW, mapH, 256, 128, 0.30f, 0.55f, 1.60f);
        if (boxes.Count != 2)
            throw new InvalidOperationException("DBNet expected 2 boxes (noise filtered), got " + boxes.Count.ToString(CultureInfo.InvariantCulture));
        if (!(boxes[0].Y < boxes[1].Y))
            throw new InvalidOperationException("DBNet boxes not sorted top-to-bottom.");

        // Unclip check: raw h=8 -> area=488, perim=138, d=488*1.6/138=5.658 -> expanded mapH=8+11.316=19.316 -> srcH=38.63
        float expectedSrcH = (8f + 2f * (61f * 8f * 1.60f / (2f * (61f + 8f)))) * 2f;
        if (Math.Abs(boxes[0].Height - expectedSrcH) > 1.0f)
            throw new InvalidOperationException("DBNet unclip height mismatch: got " + boxes[0].Height.ToString(CultureInfo.InvariantCulture));

        // Verify transitive multi-column reading order (Row 1 right, Row 2, Row 1 left -> sorted R1L, R1R, R2)
        List<RectangleF> unsorted = new List<RectangleF>
        {
            new RectangleF(200, 12, 80, 20),
            new RectangleF(20, 60, 120, 20),
            new RectangleF(18, 10, 90, 20)
        };
        List<RectangleF> ordered = DbNetPostProcessor.SortBoxesReadingOrder(unsorted);
        if (ordered[0].X != 18f || ordered[1].X != 200f || ordered[2].Y != 60f)
            throw new InvalidOperationException("Reading-order box sorting failed.");
    }

    static void FillRect(float[] map, int mapW, int x0, int y0, int x1, int y1, float val)
    {
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                map[y * mapW + x] = val;
    }

    static void TestCtcDecoderAndWideSplit()
    {
        // Vietnamese test: "Nguyễn hệ thống" with CTC blank(0) and repeated emissions.
        string[] vnDict = { "N", "g", "u", "y", "ễ", "n", " ", "h", "ệ", "t", "ố" };
        // Sequence: [N, N, 0, g, u, y, ễ, ễ, n, 0, ' ', h, ệ, 0, ' ', t, h, ố, n, g]
        int[] vnSeq = { 1, 1, 0, 2, 3, 4, 5, 5, 6, 0, 7, 8, 9, 0, 7, 10, 8, 11, 6, 2 };
        float[] vnLogits = BuildSyntheticLogits(vnSeq, vnDict.Length + 1, 6.0f, -2.0f);
        CtcDecodedLine vnRes = CtcDecoder.DecodeGreedy(vnLogits, vnSeq.Length, vnDict.Length + 1, vnDict, 0, new RectangleF(10f, 20f, 300f, 32f));

        if (!string.Equals(vnRes.Text, "Nguyễn hệ thống", StringComparison.Ordinal))
            throw new InvalidOperationException("CTC Vietnamese decode mismatch: '" + vnRes.Text + "'");
        if (vnRes.Words.Count != 3 || vnRes.Words[0].Text != "Nguyễn" || vnRes.Words[1].Text != "hệ" || vnRes.Words[2].Text != "thống")
            throw new InvalidOperationException("CTC Vietnamese word segmentation mismatch.");
        if (vnRes.MeanConfidence < 0.90f || vnRes.MeanConfidence > 1.0f)
            throw new InvalidOperationException("CTC softmax confidence out of range: " + vnRes.MeanConfidence.ToString(CultureInfo.InvariantCulture));
        if (!(vnRes.Words[0].ImageRect.X < vnRes.Words[1].ImageRect.X && vnRes.Words[1].ImageRect.X < vnRes.Words[2].ImageRect.X))
            throw new InvalidOperationException("CTC word boxes not monotonically positioned.");

        // Chinese test: "你好世界" with blank & repeats + CJK space cleanup
        string[] zhDict = { "你", "好", "世", "界" };
        int[] zhSeq = { 0, 1, 1, 0, 2, 0, 3, 3, 4, 0 };
        float[] zhLogits = BuildSyntheticLogits(zhSeq, zhDict.Length + 1, 5.5f, -1.5f);
        CtcDecodedLine zhRes = CtcDecoder.DecodeGreedy(zhLogits, zhSeq.Length, zhDict.Length + 1, zhDict, 0, new RectangleF(0f, 0f, 160f, 32f));
        if (!string.Equals(zhRes.Text, "你好世界", StringComparison.Ordinal))
            throw new InvalidOperationException("CTC Chinese decode mismatch: '" + zhRes.Text + "'");

        // Wide 15-word sentence valley split test: verify splits fall cleanly inside whitespace gaps
        using (Bitmap wide = new Bitmap(1200, 64, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(wide))
            {
                g.Clear(Color.White);
                using (SolidBrush br = new SolidBrush(Color.Black))
                {
                    for (int w = 0; w < 15; w++)
                        g.FillRectangle(br, 10 + w * 78, 12, 58, 40); // 20px whitespace gaps between words
                }
            }

            List<LineCropChunk> chunks = CtcDecoder.SplitWideLineCrop(wide, 320);
            if (chunks.Count < 4)
                throw new InvalidOperationException("Wide line splitter expected >= 4 chunks, got " + chunks.Count.ToString(CultureInfo.InvariantCulture));
            for (int c = 1; c < chunks.Count; c++)
            {
                int splitX = chunks[c].StartX;
                Color px = wide.GetPixel(splitX, 32);
                if (px.R < 200)
                    throw new InvalidOperationException("Wide line split sliced through word ink at x=" + splitX.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    static float[] BuildSyntheticLogits(int[] targetClasses, int numClasses, float peakLogit, float bgLogit)
    {
        float[] data = new float[targetClasses.Length * numClasses];
        for (int t = 0; t < targetClasses.Length; t++)
        {
            int off = t * numClasses;
            for (int c = 0; c < numClasses; c++)
                data[off + c] = bgLogit;
            data[off + targetClasses[t]] = peakLogit;
        }
        return data;
    }

    static void TestBinaryIpcRoundTripAndPipe()
    {
        OcrDocumentResult original = new OcrDocumentResult
        {
            RequestId = 42,
            TierUsed = OcrTierKind.Tier2NeuralOffline,
            BackendKind = OcrPackBackendKind.OnnxDualPipeline,
            BackendDisplayName = "ONNX Neural OCR (Vi + ZH + EN)",
            LanguageMode = OcrLangMode.Auto,
            DetectedLanguageTag = "vi+zh",
            FullText = "Nguyễn Thị Minh Nguyệt — Hệ thống xử lý ảnh (ệ, ộ, ữ, ẳ, đ)\r\n你好世界！微信截图测试",
            TranslatedFullText = "Nguyen Thi Minh Nguyet — Image Processing System\r\nHello World!",
            WarningBanner = "",
            SuggestTier2Pack = false,
            ErrorMessage = "",
            ElapsedMs = 87,
            SourceWidth = 800,
            SourceHeight = 240
        };

        OcrLineBox l1 = new OcrLineBox
        {
            Text = "Nguyễn Thị Minh Nguyệt",
            TranslatedText = "Nguyen Thi Minh Nguyet",
            ImageRect = new RectangleF(12.5f, 18.25f, 340.5f, 28.75f),
            Confidence = 0.975f
        };
        l1.Words.Add(new OcrWordBox { Text = "Nguyễn", ImageRect = new RectangleF(12.5f, 18.25f, 84.0f, 28.75f), Confidence = 0.98f });
        l1.Words.Add(new OcrWordBox { Text = "Thị", ImageRect = new RectangleF(102.0f, 18.25f, 44.0f, 28.75f), Confidence = 0.97f });
        original.Lines.Add(l1);

        OcrLineBox l2 = new OcrLineBox
        {
            Text = "你好世界！",
            TranslatedText = "Hello World!",
            ImageRect = new RectangleF(14.0f, 64.0f, 180.0f, 30.0f),
            Confidence = 0.99f
        };
        l2.Words.Add(new OcrWordBox { Text = "你好世界！", ImageRect = new RectangleF(14.0f, 64.0f, 180.0f, 30.0f), Confidence = 0.99f });
        original.Lines.Add(l2);

        // 1. Direct frame + payload round-trip in memory
        byte[] payload = OcrIpcProtocol.SerializeDocumentResult(original);
        OcrDocumentResult restored;
        using (MemoryStream ms = new MemoryStream())
        {
            OcrIpcProtocol.WriteFrame(ms, OcrIpcProtocol.OpRecognizeResult, payload);
            ms.Position = 0;
            byte op;
            byte[] readPayload;
            if (!OcrIpcProtocol.TryReadFrame(ms, out op, out readPayload) || op != OcrIpcProtocol.OpRecognizeResult)
                throw new InvalidOperationException("IPC frame read failed.");
            restored = OcrIpcProtocol.DeserializeDocumentResult(readPayload);
        }

        if (restored.RequestId != original.RequestId
            || restored.TierUsed != original.TierUsed
            || restored.BackendKind != original.BackendKind
            || restored.FullText != original.FullText
            || restored.ElapsedMs != original.ElapsedMs
            || restored.SourceWidth != original.SourceWidth
            || restored.Lines.Count != 2
            || restored.Lines[0].Words.Count != 2
            || restored.Lines[0].Words[0].Text != "Nguyễn"
            || Math.Abs(restored.Lines[0].ImageRect.X - 12.5f) > 1e-4f
            || restored.Lines[1].Text != "你好世界！")
        {
            throw new InvalidOperationException("IPC DocumentResult round-trip fidelity mismatch.");
        }

        // 2. Real local NamedPipeServerStream <-> NamedPipeClientStream Ping + Shutdown round-trip
        string testPipe = "MyCursorPet.Ocr.SelfTest." + Guid.NewGuid().ToString("N");
        Exception serverEx = null;
        using (DummySelfTestEngine dummyEngine = new DummySelfTestEngine())
        {
            Thread serverThread = new Thread(delegate()
            {
                try { OcrNeuralWorkerHost.RunPipeServerLoop(testPipe, -1, 10, dummyEngine); }
                catch (Exception ex) { serverEx = ex; }
            });
            serverThread.IsBackground = true;
            serverThread.Start();

            using (NamedPipeClientStream client = new NamedPipeClientStream(".", testPipe, PipeDirection.InOut))
            {
                client.Connect(5000);
                OcrIpcProtocol.WriteFrame(client, OcrIpcProtocol.OpPing, null);
                byte op;
                byte[] pongBytes;
                if (!OcrIpcProtocol.TryReadFrame(client, out op, out pongBytes) || op != OcrIpcProtocol.OpPong)
                    throw new InvalidOperationException("Named pipe Ping/Pong failed.");
                OcrPackBackendKind pKind;
                string pName;
                OcrIpcProtocol.DeserializePong(pongBytes, out pKind, out pName);
                if (pKind != OcrPackBackendKind.OnnxDualPipeline || pName != "SelfTestEngine")
                    throw new InvalidOperationException("Named pipe Pong content mismatch.");

                OcrIpcProtocol.WriteFrame(client, OcrIpcProtocol.OpShutdown, null);
                byte ackOp;
                byte[] ackPayload;
                OcrIpcProtocol.TryReadFrame(client, out ackOp, out ackPayload);
            }

            if (!serverThread.Join(5000))
                throw new InvalidOperationException("Named pipe worker server did not exit cleanly on shutdown.");
            if (serverEx != null)
                throw new InvalidOperationException("Named pipe server error: " + serverEx.Message);
        }
    }

    static void TestUnavailableFastPath()
    {
        string nonExistent = Path.Combine(Path.GetTempPath(), "MyCursorPet_NoOcrPack_" + Guid.NewGuid().ToString("N"));
        OcrPackLocator loc = new OcrPackLocator(nonExistent, nonExistent);
        using (OcrNeuralBackend backend = new OcrNeuralBackend(loc))
        {
            Stopwatch sw = Stopwatch.StartNew();
            bool avail = backend.IsAvailable;
            sw.Stop();
            if (avail)
                throw new InvalidOperationException("Unavailable backend returned IsAvailable=true.");
            if (sw.ElapsedMilliseconds >= 5)
                throw new InvalidOperationException("Unavailable IsAvailable fast-path too slow: " + sw.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) + " ms.");

            using (Bitmap bmp = new Bitmap(32, 16, PixelFormat.Format32bppArgb))
            {
                OcrDocumentResult res = backend.Recognize(bmp, OcrLangMode.Vietnamese, 99);
                if (res.RequestId != 99 || !res.SuggestTier2Pack || string.IsNullOrEmpty(res.ErrorMessage))
                    throw new InvalidOperationException("Unavailable Recognize did not return clean Tier 2 suggestion.");
            }
        }
    }

    sealed class DummySelfTestEngine : IWorkerOcrEngine
    {
        public OcrPackBackendKind BackendKind { get { return OcrPackBackendKind.OnnxDualPipeline; } }
        public string DisplayName { get { return "SelfTestEngine"; } }
        public OcrDocumentResult Recognize(Bitmap bitmap, OcrLangMode mode, int requestId)
        {
            return new OcrDocumentResult { RequestId = requestId, FullText = "ok" };
        }
        public void Dispose() { }
    }
}
