using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

// Stage 3 (Items 14-16): Smart Companion Life
// - Pomodoro Focus/Break + 20-20-20 Eye-Rest + Hydration 3D Companion (6-language localized)
// - Quick Sticky Notes & Interactive Mini Checklist (checking off a task triggers GPU D3D11 Fireworks!)
//   * Resizable frameless card (WM_NCHITTEST grip), multi-monitor clamped restore, debounced atomic save, Alt+F4 safe!

// ===================== ITEM 14: POMODORO & WELLNESS 3D COMPANION =====================
enum PomodoroPhase { Off = 0, Focus = 1, Break = 2 }

sealed class PomodoroManager
{
    public int FocusMinutes = 25;
    public int BreakMinutes = 5;
    public bool EyeRest20Enabled;
    public bool HydrationEnabled;

    public PomodoroPhase Phase { get; private set; }
    public double RemainingSec { get; private set; }
    double eyeAccSec, waterAccSec;

    public Action<string, string> OnPetReminder; // (demoAction, bubbleMessage)

    public void StartFocus()
    {
        Phase = PomodoroPhase.Focus;
        RemainingSec = Math.Max(1, FocusMinutes) * 60.0;
    }

    public void Stop()
    {
        Phase = PomodoroPhase.Off;
        RemainingSec = 0;
    }

    public void ToggleFocus()
    {
        if (Phase == PomodoroPhase.Off) StartFocus();
        else Stop();
    }

    static string MsgFocusDone(int langId, int brkMin)
    {
        switch (langId)
        {
            case 0: return string.Format(CultureInfo.InvariantCulture, "Xong phiên! Vươn vai nghỉ {0}p nhé!", brkMin);
            case 2: return string.Format(CultureInfo.InvariantCulture, "专注完成！伸懒腰休息 {0} 分钟！", brkMin);
            case 3: return string.Format(CultureInfo.InvariantCulture, "專注完成！伸懶腰休息 {0} 分鐘！", brkMin);
            case 4: return string.Format(CultureInfo.InvariantCulture, "集中完了！{0}分ストレッチ休憩！", brkMin);
            case 5: return string.Format(CultureInfo.InvariantCulture, "집중 완료! {0}분 스트레칭 휴식!", brkMin);
            case 6: return string.Format(CultureInfo.InvariantCulture, "¡Enfoque listo! Descansa {0} min.", brkMin);
            case 7: return string.Format(CultureInfo.InvariantCulture, "Session finie ! Pause de {0} min !", brkMin);
            case 8: return string.Format(CultureInfo.InvariantCulture, "Fokus fertig! {0} Min. Pause!", brkMin);
            case 9: return string.Format(CultureInfo.InvariantCulture, "Foco concluído! Pausa de {0} min!", brkMin);
            case 10: return string.Format(CultureInfo.InvariantCulture, "Фокус завершён! Отдых {0} мин.", brkMin);
            case 11: return string.Format(CultureInfo.InvariantCulture, "Fokus selesai! Istirahat {0} mnt!", brkMin);
            case 12: return string.Format(CultureInfo.InvariantCulture, "โฟกัสเสร็จแล้ว! พัก {0} นาที!", brkMin);
            case 13: return string.Format(CultureInfo.InvariantCulture, "Focus finito! Pausa di {0} min!", brkMin);
            case 14: return string.Format(CultureInfo.InvariantCulture, "Odak bitti! {0} dk mola ver!", brkMin);
            case 15: return string.Format(CultureInfo.InvariantCulture, "Koniec skupienia! Przerwa {0} min!", brkMin);
            case 16: return string.Format(CultureInfo.InvariantCulture, "Focus klaar! Neem {0} min pauze!", brkMin);
            case 17: return string.Format(CultureInfo.InvariantCulture, "Фокус завершено! Перерва {0} хв!", brkMin);
            case 18: return string.Format(CultureInfo.InvariantCulture, "Fokus tamat! Rehat {0} minit!", brkMin);
            case 19: return string.Format(CultureInfo.InvariantCulture, "फ़ोकस पूरा! {0} मिनट आराम करें!", brkMin);
            default: return string.Format(CultureInfo.InvariantCulture, "Focus done! Take a {0}m break!", brkMin);
        }
    }

