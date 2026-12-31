using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

// Stage 3 (Item 17): Portable .petpack ZIP Export/Import (built-in System.IO.Compression, zero external DLLs!)
// Hardened against Zip-Bomb DoS, Zip-Slip, DOS reserved names, and malformed cursor blobs.
sealed class PetPackManifest
{
    public string Name = "MyCursorPet Pack";
    public string Author = "Community";
    public int Coat = Characters.Solalion;
    public int Size = 2;
    public int PowerOverride = 0;
    public int IdleToyMode = IdleToys.Any;
    public int Theme = 0;
    public int CursorToy = CursorToys.Signature;
    public bool WearGlasses = false;
    public bool FullCursorPack = true;
    public int ShadingMode = 0;
    public int OutlineStyle = 0;
    public int CustomFurRgb = -1;
    public int CustomEyeRgb = -1;
    public int CoatVariant = 0;
    public int CustomMarkRgb = -1;
    public int ReactionMask = ReactionFlags.All;
    public int MarkerRgb = -1;
    public int MarkerSizeStep = 1;
    public bool SafeClickClearance = false;
    public CustomCursorSuite CursorSuite;
}

static class PetPackManager
{
    const long MaxZipBytes = 10L * 1024 * 1024;
    const long MaxManifestBytes = 64L * 1024;
    const long MaxCursorBytes = 4L * 1024 * 1024;
    const long MaxTotalCursorBytes = 8L * 1024 * 1024;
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
                    case 6: return "Archivo .petpack no encontrado.";
                    case 7: return "Fichier .petpack introuvable.";
                    case 8: return ".petpack-Datei nicht gefunden.";
                    case 9: return "Arquivo .petpack não encontrado.";
                    case 10: return "Файл .petpack не найден.";
                    case 11: return "File .petpack tidak ditemukan.";
                    case 12: return "ไม่พบไฟล์ .petpack";
                    case 13: return "File .petpack non trovato.";
                    case 14: return ".petpack dosyası bulunamadı.";
                    case 15: return "Nie znaleziono pliku .petpack.";
                    case 16: return ".petpack-bestand niet gevonden.";
                    case 17: return "Файл .petpack не знайдено.";
                    case 18: return "Fail .petpack tidak ditemui.";
                    case 19: return ".petpack फ़ाइल नहीं मिली।";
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
                    case 6: return ".petpack supera el límite seguro de 10 MB.";
                    case 7: return ".petpack dépasse la limite de sécurité de 10 Mo.";
                    case 8: return ".petpack überschreitet das 10-MB-Sicherheitslimit.";
                    case 9: return ".petpack excede o limite de segurança de 10 MB.";
                    case 10: return "Файл .petpack превышает безопасный лимит 10 МБ.";
                    case 11: return ".petpack melebihi batas aman 10 MB.";
                    case 12: return ".petpack มีขนาดเกินขีดจำกัดความปลอดภัย 10 MB";
                    case 13: return ".petpack supera il limite di sicurezza di 10 MB.";
                    case 14: return ".petpack 10 MB güvenlik sınırını aşıyor.";
                    case 15: return ".petpack przekracza bezpieczny limit 10 MB.";
                    case 16: return ".petpack overschrijdt de veiligheidslimiet van 10 MB.";
                    case 17: return "Файл .petpack перевищує безпечний ліміт 10 МБ.";
                    case 18: return ".petpack melebihi had keselamatan 10 MB.";
                    case 19: return ".petpack 10 MB की सुरक्षा सीमा से अधिक है।";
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
                    case 6: return "Falta manifest.txt dentro de .petpack.";
                    case 7: return "manifest.txt manquant dans .petpack.";
                    case 8: return "manifest.txt fehlt in .petpack.";
                    case 9: return "manifest.txt ausente em .petpack.";
                    case 10: return "В .petpack отсутствует manifest.txt.";
                    case 11: return "manifest.txt tidak ada di dalam .petpack.";
                    case 12: return "ไม่พบ manifest.txt ในไฟล์ .petpack";
                    case 13: return "manifest.txt mancante in .petpack.";
                    case 14: return ".petpack içinde manifest.txt eksik.";
                    case 15: return "Brak pliku manifest.txt w .petpack.";
                    case 16: return "manifest.txt ontbreekt in .petpack.";
                    case 17: return "У .petpack відсутній manifest.txt.";
                    case 18: return "manifest.txt tiada dalam .petpack.";
                    case 19: return ".petpack में manifest.txt मौजूद नहीं है।";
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
                    case 6: return "Formato de manifest.txt no válido (no es un paquete MyCursorPet).";
                    case 7: return "Format manifest.txt invalide (pas un pack MyCursorPet).";
                    case 8: return "Ungültiges manifest.txt-Format (kein MyCursorPet-Paket).";
                    case 9: return "Formato de manifest.txt inválido (não é um pacote MyCursorPet).";
                    case 10: return "Неверный формат manifest.txt (не пакет MyCursorPet).";
                    case 11: return "Format manifest.txt tidak valid (bukan paket MyCursorPet).";
                    case 12: return "รูปแบบ manifest.txt ไม่ถูกต้อง (ไม่ใช่แพ็ก MyCursorPet)";
                    case 13: return "Formato manifest.txt non valido (non è un pacchetto MyCursorPet).";
                    case 14: return "Geçersiz manifest.txt biçimi (MyCursorPet paketi değil).";
                    case 15: return "Nieprawidłowy format manifest.txt (to nie pakiet MyCursorPet).";
                    case 16: return "Ongeldige manifest.txt-indeling (geen MyCursorPet-pakket).";
                    case 17: return "Недійсний формат manifest.txt (не пакет MyCursorPet).";
                    case 18: return "Format manifest.txt tidak sah (bukan pek MyCursorPet).";
                    case 19: return "अमान्य manifest.txt प्रारूप (MyCursorPet पैक नहीं)।";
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
                    case 6: return "Los datos en .petpack superan el límite seguro o están dañados.";
                    case 7: return "Les données de .petpack dépassent les limites ou sont corrompues.";
                    case 8: return "Daten in .petpack überschreiten Limits oder sind beschädigt.";
                    case 9: return "Dados em .petpack excedem limites de segurança ou estão corrompidos.";
                    case 10: return "Данные в .petpack превышают лимит или повреждены.";
                    case 11: return "Data dalam .petpack melebihi batas aman atau rusak.";
                    case 12: return "ข้อมูลใน .petpack เกินขีดจำกัดความปลอดภัยหรือเสียหาย";
                    case 13: return "I dati in .petpack superano i limiti di sicurezza o sono danneggiati.";
                    case 14: return ".petpack verileri güvenlik sınırını aşıyor veya bozuk.";
                    case 15: return "Dane w .petpack przekraczają limity bezpieczeństwa lub są uszkodzone.";
                    case 16: return "Gegevens in .petpack overschrijden de limieten of zijn beschadigd.";
                    case 17: return "Дані у .petpack перевищують межі безпеки або пошкоджені.";
                    case 18: return "Data dalam .petpack melebihi had keselamatan atau rosak.";
                    case 19: return ".petpack के भीतर डेटा सुरक्षा सीमा से अधिक है या क्षतिग्रस्त है।";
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
        if (ext == ".ani")
            return AniCursorEncoder.IsAniFileBytes(data);
        if (ext == ".gif")
            return AniCursorEncoder.IsGifFileBytes(data);
        return false;
    }

    static bool IsAllowedCursorExt(string ext)
    {
        return ext == ".png" || ext == ".ico" || ext == ".cur" || ext == ".ani" || ext == ".gif";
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
                    sw.WriteLine("format=mycursorpet-pack-v2");
                    sw.WriteLine("name=" + SanitizeLine(m.Name));
                    sw.WriteLine("author=" + SanitizeLine(m.Author));
                    sw.WriteLine("coat=" + m.Coat.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("size=" + m.Size.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("power=" + m.PowerOverride.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("idleToy=" + m.IdleToyMode.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("theme=" + m.Theme.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("cursorToy=" + m.CursorToy.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("glasses=" + (m.WearGlasses ? "1" : "0"));
                    sw.WriteLine("fullCursorPack=" + (m.FullCursorPack ? "1" : "0"));
                    sw.WriteLine("shading=" + m.ShadingMode.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("outline=" + m.OutlineStyle.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("furRgb=" + m.CustomFurRgb.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("eyeRgb=" + m.CustomEyeRgb.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("coatVariant=" + m.CoatVariant.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("markRgb=" + m.CustomMarkRgb.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("reactionMask=" + (m.ReactionMask & ReactionFlags.All).ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("markerRgb=" + m.MarkerRgb.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("markerSize=" + m.MarkerSizeStep.ToString(CultureInfo.InvariantCulture));
                    sw.WriteLine("safeClearance=" + (m.SafeClickClearance ? "1" : "0"));
                    if (m.CursorSuite != null)
                    {
                        for (int ri = 0; ri < CustomCursorSuite.RoleCount; ri++)
                        {
                            CustomCursorSlot sl = m.CursorSuite.Slots[ri];
                            if (sl.HasCustomHotspot)
                                sw.WriteLine("cursorHot." + CustomCursorSuite.RoleKeys[ri] + "=" +
                                    sl.HotXPermille.ToString(CultureInfo.InvariantCulture) + "," +
                                    sl.HotYPermille.ToString(CultureInfo.InvariantCulture));
                        }
                    }
                }

                string mainPath = (m.CursorSuite != null && m.CursorSuite.Normal.HasFile) ? m.CursorSuite.Normal.Path : customCursorPath;
                long totalPacked = 0;
                totalPacked += TryAddCursorEntry(zip, "cursor", mainPath, totalPacked);
                if (m.CursorSuite != null)
                {
                    for (int ri = 1; ri < CustomCursorSuite.RoleCount; ri++)
                    {
                        CustomCursorSlot sl = m.CursorSuite.Slots[ri];
                        if (sl.HasFile)
                            totalPacked += TryAddCursorEntry(zip, "cursor_" + CustomCursorSuite.RoleKeys[ri], sl.Path, totalPacked);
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

    static long TryAddCursorEntry(ZipArchive zip, string prefix, string srcPath, long totalSoFar)
    {
        if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath)) return 0;
        var fi = new FileInfo(srcPath);
        if (fi.Length <= 0 || fi.Length > MaxCursorBytes || totalSoFar + fi.Length > MaxTotalCursorBytes) return 0;
        string ext = Path.GetExtension(srcPath).ToLowerInvariant();
        if (!IsAllowedCursorExt(ext)) return 0;
        var ce = zip.CreateEntry(prefix + ext, CompressionLevel.Optimal);
        using (var src = File.OpenRead(srcPath))
        using (var dst = ce.Open())
            return CopyBounded(src, dst, MaxCursorBytes);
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

                var m = new PetPackManifest { CursorSuite = new CustomCursorSuite() };
                bool formatOk = false;
                bool hasReactionMask = false;
                bool hasCoatVarOrMark = false;
                int rawReactionMask = ReactionFlags.All;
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
                        if (k == "format")
                            formatOk = string.Equals(v, "mycursorpet-pack-v1", StringComparison.Ordinal) ||
                                       string.Equals(v, "mycursorpet-pack-v2", StringComparison.Ordinal);
                        else if (k == "name" && v.Length > 0) m.Name = v.Length > 64 ? v.Substring(0, 64) : v;
                        else if (k == "author" && v.Length > 0) m.Author = v.Length > 64 ? v.Substring(0, 64) : v;
                        else if (k == "coat" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < Characters.Count) m.Coat = iv;
                        else if (k == "size" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < 5) m.Size = iv;
                        else if (k == "power" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < Characters.PowerOverrideCount) m.PowerOverride = iv;
                        else if (k == "idleToy" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < IdleToys.Count) m.IdleToyMode = iv;
                        else if (k == "theme" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < 3) m.Theme = iv;
                        else if (k == "cursorToy" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < CursorToys.Count) m.CursorToy = iv;
                        else if (k == "glasses") m.WearGlasses = v == "1";
                        else if (k == "fullCursorPack") m.FullCursorPack = v != "0";
                        else if (k == "shading" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv <= 2) m.ShadingMode = iv;
                        else if (k == "outline" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv <= 3) m.OutlineStyle = iv;
                        else if (k == "furRgb" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && (iv == -1 || (iv >= 0 && iv <= 0xFFFFFF))) m.CustomFurRgb = iv;
                        else if (k == "eyeRgb" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && (iv == -1 || (iv >= 0 && iv <= 0xFFFFFF))) m.CustomEyeRgb = iv;
                        else if (k == "coatVariant")
                        {
                            hasCoatVarOrMark = true;
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv < Characters.CoatVariantCount) m.CoatVariant = iv;
                        }
                        else if (k == "markRgb")
                        {
                            hasCoatVarOrMark = true;
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && (iv == -1 || (iv >= 0 && iv <= 0xFFFFFF))) m.CustomMarkRgb = iv;
                        }
                        else if (k == "reactionMask" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv <= ReactionFlags.All)
                        {
                            hasReactionMask = true;
                            rawReactionMask = iv;
                        }
                        else if (k == "markerRgb" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && (iv == -1 || (iv >= 0 && iv <= 0xFFFFFF))) m.MarkerRgb = iv;
                        else if (k == "markerSize" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv) && iv >= 0 && iv <= 2) m.MarkerSizeStep = iv;
                        else if (k == "safeClearance") m.SafeClickClearance = v == "1";
                        else if (k.StartsWith("cursorHot.", StringComparison.Ordinal))
                        {
                            int ri = Array.IndexOf(CustomCursorSuite.RoleKeys, k.Substring(10));
                            string[] hp = v.Split(',');
                            int hx, hy;
                            if (ri >= 0 && hp.Length >= 2 &&
                                int.TryParse(hp[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out hx) &&
                                int.TryParse(hp[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out hy) &&
                                hx >= 0 && hx <= 1000 && hy >= 0 && hy <= 1000)
                            {
                                m.CursorSuite.Slots[ri].HotXPermille = hx;
                                m.CursorSuite.Slots[ri].HotYPermille = hy;
                            }
                        }
                    }
                }
                if (!formatOk) { errorMsg = PackErr(langId, 4); return false; }
                if (hasReactionMask)
                {
                    bool isLegacy8Bit = !hasCoatVarOrMark && rawReactionMask <= 0xFF;
                    m.ReactionMask = ReactionFlags.MigrateLegacyMask(rawReactionMask, isLegacy8Bit);
                }

                // Extract allowlisted cursor roles safely (bounded stream + magic validation + total 8 MB budget + atomic swap)
                string[] exts = { ".ani", ".gif", ".cur", ".ico", ".png" };
                long totalExtracted = 0;
                for (int ri = 0; ri < CustomCursorSuite.RoleCount; ri++)
                {
                    string prefix = ri == 0 ? "cursor" : ("cursor_" + CustomCursorSuite.RoleKeys[ri]);
                    for (int ei = 0; ei < exts.Length; ei++)
                    {
                        string entryName = prefix + exts[ei];
                        ZipArchiveEntry ce = zip.GetEntry(entryName);
                        if (ce == null) continue;
                        long budget = Math.Min(MaxCursorBytes, MaxTotalCursorBytes - totalExtracted);
                        if (budget <= 0)
                            throw new InvalidDataException("Total cursor payload exceeds 8 MB safety budget");
                        byte[] curData;
                        using (var ms = new MemoryStream())
                        using (var src = ce.Open())
                        {
                            totalExtracted += CopyBounded(src, ms, budget);
                            curData = ms.ToArray();
                        }
                        if (!HasValidCursorMagic(curData, exts[ei])) continue;

                        string safeDir = Path.Combine(packsRootDir, SanitizeDirName(m.Name));
                        Directory.CreateDirectory(safeDir);
                        string outFile = Path.Combine(safeDir, entryName);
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
                            m.CursorSuite.Slots[ri].Path = outFile;
                            if (ri == 0) extractedCursorPath = outFile;
                        }
                        finally
                        {
                            try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch (Exception) { }
                        }
                        break;
                    }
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

#if !PETCORE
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

            var m = new PetPackManifest
            {
                Name = "SnowballTest", Coat = Characters.Prismbara, Size = 3, PowerOverride = 13,
                Theme = 1, CursorToy = CursorToys.PawPrint, WearGlasses = true,
                ShadingMode = 1, OutlineStyle = 2, CustomFurRgb = 0x1188CC, CustomEyeRgb = 0x00E5FF,
                CoatVariant = 2, CustomMarkRgb = 0x9C40D4,
                ReactionMask = 0xAF, MarkerRgb = 0xE84B3C, MarkerSizeStep = 2, SafeClickClearance = true
            };
            ExportPack(packFile, m, curPng);

            PetPackManifest loaded;
            string extracted, err;
            if (!ImportPackInternal(packFile, isolatedPacks, 1, out loaded, out extracted, out err))
                throw new InvalidDataException("PetPack v2 import failed: " + err);
            if (loaded.Coat != Characters.Prismbara || loaded.Size != 3 || loaded.PowerOverride != 13 || !loaded.WearGlasses ||
                loaded.CursorToy != CursorToys.PawPrint ||
                loaded.ShadingMode != 1 || loaded.OutlineStyle != 2 ||
                loaded.CustomFurRgb != 0x1188CC || loaded.CustomEyeRgb != 0x00E5FF ||
                loaded.CoatVariant != 2 || loaded.CustomMarkRgb != 0x9C40D4 ||
                loaded.ReactionMask != 0xAF || loaded.MarkerRgb != 0xE84B3C ||
                loaded.MarkerSizeStep != 2 || !loaded.SafeClickClearance ||
                string.IsNullOrEmpty(extracted) || !File.Exists(extracted))
                throw new InvalidDataException("PetPack v2 round-trip mismatch");

            // Verify v1 backward compatibility with defaults
            string v1Pack = Path.Combine(dir, "legacy_v1.petpack");
            using (var fs = new FileStream(v1Pack, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var me = zip.CreateEntry("manifest.txt");
                using (var sw = new StreamWriter(me.Open(), Encoding.UTF8))
                {
                    sw.WriteLine("format=mycursorpet-pack-v1");
                    sw.WriteLine("name=LegacyV1");
                    sw.WriteLine("coat=8");
                    sw.WriteLine("size=2");
                }
            }
            if (!ImportPackInternal(v1Pack, isolatedPacks, 1, out loaded, out extracted, out err))
                throw new InvalidDataException("PetPack v1 backward-compat import failed: " + err);
            if (loaded.Coat != 8 || loaded.ShadingMode != 0 || loaded.OutlineStyle != 0 ||
                loaded.CustomFurRgb != -1 || loaded.CustomEyeRgb != -1 ||
                loaded.CoatVariant != 0 || loaded.CustomMarkRgb != -1 ||
                loaded.ReactionMask != ReactionFlags.All || loaded.MarkerRgb != -1 ||
                loaded.MarkerSizeStep != 1 || loaded.SafeClickClearance)
                throw new InvalidDataException("PetPack v1 defaults mismatch");

            // Verify legacy v2 (without coatVariant/markRgb) defaults + out-of-range coatVariant/markRgb rejection
            string v2LegacyPack = Path.Combine(dir, "legacy_v2_oob.petpack");
            using (var fs = new FileStream(v2LegacyPack, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var me = zip.CreateEntry("manifest.txt");
                using (var sw = new StreamWriter(me.Open(), Encoding.UTF8))
                {
                    sw.WriteLine("format=mycursorpet-pack-v2");
                    sw.WriteLine("name=LegacyV2Oob");
                    sw.WriteLine("coat=6");
                    sw.WriteLine("coatVariant=99");
                    sw.WriteLine("markRgb=99999999");
                }
            }
            if (!ImportPackInternal(v2LegacyPack, isolatedPacks, 1, out loaded, out extracted, out err))
                throw new InvalidDataException("PetPack v2 out-of-range import failed: " + err);
            if (loaded.Coat != 6 || loaded.CoatVariant != 0 || loaded.CustomMarkRgb != -1)
                throw new InvalidDataException("PetPack out-of-range coatVariant/markRgb was not ignored to default");

            // Verify legacy v2 (without coatVariant/markRgb) reactionMask migration: 0xFF -> 0x1FF, 0x00 -> 0x00
            string v2LegMaskOn = Path.Combine(dir, "legacy_v2_mask_on.petpack");
            using (var fs = new FileStream(v2LegMaskOn, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var me = zip.CreateEntry("manifest.txt");
                using (var sw = new StreamWriter(me.Open(), Encoding.UTF8))
                {
                    sw.WriteLine("format=mycursorpet-pack-v2");
                    sw.WriteLine("name=LegacyV2MaskOn");
                    sw.WriteLine("reactionMask=255");
                }
            }
            if (!ImportPackInternal(v2LegMaskOn, isolatedPacks, 1, out loaded, out extracted, out err) ||
                loaded.ReactionMask != ReactionFlags.All)
                throw new InvalidDataException("PetPack legacy v2 reactionMask=255 did not migrate to 0x1FF");

            string v2LegMaskZero = Path.Combine(dir, "legacy_v2_mask_zero.petpack");
            using (var fs = new FileStream(v2LegMaskZero, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var me = zip.CreateEntry("manifest.txt");
                using (var sw = new StreamWriter(me.Open(), Encoding.UTF8))
                {
                    sw.WriteLine("format=mycursorpet-pack-v2");
                    sw.WriteLine("name=LegacyV2MaskZero");
                    sw.WriteLine("reactionMask=0");
                }
            }
            if (!ImportPackInternal(v2LegMaskZero, isolatedPacks, 1, out loaded, out extracted, out err) ||
                loaded.ReactionMask != 0)
                throw new InvalidDataException("PetPack legacy v2 reactionMask=0 was not preserved as 0");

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

            // Verify multi-role .ani + cursorHot.* + fullCursorPack=0 round-trip
            string aniNormal = Path.Combine(dir, "normal.ani");
            string aniWait = Path.Combine(dir, "wait.ani");
            string handPng = Path.Combine(dir, "hand.png");
            int ahx, ahy;
            Bitmap[] wFrames = CursorRoleRenderer.RenderAnimatedWait(32, Color.FromArgb(234, 126, 54), Color.FromArgb(255, 210, 145), out ahx, out ahy);
            try
            {
                byte[] aniBytes = AniCursorEncoder.EncodeAni(wFrames, ahx, ahy, 4, null);
                File.WriteAllBytes(aniNormal, aniBytes);
                File.WriteAllBytes(aniWait, aniBytes);
            }
            finally { for (int i = 0; i < wFrames.Length; i++) wFrames[i].Dispose(); }
            File.Copy(curPng, handPng, true);

            var suite = new CustomCursorSuite();
            suite.Normal.Path = aniNormal; suite.Normal.HotXPermille = 125; suite.Normal.HotYPermille = 250;
            suite.Get(CursorRole.Wait).Path = aniWait; suite.Get(CursorRole.Wait).HotXPermille = 500; suite.Get(CursorRole.Wait).HotYPermille = 500;
            suite.Get(CursorRole.Hand).Path = handPng; suite.Get(CursorRole.Hand).HotXPermille = 333; suite.Get(CursorRole.Hand).HotYPermille = 111;
            var mMulti = new PetPackManifest
            {
                Name = "MultiAniPack", Coat = Characters.Voltpaw, Size = 2, PowerOverride = 1,
                Theme = 2, CursorToy = CursorToys.Custom, FullCursorPack = false, CursorSuite = suite
            };
            string multiPack = Path.Combine(dir, "multi_ani.petpack");
            ExportPack(multiPack, mMulti, aniNormal);
            if (!ImportPackInternal(multiPack, isolatedPacks, 1, out loaded, out extracted, out err))
                throw new InvalidDataException("Multi-role .ani PetPack import failed: " + err);
            if (loaded.FullCursorPack)
                throw new InvalidDataException("fullCursorPack=0 was not preserved on round-trip");
            if (loaded.CursorSuite == null ||
                !loaded.CursorSuite.Normal.HasFile || !loaded.CursorSuite.Normal.Path.EndsWith(".ani", StringComparison.OrdinalIgnoreCase) ||
                loaded.CursorSuite.Normal.HotXPermille != 125 || loaded.CursorSuite.Normal.HotYPermille != 250 ||
                !loaded.CursorSuite.Get(CursorRole.Wait).HasFile || !loaded.CursorSuite.Get(CursorRole.Wait).Path.EndsWith(".ani", StringComparison.OrdinalIgnoreCase) ||
                loaded.CursorSuite.Get(CursorRole.Wait).HotXPermille != 500 || loaded.CursorSuite.Get(CursorRole.Wait).HotYPermille != 500 ||
                !loaded.CursorSuite.Get(CursorRole.Hand).HasFile ||
                loaded.CursorSuite.Get(CursorRole.Hand).HotXPermille != 333 || loaded.CursorSuite.Get(CursorRole.Hand).HotYPermille != 111)
                throw new InvalidDataException("Multi-role .ani + cursorHot.* round-trip mismatch");

            // Verify >8 MB total cursor budget rejection (3 x 3.2 MB compressible entries -> tiny zip, 9.6 MB unpacked!)
            string overPack = Path.Combine(dir, "overbudget.petpack");
            using (var fs = new FileStream(overPack, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var me = zip.CreateEntry("manifest.txt");
                using (var sw = new StreamWriter(me.Open(), Encoding.UTF8))
                {
                    sw.WriteLine("format=mycursorpet-pack-v1");
                    sw.WriteLine("name=OverBudget");
                }
                byte[] bigPng = new byte[3200 * 1024];
                bigPng[0] = 0x89; bigPng[1] = 0x50; bigPng[2] = 0x4E; bigPng[3] = 0x47;
                bigPng[4] = 0x0D; bigPng[5] = 0x0A; bigPng[6] = 0x1A; bigPng[7] = 0x0A;
                string[] bigEntries = { "cursor.png", "cursor_wait.png", "cursor_hand.png" };
                for (int bi = 0; bi < bigEntries.Length; bi++)
                {
                    var ce = zip.CreateEntry(bigEntries[bi], CompressionLevel.Optimal);
                    using (var dst = ce.Open()) dst.Write(bigPng, 0, bigPng.Length);
                }
            }
            if (ImportPackInternal(overPack, isolatedPacks, 1, out loaded, out extracted, out err))
                throw new InvalidDataException(">8 MB cursor budget pack was accepted instead of rejected");

            RunCoatVariantPixelSelfTest();
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (Exception) { }
        }
    }

    static int CountDiffPixels(int[] a, int[] b)
    {
        int diff = 0;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) diff++;
        return diff;
    }

    static void RunCoatVariantPixelSelfTest()
    {
        // Verify PetLookOptions.IsDefault, Create overloads, clamping, and SameAs
        if (!PetLookOptions.Default.IsDefault)
            throw new InvalidDataException("PetLookOptions.Default.IsDefault must be true");
        PetLookOptions v0 = PetLookOptions.Create(0, 0, -1, -1, 0, -1);
        if (!v0.IsDefault || !v0.SameAs(PetLookOptions.Default))
            throw new InvalidDataException("CoatVariant=0 without mark must equal Default");
        PetLookOptions v1 = PetLookOptions.Create(0, 0, -1, -1, 1, -1);
        if (v1.IsDefault || v1.SameAs(v0))
            throw new InvalidDataException("CoatVariant=1 must not be Default or SameAs v0");
        PetLookOptions vMark = PetLookOptions.Create(0, 0, -1, -1, 0, 0xCC4488);
        if (vMark.IsDefault || vMark.SameAs(v0) || !vMark.HasCustomMark || vMark.CustomMarkRgb != 0xCC4488)
            throw new InvalidDataException("CustomMarkRgb option mismatch");
        PetLookOptions vClampHi = PetLookOptions.Create(0, 0, -1, -1, 99, -1);
        PetLookOptions vClampLo = PetLookOptions.Create(0, 0, -1, -1, -5, -1);
        if (vClampHi.CoatVariant != 2 || vClampLo.CoatVariant != 0)
            throw new InvalidDataException("PetLookOptions.Create coatVariant clamping mismatch");

        const int side = 192;
        int[] bufDef = new int[side * side];
        int[] buf0 = new int[side * side];
        int[] buf1 = new int[side * side];
        int[] buf2 = new int[side * side];
        int[] bufCur = new int[side * side];
        GCHandle pin = GCHandle.Alloc(bufCur, GCHandleType.Pinned);
        try
        {
            using (var bmp = new Bitmap(side, side, side * 4, PixelFormat.Format32bppPArgb, pin.AddrOfPinnedObject()))
            using (var gfx = Graphics.FromImage(bmp))
            using (var cat = new Cat(2))
            {
                int[] testCoats =
                {
                    Characters.PawSiamese,
                    Characters.PawWhite,
                    Characters.PawBlack,
                    Characters.RedFox,
                    Characters.Solalion
                };
                Posture pose = Moves.Idle(0.15);
                pose.yaw = -0.35;

                for (int ci = 0; ci < testCoats.Length; ci++)
                {
                    int cid = testCoats[ci];

                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, PetLookOptions.Default);
                    Array.Copy(bufCur, bufDef, bufCur.Length);

                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, PetLookOptions.Create(0, 0, -1, -1, 0, -1));
                    Array.Copy(bufCur, buf0, bufCur.Length);

                    int dDef0 = CountDiffPixels(bufDef, buf0);
                    if (dDef0 != 0)
                        throw new InvalidDataException("CoatVariant 0 differed from Default on coat " + cid + " (diff=" + dDef0 + ")");

                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, PetLookOptions.Create(0, 0, -1, -1, 1, -1));
                    Array.Copy(bufCur, buf1, bufCur.Length);

                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, PetLookOptions.Create(0, 0, -1, -1, 2, -1));
                    Array.Copy(bufCur, buf2, bufCur.Length);

                    int d01 = CountDiffPixels(buf0, buf1);
                    int d02 = CountDiffPixels(buf0, buf2);
                    int d12 = CountDiffPixels(buf1, buf2);
                    if (d01 <= 100 || d02 <= 100 || d12 <= 100)
                        throw new InvalidDataException("CoatVariant pixel delta too small on coat " + cid + " (0v1=" + d01 + ", 0v2=" + d02 + ", 1v2=" + d12 + ")");

                    // Return to CoatVariant 0 after rendering 1 & 2 -> must match Default 100% pixel-for-pixel (no stale state!)
                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, PetLookOptions.Create(0, 0, -1, -1, 0, -1));
                    int dReturn = CountDiffPixels(bufDef, bufCur);
                    if (dReturn != 0)
                        throw new InvalidDataException("Returning to CoatVariant 0 left stale state on coat " + cid + " (diff=" + dReturn + ")");
                }

                // Verify CustomMarkRgb alone AND combined CustomFurRgb + CustomMarkRgb across Soft/Flat/Velvet
                PetLookOptions markOnly = PetLookOptions.Create(0, 0, -1, -1, 0, 0xD946EF);
                PetLookOptions furAndMark = PetLookOptions.Create(2, 0, 0x2FA89B, -1, 1, 0xFFCC22);
                Array.Clear(bufCur, 0, bufCur.Length);
                cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, Characters.PawSiamese, pose, 0.5, false, 0, 0, PetLookOptions.Default);
                Array.Copy(bufCur, bufDef, bufCur.Length);
                Array.Clear(bufCur, 0, bufCur.Length);
                cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, Characters.PawSiamese, pose, 0.5, false, 0, 0, markOnly);
                if (CountDiffPixels(bufDef, bufCur) <= 100)
                    throw new InvalidDataException("CustomMarkRgb had insufficient visible delta on PawSiamese");
                Array.Copy(bufCur, buf1, bufCur.Length);
                Array.Clear(bufCur, 0, bufCur.Length);
                cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, Characters.PawSiamese, pose, 0.5, false, 0, 0, furAndMark);
                if (CountDiffPixels(buf1, bufCur) <= 100 || CountDiffPixels(bufDef, bufCur) <= 100)
                    throw new InvalidDataException("Combined CustomFurRgb + CustomMarkRgb had insufficient visible delta on PawSiamese");

                // Verify ALL 7 previously-collapsing characters keep distinct V0/V1/V2 even when BOTH CustomFurRgb + CustomMarkRgb are set!
                int[] geoCoats =
                {
                    Characters.Momonga, Characters.Kurimanju, Characters.Shisa,
                    Characters.Furuhonya, Characters.Usagi, Characters.Rakko, Characters.Chloe
                };
                for (int gi = 0; gi < geoCoats.Length; gi++)
                {
                    int cid = geoCoats[gi];
                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, PetLookOptions.Create(0, 0, 0x2FA89B, -1, 0, 0xFFCC22));
                    Array.Copy(bufCur, buf0, bufCur.Length);
                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, PetLookOptions.Create(0, 0, 0x2FA89B, -1, 1, 0xFFCC22));
                    Array.Copy(bufCur, buf1, bufCur.Length);
                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, PetLookOptions.Create(0, 0, 0x2FA89B, -1, 2, 0xFFCC22));
                    Array.Copy(bufCur, buf2, bufCur.Length);
                    int g01 = CountDiffPixels(buf0, buf1), g02 = CountDiffPixels(buf0, buf2), g12 = CountDiffPixels(buf1, buf2);
                    if (g01 <= 100 || g02 <= 100 || g12 <= 100)
                        throw new InvalidDataException("CustomFur+CustomMark collapsed coat variants on coat " + cid + " (0v1=" + g01 + ", 0v2=" + g02 + ", 1v2=" + g12 + ")");
                }

                // Verify GoldenDog, Chiikawa, PawBlack show strong visible CustomMarkRgb delta (>= 200px)
                int[] markCoats = { Characters.GoldenDog, Characters.Chiikawa, Characters.PawBlack };
                for (int mi = 0; mi < markCoats.Length; mi++)
                {
                    int cid = markCoats[mi];
                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, PetLookOptions.Default);
                    Array.Copy(bufCur, bufDef, bufCur.Length);
                    Array.Clear(bufCur, 0, bufCur.Length);
                    cat.DrawDirect(pin.AddrOfPinnedObject(), side, side, gfx, side * 0.5f, side * 0.725f, 1.0f, cid, pose, 0.5, false, 0, 0, markOnly);
                    int md = CountDiffPixels(bufDef, bufCur);
                    if (md < 200)
                        throw new InvalidDataException("CustomMarkRgb visible delta too small on coat " + cid + " (diff=" + md + ")");
                }
            }
        }
        finally
        {
            pin.Free();
        }
    }
#endif
}
