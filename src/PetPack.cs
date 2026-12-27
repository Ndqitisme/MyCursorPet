using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

// Stage 3 (Item 17): Portable .petpack ZIP Export/Import (built-in System.IO.Compression, zero external DLLs!)
// Hardened against Zip-Bomb DoS, Zip-Slip, DOS reserved names, and malformed cursor blobs.
sealed class PetPackManifest
{
    public string Name = "MyCursorPet Pack";
    public string Author = "Community";
    public int Coat = Characters.Snowball;
    public int Size = 2;
    public int PowerOverride = 0;
    public int IdleToyMode = IdleToys.Any;
    public int Theme = 0;
    public int CursorToy = CursorToys.Signature;
    public bool WearGlasses = false;
}

static class PetPackManager
{
    const long MaxZipBytes = 10L * 1024 * 1024;
    const long MaxManifestBytes = 64L * 1024;
    const long MaxCursorBytes = 4L * 1024 * 1024;
    const int MaxManifestLines = 200;

    static readonly HashSet<string> ReservedWinNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static readonly string PacksDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyCursorPet", "Packs");

    static string PackErr(int langId, int code)
    {
        switch (code)
        {
            case 1: // Not found
                switch (langId)
                {
                    case 0: return "File .petpack không tồn tại.";
                    case 2: return ".petpack 文件不存在。";
                    case 3: return ".petpack 檔案不存在。";
                    case 4: return ".petpack ファイルが見つかりません。";
                    case 5: return ".petpack 파일을 찾을 수 없습니다.";
                    default: return ".petpack file not found.";
                }
            case 2: // Too large
                switch (langId)
                {
                    case 0: return "Gói .petpack vượt quá giới hạn an toàn 10 MB.";
                    case 2: return ".petpack 文件超过 10 MB 安全限制。";
                    case 3: return ".petpack 檔案超過 10 MB 安全限制。";
                    case 4: return ".petpack は 10 MB の安全上限を超えています。";
                    case 5: return ".petpack 파일이 10 MB 안전 제한을 초과했습니다.";
                    default: return ".petpack exceeds the 10 MB safety limit.";
                }
            case 3: // Missing manifest
                switch (langId)
                {
                    case 0: return "Thiếu manifest.txt trong gói .petpack.";
                    case 2: return ".petpack 中缺少 manifest.txt。";
                    case 3: return ".petpack 中缺少 manifest.txt。";
                    case 4: return ".petpack に manifest.txt がありません。";
                    case 5: return ".petpack에 manifest.txt가 없습니다.";
                    default: return "Missing manifest.txt inside .petpack.";
                }
            case 4: // Invalid format
                switch (langId)
                {
                    case 0: return "Định dạng manifest.txt không hợp lệ (không phải gói MyCursorPet).";
                    case 2: return "manifest.txt 格式无效（非 MyCursorPet 资源包）。";
                    case 3: return "manifest.txt 格式無效（非 MyCursorPet 資源包）。";
                    case 4: return "manifest.txt の形式が無効です（MyCursorPet パックではありません）。";
                    case 5: return "manifest.txt 형식이 올바르지 않습니다(MyCursorPet 팩 아님).";
                    default: return "Invalid manifest.txt format (not a MyCursorPet pack).";
                }
            default: // Oversized / corrupt entry
                switch (langId)
                {
                    case 0: return "Dữ liệu bên trong .petpack vượt ngưỡng an toàn hoặc bị hỏng.";
                    case 2: return ".petpack 内部数据超出安全限制或已损坏。";
                    case 3: return ".petpack 內部資料超出安全限制或已損毀。";
                    case 4: return ".petpack 内のデータが安全上限を超えているか破損しています。";
                    case 5: return ".petpack 내부 데이터가 안전 제한을 초과했거나 손상되었습니다.";
                    default: return "Data inside .petpack exceeds safety limits or is corrupted.";
                }
        }
    }

    static long CopyBounded(Stream src, Stream dst, long maxBytes)
    {
        byte[] buf = new byte[8192];
        long total = 0;
        int n;
        while ((n = src.Read(buf, 0, buf.Length)) > 0)
        {
            total += n;
            if (total > maxBytes)
                throw new InvalidDataException("Decompressed entry exceeds safety limit");
            dst.Write(buf, 0, n);
        }
        return total;
    }

    static bool HasValidCursorMagic(byte[] data, string ext)
    {
        if (data == null || data.Length < 8) return false;
        if (ext == ".png")
            return data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
                   data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A;
        if (ext == ".ico")
            return data[0] == 0x00 && data[1] == 0x00 && data[2] == 0x01 && data[3] == 0x00;
        if (ext == ".cur")
            return data[0] == 0x00 && data[1] == 0x00 && data[2] == 0x02 && data[3] == 0x00;
        return false;
    }