    static string MsgBreakOver(int langId)
    {
        switch (langId)
        {
            case 0: return "Hết giờ nghỉ, tập trung tiếp nào!";
            case 2: return "休息结束，继续专注吧！";
            case 3: return "休息結束，繼續專注吧！";
            case 4: return "休憩終了！また集中しよう！";
            case 5: return "휴식 끝! 다시 집중해봐요!";
            case 6: return "¡Fin del descanso, a enfocarse!";
            case 7: return "Pause finie, retour au focus !";
            case 8: return "Pause vorbei, weiter geht's!";
            case 9: return "Fim da pausa, de volta ao foco!";
            case 10: return "Перерыв окончен, снова за дело!";
            case 11: return "Istirahat selesai, ayo fokus lagi!";
            case 12: return "หมดเวลาพัก กลับมาโฟกัสกันต่อ!";
            case 13: return "Pausa finita, torniamo al focus!";
            case 14: return "Mola bitti, tekrar odaklanalım!";
            case 15: return "Koniec przerwy, wracamy do skupienia!";
            case 16: return "Pauze voorbij, weer aan de slag!";
            case 17: return "Перерва закінчилась, час до роботи!";
            case 18: return "Masa rehat tamat, kembali fokus!";
            case 19: return "ब्रेक समाप्त, फिर से फ़ोकस करें!";
            default: return "Break over, back to focus!";
        }
    }

    static string MsgEyeRest(int langId)
    {
        switch (langId)
        {
            case 0: return "20-20-20: Nhìn xa 6m trong 20 giây!";
            case 2: return "20-20-20：远眺 6 米休息 20 秒！";
            case 3: return "20-20-20：遠眺 6 公尺休息 20 秒！";
            case 4: return "20-20-20：6m先を20秒見よう！";
            case 5: return "20-20-20: 6m 먼 곳을 20초 보세요!";
            case 6: return "20-20-20: Mira a 6 m por 20 s.";
            case 7: return "20-20-20 : Regardez à 6 m pendant 20 s !";
            case 8: return "20-20-20: 20 Sek. 6 m weit schauen!";
            case 9: return "20-20-20: Olhe a 6 m por 20 s!";
            case 10: return "20-20-20: Смотрите на 6 м 20 сек!";
            case 11: return "20-20-20: Lihat jauh 6 m selama 20 dtk!";
            case 12: return "20-20-20: มองไกล 6 เมตร 20 วินาที!";
            case 13: return "20-20-20: Guarda a 6 m per 20 s!";
            case 14: return "20-20-20: 20 sn boyunca 6 m uzağa bak!";
            case 15: return "20-20-20: Spójrz na 6 m przez 20 s!";
            case 16: return "20-20-20: Kijk 20 sec naar 6 m afstand!";
            case 17: return "20-20-20: Дивіться на 6 м 20 секунд!";
            case 18: return "20-20-20: Lihat jauh 6 m selama 20 saat!";
            case 19: return "20-20-20: 20 सेकंड 6 मी. दूर देखें!";
            default: return "20-20-20: Look 20ft away for 20s!";
        }
    }

    static string MsgWater(int langId)
    {
        switch (langId)
        {
            case 0: return "Uống một ngụm nước nào bạn ơi!";
            case 2: return "该喝一口水啦！";
            case 3: return "該喝一口水啦！";
            case 4: return "お水をひと口飲もう！";
            case 5: return "물 한 모금 마실 시간이에요!";
            case 6: return "¡Hora de beber un sorbo de agua!";
            case 7: return "Il est temps de boire un peu d'eau !";
            case 8: return "Zeit für einen Schluck Wasser!";
            case 9: return "Hora de beber um gole de água!";
            case 10: return "Пора сделать глоток воды!";
            case 11: return "Waktunya minum air sebentar!";
            case 12: return "ได้เวลาดื่มน้ำสักอึกแล้ว!";
            case 13: return "È ora di bere un sorso d'acqua!";
            case 14: return "Bir yudum su içme zamanı!";
            case 15: return "Czas na łyk wody!";
            case 16: return "Tijd voor een slokje water!";
            case 17: return "Час випити ковток води!";
            case 18: return "Masa untuk minum sedikit air!";
            case 19: return "थोड़ा पानी पीने का समय हो गया!";
            default: return "Time for a sip of water!";
        }
    }

