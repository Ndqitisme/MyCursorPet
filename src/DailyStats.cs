using System;
using System.Globalization;
using System.IO;
using System.Threading;

// Persistent Daily Stats & Mini Achievements (zero hot-path allocations, async background disk flush, 6-lang UI)
static class DailyStats
{
    static readonly object gate = new object();
    static readonly object ioGate = new object();
    static readonly string StatsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyCursorPet", "stats.txt");

    static int dayStamp;
    static string dayKey = "";
    static long lastDayCheckUtcTicks;
    static double mousePixels;
    static long clicks;
    static int captures;
    static int ocrScans;
    static int pomodoros;
    static bool loaded;
    static long lastSaveUtcTicks;
    static int savingFlag;

    // Set by --test so the self-test never writes into the user's real statistics.
    public static bool ReadOnly;

    static int ComputeDayStamp(DateTime localNow)
    {
        return localNow.Year * 10000 + localNow.Month * 100 + localNow.Day;
    }

    static string FormatDayKey(int stamp)
    {
        int y = stamp / 10000;
        int m = (stamp / 100) % 100;
        int d = stamp % 100;
        return string.Format(CultureInfo.InvariantCulture, "{0:0000}-{1:00}-{2:00}", y, m, d);
    }

    static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            DateTime now = DateTime.Now;
            dayStamp = ComputeDayStamp(now);
            dayKey = FormatDayKey(dayStamp);
            lastDayCheckUtcTicks = DateTime.UtcNow.Ticks;
            if (!File.Exists(StatsPath)) return;
            string[] lines = File.ReadAllLines(StatsPath);
            if (lines.Length >= 2 && lines[0].Trim() == dayKey)
            {
                string[] p = lines[1].Split(',');
                if (p.Length >= 5)
                {
                    double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out mousePixels);
                    long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out clicks);
                    int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out captures);
                    int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out ocrScans);
                    int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out pomodoros);
                }
            }
        }
        catch (Exception) { }
    }

    // Zero-allocation hot-path day rollover check (queries DateTime.Now at most once every 30s!)
    static void RollDayIfNeeded()
    {
        long utc = DateTime.UtcNow.Ticks;
        if (utc - lastDayCheckUtcTicks < 30L * TimeSpan.TicksPerSecond && dayStamp != 0) return;
        lastDayCheckUtcTicks = utc;
        int stamp = ComputeDayStamp(DateTime.Now);
        if (stamp != dayStamp)
        {
            dayStamp = stamp;
            dayKey = FormatDayKey(stamp);
            mousePixels = 0; clicks = 0; captures = 0; ocrScans = 0; pomodoros = 0;
        }
    }

    static void WriteBodyAtomic(string body)
    {
        lock (ioGate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StatsPath));
                string tmp = StatsPath + ".tmp";
                File.WriteAllText(tmp, body);
                try
                {
                    if (File.Exists(StatsPath))
                    {
                        try { File.Replace(tmp, StatsPath, null, true); }
                        catch (Exception) { File.Copy(tmp, StatsPath, true); }
                    }
                    else File.Move(tmp, StatsPath);
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                }
            }
            catch (Exception) { }
        }
    }

    static string BuildSnapshotBodyLocked()
    {
        return dayKey + Environment.NewLine + string.Format(
            CultureInfo.InvariantCulture, "{0:F1},{1},{2},{3},{4}",
            mousePixels, clicks, captures, ocrScans, pomodoros);
    }

    static void SaveThrottled(bool forceSync)
    {
        if (ReadOnly) return;
        long utc = DateTime.UtcNow.Ticks;
        if (!forceSync && utc - lastSaveUtcTicks < 20L * TimeSpan.TicksPerSecond) return;
        lastSaveUtcTicks = utc;
        string body = BuildSnapshotBodyLocked();

        if (forceSync)
        {
            WriteBodyAtomic(body);
            return;
        }

        // Background async flush so VSync render thread NEVER hitches on File.Replace!
        if (Interlocked.CompareExchange(ref savingFlag, 1, 0) != 0) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { WriteBodyAtomic(body); }
            finally { Interlocked.Exchange(ref savingFlag, 0); }
        });
    }

    public static void RecordMouseMove(double dx, double dy)
    {
        double d = Math.Sqrt(dx * dx + dy * dy);
        if (d <= 0.1 || d > 2500) return;
        lock (gate) { EnsureLoaded(); RollDayIfNeeded(); mousePixels += d; SaveThrottled(false); }
    }

    public static void RecordClick()
    {
        lock (gate) { EnsureLoaded(); RollDayIfNeeded(); clicks++; SaveThrottled(false); }
    }

    public static void RecordCapture()
    {
        lock (gate) { EnsureLoaded(); RollDayIfNeeded(); captures++; SaveThrottled(false); }
    }

    public static void RecordOcr()
    {
        lock (gate) { EnsureLoaded(); RollDayIfNeeded(); ocrScans++; SaveThrottled(false); }
    }

    public static void RecordPomodoro()
    {
        lock (gate) { EnsureLoaded(); RollDayIfNeeded(); pomodoros++; SaveThrottled(false); }
    }

    public static void Flush()
    {
        lock (gate) { if (loaded) SaveThrottled(true); }
    }

    public static string FormatSummary(int langId)
    {
        lock (gate)
        {
            EnsureLoaded();
            RollDayIfNeeded();
            double meters = mousePixels / 3800.0;
            string dist = meters >= 1000.0
                ? string.Format(CultureInfo.InvariantCulture, "{0:F2} km", meters / 1000.0)
                : string.Format(CultureInfo.InvariantCulture, "{0:F1} m", meters);
            switch (langId)
            {
                case 0: return string.Format("Hôm nay: {0} · {1} click · {2} ảnh · {3} OCR · {4} phiên tập trung", dist, clicks, captures, ocrScans, pomodoros);
                case 2: return string.Format("今日：{0} · {1} 次点击 · {2} 截图 · {3} OCR · {4} 番茄钟", dist, clicks, captures, ocrScans, pomodoros);
                case 3: return string.Format("今日：{0} · {1} 次點擊 · {2} 截圖 · {3} OCR · {4} 番茄鐘", dist, clicks, captures, ocrScans, pomodoros);
                case 4: return string.Format("今日: {0} · {1}クリック · {2}撮影 · {3} OCR · {4}集中", dist, clicks, captures, ocrScans, pomodoros);
                case 5: return string.Format("오늘: {0} · {1} 클릭 · {2} 캡처 · {3} OCR · {4} 집중", dist, clicks, captures, ocrScans, pomodoros);
                case 6: return string.Format("Hoy: {0} · {1} clics · {2} capturas · {3} OCR · {4} enfoque", dist, clicks, captures, ocrScans, pomodoros);
                case 7: return string.Format("Aujourd'hui : {0} · {1} clics · {2} captures · {3} OCR · {4} focus", dist, clicks, captures, ocrScans, pomodoros);
                case 8: return string.Format("Heute: {0} · {1} Klicks · {2} Snips · {3} OCR · {4} Fokus", dist, clicks, captures, ocrScans, pomodoros);
                case 9: return string.Format("Hoje: {0} · {1} cliques · {2} capturas · {3} OCR · {4} foco", dist, clicks, captures, ocrScans, pomodoros);
                case 10: return string.Format("Сегодня: {0} · {1} клик. · {2} снимк. · {3} OCR · {4} фокус", dist, clicks, captures, ocrScans, pomodoros);
                case 11: return string.Format("Hari ini: {0} · {1} klik · {2} tangkapan · {3} OCR · {4} fokus", dist, clicks, captures, ocrScans, pomodoros);
                case 12: return string.Format("วันนี้: {0} · {1} คลิก · {2} ภาพ · {3} OCR · {4} โฟกัส", dist, clicks, captures, ocrScans, pomodoros);
                case 13: return string.Format("Oggi: {0} · {1} clic · {2} catture · {3} OCR · {4} focus", dist, clicks, captures, ocrScans, pomodoros);
                case 14: return string.Format("Bugün: {0} · {1} tık · {2} yakalama · {3} OCR · {4} odak", dist, clicks, captures, ocrScans, pomodoros);
                case 15: return string.Format("Dziś: {0} · {1} klik. · {2} zrzuty · {3} OCR · {4} fokus", dist, clicks, captures, ocrScans, pomodoros);
                case 16: return string.Format("Vandaag: {0} · {1} kliks · {2} knipsels · {3} OCR · {4} focus", dist, clicks, captures, ocrScans, pomodoros);
                case 17: return string.Format("Сьогодні: {0} · {1} клік. · {2} знімк. · {3} OCR · {4} фокус", dist, clicks, captures, ocrScans, pomodoros);
                case 18: return string.Format("Hari ini: {0} · {1} klik · {2} tangkapan · {3} OCR · {4} fokus", dist, clicks, captures, ocrScans, pomodoros);
                case 19: return string.Format("आज: {0} · {1} क्लिक · {2} स्निप · {3} OCR · {4} फ़ोकस", dist, clicks, captures, ocrScans, pomodoros);
                default: return string.Format("Today: {0} · {1} clicks · {2} snips · {3} OCR · {4} focus", dist, clicks, captures, ocrScans, pomodoros);
            }
        }
    }
}