    public static void ExportPack(string outZipPath, PetPackManifest m, string customCursorPath)
    {
        if (m == null) throw new ArgumentNullException("m");
        string tmp = outZipPath + ".tmp";
        try
        {
            if (File.Exists(tmp)) File.Delete(tmp);
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var me = zip.CreateEntry("manifest.txt", CompressionLevel.Optimal);
                using (var sw = new StreamWriter(me.Open(), Encoding.UTF8))
                {
                    sw.WriteLine("format=mycursorpet-pack-v1");
                    sw.WriteLine("name=" + SanitizeLine(m.Name));
                    sw.WriteLine("author=" + SanitizeLine(m.Author));
                    sw.WriteLine("coat=" + m.Coat.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("size=" + m.Size.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("power=" + m.PowerOverride.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("idleToy=" + m.IdleToyMode.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("theme=" + m.Theme.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("cursorToy=" + m.CursorToy.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("glasses=" + (m.WearGlasses ? "1" : "0"));
                }

                if (!string.IsNullOrEmpty(customCursorPath) && File.Exists(customCursorPath))
                {
                    var fi = new FileInfo(customCursorPath);
                    if (fi.Length > 0 && fi.Length <= MaxCursorBytes)
                    {
                        string ext = Path.GetExtension(customCursorPath).ToLowerInvariant();
                        if (ext == ".png" || ext == ".ico" || ext == ".cur")
                        {
                            var ce = zip.CreateEntry("cursor" + ext, CompressionLevel.Optimal);
                            using (var src = File.OpenRead(customCursorPath))
                            using (var dst = ce.Open())
                                CopyBounded(src, dst, MaxCursorBytes);
                        }
                    }
                }
            }
            if (File.Exists(outZipPath))
            {
                try { File.Replace(tmp, outZipPath, null, true); }
                catch (Exception) { File.Copy(tmp, outZipPath, true); }
            }
            else File.Move(tmp, outZipPath);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
        }
    }

    public static bool ImportPack(string zipPath, int langId, out PetPackManifest manifest, out string extractedCursorPath, out string errorMsg)
    {
        return ImportPackInternal(zipPath, PacksDir, langId, out manifest, out extractedCursorPath, out errorMsg);
    }

    static bool ImportPackInternal(string zipPath, string packsRootDir, int langId, out PetPackManifest manifest, out string extractedCursorPath, out string errorMsg)
    {
        manifest = null;
        extractedCursorPath = null;
        errorMsg = null;
        if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
        {
            errorMsg = PackErr(langId, 1);
            return false;
        }
        try
        {
            var fi = new FileInfo(zipPath);
            if (fi.Length > MaxZipBytes)
            {
                errorMsg = PackErr(langId, 2);
                return false;
            }
            using (var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                ZipArchiveEntry me = zip.GetEntry("manifest.txt");
                if (me == null) { errorMsg = PackErr(langId, 3); return false; }

                // Zip-bomb safe bounded read of manifest.txt (64 KB max, 200 lines max!)
                byte[] manifestBytes;
                using (var ms = new MemoryStream())
                using (var src = me.Open())
                {
                    CopyBounded(src, ms, MaxManifestBytes);
                    manifestBytes = ms.ToArray();
                }

                var m = new PetPackManifest();
                bool formatOk = false;
                int lineCount = 0;
                using (var sr = new StreamReader(new MemoryStream(manifestBytes), Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (++lineCount > MaxManifestLines) { errorMsg = PackErr(langId, 5); return false; }
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq).Trim();
                        string v = line.Substring(eq + 1).Trim();
                        int iv;
                        if (k == "format") formatOk = string.Equals(v, "mycursorpet-pack-v1", StringComparison.Ordinal);
                        else if (k == "name" && v.Length > 0) m.Name = v.Length > 64 ? v.Substring(0, 64) : v;
                        else if (k == "author" && v.Length > 0) m.Author = v.Length > 64 ? v.Substring(0, 64) : v;
                        else if (k == "coat" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < Characters.Count) m.Coat = iv;
                        else if (k == "size" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < 5) m.Size = iv;
                        else if (k == "power" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < 8) m.PowerOverride = iv;
                        else if (k == "idleToy" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < IdleToys.Count) m.IdleToyMode = iv;
                        else if (k == "theme" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < 3) m.Theme = iv;
                        else if (k == "cursorToy" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < CursorToys.Count) m.CursorToy = iv;
                        else if (k == "glasses") m.WearGlasses = v == "1";
                    }
                }
                if (!formatOk) { errorMsg = PackErr(langId, 4); return false; }

                // Extract bundled custom cursor safely (strict allowlist + bounded stream + magic header validation + atomic swap!)
                string[] allowedCursors = { "cursor.png", "cursor.ico", "cursor.cur" };
                for (int i = 0; i < allowedCursors.Length; i++)
                {
                    ZipArchiveEntry ce = zip.GetEntry(allowedCursors[i]);
                    if (ce == null) continue;
                    byte[] curData;
                    using (var ms = new MemoryStream())
                    using (var src = ce.Open())
                    {
                        CopyBounded(src, ms, MaxCursorBytes);
                        curData = ms.ToArray();
                    }
                    string ext = Path.GetExtension(allowedCursors[i]).ToLowerInvariant();
                    if (!HasValidCursorMagic(curData, ext)) continue;

                    string safeDir = Path.Combine(packsRootDir, SanitizeDirName(m.Name));
                    Directory.CreateDirectory(safeDir);
                    string outFile = Path.Combine(safeDir, allowedCursors[i]);
                    string tmpFile = outFile + ".tmp";
                    try
                    {
                        File.WriteAllBytes(tmpFile, curData);
                        if (File.Exists(outFile))
                        {
                            try { File.Replace(tmpFile, outFile, null, true); }
                            catch (Exception) { File.Copy(tmpFile, outFile, true); }
                        }
                        else File.Move(tmpFile, outFile);
                        extractedCursorPath = outFile;
                    }
                    finally
                    {
                        try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch (Exception) { }
                    }
                    break;
                }

                manifest = m;
                return true;
            }
        }
        catch (InvalidDataException)
        {
            errorMsg = PackErr(langId, 5);
            return false;
        }
        catch (Exception ex)
        {
            errorMsg = ex.Message;
            return false;
        }
    }

    static string SanitizeLine(string s)
    {
        string r = (s ?? "").Replace("\r", "").Replace("\n", "").Trim();
        return r.Length > 64 ? r.Substring(0, 64) : r;
    }

    static string SanitizeDirName(string raw)
    {
        var sb = new StringBuilder();
        string s = raw ?? "pack";
        for (int i = 0; i < s.Length && sb.Length < 32; i++)
        {
            char c = s[i];
            if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                sb.Append(c);
            else sb.Append('_');
        }
        string r = sb.ToString().Trim('_', '.');
        if (r.Length == 0) return "pack";
        if (ReservedWinNames.Contains(r)) r = "pack_" + r;
        return r;
    }

    public static void RunSelfTest()
    {
        string dir = Path.Combine(Path.GetTempPath(), "MyCursorPet_PackTest_" + Guid.NewGuid().ToString("N"));
        string isolatedPacks = Path.Combine(dir, "Packs");
        Directory.CreateDirectory(dir);
        try
        {
            string curPng = Path.Combine(dir, "sample.png");
            string packFile = Path.Combine(dir, "demo.petpack");
            using (var b = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(b)) g.Clear(Color.Orange);
                b.Save(curPng, ImageFormat.Png);
            }
            // Test DOS reserved name protection too!
            if (SanitizeDirName("CON") == "CON" || SanitizeDirName("NUL") == "NUL")
                throw new InvalidDataException("DOS reserved name was not sanitized");

            var m = new PetPackManifest { Name = "SnowballTest", Coat = Characters.Snowball, Size = 3, PowerOverride = 2, Theme = 1, CursorToy = CursorToys.Custom, WearGlasses = true };
            ExportPack(packFile, m, curPng);

            PetPackManifest loaded;
            string extracted, err;
            if (!ImportPackInternal(packFile, isolatedPacks, 1, out loaded, out extracted, out err))
                throw new InvalidDataException("PetPack import failed: " + err);
            if (loaded.Coat != Characters.Snowball || loaded.Size != 3 || !loaded.WearGlasses || string.IsNullOrEmpty(extracted) || !File.Exists(extracted))
                throw new InvalidDataException("PetPack round-trip mismatch");

            // Verify missing format=mycursorpet-pack-v1 is rejected
            string badPack = Path.Combine(dir, "bad.petpack");
            using (var fs = new FileStream(badPack, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var me = zip.CreateEntry("manifest.txt");
                using (var sw = new StreamWriter(me.Open(), Encoding.UTF8)) sw.WriteLine("name=Bogus");
            }
            if (ImportPackInternal(badPack, isolatedPacks, 1, out loaded, out extracted, out err))
                throw new InvalidDataException("Invalid manifest format was accepted");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (Exception) { }
        }
    }
}