    public void Tick(double dt, int langId)
    {
        if (dt <= 0 || dt > 10.0) return;

        if (Phase != PomodoroPhase.Off)
        {
            RemainingSec -= dt;
            if (RemainingSec <= 0)
            {
                if (Phase == PomodoroPhase.Focus)
                {
                    DailyStats.RecordPomodoro();
                    Phase = PomodoroPhase.Break;
                    int brk = Math.Max(1, BreakMinutes);
                    RemainingSec = brk * 60.0;
                    if (OnPetReminder != null)
                        OnPetReminder("victoryDance", MsgFocusDone(langId, brk));
                }
                else
                {
                    Phase = PomodoroPhase.Focus;
                    RemainingSec = Math.Max(1, FocusMinutes) * 60.0;
                    if (OnPetReminder != null)
                        OnPetReminder("pounce", MsgBreakOver(langId));
                }
            }
        }

        if (EyeRest20Enabled)
        {
            eyeAccSec += dt;
            if (eyeAccSec >= 20.0 * 60.0)
            {
                eyeAccSec = 0;
                if (OnPetReminder != null)
                    OnPetReminder("wash", MsgEyeRest(langId));
            }
        }
        else eyeAccSec = 0;

        if (HydrationEnabled)
        {
            waterAccSec += dt;
            if (waterAccSec >= 45.0 * 60.0)
            {
                waterAccSec = 0;
                if (OnPetReminder != null)
                    OnPetReminder("meow", MsgWater(langId));
            }
        }
        else waterAccSec = 0;
    }

    public string FormatBadge(int langId)
    {
        if (Phase == PomodoroPhase.Off) return "";
        int s = Math.Max(0, (int)Math.Ceiling(RemainingSec));
        string prefix;
        if (Phase == PomodoroPhase.Focus)
        {
            switch (langId)
            {
                case 0: prefix = "Tập trung"; break;
                case 2: prefix = "专注"; break;
                case 3: prefix = "專注"; break;
                case 4: prefix = "集中"; break;
                case 5: prefix = "집중"; break;
                case 6: prefix = "Enfoque"; break;
                case 7: prefix = "Focus"; break;
                case 8: prefix = "Fokus"; break;
                case 9: prefix = "Foco"; break;
                case 10: prefix = "Фокус"; break;
                case 11: prefix = "Fokus"; break;
                case 12: prefix = "โฟกัส"; break;
                case 13: prefix = "Focus"; break;
                case 14: prefix = "Odak"; break;
                case 15: prefix = "Skupienie"; break;
                case 16: prefix = "Focus"; break;
                case 17: prefix = "Фокус"; break;
                case 18: prefix = "Fokus"; break;
                case 19: prefix = "फ़ोकस"; break;
                default: prefix = "Focus"; break;
            }
        }
        else
        {
            switch (langId)
            {
                case 0: prefix = "Nghỉ"; break;
                case 2: prefix = "休息"; break;
                case 3: prefix = "休息"; break;
                case 4: prefix = "休憩"; break;
                case 5: prefix = "휴식"; break;
                case 6: prefix = "Pausa"; break;
                case 7: prefix = "Pause"; break;
                case 8: prefix = "Pause"; break;
                case 9: prefix = "Pausa"; break;
                case 10: prefix = "Отдых"; break;
                case 11: prefix = "Istirahat"; break;
                case 12: prefix = "พัก"; break;
                case 13: prefix = "Pausa"; break;
                case 14: prefix = "Mola"; break;
                case 15: prefix = "Przerwa"; break;
                case 16: prefix = "Pauze"; break;
                case 17: prefix = "Перерва"; break;
                case 18: prefix = "Rehat"; break;
                case 19: prefix = "आराम"; break;
                default: prefix = "Break"; break;
            }
        }
        return string.Format(CultureInfo.InvariantCulture, "{0} {1:00}:{2:00}", prefix, s / 60, s % 60);
    }

    public static void RunSelfTest()
    {
        var pm = new PomodoroManager { FocusMinutes = 1, BreakMinutes = 2, EyeRest20Enabled = true };
        string lastAct = "", lastMsg = "";
        pm.OnPetReminder = delegate(string act, string msg) { lastAct = act; lastMsg = msg; };
        pm.StartFocus();
        for (int i = 0; i < 65; i++) pm.Tick(1.0, 0);
        if (pm.Phase != PomodoroPhase.Break || lastAct != "victoryDance" || !lastMsg.Contains("2p"))
            throw new InvalidDataException("Pomodoro focus->break transition failed: phase=" + pm.Phase + " act=" + lastAct + " msg=" + lastMsg);
        for (int i = 0; i < 125; i++) pm.Tick(1.0, 0);
        if (pm.Phase != PomodoroPhase.Focus || lastAct != "pounce")
            throw new InvalidDataException("Pomodoro break->focus transition failed");
    }
}

#if !PETCORE
// ===================== ITEM 15: QUICK STICKY NOTES & MINI CHECKLIST (GPU FIREWORKS!) =====================
sealed class StickyNoteData
{
    public string Id;
    public string Text;
    public int Theme; // 0 = Warm Cream, 1 = Mint Sage, 2 = Sky Mist
    public int X, Y, W, H;
    public bool TopMost;
}

static class StickyNoteManager
{
    const int MaxOpenNotes = 12;
    static readonly string NotesPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyCursorPet", "notes.txt");
    static readonly List<StickyNoteForm> openNotes = new List<StickyNoteForm>();
    static readonly System.Windows.Forms.Timer saveDebounce = new System.Windows.Forms.Timer { Interval = 350 };
    static bool debounceHooked, loadFailed, sessionEnded;

    public static Action OnTaskCheckedFireworks { get; set; }

    static void EnsureDebounceHooked()
    {
        if (debounceHooked) return;
        debounceHooked = true;
        saveDebounce.Tick += delegate { saveDebounce.Stop(); SaveAll(); };
    }

    public static void ScheduleSave()
    {
        EnsureDebounceHooked();
        saveDebounce.Stop();
        saveDebounce.Start();
    }

    public static void ClampToVisibleScreen(StickyNoteData d)
    {
        if (d == null) return;
        d.Theme = ((d.Theme % 3) + 3) % 3;
        Screen[] screens = Screen.AllScreens;
        if (screens == null || screens.Length == 0) return;

        Rectangle wa = Screen.FromPoint(new Point(d.X, d.Y)).WorkingArea;
        int maxW = Math.Max(220, wa.Width - 20);
        int maxH = Math.Max(160, wa.Height - 20);
        d.W = Math.Max(220, Math.Min(maxW, d.W));
        d.H = Math.Max(160, Math.Min(maxH, d.H));

        Rectangle grabBar = new Rectangle(d.X, d.Y, Math.Min(d.W, 140), 30);
        bool visibleOnAny = false;
        for (int i = 0; i < screens.Length; i++)
        {
            if (screens[i].WorkingArea.IntersectsWith(grabBar)) { visibleOnAny = true; break; }
        }
        if (!visibleOnAny)
        {
            d.X = Math.Max(wa.Left + 16, Math.Min(wa.Right - d.W - 16, d.X));
            d.Y = Math.Max(wa.Top + 16, Math.Min(wa.Bottom - d.H - 16, d.Y));
        }
    }

    public static void CreateNewNote(string initialText, int langId)
    {
        // Prune any disposed references and cap to MaxOpenNotes cleanly
        for (int i = openNotes.Count - 1; i >= 0; i--)
            if (openNotes[i].IsDisposed) openNotes.RemoveAt(i);
        if (openNotes.Count >= MaxOpenNotes)
        {
            openNotes[openNotes.Count - 1].BringToFront();
            openNotes[openNotes.Count - 1].Activate();
            return;
        }

        Point cp = Cursor.Position;
        Rectangle wa = Screen.FromPoint(cp).WorkingArea;
        var data = new StickyNoteData
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 8),
            Text = string.IsNullOrEmpty(initialText)
                ? (langId == 0 ? "[ ] Ghi chú mới của bạn\r\n[ ] Tick vào đây để thú bắn pháo hoa!" : "[ ] Your quick note\r\n[ ] Tick me for GPU fireworks!")
                : initialText,
            Theme = openNotes.Count % 3,
            W = 264, H = 220,
            X = Math.Max(wa.Left + 20, Math.Min(wa.Right - 284, cp.X - 120)),
            Y = Math.Max(wa.Top + 20, Math.Min(wa.Bottom - 240, cp.Y - 40)),
            TopMost = true
        };
        ClampToVisibleScreen(data);
        OpenNoteWindow(data, langId);
        SaveAll();
    }

    public static void RestoreSavedNotes(int langId)
    {
        List<StickyNoteData> list = LoadFromPath(NotesPath);
        for (int i = 0; i < list.Count && openNotes.Count < MaxOpenNotes; i++)
        {
            ClampToVisibleScreen(list[i]);
            OpenNoteWindow(list[i], langId);
        }
    }

    static void OpenNoteWindow(StickyNoteData data, int langId)
    {
        var f = new StickyNoteForm(data, langId, delegate { ScheduleSave(); }, delegate(StickyNoteForm form)
        {
            openNotes.Remove(form);
            saveDebounce.Stop();
            SaveAll();
        });
        f.FormClosed += delegate(object s, FormClosedEventArgs e)
        {
            if (e.CloseReason == CloseReason.WindowsShutDown)
            {
                // Windows destroys the notes one by one: save while all of them are still alive, then keep that file.
                if (!sessionEnded) SaveAll();
                sessionEnded = true;
                return;
            }
            if (e.CloseReason == CloseReason.ApplicationExitCall) return;
            if (openNotes.Remove(f)) SaveAll();
        };
        openNotes.Add(f);
        f.Show();
    }

    public static void SaveAll()
    {
        if (sessionEnded) return;
        if (loadFailed)
        {
            // The saved notes could not be read at startup: keep them aside before the first overwrite.
            try { File.Copy(NotesPath, NotesPath + ".bak", true); loadFailed = false; }
            catch (Exception) { return; }
        }
        var list = new List<StickyNoteData>(openNotes.Count);
        for (int i = 0; i < openNotes.Count; i++)
            if (!openNotes[i].IsDisposed) list.Add(openNotes[i].GetData());
        SaveToPath(NotesPath, list);
    }

    public static void SaveToPath(string path, IList<StickyNoteData> list)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                StickyNoteData d = list[i];
                string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(d.Text ?? ""));
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}{8}",
                    d.Id, d.Theme, d.X, d.Y, d.W, d.H, d.TopMost ? 1 : 0, b64, Environment.NewLine);
            }
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
            try
            {
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null, true); }
                    catch (Exception) { File.Copy(tmp, path, true); }
                }
                else File.Move(tmp, path);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { } }
        }
        catch (Exception) { }
    }

    public static List<StickyNoteData> LoadFromPath(string path)
    {
        var list = new List<StickyNoteData>();
        try
        {
            if (!File.Exists(path)) return list;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                try
                {
                    string[] p = lines[i].Split('|');
                    if (p.Length < 8) continue;
                    int theme, x, y, w, h, tm;
                    if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out theme)) continue;
                    if (!int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ||
                        !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out y)) continue;
                    if (!int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out w) ||
                        !int.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out h)) continue;
                    int.TryParse(p[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out tm);
                    string txt = Encoding.UTF8.GetString(Convert.FromBase64String(p[7]));
                    list.Add(new StickyNoteData
                    {
                        Id = p[0],
                        Theme = ((theme % 3) + 3) % 3,
                        X = x, Y = y,
                        W = Math.Max(220, w), H = Math.Max(160, h),
                        TopMost = tm != 0,
                        Text = txt
                    });
                }
                catch (Exception) { /* skip malformed line without losing other notes */ }
            }
        }
        catch (Exception) { loadFailed = true; }
        return list;
    }

    public static void CloseAll()
    {
        saveDebounce.Stop();
        SaveAll();
        StickyNoteForm[] copy = openNotes.ToArray();
        openNotes.Clear();
        for (int i = 0; i < copy.Length; i++)
            try { if (!copy[i].IsDisposed) copy[i].CloseWithoutDelete(); } catch (Exception) { }
    }

    public static void RunSelfTest()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "MyCursorPet_notes_test_" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            var src = new List<StickyNoteData>
            {
                new StickyNoteData { Id = "n1", Theme = 1, X = -99999, Y = -99999, W = 260, H = 200, TopMost = true, Text = "[ ] Việc tiếng Việt\n[x] Xong rồi!" }
            };
            SaveToPath(tmp, src);
            // Append a corrupt line and verify healthy notes still load cleanly
            File.AppendAllText(tmp, "bad|0|0|0|200|200|1|NOT_VALID_BASE64!!!" + Environment.NewLine, Encoding.UTF8);
            var loaded = LoadFromPath(tmp);
            if (loaded.Count != 1 || loaded[0].Text != src[0].Text || loaded[0].Theme != 1)
                throw new InvalidDataException("StickyNote persistence round-trip failed");
            ClampToVisibleScreen(loaded[0]);
            if (loaded[0].X < -10000 || loaded[0].Y < -10000)
                throw new InvalidDataException("StickyNote off-screen clamp failed");
        }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { } }
    }
}

sealed class StickyNoteForm : Form
{
    static readonly Color[] BgColors = { Color.FromArgb(255, 249, 224), Color.FromArgb(232, 248, 238), Color.FromArgb(232, 244, 255) };
    static readonly Color[] BarColors = { Color.FromArgb(245, 228, 174), Color.FromArgb(192, 232, 206), Color.FromArgb(192, 222, 248) };
    static readonly Color[] BorderColors = { Color.FromArgb(218, 198, 140), Color.FromArgb(156, 204, 172), Color.FromArgb(156, 192, 224) };

    const int WM_NCHITTEST = 0x0084;
    const int HTRIGHT = 11;
    const int HTBOTTOM = 15;
    const int HTBOTTOMRIGHT = 17;

    readonly StickyNoteData data;
    readonly int langId;
    readonly Action onChanged;
    readonly Action<StickyNoteForm> onDeleted;
    readonly Panel header = new Panel();
    readonly TextBox editor = new TextBox();
    readonly Panel checkPanel = new Panel();
    readonly Button btnMode = new Button();
    readonly Button btnTheme = new Button();
    readonly Button btnPin = new Button();
    readonly Button btnDel = new Button();
    readonly Font fHdr, fBody, fChk;
    bool checklistMode = true;
    bool dragging, suppressTextSync, confirmedDelete, shutdownClose;
    Point dragStart;

    public StickyNoteForm(StickyNoteData d, int lang, Action changedCb, Action<StickyNoteForm> deletedCb)
    {
        data = d;
        langId = lang;
        onChanged = changedCb;
        onDeleted = deletedCb;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        TopMost = d.TopMost;
        Opacity = 0.95;
        MinimumSize = new Size(220, 160);
        Padding = new Padding(1, 1, 1, 8);
        Bounds = new Rectangle(d.X, d.Y, Math.Max(220, d.W), Math.Max(160, d.H));

        fHdr = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        fBody = new Font("Segoe UI", 12.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        fChk = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);

        header.Dock = DockStyle.Top;
        header.Height = 30;
        header.Width = ClientSize.Width;
        header.MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { dragging = true; dragStart = e.Location; }
        };
        header.MouseMove += delegate(object s, MouseEventArgs e)
        {
            if (dragging) Location = new Point(Left + e.X - dragStart.X, Top + e.Y - dragStart.Y);
        };
        header.MouseUp += delegate(object s, MouseEventArgs e)
        {
            if (dragging && e.Button == MouseButtons.Left) { dragging = false; SyncGeometryAndSave(); }
        };
        header.MouseCaptureChanged += delegate { dragging = false; };
        header.Resize += delegate { PositionHeaderButtons(); };

        bool vi = lang == 0;
        btnMode.Text = vi ? "Sửa" : "Edit";
        btnMode.FlatStyle = FlatStyle.Flat;
        btnMode.FlatAppearance.BorderSize = 0;
        btnMode.BackColor = Color.Transparent;
        btnMode.Font = fHdr;
        btnMode.Bounds = new Rectangle(6, 3, 46, 24);
        btnMode.Click += delegate { ToggleMode(); };

        var btnAddTask = new Button { Text = "+ ☑", FlatStyle = FlatStyle.Flat, BackColor = Color.Transparent, Font = fHdr, Bounds = new Rectangle(54, 3, 40, 24) };
        btnAddTask.FlatAppearance.BorderSize = 0;
        btnAddTask.Click += delegate
        {
            editor.Text = (string.IsNullOrWhiteSpace(editor.Text) ? "" : editor.Text.TrimEnd() + Environment.NewLine) + "[ ] ";
            if (checklistMode) ToggleMode();
            editor.SelectionStart = editor.Text.Length;
            editor.Focus();
        };

        btnTheme.Text = "●";
        btnTheme.FlatStyle = FlatStyle.Flat;
        btnTheme.FlatAppearance.BorderSize = 0;
        btnTheme.BackColor = Color.Transparent;
        btnTheme.ForeColor = Color.FromArgb(234, 126, 54);
        btnTheme.Font = fHdr;
        btnTheme.Size = new Size(24, 24);
        btnTheme.Click += delegate { data.Theme = (data.Theme + 1) % 3; ApplyTheme(); onChanged(); };

        btnPin.Text = TopMost ? "📌" : "○";
        btnPin.FlatStyle = FlatStyle.Flat;
        btnPin.FlatAppearance.BorderSize = 0;
        btnPin.BackColor = Color.Transparent;
        btnPin.Font = fHdr;
        btnPin.Size = new Size(24, 24);
        btnPin.Click += delegate { TopMost = !TopMost; data.TopMost = TopMost; btnPin.Text = TopMost ? "📌" : "○"; onChanged(); };

        btnDel.Text = "×";
        btnDel.FlatStyle = FlatStyle.Flat;
        btnDel.FlatAppearance.BorderSize = 0;
        btnDel.BackColor = Color.Transparent;
        btnDel.ForeColor = Color.FromArgb(165, 58, 58);
        btnDel.Font = fHdr;
        btnDel.Size = new Size(24, 24);
        btnDel.Click += delegate { ConfirmAndDelete(); };

        header.Controls.AddRange(new Control[] { btnMode, btnAddTask, btnTheme, btnPin, btnDel });

        editor.Dock = DockStyle.Fill;
        editor.Multiline = true;
        editor.BorderStyle = BorderStyle.None;
        editor.ScrollBars = ScrollBars.Vertical;
        editor.Font = fBody;
        editor.Text = d.Text ?? "";
        editor.TextChanged += delegate
        {
            if (suppressTextSync) return;
            data.Text = editor.Text;
            onChanged();
        };

        checkPanel.Dock = DockStyle.Fill;
        checkPanel.AutoScroll = true;
        checkPanel.Padding = new Padding(8, 6, 8, 6);

        Controls.Add(checkPanel);
        Controls.Add(editor);
        Controls.Add(header);
        PositionHeaderButtons();

        ResizeEnd += delegate { SyncGeometryAndSave(); };

        checklistMode = (d.Text ?? "").IndexOf("[ ]", StringComparison.Ordinal) >= 0 || (d.Text ?? "").IndexOf("[x]", StringComparison.OrdinalIgnoreCase) >= 0;
        ApplyTheme();
        SyncViewMode();
    }

    public void CloseWithoutDelete()
    {
        shutdownClose = true;
        Close();
    }

    void ConfirmAndDelete()
    {
        string q = langId == 0 ? "Xóa ghi chú này?" : "Delete this sticky note?";
        if (MessageBox.Show(this, q, "Sticky Note", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            confirmedDelete = true;
            if (onDeleted != null) onDeleted(this);
            Close();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Guard Alt+F4 against silent data loss (prompt confirmation unless app is shutting down or already confirmed)
        if (!shutdownClose && !confirmedDelete && e.CloseReason == CloseReason.UserClosing)
        {
            string q = langId == 0 ? "Xóa ghi chú này?" : "Delete this sticky note?";
            if (MessageBox.Show(this, q, "Sticky Note", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            confirmedDelete = true;
            if (onDeleted != null) onDeleted(this);
        }
        base.OnFormClosing(e);
    }

    void PositionHeaderButtons()
    {
        int w = header.ClientSize.Width;
        if (w < 120) w = ClientSize.Width;
        btnDel.Location = new Point(w - 28, 3);
        btnPin.Location = new Point(w - 54, 3);
        btnTheme.Location = new Point(w - 80, 3);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST)
        {
            Point pt = PointToClient(new Point(unchecked((short)(m.LParam.ToInt64() & 0xFFFF)), unchecked((short)((m.LParam.ToInt64() >> 16) & 0xFFFF))));
            bool rightEdge = pt.X >= ClientSize.Width - 10;
            bool bottomEdge = pt.Y >= ClientSize.Height - 10;
            if (rightEdge && bottomEdge) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
            if (rightEdge && pt.Y > header.Height) { m.Result = (IntPtr)HTRIGHT; return; }
            if (bottomEdge) { m.Result = (IntPtr)HTBOTTOM; return; }
        }
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int t = Math.Max(0, Math.Min(2, data.Theme));
        using (var pen = new Pen(BorderColors[t], 1f))
            e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        // Subtle diagonal resize grip dots at bottom-right corner
        using (var dot = new SolidBrush(BorderColors[t]))
        {
            int rx = ClientSize.Width - 4, by = ClientSize.Height - 4;
            e.Graphics.FillRectangle(dot, rx - 1, by - 1, 2, 2);
            e.Graphics.FillRectangle(dot, rx - 5, by - 1, 2, 2);
            e.Graphics.FillRectangle(dot, rx - 1, by - 5, 2, 2);
        }
    }

    public StickyNoteData GetData()
    {
        data.X = Left; data.Y = Top; data.W = Width; data.H = Height; data.TopMost = TopMost;
        return data;
    }

    void SyncGeometryAndSave()
    {
        GetData();
        onChanged();
    }

    void ApplyTheme()
    {
        int t = Math.Max(0, Math.Min(2, data.Theme));
        BackColor = BgColors[t];
        editor.BackColor = BgColors[t];
        checkPanel.BackColor = BgColors[t];
        header.BackColor = BarColors[t];
        Invalidate();
    }

    void ToggleMode()
    {
        checklistMode = !checklistMode;
        SyncViewMode();
    }

    void SyncViewMode()
    {
        bool vi = langId == 0;
        btnMode.Text = checklistMode ? (vi ? "Sửa" : "Edit") : (vi ? "Xem" : "Done");
        editor.Visible = !checklistMode;
        checkPanel.Visible = checklistMode;
        if (checklistMode) RebuildChecklistView();
    }

    void ClearCheckControls()
    {
        checkPanel.SuspendLayout();
        while (checkPanel.Controls.Count > 0)
        {
            Control c = checkPanel.Controls[0];
            checkPanel.Controls.RemoveAt(0);
            c.Dispose();
        }
        checkPanel.ResumeLayout();
    }

    void RebuildChecklistView()
    {
        ClearCheckControls();
        string[] lines = (data.Text ?? "").Replace("\r\n", "\n").Split('\n');
        checkPanel.SuspendLayout();
        int itemW = Math.Max(140, checkPanel.ClientSize.Width - 22);
        int y = 4;
        for (int i = 0; i < lines.Length; i++)
        {
            int lineIdx = i;
            string ln = lines[i];
            string trimmed = ln.TrimStart();
            bool isUnchecked = trimmed.StartsWith("[ ]", StringComparison.Ordinal) || trimmed.StartsWith("- [ ]", StringComparison.Ordinal);
            bool isChecked = trimmed.StartsWith("[x]", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("- [x]", StringComparison.OrdinalIgnoreCase);

            if (isUnchecked || isChecked)
            {
                int cut = trimmed.IndexOf(']') + 1;
                string label = trimmed.Substring(cut).Trim();
                var cb = new CheckBox
                {
                    Text = label,
                    Checked = isChecked,
                    Font = fChk,
                    ForeColor = isChecked ? Color.FromArgb(128, 124, 118) : Color.FromArgb(34, 30, 28),
                    AutoSize = false,
                    AutoEllipsis = true,
                    UseMnemonic = false,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    Bounds = new Rectangle(6, y, itemW, 24)
                };
                cb.CheckedChanged += delegate
                {
                    string[] cur = (data.Text ?? "").Replace("\r\n", "\n").Split('\n');
                    if (lineIdx < cur.Length)
                    {
                        cur[lineIdx] = (cb.Checked ? "[x] " : "[ ] ") + label;
                        data.Text = string.Join(Environment.NewLine, cur);
                        suppressTextSync = true;
                        try { editor.Text = data.Text; }
                        finally { suppressTextSync = false; }
                        cb.ForeColor = cb.Checked ? Color.FromArgb(128, 124, 118) : Color.FromArgb(34, 30, 28);
                        onChanged();
                        if (cb.Checked && StickyNoteManager.OnTaskCheckedFireworks != null)
                            StickyNoteManager.OnTaskCheckedFireworks();
                    }
                };
                checkPanel.Controls.Add(cb);
                y += 26;
            }
            else if (trimmed.Length > 0)
            {
                var lbl = new Label
                {
                    Text = ln,
                    Font = fChk,
                    ForeColor = Color.FromArgb(38, 34, 30),
                    UseMnemonic = false,
                    AutoEllipsis = true,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    Bounds = new Rectangle(6, y, itemW, 22)
                };
                lbl.DoubleClick += delegate { ToggleMode(); };
                checkPanel.Controls.Add(lbl);
                y += 24;
            }
        }
        checkPanel.ResumeLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ClearCheckControls();
        base.Dispose(disposing);
        if (disposing) { fHdr.Dispose(); fBody.Dispose(); fChk.Dispose(); }
    }
}
#endif
