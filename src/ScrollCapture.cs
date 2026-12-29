using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// V2 Scrolling Capture Engine + Live Stitch Preview Session UI.
// Strictly C# 5 (.NET Framework 4.x csc.exe /warn:4 /unsafe), zero naming collisions with legacy ScrollingCaptureEngine.

public sealed class ScrollCapturePipeline : IDisposable
{
    public const int DefaultMaxFrames = ScrollCaptureEngineV2.MaxFrames;
    public const int DefaultMaxHeight = ScrollCaptureEngineV2.MaxStitchedHeight;

    readonly int maxFrames;
    readonly int maxHeight;
    Bitmap stitched;
    Bitmap lastObserved;
    Bitmap lastAccepted;
    ScrollCaptureMode mode;
    ScrollCapturePhase phase;
    int frameCount;
    int consecutiveStaticAutoSteps;
    int lastOverlapPx;
    int lastDeltaPx;
    int largestDeltaPx;
    int contentHeight;
    int wheelNotches = 1;
    bool hitBottomOrLimit;
    string errorMessage;
    bool disposed;

    public ScrollCapturePipeline(int maxFramesLimit, int maxHeightLimit)
    {
        maxFrames = maxFramesLimit > 0 ? maxFramesLimit : DefaultMaxFrames;
        maxHeight = maxHeightLimit > 0 ? maxHeightLimit : DefaultMaxHeight;
        mode = ScrollCaptureMode.AutoScroll;
        phase = ScrollCapturePhase.Idle;
        errorMessage = "";
    }

    public ScrollCapturePipeline() : this(DefaultMaxFrames, DefaultMaxHeight) { }

    public ScrollCaptureMode Mode { get { return mode; } }
    public ScrollCapturePhase Phase { get { return phase; } }
    public int FrameCount { get { return frameCount; } }
    public int StitchedWidth { get { return stitched != null ? stitched.Width : 0; } }
    public int StitchedHeight { get { return stitched != null ? stitched.Height : 0; } }
    public int LastOverlapPx { get { return lastOverlapPx; } }
    public int LastDeltaPx { get { return lastDeltaPx; } }
    public bool HitBottomOrLimit { get { return hitBottomOrLimit; } }
    public int ConsecutiveStaticAutoSteps { get { return consecutiveStaticAutoSteps; } }
    public bool HasImage { get { return stitched != null; } }

    public bool HasChangedFromLastObserved(Bitmap frame)
    {
        if (disposed || frame == null) return false;
        Bitmap reference = lastObserved ?? stitched;
        if (reference == null) return true;
        return !ScrollCaptureEngineV2.FramesIdenticalInContentBand(reference, frame);
    }

    public void SetMode(ScrollCaptureMode newMode)
    {
        if (disposed) return;
        mode = newMode;
        consecutiveStaticAutoSteps = 0;
        if (phase == ScrollCapturePhase.Running || phase == ScrollCapturePhase.WaitingForManualScroll)
        {
            phase = (mode == ScrollCaptureMode.ManualScroll)
                ? ScrollCapturePhase.WaitingForManualScroll
                : ScrollCapturePhase.Running;
        }
    }

    public void SetError(string message)
    {
        errorMessage = message ?? "";
        phase = ScrollCapturePhase.Error;
    }

    public void MarkCancelled()
    {
        phase = ScrollCapturePhase.Cancelled;
    }

    public void MarkCompleted()
    {
        phase = ScrollCapturePhase.Completed;
    }

    // Wheel travel for the next automatic step. One notch moves a different distance in every program, so the
    // first step is a single notch; later steps grow to three as long as over half of the content stays in view.
    public int NextWheelDelta()
    {
        if (largestDeltaPx > 0)
        {
            int perNotch = Math.Max(1, (largestDeltaPx + wheelNotches - 1) / wheelNotches);
            int fits = Math.Max(1, Math.Min(3, contentHeight * 45 / 100 / perNotch));
            if (fits != wheelNotches)
            {
                largestDeltaPx = perNotch * fits;
                wheelNotches = fits;
            }
        }
        return -120 * wheelNotches;
    }

    public bool FeedInitialFrame(Bitmap frame)
    {
        if (disposed || frame == null || frame.Width < 8 || frame.Height < 8) return false;
        ReplaceBitmap(ref stitched, CloneArgb32(frame));
        ReplaceBitmap(ref lastObserved, CloneArgb32(frame));
        ReplaceBitmap(ref lastAccepted, CloneArgb32(frame));
        frameCount = 1;
        consecutiveStaticAutoSteps = 0;
        lastOverlapPx = 0;
        lastDeltaPx = 0;
        hitBottomOrLimit = (stitched.Height >= maxHeight || frameCount >= maxFrames);
        phase = (mode == ScrollCaptureMode.ManualScroll)
            ? ScrollCapturePhase.WaitingForManualScroll
            : ScrollCapturePhase.Running;
        return true;
    }

    // Evaluates a newly settled frame in the active mode (AutoScroll or ManualScroll).
    // Returns true when new content was stitched onto the growing image.
    public bool FeedFrame(Bitmap frame)
    {
        if (disposed || frame == null) return false;
        if (stitched == null) return FeedInitialFrame(frame);
        if (hitBottomOrLimit || frameCount >= maxFrames || stitched.Height >= maxHeight)
        {
            hitBottomOrLimit = true;
            return false;
        }

        if (ScrollCaptureEngineV2.FramesIdenticalInContentBand(lastAccepted, frame))
        {
            ReplaceBitmap(ref lastObserved, CloneArgb32(frame));
            if (mode == ScrollCaptureMode.AutoScroll)
            {
                consecutiveStaticAutoSteps++;
                if (consecutiveStaticAutoSteps >= 2)
                {
                    // Auto fallback to manual scroll so UAC/custom scrollbars or lazy feeds keep working live.
                    mode = ScrollCaptureMode.ManualScroll;
                    phase = ScrollCapturePhase.WaitingForManualScroll;
                    consecutiveStaticAutoSteps = 0;
                }
            }
            return false;
        }

        // In Manual mode, ignore if identical to the last rejected/observed static frame.
        if (mode == ScrollCaptureMode.ManualScroll && lastObserved != null
            && ScrollCaptureEngineV2.FramesIdenticalInContentBand(lastObserved, frame))
        {
            return false;
        }

        ScrollCaptureEngineV2.ScrollShift shift = ScrollCaptureEngineV2.FindScrollShift(lastAccepted, frame, lastDeltaPx);
        // Repeating content can also line up downwards after the user scrolls back up.
        if (shift.Delta > 0 && mode == ScrollCaptureMode.ManualScroll
            && ScrollCaptureEngineV2.FindScrollShift(frame, lastAccepted, 0).Score > shift.Score)
            shift.Delta = 0;
        ReplaceBitmap(ref lastObserved, CloneArgb32(frame));

        if (shift.Delta <= 0)
        {
            if (mode == ScrollCaptureMode.AutoScroll && ++consecutiveStaticAutoSteps >= 3)
            {
                mode = ScrollCaptureMode.ManualScroll;
                phase = ScrollCapturePhase.WaitingForManualScroll;
                consecutiveStaticAutoSteps = 0;
            }
            return false;
        }

        ReplaceBitmap(ref stitched, ScrollCaptureEngineV2.StitchVertical(stitched, frame, shift, maxHeight));
        ReplaceBitmap(ref lastAccepted, CloneArgb32(frame));
        frameCount++;
        consecutiveStaticAutoSteps = 0;
        lastOverlapPx = frame.Height - shift.Delta;
        lastDeltaPx = shift.Delta;
        largestDeltaPx = Math.Max(largestDeltaPx, shift.Delta);
        contentHeight = frame.Height - shift.Header - shift.Footer;

        if (frameCount >= maxFrames || stitched.Height >= maxHeight)
            hitBottomOrLimit = true;

        return true;
    }

    // Creates a lightweight scaled snapshot anchored at the bottom (or offset from bottom) for the live UI preview.
    public Bitmap CreatePreviewSnapshot(int targetWidth, int viewportHeight, float scrollFromBottomRatio)
    {
        if (disposed || stitched == null || targetWidth < 16 || viewportHeight < 16) return null;
        int sw = stitched.Width;
        int sh = stitched.Height;
        if (sw <= 0 || sh <= 0) return null;

        float scale = (float)targetWidth / (float)sw;
        float scaledTotalH = sh * scale;

        if (scaledTotalH <= viewportHeight)
        {
            int dstH = Math.Max(1, (int)Math.Round(scaledTotalH));
            var snap = new Bitmap(targetWidth, dstH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(snap))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(stitched, new Rectangle(0, 0, targetWidth, dstH), new Rectangle(0, 0, sw, sh), GraphicsUnit.Pixel);
            }
            return snap;
        }

        int srcSliceH = Math.Min(sh, Math.Max(1, (int)Math.Ceiling(viewportHeight / scale)));
        int maxSrcY = Math.Max(0, sh - srcSliceH);
        float clampedRatio = Math.Max(0f, Math.Min(1f, scrollFromBottomRatio));
        int srcY = Math.Max(0, Math.Min(maxSrcY, (int)Math.Round(maxSrcY * (1f - clampedRatio))));

        var slice = new Bitmap(targetWidth, viewportHeight, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(slice))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(
                stitched,
                new Rectangle(0, 0, targetWidth, viewportHeight),
                new Rectangle(0, srcY, sw, srcSliceH),
                GraphicsUnit.Pixel);
        }
        return slice;
    }

    public ScrollCaptureStatus BuildStatus(int langId, bool paused)
    {
        SnipUiStrings ui = SnipUiStrings.ForLang(langId);
        string msg;
        if (phase == ScrollCapturePhase.Error)
            msg = string.IsNullOrEmpty(errorMessage) ? ui.ScrollErrorMsg : errorMessage;
        else if (hitBottomOrLimit)
            msg = ui.ScrollLimitReached;
        else if (paused)
            msg = ScrollCaptureLocale.PausedHint(langId);
        else if (mode == ScrollCaptureMode.ManualScroll)
            msg = ui.ScrollManualHint;
        else
            msg = ui.ScrollAutoHint;

        return new ScrollCaptureStatus
        {
            Phase = phase,
            Mode = mode,
            FrameCount = frameCount,
            StitchedWidth = StitchedWidth,
            StitchedHeight = StitchedHeight,
            MaxHeightLimit = maxHeight,
            MaxFrameLimit = maxFrames,
            LastOverlapPx = lastOverlapPx,
            HitBottomOrLimit = hitBottomOrLimit,
            StatusMessage = msg,
            ErrorMessage = errorMessage
        };
    }

    // Transfers ownership of the stitched bitmap to caller so Dispose() will not release it.
    public Bitmap DetachFinalBitmap()
    {
        Bitmap result = stitched;
        stitched = null;
        return result;
    }

    static Bitmap CloneArgb32(Bitmap src)
    {
        var copy = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(copy))
            g.DrawImageUnscaled(src, 0, 0);
        return copy;
    }

    static void ReplaceBitmap(ref Bitmap field, Bitmap next)
    {
        Bitmap old = field;
        field = next;
        if (old != null) old.Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (stitched != null) { stitched.Dispose(); stitched = null; }
        if (lastObserved != null) { lastObserved.Dispose(); lastObserved = null; }
        if (lastAccepted != null) { lastAccepted.Dispose(); lastAccepted = null; }
    }
}

static class ScrollCaptureLocale
{
    static readonly string[] AutoBadgeTable =
    {
        "Tự động", "Auto", "自动", "自動", "自動", "자동",
        "Auto", "Auto", "Auto", "Auto", "Авто", "Otomatis",
        "อัตโนมัติ", "Auto", "Otomatik", "Auto", "Auto", "Авто",
        "Auto", "स्वतः"
    };
    static readonly string[] ManualBadgeTable =
    {
        "Thủ công", "Manual", "手动", "手動", "手動", "수동",
        "Manual", "Manuel", "Manuell", "Manual", "Вручную", "Manual",
        "ด้วยตนเอง", "Manuale", "Manuel", "Ręczny", "Handmatig", "Вручну",
        "Manual", "मैनुअल"
    };
    static readonly string[] PauseBtnTable =
    {
        "Tạm dừng", "Pause", "暂停", "暫停", "一時停止", "일시정지",
        "Pausar", "Pause", "Pause", "Pausar", "Пауза", "Jeda",
        "พัก", "Pausa", "Duraklat", "Pauza", "Pauze", "Пауза",
        "Jeda", "रोकें"
    };
    static readonly string[] ResumeBtnTable =
    {
        "Tiếp tục", "Resume", "继续", "繼續", "再開", "계속",
        "Reanudar", "Reprendre", "Fortsetzen", "Retomar", "Продолжить", "Lanjutkan",
        "ทำต่อ", "Riprendi", "Sürdür", "Wznów", "Hervatten", "Продовжити",
        "Teruskan", "जारी रखें"
    };
    static readonly string[] PausedBadgeTable =
    {
        "Tạm dừng", "Paused", "已暂停", "已暫停", "停止中", "일시정지",
        "En pausa", "En pause", "Pausiert", "Pausado", "На паузе", "Dijeda",
        "พักอยู่", "In pausa", "Duraklatıldı", "Wstrzymano", "Gepauzeerd", "На паузі",
        "Dijeda", "रुका हुआ"
    };
    static readonly string[] PausedHintTable =
    {
        "Đã tạm dừng. Chọn Tiếp tục hoặc Hoàn tất.",
        "Capture paused. Choose Resume or Finish.",
        "已暂停拼接。选择继续或完成。",
        "已暫停拼接。選擇繼續或完成。",
        "一時停止中です。再開または完了を選択します。",
        "캡처가 일시 정지되었습니다. 계속 또는 완료를 선택하세요.",
        "Captura en pausa. Elige Reanudar o Finalizar.",
        "Capture en pause. Choisissez Reprendre ou Terminer.",
        "Aufnahme pausiert. Fortsetzen oder Fertig wählen.",
        "Captura pausada. Escolha Retomar ou Concluir.",
        "Захват на паузе. Нажмите Продолжить или Готово.",
        "Tangkapan dijeda. Pilih Lanjutkan atau Selesai.",
        "หยุดชั่วคราว เลือก ทำต่อ หรือ เสร็จสิ้น",
        "Cattura in pausa. Scegli Riprendi o Fine.",
        "Yakalama duraklatıldı. Sürdür veya Bitir seçin.",
        "Zrzut wstrzymany. Wybierz Wznów lub Zakończ.",
        "Opname gepauzeerd. Kies Hervatten of Gereed.",
        "Захоплення на паузі. Оберіть Продовжити або Готово.",
        "Tangkapan dijeda. Pilih Teruskan atau Selesai.",
        "कैप्चर रुका हुआ है। जारी रखें या पूर्ण चुनें।"
    };

    static int Clamp(int langId) { return (langId >= 0 && langId < AutoBadgeTable.Length) ? langId : 0; }
    public static string AutoBadge(int langId) { return AutoBadgeTable[Clamp(langId)]; }
    public static string ManualBadge(int langId) { return ManualBadgeTable[Clamp(langId)]; }
    public static string PauseBtn(int langId) { return PauseBtnTable[Clamp(langId)]; }
    public static string ResumeBtn(int langId) { return ResumeBtnTable[Clamp(langId)]; }
    public static string PausedBadge(int langId) { return PausedBadgeTable[Clamp(langId)]; }
    public static string PausedHint(int langId) { return PausedHintTable[Clamp(langId)]; }

    public static void VerifyAll()
    {
        string[][] allTables = { AutoBadgeTable, ManualBadgeTable, PauseBtnTable, ResumeBtnTable, PausedBadgeTable, PausedHintTable };
        for (int t = 0; t < allTables.Length; t++)
        {
            if (allTables[t].Length != Locale.Count)
                throw new InvalidOperationException("ScrollCaptureLocale table #" + t + " length mismatch: " + allTables[t].Length + " != " + Locale.Count);
            for (int i = 0; i < allTables[t].Length; i++)
                if (string.IsNullOrEmpty(allTables[t][i]))
                    throw new InvalidOperationException("ScrollCaptureLocale table #" + t + " empty at lang " + i);
        }
        string simplifiedForbidden = "红猫盘壳银绒动边细线无还触发开关击滚轮摇键转飞与闲启环让处标记样冲汇浆笋贝鹅呜嘤请组鱼风阳狮辉樱剑圣麦棱镜哗绽啸节"
            + "复图头笔荧马赛涂销认贴宠简语离设闭错将仅帧编辑签块宽圆骤检扫损径压权暂继选";
        string[] twStrings = { AutoBadgeTable[3], ManualBadgeTable[3], PauseBtnTable[3], ResumeBtnTable[3], PausedBadgeTable[3], PausedHintTable[3] };
        for (int i = 0; i < twStrings.Length; i++)
        {
            string val = twStrings[i];
            for (int c = 0; c < val.Length; c++)
            {
                if (simplifiedForbidden.IndexOf(val[c]) >= 0)
                    throw new InvalidOperationException("Simplified char '" + val[c] + "' in zh-TW ScrollCaptureLocale: " + val);
            }
        }
    }
}

public static class ScrollCaptureEngineV2
{
    public const int MaxFrames = 80;
    public const int MaxStitchedHeight = 24000;
    public const double TopStickyIgnoreRatio = 0.22;
    public const double BottomStickyIgnoreRatio = 0.12;

    const uint MOUSEEVENTF_WHEEL = 0x0800;

    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);

    public static Bitmap GrabRegion(Rectangle region)
    {
        int w = Math.Max(1, region.Width);
        int h = Math.Max(1, region.Height);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
            g.CopyFromScreen(region.Location, Point.Empty, new Size(w, h), CopyPixelOperation.SourceCopy);
        return bmp;
    }

    public static void EmitWheelDown(int wheelDelta)
    {
        int delta = wheelDelta > 0 ? -wheelDelta : wheelDelta;
        if (delta == 0) delta = -360;
        mouse_event(MOUSEEVENTF_WHEEL, 0, 0, delta, UIntPtr.Zero);
    }

    // Waits until smooth-scroll animation settles so browsers/Electron apps do not blur mid-scroll.
    public static Bitmap CaptureSettledFrame(Rectangle region, Func<int, bool> waitSliceCancelable, int initialDelayMs, int settleStepMs, int maxSettleChecks)
    {
        return CaptureSettledFrame(delegate { return GrabRegion(region); }, waitSliceCancelable, initialDelayMs, settleStepMs, maxSettleChecks);
    }

    public static Bitmap CaptureSettledFrame(Func<Bitmap> grabFrame, Func<int, bool> waitSliceCancelable, int initialDelayMs, int settleStepMs, int maxSettleChecks)
    {
        if (grabFrame == null) return null;
        if (initialDelayMs > 0 && waitSliceCancelable != null && waitSliceCancelable(initialDelayMs))
            return null;

        Bitmap prev = grabFrame();
        if (prev == null) return null;
        try
        {
            for (int check = 0; check < maxSettleChecks; check++)
            {
                if (waitSliceCancelable != null && waitSliceCancelable(settleStepMs))
                {
                    prev.Dispose();
                    prev = null;
                    return null;
                }
                Bitmap cur = grabFrame();
                if (cur == null) continue;
                if (FramesIdenticalInContentBand(prev, cur))
                {
                    prev.Dispose();
                    prev = null;
                    return cur;
                }
                prev.Dispose();
                prev = cur;
            }
            Bitmap result = prev;
            prev = null;
            return result;
        }
        finally
        {
            if (prev != null) prev.Dispose();
        }
    }

    // Headless convenience capture (auto-scroll up to 80 steps / 24,000px, smooth-scroll settling, restores cursor in finally).
    public static Bitmap CaptureScrollingRegion(Rectangle region)
    {
        if (region.Width < 40 || region.Height < 40) return null;
        Point originalCursor = Cursor.Position;
        using (var pipeline = new ScrollCapturePipeline(MaxFrames, MaxStitchedHeight))
        {
            try
            {
                Cursor.Position = new Point(region.Left + region.Width / 2, region.Top + region.Height / 2);
                Thread.Sleep(110);

                using (Bitmap first = GrabRegion(region))
                    pipeline.FeedInitialFrame(first);

                Func<int, bool> waitCancel = delegate(int ms)
                {
                    int elapsed = 0;
                    while (elapsed < ms)
                    {
                        if ((GetAsyncKeyState((int)Keys.Escape) & 0x8000) != 0) return true;
                        int slice = Math.Min(25, ms - elapsed);
                        Thread.Sleep(slice);
                        elapsed += slice;
                    }
                    return (GetAsyncKeyState((int)Keys.Escape) & 0x8000) != 0;
                };

                while (pipeline.FrameCount < MaxFrames && pipeline.StitchedHeight < MaxStitchedHeight)
                {
                    if ((GetAsyncKeyState((int)Keys.Escape) & 0x8000) != 0) break;
                    EmitWheelDown(pipeline.NextWheelDelta());
                    using (Bitmap settled = CaptureSettledFrame(region, waitCancel, 140, 80, 4))
                    {
                        if (settled == null) break;
                        pipeline.FeedFrame(settled);
                        if (pipeline.Mode == ScrollCaptureMode.ManualScroll || pipeline.HitBottomOrLimit)
                            break;
                    }
                }
                return pipeline.DetachFinalBitmap();
            }
            finally
            {
                try { Cursor.Position = originalCursor; } catch (Exception) { }
            }
        }
    }

    // Compares the active scrolling content band [22%, 88%) while ignoring sticky headers, sticky footers, and scrollbars.
    public static unsafe bool FramesIdenticalInContentBand(Bitmap top, Bitmap next)
    {
        if (top == null || next == null) return false;
        int w = Math.Min(top.Width, next.Width);
        int h2 = next.Height;
        if (w < 8 || h2 < 8 || top.Height < 8) return false;

        int bh1 = Math.Min(top.Height, h2);
        int yStart1 = top.Height - bh1;
        int yOffset2 = h2 - bh1;

        int bandTop = (int)(h2 * TopStickyIgnoreRatio);
        int bandBot = h2 - (int)(h2 * BottomStickyIgnoreRatio);
        if (bandBot <= bandTop + 4) { bandTop = 0; bandBot = h2; }

        int marginL = w > 80 ? Math.Min(w / 10, 24) : Math.Max(0, w / 12);
        int marginR = w > 80 ? Math.Min(w / 8, 28) : Math.Max(0, w / 10);
        int x0 = marginL;
        int x1 = Math.Max(x0 + 4, w - marginR);

        BitmapData bd1 = top.LockBits(new Rectangle(0, yStart1, w, bh1), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData bd2 = next.LockBits(new Rectangle(0, yOffset2, w, bh1), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte* p1 = (byte*)bd1.Scan0;
            byte* p2 = (byte*)bd2.Scan0;
            int s1 = bd1.Stride;
            int s2 = bd2.Stride;

            int yLo = Math.Max(0, bandTop - yOffset2);
            int yHi = Math.Min(bh1, bandBot - yOffset2);
            if (yHi <= yLo) { yLo = 0; yHi = bh1; }

            int stepX = Math.Max(1, (x1 - x0) / 400);
            int stepY = Math.Max(1, (yHi - yLo) / 300);
            long diffSum = 0;
            int changedPts = 0;
            int samples = 0;

            for (int y = yLo; y < yHi; y += stepY)
            {
                byte* r1 = p1 + y * s1;
                byte* r2 = p2 + y * s2;
                for (int x = x0; x < x1; x += stepX)
                {
                    int off = x * 4;
                    int d = Math.Abs(r1[off] - r2[off])
                          + Math.Abs(r1[off + 1] - r2[off + 1])
                          + Math.Abs(r1[off + 2] - r2[off + 2]);
                    diffSum += d;
                    if (d > 15) changedPts++;
                    samples++;
                }
            }
            if (samples == 0) return true;
            double meanDiff = (double)diffSum / samples;
            double changedRatio = (double)changedPts / samples;
            // A page with a few short lines changes very few pixels when it scrolls.
            return meanDiff < 2.2 && changedRatio < 0.001;
        }
        finally
        {
            top.UnlockBits(bd1);
            next.UnlockBits(bd2);
        }
    }

    // How far the content moved up between two frames of the same region.
    public struct ScrollShift
    {
        public int Delta;   // 0 when no trustworthy position exists
        public int Header;  // rows at the top that did not move
        public int Footer;  // rows at the bottom that did not move
        public double Score;
    }

    const int InkContrast = 20;
    const int PixelTolerance = 28;
    const int MinInkRows = 10;

    // A row counts as evidence only when it holds ink; blank rows line up at any offset.
    // The position must agree on nearly every inked row, or clearly beat every other position
    // (a hovered row or a moving picture spoils some rows). Repeating rows that differ only in a
    // few digits fail both tests when the real position is out of reach, so they are refused, not guessed.
    public static unsafe ScrollShift FindScrollShift(Bitmap prev, Bitmap next, int expectedDelta)
    {
        var result = new ScrollShift();
        if (prev == null || next == null || prev.Width != next.Width || prev.Height != next.Height) return result;
        int w = prev.Width, h = prev.Height;
        if (w < 16 || h < 16) return result;

        int marginL = w > 80 ? Math.Min(w / 10, 24) : w / 12;
        int marginR = w > 80 ? Math.Min(w / 8, 28) : w / 10;
        int cols = w - marginL - marginR;
        byte[] a = ReadLuma(prev, marginL, cols);
        byte[] b = ReadLuma(next, marginL, cols);

        // Columns that stayed put (a side menu) say nothing about the scroll.
        const int Block = 16;
        int blocks = (cols + Block - 1) / Block;
        var moving = new bool[blocks];
        bool anyMoving = false;
        for (int c = 0; c < blocks; c++)
        {
            int from = c * Block, to = Math.Min(cols, from + Block);
            int changed = 0;
            for (int y = 0; y < h && changed < 3; y++)
                for (int x = from; x < to; x++)
                    if (Math.Abs(a[y * cols + x] - b[y * cols + x]) > PixelTolerance) { changed++; break; }
            moving[c] = changed >= 3;
            anyMoving |= moving[c];
        }
        if (!anyMoving) return result;
        int kept = 0;
        for (int x = 0; x < cols; x++) if (moving[x / Block]) kept++;
        a = KeepColumns(a, cols, h, moving, Block, kept);
        b = KeepColumns(b, cols, h, moving, Block, kept);
        cols = kept;

        bool[] inkA = FindInkRows(a, cols, h);
        bool[] inkB = FindInkRows(b, cols, h);
        int tolerated = Math.Max(1, cols / 600);

        int header = 0;
        for (int y = 0; y < h && RowsMatch(a, y, b, y, cols, tolerated); y++) if (inkB[y]) header = y + 1;
        int footer = 0;
        for (int y = h - 1; y > header && RowsMatch(a, y, b, y, cols, tolerated); y--) if (inkB[y]) footer = h - y;
        result.Header = header;
        result.Footer = footer;

        const int Buckets = 48;
        byte[] sa = RowSignatures(a, cols, h, Buckets);
        byte[] sb = RowSignatures(b, cols, h, Buckets);

        int maxDelta = h - header - footer - MinInkRows;
        if (maxDelta < 1) return result;
        var rough = new double[maxDelta + 1];
        int rowStep = h > 900 ? 2 : 1;
        fixed (byte* pa = sa, pb = sb)
        {
            for (int d = 1; d <= maxDelta; d++)
            {
                int ink = 0, same = 0;
                for (int y = header; y < h - footer - d; y += rowStep)
                {
                    if (!inkB[y] && !inkA[y + d]) continue;
                    ink++;
                    byte* ra = pa + (y + d) * Buckets;
                    byte* rb = pb + y * Buckets;
                    int c = 0;
                    while (c < Buckets && ra[c] - rb[c] <= 4 && rb[c] - ra[c] <= 4) c++;
                    if (c == Buckets) same++;
                }
                rough[d] = ink * rowStep >= MinInkRows ? (double)same / ink : 0.0;
            }
        }

        // Exact check of the most promising positions, against every pixel.
        const int Candidates = 24;
        var tried = new int[Candidates];
        var scores = new double[Candidates];
        int count = 0;
        for (; count < Candidates; count++)
        {
            int pick = 0;
            for (int d = 1; d <= maxDelta; d++) if (rough[d] > rough[pick]) pick = d;
            if (rough[pick] <= 0.0) break;
            rough[pick] = 0.0;
            int ink = 0, same = 0;
            for (int y = header; y < h - footer - pick; y++)
            {
                if (!inkB[y] && !inkA[y + pick]) continue;
                ink++;
                if (RowsMatch(a, y + pick, b, y, cols, tolerated)) same++;
            }
            tried[count] = pick;
            scores[count] = ink >= MinInkRows ? (double)same / ink : 0.0;
        }

        int best = -1;
        for (int i = 0; i < count; i++)
        {
            if (best < 0 || scores[i] > scores[best] + 0.01) { best = i; continue; }
            if (scores[i] < scores[best] - 0.01) continue;
            // Identical content repeats: keep the position nearest to the previous step.
            if (Math.Abs(tried[i] - expectedDelta) < Math.Abs(tried[best] - expectedDelta)) best = i;
        }
        if (best < 0) return result;

        double runnerUp = 0.0;
        for (int i = 0; i < count; i++)
            if (Math.Abs(tried[i] - tried[best]) > 3) runnerUp = Math.Max(runnerUp, scores[i]);
        result.Score = scores[best];
        if (scores[best] >= 0.9 || (scores[best] >= 0.5 && scores[best] - runnerUp >= 0.25))
            result.Delta = tried[best];
        else
            result.Delta = FindShiftAroundMovingPicture(a, b, cols, h, header, footer, tried, count, Block);
        return result;
    }

    // An advert or a video keeps changing in place and spoils every row it covers. Leave out the half of the
    // columns that disagrees most; only a position that then stands alone is believed.
    static int FindShiftAroundMovingPicture(byte[] a, byte[] b, int cols, int h, int header, int footer,
        int[] tried, int count, int block)
    {
        const int MinRows = 60;
        int blocks = (cols + block - 1) / block;
        int best = -1;
        var scores = new double[count];
        for (int i = 0; i < count; i++)
        {
            int d = tried[i], rows = h - footer - d - header;
            if (rows < MinRows) continue;
            var off = new bool[rows * blocks];
            var inked = new bool[rows * blocks];
            var offByBlock = new int[blocks];
            for (int r = 0; r < rows; r++)
            {
                int ra = (header + r + d) * cols, rb = (header + r) * cols;
                for (int c = 0; c < blocks; c++)
                {
                    int to = Math.Min(cols, (c + 1) * block);
                    for (int x = c * block + 1; x < to && !inked[r * blocks + c]; x++)
                        inked[r * blocks + c] = Math.Abs(a[ra + x] - a[ra + x - 1]) > InkContrast || Math.Abs(b[rb + x] - b[rb + x - 1]) > InkContrast;
                    for (int x = c * block; x < to; x++)
                        if (Math.Abs(a[ra + x] - b[rb + x]) > PixelTolerance) { off[r * blocks + c] = true; offByBlock[c]++; break; }
                }
            }
            var order = new int[blocks];
            for (int c = 0; c < blocks; c++) order[c] = c;
            Array.Sort((int[])offByBlock.Clone(), order);
            int trusted = blocks - blocks / 2;
            int ink = 0, same = 0;
            for (int r = 0; r < rows; r++)
            {
                bool hasInk = false, agrees = true;
                for (int k = 0; k < trusted; k++)
                {
                    hasInk |= inked[r * blocks + order[k]];
                    agrees &= !off[r * blocks + order[k]];
                }
                if (!hasInk && agrees) continue;
                ink++;
                if (agrees) same++;
            }
            if (ink < MinRows) continue;
            scores[i] = (double)same / ink;
            if (best < 0 || scores[i] > scores[best]) best = i;
        }
        if (best < 0 || scores[best] < 0.9) return 0;
        for (int i = 0; i < count; i++)
            if (Math.Abs(tried[i] - tried[best]) > 3 && scores[best] - scores[i] < 0.25) return 0;
        return tried[best];
    }

    static unsafe byte[] ReadLuma(Bitmap bmp, int left, int cols)
    {
        int h = bmp.Height;
        var luma = new byte[cols * h];
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            fixed (byte* dst = luma)
            {
                byte* q = dst;
                for (int y = 0; y < h; y++)
                {
                    byte* p = (byte*)bd.Scan0 + y * bd.Stride + left * 4;
                    for (int x = 0; x < cols; x++, p += 4)
                        *q++ = (byte)((29 * p[0] + 150 * p[1] + 77 * p[2]) >> 8);
                }
            }
        }
        finally { bmp.UnlockBits(bd); }
        return luma;
    }

    static byte[] KeepColumns(byte[] luma, int cols, int h, bool[] moving, int block, int kept)
    {
        if (kept == cols) return luma;
        var packed = new byte[kept * h];
        int q = 0;
        for (int y = 0; y < h; y++)
            for (int c = 0; c < moving.Length; c++)
            {
                if (!moving[c]) continue;
                int from = c * block, n = Math.Min(block, cols - from);
                Buffer.BlockCopy(luma, y * cols + from, packed, q, n);
                q += n;
            }
        return packed;
    }

    static bool[] FindInkRows(byte[] luma, int cols, int h)
    {
        var ink = new bool[h];
        for (int y = 0; y < h; y++)
        {
            int row = y * cols;
            for (int x = 1; x < cols; x++)
                if (Math.Abs(luma[row + x] - luma[row + x - 1]) > InkContrast) { ink[y] = true; break; }
            if (ink[y] || y == 0) continue;
            // The edge of a full-width band has no contrast along the row, only against the row above.
            int changed = 0;
            for (int x = 0; x < cols; x += 4)
                if (Math.Abs(luma[row + x] - luma[row + x - cols]) > InkContrast) changed++;
            ink[y] = changed * 8 > cols / 4;
        }
        return ink;
    }

    static byte[] RowSignatures(byte[] luma, int cols, int h, int buckets)
    {
        var sig = new byte[h * buckets];
        for (int y = 0; y < h; y++)
            for (int c = 0; c < buckets; c++)
            {
                int from = c * cols / buckets, to = Math.Max(from + 1, (c + 1) * cols / buckets);
                int sum = 0;
                for (int x = from; x < to; x++) sum += luma[y * cols + x];
                sig[y * buckets + c] = (byte)(sum / (to - from));
            }
        return sig;
    }

    static unsafe bool RowsMatch(byte[] a, int ya, byte[] b, int yb, int cols, int tolerated)
    {
        int off = 0;
        fixed (byte* pa = a, pb = b)
        {
            byte* ra = pa + ya * cols;
            byte* rb = pb + yb * cols;
            for (int x = 0; x < cols; x++)
            {
                int d = ra[x] - rb[x];
                if ((d > PixelTolerance || d < -PixelTolerance) && ++off > tolerated) return false;
            }
        }
        return true;
    }

    // Places the new rows under the old ones. The join sits above anything pinned to the bottom of the
    // region, so a sticky footer appears once, at the end. Rows past maxHeight are dropped from the end.
    public static Bitmap StitchVertical(Bitmap top, Bitmap next, ScrollShift shift, int maxHeight)
    {
        int overlap = next.Height - shift.Delta;
        int guard = Math.Max(shift.Footer + 12, (int)(next.Height * BottomStickyIgnoreRatio));
        int footKeep = Math.Max(shift.Footer, Math.Min(guard, overlap - shift.Header - 12));

        int keepTopH = top.Height - footKeep;
        int nextSrcY = overlap - footKeep;
        int nextCopyH = next.Height - nextSrcY;

        var outBmp = new Bitmap(top.Width, Math.Min(maxHeight, top.Height + shift.Delta), PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(outBmp))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            var kept = new Rectangle(0, 0, top.Width, keepTopH);
            g.DrawImage(top, kept, kept, GraphicsUnit.Pixel);
            g.DrawImage(
                next,
                new Rectangle(0, keepTopH, next.Width, nextCopyH),
                new Rectangle(0, nextSrcY, next.Width, nextCopyH),
                GraphicsUnit.Pixel);
        }
        return outBmp;
    }

    public static void RunSelfTest()
    {
        ScrollCaptureLocale.VerifyAll();
        TestStickyHeaderAndFooter8FrameStitch();
        TestFlatContentRejectionAndLimits();
        TestManualScrollStateMachine();
        ScrollCaptureSessionForm.RunSelfTest();
        TestZeroLeakSanity();
    }

    static void TestFlatContentRejectionAndLimits()
    {
        // Pure flat frames with zero horizontal luma contrast must not hallucinate a fake overlap.
        using (var flatA = new Bitmap(200, 200, PixelFormat.Format32bppArgb))
        using (var flatB = new Bitmap(200, 200, PixelFormat.Format32bppArgb))
        {
            using (var ga = Graphics.FromImage(flatA)) ga.Clear(Color.White);
            using (var gb = Graphics.FromImage(flatB)) gb.Clear(Color.White);
            int delta = FindScrollShift(flatA, flatB, 0).Delta;
            if (delta != 0)
                throw new InvalidDataException("Flat blank images should not match, got " + delta);
        }

        // Verify pipeline enforces configured max height and max frame caps cleanly.
        using (Bitmap doc = CreateSyntheticDocument(220, 900))
        using (var capped = new ScrollCapturePipeline(3, 300))
        {
            using (Bitmap f0 = RenderSyntheticViewport(doc, 0, 220, 40, 22))
                capped.FeedInitialFrame(f0);
            using (Bitmap f1 = RenderSyntheticViewport(doc, 60, 220, 40, 22))
                capped.FeedFrame(f1);
            using (Bitmap f2 = RenderSyntheticViewport(doc, 120, 220, 40, 22))
                capped.FeedFrame(f2);
            if (!capped.HitBottomOrLimit || capped.StitchedHeight > 300)
                throw new InvalidDataException("Pipeline did not enforce MaxHeightLimit=300: h=" + capped.StitchedHeight);
        }
    }

    static Bitmap CreateSyntheticDocument(int width, int totalHeight)
    {
        var doc = new Bitmap(width, totalHeight, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(doc))
        {
            g.Clear(Color.FromArgb(250, 248, 245));
            for (int y = 0; y < totalHeight; y++)
            {
                int band = y / 18;
                int localY = y % 18;
                int rBase = 236 - ((band * 13) % 45);
                int gBase = 232 - ((band * 23) % 40);
                int bBase = 228 - ((band * 31) % 38);
                if (localY == 0) { rBase = 190; gBase = 185; bBase = 178; }
                using (var bg = new Pen(Color.FromArgb(rBase, gBase, bBase)))
                    g.DrawLine(bg, 0, y, width - 1, y);

                // Deterministic high-contrast horizontal features unique to each row y.
                int hash = (y * 1103515245 + 12345) & 0x7FFFFFFF;
                for (int blk = 0; blk < 5; blk++)
                {
                    int bx = 14 + ((hash >> (blk * 4)) & 31) * 7 + blk * 36;
                    bx = bx % Math.Max(20, width - 48);
                    int bw = 12 + ((y * (blk + 3) + blk * 17) % 26);
                    Color ink = Color.FromArgb(
                        38 + ((y * 7 + blk * 43) % 140),
                        42 + ((y * 11 + blk * 29) % 130),
                        52 + ((y * 5 + blk * 59) % 150));
                    using (var pen = new Pen(ink))
                        g.DrawLine(pen, bx, y, Math.Min(width - 14, bx + bw), y);
                }
            }
        }
        return doc;
    }

    static Bitmap RenderSyntheticViewport(Bitmap virtualDoc, int scrollY, int viewHeight, int stickyHeaderH, int stickyFooterH)
    {
        int w = virtualDoc.Width;
        var frame = new Bitmap(w, viewHeight, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(frame))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            int bodyH = viewHeight - stickyHeaderH - stickyFooterH;
            g.DrawImage(
                virtualDoc,
                new Rectangle(0, stickyHeaderH, w, bodyH),
                new Rectangle(0, scrollY + stickyHeaderH, w, bodyH),
                GraphicsUnit.Pixel);

            // Identical 44px sticky top navbar on every frame.
            using (var hdrBg = new SolidBrush(Color.FromArgb(26, 30, 42)))
                g.FillRectangle(hdrBg, 0, 0, w, stickyHeaderH);
            using (var accent = new SolidBrush(Color.FromArgb(234, 126, 54)))
                g.FillRectangle(accent, 14, 12, 74, 18);
            using (var pill = new SolidBrush(Color.FromArgb(230, 232, 240)))
                g.FillRectangle(pill, 104, 15, 92, 12);
            using (var div = new SolidBrush(Color.FromArgb(62, 68, 86)))
                g.FillRectangle(div, 0, stickyHeaderH - 2, w, 2);

            // Identical 28px sticky bottom status bar on every frame.
            int fy = viewHeight - stickyFooterH;
            using (var ftrBg = new SolidBrush(Color.FromArgb(32, 36, 48)))
                g.FillRectangle(ftrBg, 0, fy, w, stickyFooterH);
            using (var ftrDiv = new SolidBrush(Color.FromArgb(72, 78, 96)))
                g.FillRectangle(ftrDiv, 0, fy, w, 2);
            using (var ftrPill = new SolidBrush(Color.FromArgb(46, 178, 108)))
                g.FillRectangle(ftrPill, w - 82, fy + 7, 64, 14);
        }
        return frame;
    }

    static void TestStickyHeaderAndFooter8FrameStitch()
    {
        const int width = 320;
        const int viewH = 260;
        const int headerH = 44;
        const int footerH = 28;
        int[] deltas = { 63, 71, 58, 77, 65, 69, 54 };
        int totalScroll = 0;
        for (int i = 0; i < deltas.Length; i++) totalScroll += deltas[i];
        int expectedHeight = viewH + totalScroll;

        using (Bitmap doc = CreateSyntheticDocument(width, expectedHeight + 120))
        using (var pipeline = new ScrollCapturePipeline(MaxFrames, MaxStitchedHeight))
        {
            int scrollY = 0;
            using (Bitmap f0 = RenderSyntheticViewport(doc, scrollY, viewH, headerH, footerH))
            {
                if (!pipeline.FeedInitialFrame(f0))
                    throw new InvalidDataException("FeedInitialFrame failed");
            }

            for (int step = 0; step < deltas.Length; step++)
            {
                scrollY += deltas[step];
                int expectedOverlap = viewH - deltas[step];
                using (Bitmap fk = RenderSyntheticViewport(doc, scrollY, viewH, headerH, footerH))
                {
                    if (!pipeline.FeedFrame(fk))
                        throw new InvalidDataException("Frame " + (step + 1) + " failed to stitch");
                    int err = Math.Abs(pipeline.LastOverlapPx - expectedOverlap);
                    if (err > 1)
                        throw new InvalidDataException(string.Format(
                            CultureInfo.InvariantCulture,
                            "Overlap error at join {0}: expected {1}, got {2}",
                            step + 1, expectedOverlap, pipeline.LastOverlapPx));
                }
            }

            if (pipeline.FrameCount != 8)
                throw new InvalidDataException("Expected 8 frames, got " + pipeline.FrameCount);

            using (Bitmap stitched = pipeline.DetachFinalBitmap())
            {
                if (stitched == null)
                    throw new InvalidDataException("Stitched bitmap was null");
                int totalErr = Math.Abs(stitched.Height - expectedHeight);
                if (totalErr > 2)
                    throw new InvalidDataException(string.Format(
                        CultureInfo.InvariantCulture,
                        "8-frame stitched height off: expected {0}, got {1}",
                        expectedHeight, stitched.Height));

                // Verify sticky header stays at top, sticky footer stays ONLY at bottom, and interior never contains sticky footer bars.
                Color topHdr = stitched.GetPixel(20, 18);
                if (topHdr.R < 200 || topHdr.G < 100 || topHdr.B > 90)
                    throw new InvalidDataException("Top sticky header accent missing");

                Color botFtr = stitched.GetPixel(width - 50, stitched.Height - 14);
                if (botFtr.G < 150 || botFtr.R > 80)
                    throw new InvalidDataException("Bottom sticky footer pill missing");

                // Check around the first interior join zone (where naive stitcher would have baked frame 0's sticky footer).
                int checkY = viewH - footerH + 10;
                Color interiorPx = stitched.GetPixel(width - 50, checkY);
                Color docPx = doc.GetPixel(width - 50, checkY);
                int cdiff = Math.Abs(interiorPx.R - docPx.R) + Math.Abs(interiorPx.G - docPx.G) + Math.Abs(interiorPx.B - docPx.B);
                if (cdiff > 6)
                    throw new InvalidDataException("Sticky footer leaked into stitched interior at y=" + checkY);
            }
        }
    }

    static void TestManualScrollStateMachine()
    {
        const int width = 280;
        const int viewH = 240;
        const int headerH = 44;
        const int footerH = 28;

        using (Bitmap doc = CreateSyntheticDocument(width, 900))
        using (var pipeline = new ScrollCapturePipeline(MaxFrames, MaxStitchedHeight))
        {
            using (Bitmap f0 = RenderSyntheticViewport(doc, 0, viewH, headerH, footerH))
            {
                pipeline.FeedInitialFrame(f0);
                if (pipeline.Mode != ScrollCaptureMode.AutoScroll || pipeline.Phase != ScrollCapturePhase.Running)
                    throw new InvalidDataException("Initial state must be AutoScroll/Running");

                // Static frame #1 -> stays AutoScroll (1 of 2 consecutive static impulses)
                if (pipeline.FeedFrame(f0))
                    throw new InvalidDataException("Static frame #1 must not stitch");
                if (pipeline.Mode != ScrollCaptureMode.AutoScroll)
                    throw new InvalidDataException("Should wait for 2 consecutive static frames before switching to Manual");

                // Static frame #2 -> automatically falls back to ManualScroll!
                if (pipeline.FeedFrame(f0))
                    throw new InvalidDataException("Static frame #2 must not stitch");
                if (pipeline.Mode != ScrollCaptureMode.ManualScroll || pipeline.Phase != ScrollCapturePhase.WaitingForManualScroll)
                    throw new InvalidDataException("Did not fall back to ManualScroll after 2 static impulses");

                // Static frame #3 (in ManualScroll) -> remains clean and idle at 1 frame
                if (pipeline.FeedFrame(f0))
                    throw new InvalidDataException("Static frame #3 in Manual mode must not stitch");
                if (pipeline.FrameCount != 1 || pipeline.Mode != ScrollCaptureMode.ManualScroll)
                    throw new InvalidDataException("Static frame #3 corrupted manual state");
            }

            // Now user manually scrolls twice: +64px, then +58px -> both must stitch live!
            using (Bitmap fm1 = RenderSyntheticViewport(doc, 64, viewH, headerH, footerH))
            {
                if (!pipeline.FeedFrame(fm1))
                    throw new InvalidDataException("Manual scrolled frame #1 failed to stitch");
            }
            using (Bitmap fm2 = RenderSyntheticViewport(doc, 122, viewH, headerH, footerH))
            {
                if (!pipeline.FeedFrame(fm2))
                    throw new InvalidDataException("Manual scrolled frame #2 failed to stitch");
            }

            if (pipeline.FrameCount != 3 || pipeline.Mode != ScrollCaptureMode.ManualScroll)
                throw new InvalidDataException("Manual scroll expected 3 frames in ManualScroll mode, got " + pipeline.FrameCount);
            if (Math.Abs(pipeline.StitchedHeight - (viewH + 122)) > 2)
                throw new InvalidDataException("Manual scroll stitched height off: expected " + (viewH + 122) + ", got " + pipeline.StitchedHeight);
        }
    }

    static void TestZeroLeakSanity()
    {
        IntPtr proc = Process.GetCurrentProcess().Handle;
        // Warm up GDI+ once before measuring baseline.
        using (Bitmap warm = ScrollCaptureSessionForm.RenderPreviewDemo(false, 1.0f))
        {
            if (warm == null || warm.Width < 100) throw new InvalidDataException("Warm demo failed");
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        uint gdiBefore = GetGuiResources(proc, 0);

        for (int i = 0; i < 6; i++)
        {
            using (Bitmap doc = CreateSyntheticDocument(220, 600))
            using (var pipe = new ScrollCapturePipeline(MaxFrames, MaxStitchedHeight))
            {
                using (Bitmap a = RenderSyntheticViewport(doc, 0, 220, 40, 24))
                using (Bitmap b = RenderSyntheticViewport(doc, 55, 220, 40, 24))
                {
                    pipe.FeedInitialFrame(a);
                    pipe.FeedFrame(b);
                    using (Bitmap prev = pipe.CreatePreviewSnapshot(180, 140, 0f))
                    {
                        if (prev == null) throw new InvalidDataException("Preview snapshot returned null");
                    }
                }
            }
            using (Bitmap demo = ScrollCaptureSessionForm.RenderPreviewDemo((i & 1) == 1, 1.25f))
            {
                if (demo == null) throw new InvalidDataException("RenderPreviewDemo returned null");
            }
            var form = new ScrollCaptureSessionForm(new Rectangle(100, 100, 400, 300), null, i % 6, (i & 1) == 1, i % 3, 1.25f);
            form.Dispose();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        uint gdiAfter = GetGuiResources(proc, 0);
        if (gdiAfter > gdiBefore + 12)
            throw new InvalidDataException(string.Format(
                CultureInfo.InvariantCulture,
                "Potential GDI handle leak detected: before={0}, after={1}",
                gdiBefore, gdiAfter));
    }
}

// Click-through hollow border strictly outside captureRect so interior pixels remain 100% untouched.
sealed class ScrollRegionBorderForm : Form
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

    readonly Rectangle captureRect;
    readonly int borderThickness;
    Color borderColor;
    Color outerHaloColor;

    public ScrollRegionBorderForm(Rectangle region, float dpi, SnipThemePalette palette)
    {
        captureRect = region;
        borderThickness = Math.Max(3, (int)Math.Round(3f * Math.Max(1f, dpi)));
        borderColor = palette.SelectionBorder;
        outerHaloColor = palette.IsDark ? Color.FromArgb(20, 22, 30) : Color.FromArgb(255, 255, 255);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = borderColor;
        Text = "MyCursorPet Scroll Region Frame";

        Rectangle outer = Rectangle.Inflate(captureRect, borderThickness, borderThickness);
        outer.Intersect(SystemInformation.VirtualScreen);
        if (outer.Width < 4) outer.Width = 4;
        if (outer.Height < 4) outer.Height = 4;
        Bounds = outer;

        ApplyHollowRegion(outer);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            // WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE
            cp.ExStyle |= 0x00000020 | 0x00000080 | 0x00000008 | 0x08000000;
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try { SetWindowDisplayAffinity(Handle, 0x11u); } catch (Exception) { }
    }

    public void UpdateAccent(SnipThemePalette palette, ScrollCaptureMode mode, bool paused)
    {
        if (IsDisposed) return;
        borderColor = paused
            ? palette.TextMuted
            : (mode == ScrollCaptureMode.ManualScroll ? palette.WarningText : palette.SelectionBorder);
        outerHaloColor = palette.IsDark ? Color.FromArgb(20, 22, 30) : Color.FromArgb(255, 255, 255);
        Invalidate();
    }

    void ApplyHollowRegion(Rectangle outerScreen)
    {
        var rgn = new Region(new Rectangle(0, 0, outerScreen.Width, outerScreen.Height));
        Rectangle innerLocal = new Rectangle(
            captureRect.X - outerScreen.X,
            captureRect.Y - outerScreen.Y,
            captureRect.Width,
            captureRect.Height);
        rgn.Exclude(innerLocal);
        Region prev = Region;
        Region = rgn;
        if (prev != null) prev.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        using (var bg = new SolidBrush(borderColor))
            g.FillRectangle(bg, 0, 0, Width, Height);
        using (var halo = new Pen(outerHaloColor, 1f))
            g.DrawRectangle(halo, 0, 0, Width - 1, Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Region prev = Region;
            Region = null;
            if (prev != null) prev.Dispose();
        }
        base.Dispose(disposing);
    }
}

public sealed class ScrollCaptureSessionForm : Form
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    const float LogicalPanelWidth = 288f;
    const float LogicalPanelHeight = 444f;

    enum ButtonId
    {
        None = 0,
        ModeAuto = 1,
        ModeManual = 2,
        TogglePause = 3,
        Cancel = 4,
        Done = 5
    }

    struct PanelLayout
    {
        public RectangleF CardRect;
        public RectangleF HeaderRect;
        public RectangleF HeaderIconRect;
        public RectangleF TitleRect;
        public RectangleF StatusPillRect;
        public float HeaderDividerY;

        public RectangleF PreviewOuterRect;
        public RectangleF PreviewInnerRect;
        public RectangleF MetricsTextRect;
        public RectangleF ProgressBarRect;
        public RectangleF HintBoxRect;

        public RectangleF ModeGroupRect;
        public RectangleF AutoSegRect;
        public RectangleF ManualSegRect;
        public RectangleF PauseBtnRect;

        public RectangleF CancelBtnRect;
        public RectangleF DoneBtnRect;
    }

    readonly Rectangle captureRegion;
    readonly ScrollCaptureCallbacks callbacks;
    readonly int langId;
    readonly float dpi;
    readonly object workerSync = new object();

    SnipThemePalette palette;
    int studioTheme;
    bool isDarkTheme;

    ScrollRegionBorderForm borderForm;
    System.Windows.Forms.Timer keyPollTimer;
    Bitmap previewBitmap;
    ScrollCaptureStatus currentStatus;
    PanelLayout layout;

    ButtonId hoverButton = ButtonId.None;
    ButtonId pressedButton = ButtonId.None;
    bool draggingHeader;
    Point dragStartScreen;
    Point dragStartFormLoc;
    float previewScrollRatio = 0f; // 0 = anchored to live bottom edge, 1 = scrolled to top

    // Shared worker coordination flags guarded by workerSync
    bool workerStarted;
    bool workerPaused;
    bool finishRequested;
    bool cancelRequested;
    bool modeChangePending;
    ScrollCaptureMode pendingMode;
    bool sessionEnded;
    bool visibilityHidden;
    bool enterReleasedOnce;
    bool escReleasedOnce;
    bool excludedFromCapture;
    Rectangle cachedPanelBounds;

    public ScrollCaptureSessionForm(
        Rectangle captureRegion,
        ScrollCaptureCallbacks callbacks,
        int langId)
        : this(
            captureRegion,
            callbacks,
            langId,
            SnipThemePalette.DetectSystemDarkTheme(),
            0,
            DetectMonitorDpi(captureRegion))
    {
    }

    public ScrollCaptureSessionForm(
        Rectangle captureRegion,
        ScrollCaptureCallbacks callbacks,
        int langId,
        bool isDarkTheme,
        int studioTheme,
        float dpi)
    {
        if (captureRegion.Width < 40) captureRegion.Width = 40;
        if (captureRegion.Height < 40) captureRegion.Height = 40;
        this.captureRegion = captureRegion;
        this.callbacks = callbacks;
        this.langId = (langId >= 0 && langId < SnipUiStrings.Count) ? langId : 0;
        this.isDarkTheme = isDarkTheme;
        this.studioTheme = (studioTheme >= 0 && studioTheme <= 2) ? studioTheme : 0;
        this.dpi = Math.Max(1f, Math.Min(2.5f, dpi));
        this.palette = SnipThemePalette.Create(this.isDarkTheme, this.studioTheme);

        SnipUiStrings ui = SnipUiStrings.ForLang(this.langId);
        currentStatus = new ScrollCaptureStatus
        {
            Phase = ScrollCapturePhase.Running,
            Mode = ScrollCaptureMode.AutoScroll,
            FrameCount = 0,
            StitchedWidth = captureRegion.Width,
            StitchedHeight = captureRegion.Height,
            MaxHeightLimit = ScrollCaptureEngineV2.MaxStitchedHeight,
            MaxFrameLimit = ScrollCaptureEngineV2.MaxFrames,
            StatusMessage = ui.ScrollAutoHint
        };

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        BackColor = palette.PanelBg;
        Text = ui.ScrollTitle;

        Rectangle workArea = Screen.FromPoint(new Point(
            captureRegion.Left + captureRegion.Width / 2,
            captureRegion.Top + captureRegion.Height / 2)).WorkingArea;
        int panelW = (int)Math.Round(LogicalPanelWidth * this.dpi);
        int panelH = (int)Math.Round(LogicalPanelHeight * this.dpi);
        Rectangle panelBounds = ComputePanelBounds(captureRegion, workArea, panelW, panelH, this.dpi);
        Bounds = panelBounds;
        cachedPanelBounds = panelBounds;
        layout = BuildLayout(new RectangleF(0, 0, Width, Height), this.dpi);

        keyPollTimer = new System.Windows.Forms.Timer { Interval = 50 };
        keyPollTimer.Tick += OnKeyPollTick;
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x00000080 | 0x00000008; // WS_EX_TOOLWINDOW | WS_EX_TOPMOST
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    public static Rectangle ComputePanelBounds(
        Rectangle captureRegion,
        Rectangle monitorWorkArea,
        int panelWidth,
        int panelHeight,
        float dpi)
    {
        float s = Math.Max(1f, Math.Min(2.5f, dpi));
        int pad = Math.Max(8, (int)Math.Round(10f * s));
        int gap = Math.Max(10, (int)Math.Round(14f * s));
        int w = Math.Min(panelWidth, Math.Max(180, monitorWorkArea.Width - pad * 2));
        int h = Math.Min(panelHeight, Math.Max(260, monitorWorkArea.Height - pad * 2));

        int clampedTop = Math.Max(monitorWorkArea.Top + pad,
            Math.Min(monitorWorkArea.Bottom - h - pad, captureRegion.Top));

        // 1. Right side (preferred)
        int rightX = captureRegion.Right + gap;
        if (rightX + w <= monitorWorkArea.Right - pad)
            return new Rectangle(rightX, clampedTop, w, h);

        // 2. Left side (flip if near right edge)
        int leftX = captureRegion.Left - gap - w;
        if (leftX >= monitorWorkArea.Left + pad)
            return new Rectangle(leftX, clampedTop, w, h);

        int clampedCenterX = Math.Max(monitorWorkArea.Left + pad,
            Math.Min(monitorWorkArea.Right - w - pad, captureRegion.Left + (captureRegion.Width - w) / 2));

        // 3. Below capture region
        int belowY = captureRegion.Bottom + gap;
        if (belowY + h <= monitorWorkArea.Bottom - pad)
            return new Rectangle(clampedCenterX, belowY, w, h);

        // 4. Above capture region
        int aboveY = captureRegion.Top - gap - h;
        if (aboveY >= monitorWorkArea.Top + pad)
            return new Rectangle(clampedCenterX, aboveY, w, h);

        // 5. Fallback strictly inside monitor WorkingArea (bottom-right)
        int fallbackX = Math.Max(monitorWorkArea.Left + pad, monitorWorkArea.Right - w - pad);
        int fallbackY = Math.Max(monitorWorkArea.Top + pad, monitorWorkArea.Bottom - h - pad);
        return new Rectangle(fallbackX, fallbackY, w, h);
    }

    public void ApplyTheme(bool darkMode, int themeIndex)
    {
        isDarkTheme = darkMode;
        studioTheme = (themeIndex >= 0 && themeIndex <= 2) ? themeIndex : 0;
        palette = SnipThemePalette.Create(isDarkTheme, studioTheme);
        BackColor = palette.PanelBg;
        if (borderForm != null && !borderForm.IsDisposed)
            borderForm.UpdateAccent(palette, currentStatus.Mode, workerPaused);
        Invalidate();
    }

    public void RequestFinish()
    {
        lock (workerSync)
        {
            if (finishRequested || cancelRequested || sessionEnded) return;
            finishRequested = true;
            Monitor.PulseAll(workerSync);
        }
    }

    public void RequestCancel()
    {
        lock (workerSync)
        {
            if (finishRequested || cancelRequested || sessionEnded) return;
            cancelRequested = true;
            Monitor.PulseAll(workerSync);
        }
    }

    void RequestModeSwitch(ScrollCaptureMode targetMode)
    {
        lock (workerSync)
        {
            if (sessionEnded) return;
            pendingMode = targetMode;
            modeChangePending = true;
            workerPaused = false;
            Monitor.PulseAll(workerSync);
        }
    }

    void TogglePause()
    {
        bool nowPaused;
        lock (workerSync)
        {
            if (sessionEnded) return;
            workerPaused = !workerPaused;
            nowPaused = workerPaused;
            Monitor.PulseAll(workerSync);
        }
        currentStatus.StatusMessage = nowPaused
            ? ScrollCaptureLocale.PausedHint(langId)
            : (currentStatus.Mode == ScrollCaptureMode.ManualScroll
                ? SnipUiStrings.ForLang(langId).ScrollManualHint
                : SnipUiStrings.ForLang(langId).ScrollAutoHint);
        if (borderForm != null && !borderForm.IsDisposed)
            borderForm.UpdateAccent(palette, currentStatus.Mode, nowPaused);
        Invalidate();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            int pref = 2; // DWMWCP_ROUND on Windows 11
            DwmSetWindowAttribute(Handle, 33, ref pref, 4);
        }
        catch (Exception) { }
        try
        {
            excludedFromCapture = SetWindowDisplayAffinity(Handle, 0x11u);
        }
        catch (Exception) { excludedFromCapture = false; }

        if (borderForm == null || borderForm.IsDisposed)
        {
            borderForm = new ScrollRegionBorderForm(captureRegion, dpi, palette);
            borderForm.Show();
        }

        enterReleasedOnce = (GetAsyncKeyState((int)Keys.Return) & 0x8000) == 0;
        escReleasedOnce = (GetAsyncKeyState((int)Keys.Escape) & 0x8000) == 0;
        keyPollTimer.Start();
        StartCaptureWorker();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        keyPollTimer.Stop();
        lock (workerSync)
        {
            if (!finishRequested && !cancelRequested && !sessionEnded)
            {
                cancelRequested = true;
                Monitor.PulseAll(workerSync);
            }
        }
        if (borderForm != null && !borderForm.IsDisposed)
        {
            borderForm.Close();
            borderForm.Dispose();
            borderForm = null;
        }
        base.OnFormClosing(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        lock (workerSync) cachedPanelBounds = Bounds;
        layout = BuildLayout(new RectangleF(0, 0, Width, Height), dpi);
        Invalidate();
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        lock (workerSync) cachedPanelBounds = Bounds;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            RequestFinish();
        }
        else if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            RequestCancel();
        }
        else if (e.KeyCode == Keys.Space)
        {
            e.Handled = true;
            TogglePause();
        }
    }

    void OnKeyPollTick(object sender, EventArgs e)
    {
        if (IsDisposed || sessionEnded) return;
        bool escDown = (GetAsyncKeyState((int)Keys.Escape) & 0x8000) != 0;
        bool entDown = (GetAsyncKeyState((int)Keys.Return) & 0x8000) != 0;
        if (!escDown) escReleasedOnce = true;
        else if (escReleasedOnce) { escReleasedOnce = false; RequestCancel(); return; }

        if (!entDown) enterReleasedOnce = true;
        else if (enterReleasedOnce) { enterReleasedOnce = false; RequestFinish(); }
    }

    void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(new Action(delegate
            {
                if (IsDisposed) return;
                bool sysDark = SnipThemePalette.DetectSystemDarkTheme();
                if (sysDark != isDarkTheme) ApplyTheme(sysDark, studioTheme);
            }));
        }
        catch (Exception) { }
    }

    void StartCaptureWorker()
    {
        lock (workerSync)
        {
            if (workerStarted) return;
            workerStarted = true;
        }
        NotifyPetVisibility(true);

        ThreadPool.QueueUserWorkItem(delegate { RunCaptureLoop(); });
    }

    void NotifyPetVisibility(bool hide)
    {
        if (callbacks == null || callbacks.OnCaptureVisibilityRequested == null) return;
        lock (workerSync)
        {
            if (hide == visibilityHidden) return;
            visibilityHidden = hide;
        }
        try { callbacks.OnCaptureVisibilityRequested(hide); } catch (Exception) { }
    }

    bool WaitCancelableOrModeChange(int ms)
    {
        if (ms <= 0) return IsStopRequested();
        long endTick = Stopwatch.GetTimestamp() + (long)(ms * (Stopwatch.Frequency / 1000.0));
        lock (workerSync)
        {
            while (!finishRequested && !cancelRequested && !modeChangePending)
            {
                long remTicks = endTick - Stopwatch.GetTimestamp();
                if (remTicks <= 0) return false;
                int remMs = Math.Max(1, (int)(remTicks * 1000L / Stopwatch.Frequency));
                Monitor.Wait(workerSync, remMs);
            }
            return finishRequested || cancelRequested;
        }
    }

    bool IsStopRequested()
    {
        lock (workerSync) return finishRequested || cancelRequested;
    }

    bool IsCursorOverPanel()
    {
        try
        {
            Rectangle pb;
            lock (workerSync) pb = cachedPanelBounds;
            return pb.Contains(Cursor.Position);
        }
        catch (Exception) { return false; }
    }

    void RunCaptureLoop()
    {
        Point originalCursor = Cursor.Position;
        Bitmap finalResult = null;
        bool wasCancelled = false;
        string errorText = null;
        int previewW = Math.Max(80, (int)Math.Round(layout.PreviewInnerRect.Width));
        int previewH = Math.Max(80, (int)Math.Round(layout.PreviewInnerRect.Height));

        using (var pipeline = new ScrollCapturePipeline(ScrollCaptureEngineV2.MaxFrames, ScrollCaptureEngineV2.MaxStitchedHeight))
        {
            try
            {
                bool abortedEarly = false;

                // Brief settle so pet overlay hide and border window render complete before Frame 0.
                if (WaitCancelableOrModeChange(60))
                {
                    lock (workerSync) wasCancelled = cancelRequested || !finishRequested;
                    abortedEarly = true;
                }

                // Position cursor inside capture region once when starting AutoScroll.
                Point targetCenter = new Point(
                    captureRegion.Left + captureRegion.Width / 2,
                    captureRegion.Top + captureRegion.Height / 2);
                if (!abortedEarly)
                {
                    try { Cursor.Position = targetCenter; } catch (Exception) { }
                    if (WaitCancelableOrModeChange(75))
                    {
                        lock (workerSync) wasCancelled = cancelRequested || !finishRequested;
                        abortedEarly = true;
                    }
                }

                if (!abortedEarly)
                {
                    using (Bitmap first = GrabRegionSafely())
                    {
                        if (first == null)
                        {
                            errorText = SnipUiStrings.ForLang(langId).ScrollErrorMsg;
                            pipeline.SetError(errorText);
                            DispatchStatusUpdate(pipeline, previewW, previewH, false);
                            abortedEarly = true;
                        }
                        else
                        {
                            pipeline.FeedInitialFrame(first);
                            DispatchStatusUpdate(pipeline, previewW, previewH, true);
                        }
                    }
                }

                bool cursorMovedForAuto = true;

                while (!abortedEarly)
                {
                    bool pausedNow;
                    bool stopNow;
                    ScrollCaptureMode switchedMode = pipeline.Mode;
                    bool applyModeSwitch = false;

                    lock (workerSync)
                    {
                        stopNow = finishRequested || cancelRequested;
                        wasCancelled = cancelRequested;
                        pausedNow = workerPaused;
                        if (modeChangePending)
                        {
                            switchedMode = pendingMode;
                            applyModeSwitch = true;
                            modeChangePending = false;
                        }
                    }

                    if (stopNow) break;

                    if (applyModeSwitch)
                    {
                        pipeline.SetMode(switchedMode);
                        cursorMovedForAuto = (switchedMode != ScrollCaptureMode.AutoScroll);
                        DispatchStatusUpdate(pipeline, previewW, previewH, false);
                    }

                    if (pausedNow || pipeline.HitBottomOrLimit)
                    {
                        WaitCancelableOrModeChange(70);
                        continue;
                    }

                    if (pipeline.Mode == ScrollCaptureMode.AutoScroll)
                    {
                        // The wheel goes to whatever is under the pointer: wait while it is over the panel or another window.
                        if (cursorMovedForAuto && !captureRegion.Contains(Cursor.Position) || IsCursorOverPanel())
                        {
                            WaitCancelableOrModeChange(80);
                            continue;
                        }
                        if (!cursorMovedForAuto)
                        {
                            try { Cursor.Position = targetCenter; } catch (Exception) { }
                            cursorMovedForAuto = true;
                            if (WaitCancelableOrModeChange(60)) continue;
                        }

                        ScrollCaptureEngineV2.EmitWheelDown(pipeline.NextWheelDelta());
                        ScrollCaptureMode prevMode = pipeline.Mode;
                        using (Bitmap settled = ScrollCaptureEngineV2.CaptureSettledFrame(
                            GrabRegionSafely,
                            WaitCancelableOrModeChange,
                            135,
                            80,
                            4))
                        {
                            if (settled == null) continue;
                            bool stitchedNew = pipeline.FeedFrame(settled);
                            if (stitchedNew || pipeline.Mode != prevMode || pipeline.HitBottomOrLimit)
                                DispatchStatusUpdate(pipeline, previewW, previewH, stitchedNew);
                        }
                    }
                    else
                    {
                        // ManualScroll: poll lightweight until motion is detected, then settle before stitching live.
                        if (WaitCancelableOrModeChange(105)) continue;
                        bool detectedChange;
                        using (Bitmap probe = GrabRegionSafely())
                        {
                            if (probe == null) continue;
                            detectedChange = pipeline.HasChangedFromLastObserved(probe);
                        }
                        if (!detectedChange) continue;

                        using (Bitmap settled = ScrollCaptureEngineV2.CaptureSettledFrame(
                            GrabRegionSafely,
                            WaitCancelableOrModeChange,
                            60,
                            75,
                            4))
                        {
                            if (settled == null) continue;
                            if (pipeline.FeedFrame(settled))
                                DispatchStatusUpdate(pipeline, previewW, previewH, true);
                        }
                    }
                }

                lock (workerSync)
                {
                    wasCancelled = (cancelRequested && !finishRequested) || (abortedEarly && string.IsNullOrEmpty(errorText));
                    sessionEnded = true;
                }

                if (!abortedEarly && !wasCancelled && pipeline.HasImage)
                {
                    pipeline.MarkCompleted();
                    finalResult = pipeline.DetachFinalBitmap();
                }
                else if (string.IsNullOrEmpty(errorText))
                {
                    pipeline.MarkCancelled();
                }
            }
            catch (Exception ex)
            {
                errorText = string.IsNullOrEmpty(ex.Message)
                    ? SnipUiStrings.ForLang(langId).ScrollErrorMsg
                    : ex.Message;
            }
            finally
            {
                lock (workerSync) sessionEnded = true;
                NotifyPetVisibility(false);
                try { Cursor.Position = originalCursor; } catch (Exception) { }
            }
        }

        DeliverSessionOutcome(finalResult, wasCancelled, errorText);
    }

    Bitmap GrabRegionSafely()
    {
        try
        {
            // Defensive check when WDA_EXCLUDEFROMCAPTURE is unavailable on legacy Win10 builds and panel overlaps region.
            Rectangle pb;
            lock (workerSync) pb = cachedPanelBounds;
            bool needHide = !excludedFromCapture && !IsDisposed && IsHandleCreated && pb.IntersectsWith(captureRegion);
            if (needHide)
            {
                try { Invoke(new Action(delegate { if (!IsDisposed) Opacity = 0.0; })); } catch (Exception) { }
                Thread.Sleep(15);
            }
            try
            {
                return ScrollCaptureEngineV2.GrabRegion(captureRegion);
            }
            finally
            {
                if (needHide)
                {
                    try { Invoke(new Action(delegate { if (!IsDisposed) Opacity = 1.0; })); } catch (Exception) { }
                }
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    void DispatchStatusUpdate(ScrollCapturePipeline pipeline, int previewW, int previewH, bool includePreview)
    {
        bool pausedNow;
        lock (workerSync) pausedNow = workerPaused;
        ScrollCaptureStatus st = pipeline.BuildStatus(langId, pausedNow);
        Bitmap snap = includePreview ? pipeline.CreatePreviewSnapshot(previewW, previewH, 0f) : null;

        bool queued = false;
        try
        {
            if (!IsDisposed && IsHandleCreated)
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed)
                    {
                        if (snap != null) snap.Dispose();
                        return;
                    }
                    currentStatus = st;
                    if (snap != null)
                    {
                        Bitmap old = previewBitmap;
                        previewBitmap = snap;
                        previewScrollRatio = 0f; // Auto-scroll to bottom edge on new stitch
                        if (old != null) old.Dispose();
                    }
                    if (borderForm != null && !borderForm.IsDisposed)
                        borderForm.UpdateAccent(palette, st.Mode, pausedNow);
                    Invalidate();

                    if (callbacks != null)
                    {
                        if (snap != null && callbacks.OnPreviewUpdated != null)
                            callbacks.OnPreviewUpdated(previewBitmap, st);
                        if (callbacks.OnStatusChanged != null)
                            callbacks.OnStatusChanged(st);
                    }
                }));
                queued = true;
            }
        }
        catch (Exception) { queued = false; }

        if (!queued && snap != null)
            snap.Dispose();
    }

    void DeliverSessionOutcome(Bitmap finalBitmap, bool wasCancelled, string errorText)
    {
        bool queued = false;
        try
        {
            if (!IsDisposed && IsHandleCreated)
            {
                BeginInvoke(new Action(delegate
                {
                    bool delivered = false;
                    try
                    {
                        if (!string.IsNullOrEmpty(errorText))
                        {
                            if (callbacks != null && callbacks.OnError != null)
                                callbacks.OnError(errorText);
                        }
                        else if (!wasCancelled && finalBitmap != null)
                        {
                            if (callbacks != null && callbacks.OnCompleted != null)
                            {
                                callbacks.OnCompleted(finalBitmap);
                                delivered = true;
                            }
                        }
                        else
                        {
                            if (callbacks != null && callbacks.OnCancelled != null)
                                callbacks.OnCancelled();
                        }
                    }
                    finally
                    {
                        if (!delivered && finalBitmap != null)
                            finalBitmap.Dispose();
                        if (!IsDisposed) Close();
                    }
                }));
                queued = true;
            }
        }
        catch (Exception) { queued = false; }

        if (!queued && finalBitmap != null)
            finalBitmap.Dispose();
    }

    ButtonId HitTestButton(Point pt)
    {
        if (layout.DoneBtnRect.Contains(pt)) return ButtonId.Done;
        if (layout.CancelBtnRect.Contains(pt)) return ButtonId.Cancel;
        if (layout.AutoSegRect.Contains(pt)) return ButtonId.ModeAuto;
        if (layout.ManualSegRect.Contains(pt)) return ButtonId.ModeManual;
        if (layout.PauseBtnRect.Contains(pt)) return ButtonId.TogglePause;
        return ButtonId.None;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (draggingHeader)
        {
            Point cur = Cursor.Position;
            int nx = dragStartFormLoc.X + (cur.X - dragStartScreen.X);
            int ny = dragStartFormLoc.Y + (cur.Y - dragStartScreen.Y);
            Rectangle work = Screen.FromPoint(cur).WorkingArea;
            nx = Math.Max(work.Left, Math.Min(work.Right - Width, nx));
            ny = Math.Max(work.Top, Math.Min(work.Bottom - Height, ny));
            Location = new Point(nx, ny);
            return;
        }
        ButtonId hit = HitTestButton(e.Location);
        if (hit != hoverButton)
        {
            hoverButton = hit;
            Cursor = hit != ButtonId.None ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverButton != ButtonId.None)
        {
            hoverButton = ButtonId.None;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        ButtonId hit = HitTestButton(e.Location);
        if (hit != ButtonId.None)
        {
            pressedButton = hit;
            Invalidate();
            return;
        }
        if (layout.HeaderRect.Contains(e.Location))
        {
            draggingHeader = true;
            dragStartScreen = Cursor.Position;
            dragStartFormLoc = Location;
            Capture = true;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (draggingHeader)
        {
            draggingHeader = false;
            Capture = false;
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        ButtonId clicked = pressedButton;
        pressedButton = ButtonId.None;
        Invalidate();

        if (clicked == ButtonId.None || HitTestButton(e.Location) != clicked) return;
        switch (clicked)
        {
            case ButtonId.Done: RequestFinish(); break;
            case ButtonId.Cancel: RequestCancel(); break;
            case ButtonId.ModeAuto: RequestModeSwitch(ScrollCaptureMode.AutoScroll); break;
            case ButtonId.ModeManual: RequestModeSwitch(ScrollCaptureMode.ManualScroll); break;
            case ButtonId.TogglePause: TogglePause(); break;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        bool pausedNow;
        lock (workerSync) pausedNow = workerPaused;
        PaintPanel(
            e.Graphics,
            layout,
            palette,
            SnipUiStrings.ForLang(langId),
            langId,
            dpi,
            currentStatus,
            previewBitmap,
            previewScrollRatio,
            pausedNow,
            hoverButton,
            pressedButton,
            false);
    }

    static PanelLayout BuildLayout(RectangleF card, float dpi)
    {
        float s = Math.Max(1f, Math.Min(2.5f, dpi));
        float padX = 14f * s;
        float innerX = card.X + padX;
        float innerW = card.Width - padX * 2f;

        var L = new PanelLayout();
        L.CardRect = card;

        float headerH = 42f * s;
        L.HeaderRect = new RectangleF(card.X, card.Y, card.Width, headerH);
        float iconSz = 18f * s;
        L.HeaderIconRect = new RectangleF(innerX, card.Y + (headerH - iconSz) * 0.5f, iconSz, iconSz);

        float pillW = 78f * s;
        float pillH = 22f * s;
        L.StatusPillRect = new RectangleF(card.Right - padX - pillW, card.Y + (headerH - pillH) * 0.5f, pillW, pillH);
        L.TitleRect = new RectangleF(
            L.HeaderIconRect.Right + 8f * s,
            card.Y,
            Math.Max(40f, L.StatusPillRect.Left - L.HeaderIconRect.Right - 14f * s),
            headerH);
        L.HeaderDividerY = card.Y + headerH;

        float bottomPad = 14f * s;
        float actionH = 36f * s;
        float actionY = card.Bottom - bottomPad - actionH;
        float btnGap = 8f * s;
        float cancelW = (float)Math.Round(innerW * 0.41f);
        float doneW = innerW - cancelW - btnGap;
        L.CancelBtnRect = new RectangleF(innerX, actionY, cancelW, actionH);
        L.DoneBtnRect = new RectangleF(L.CancelBtnRect.Right + btnGap, actionY, doneW, actionH);

        float modeRowH = 28f * s;
        float modeRowY = actionY - 10f * s - modeRowH;
        float pauseW = 98f * s;
        float modeGroupW = Math.Max(90f * s, innerW - pauseW - btnGap);
        L.ModeGroupRect = new RectangleF(innerX, modeRowY, modeGroupW, modeRowH);
        float segPad = 2f * s;
        float segW = (modeGroupW - segPad * 2f) * 0.5f;
        float segH = modeRowH - segPad * 2f;
        L.AutoSegRect = new RectangleF(L.ModeGroupRect.X + segPad, L.ModeGroupRect.Y + segPad, segW, segH);
        L.ManualSegRect = new RectangleF(L.AutoSegRect.Right, L.ModeGroupRect.Y + segPad, segW, segH);
        L.PauseBtnRect = new RectangleF(L.ModeGroupRect.Right + btnGap, modeRowY, pauseW, modeRowH);

        float hintH = 38f * s;
        float hintY = modeRowY - 8f * s - hintH;
        L.HintBoxRect = new RectangleF(innerX, hintY, innerW, hintH);

        float metricsH = 20f * s;
        float metricsY = hintY - 8f * s - metricsH;
        float progW = 46f * s;
        float progH = 5f * s;
        L.MetricsTextRect = new RectangleF(innerX, metricsY, Math.Max(60f, innerW - progW - 10f * s), metricsH);
        L.ProgressBarRect = new RectangleF(innerX + innerW - progW, metricsY + (metricsH - progH) * 0.5f, progW, progH);

        float previewTop = L.HeaderDividerY + 10f * s;
        float previewBottom = metricsY - 10f * s;
        float previewH = Math.Max(72f * s, previewBottom - previewTop);
        L.PreviewOuterRect = new RectangleF(innerX, previewTop, innerW, previewH);
        float inset = Math.Max(1f, 1.5f * s);
        L.PreviewInnerRect = new RectangleF(
            L.PreviewOuterRect.X + inset,
            L.PreviewOuterRect.Y + inset,
            Math.Max(16f, L.PreviewOuterRect.Width - inset * 2f),
            Math.Max(16f, L.PreviewOuterRect.Height - inset * 2f));
        return L;
    }

    static Color ResolvePrimaryButtonFill(SnipThemePalette pal)
    {
        return pal.IsDark ? pal.Accent : pal.ActiveIcon;
    }

    static Color ResolvePrimaryButtonText(SnipThemePalette pal)
    {
        return pal.IsDark ? Color.FromArgb(28, 22, 18) : Color.FromArgb(255, 255, 255);
    }

    static void PaintPanel(
        Graphics g,
        PanelLayout L,
        SnipThemePalette pal,
        SnipUiStrings ui,
        int langId,
        float dpi,
        ScrollCaptureStatus status,
        Bitmap previewBmp,
        float scrollRatio,
        bool paused,
        ButtonId hoverBtn,
        ButtonId pressedBtn,
        bool drawOuterShadow)
    {
        float s = Math.Max(1f, Math.Min(2.5f, dpi));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        float rOut = 12f * s;
        float rIn = 8f * s;

        if (drawOuterShadow)
        {
            PaintCardShadow(g, L.CardRect, rOut, pal, s);
        }

        // Card surface + 1px border
        RectangleF surfaceRect = drawOuterShadow
            ? L.CardRect
            : new RectangleF(L.CardRect.X, L.CardRect.Y, L.CardRect.Width - 1f, L.CardRect.Height - 1f);
        float surfaceRadius = drawOuterShadow ? rOut : 0f;

        if (surfaceRadius > 1f)
        {
            using (GraphicsPath cardPath = MakeRoundPath(surfaceRect, surfaceRadius))
            using (var bg = new SolidBrush(pal.PanelBg))
            using (var border = new Pen(pal.PanelBorder, Math.Max(1f, 1f * s)))
            {
                g.FillPath(bg, cardPath);
                g.DrawPath(border, cardPath);
            }
        }
        else
        {
            using (var bg = new SolidBrush(pal.PanelBg))
                g.FillRectangle(bg, L.CardRect);
            using (var border = new Pen(pal.PanelBorder, Math.Max(1f, 1f * s)))
                g.DrawRectangle(border, surfaceRect.X, surfaceRect.Y, surfaceRect.Width, surfaceRect.Height);
        }

        // Header divider
        using (var div = new Pen(pal.GroupDivider, Math.Max(1f, 1f * s)))
            g.DrawLine(div, L.CardRect.Left + 1f, L.HeaderDividerY, L.CardRect.Right - 1f, L.HeaderDividerY);

        // Header vector icon + Title + Live status pill
        DrawScrollHeaderIcon(g, L.HeaderIconRect, pal.Accent, 1.7f * s);

        using (var titleFont = new Font(ui.FontFamily, 13f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var badgeFont = new Font(ui.FontFamily, 10.8f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var metricFont = new Font(ui.FontFamily, 11.5f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var hintFont = new Font(ui.FontFamily, 11f * s, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var btnFont = new Font(ui.FontFamily, 11.8f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var segFont = new Font(ui.FontFamily, 11f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fmtLeft = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
        using (var fmtCenter = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
        using (var fmtWrap = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
        {
            // Status pill badge (dynamically sized to text so short labels like Auto / 手動 stay balanced)
            bool isManual = status.Mode == ScrollCaptureMode.ManualScroll;
            Color pillBg = paused ? pal.PanelSubtleBg : (isManual ? pal.WarningBg : pal.SuccessBg);
            Color pillFg = paused ? pal.TextMuted : (isManual ? pal.WarningText : pal.SuccessText);
            string pillText = paused
                ? ScrollCaptureLocale.PausedBadge(langId)
                : (isManual ? ScrollCaptureLocale.ManualBadge(langId) : ScrollCaptureLocale.AutoBadge(langId));

            SizeF pillTxtSz = g.MeasureString(pillText, badgeFont, 160, fmtLeft);
            float dotSz = 6f * s;
            float pillPadX = 9f * s;
            float dotGap = 5f * s;
            float dynPillW = Math.Max(56f * s, Math.Min(96f * s, pillPadX * 2f + dotSz + dotGap + pillTxtSz.Width + 2f * s));
            RectangleF pillRect = new RectangleF(L.StatusPillRect.Right - dynPillW, L.StatusPillRect.Y, dynPillW, L.StatusPillRect.Height);
            RectangleF dynTitleRect = new RectangleF(
                L.TitleRect.X,
                L.TitleRect.Y,
                Math.Max(40f, pillRect.Left - L.TitleRect.X - 8f * s),
                L.TitleRect.Height);

            using (var titleBr = new SolidBrush(pal.TextPrimary))
                g.DrawString(ui.ScrollTitle, titleFont, titleBr, dynTitleRect, fmtLeft);

            using (GraphicsPath pillPath = MakeRoundPath(pillRect, pillRect.Height * 0.5f))
            using (var pBg = new SolidBrush(pillBg))
                g.FillPath(pBg, pillPath);

            float dotX = pillRect.X + pillPadX;
            float dotY = pillRect.Y + (pillRect.Height - dotSz) * 0.5f;
            using (var dotBr = new SolidBrush(pillFg))
                g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);

            RectangleF pillTextRect = new RectangleF(
                dotX + dotSz + dotGap,
                pillRect.Y,
                Math.Max(10f, pillRect.Right - (dotX + dotSz + dotGap + pillPadX * 0.5f)),
                pillRect.Height);
            using (var pFg = new SolidBrush(pillFg))
                g.DrawString(pillText, badgeFont, pFg, pillTextRect, fmtLeft);

            // Live Stitch Preview Viewport
            PaintPreviewViewport(g, L, pal, status, previewBmp, scrollRatio, paused, rIn, s);

            // Status readout: "N frames · W × H px" + subtle height-limit progress bar
            string metrics = string.Format(
                CultureInfo.InvariantCulture,
                ui.ScrollProgressFormat,
                status.FrameCount,
                status.StitchedWidth,
                status.StitchedHeight);
            using (var metBr = new SolidBrush(pal.TextPrimary))
                g.DrawString(metrics, metricFont, metBr, L.MetricsTextRect, fmtLeft);

            float heightFrac = status.MaxHeightLimit > 0
                ? Math.Max(0.05f, Math.Min(1f, (float)status.StitchedHeight / (float)status.MaxHeightLimit))
                : 0.05f;
            using (GraphicsPath trackPath = MakeRoundPath(L.ProgressBarRect, L.ProgressBarRect.Height * 0.5f))
            using (var trackBr = new SolidBrush(pal.PanelSubtleBg))
                g.FillPath(trackBr, trackPath);
            RectangleF fillRect = new RectangleF(
                L.ProgressBarRect.X,
                L.ProgressBarRect.Y,
                Math.Max(L.ProgressBarRect.Height, L.ProgressBarRect.Width * heightFrac),
                L.ProgressBarRect.Height);
            Color barCol = (heightFrac >= 0.85f || status.HitBottomOrLimit) ? pal.WarningText : pal.Accent;
            using (GraphicsPath fillPath = MakeRoundPath(fillRect, fillRect.Height * 0.5f))
            using (var fillBr = new SolidBrush(barCol))
                g.FillPath(fillBr, fillPath);

            // Contextual Instruction Strip
            bool isErr = status.Phase == ScrollCapturePhase.Error;
            bool emphasizeHint = isManual || status.HitBottomOrLimit;
            Color hintBg = isErr ? pal.CancelHoverBg : (emphasizeHint ? pal.WarningBg : pal.PanelSubtleBg);
            Color hintBorder = isErr ? pal.CancelIcon : (emphasizeHint ? pal.WarningBorder : pal.PanelBorder);
            Color hintFg = isErr ? pal.DangerText : (emphasizeHint ? pal.WarningText : pal.TextMuted);

            using (GraphicsPath hPath = MakeRoundPath(L.HintBoxRect, rIn))
            using (var hBg = new SolidBrush(hintBg))
            using (var hPen = new Pen(hintBorder, Math.Max(1f, 1f * s)))
            {
                g.FillPath(hBg, hPath);
                g.DrawPath(hPen, hPath);
            }
            RectangleF hintTextRect = new RectangleF(
                L.HintBoxRect.X + 10f * s,
                L.HintBoxRect.Y + 3f * s,
                L.HintBoxRect.Width - 20f * s,
                L.HintBoxRect.Height - 6f * s);
            using (var hFg = new SolidBrush(hintFg))
                g.DrawString(status.StatusMessage ?? "", hintFont, hFg, hintTextRect, fmtWrap);

            // Mode Segmented Control (Auto / Manual) + Pause Toggle Button
            float rSegOuter = 7f * s;
            float rSegInner = 5f * s;
            Color segTrayBg = pal.IsDark ? Color.FromArgb(24, 23, 31) : pal.PanelSubtleBg;
            using (GraphicsPath mgPath = MakeRoundPath(L.ModeGroupRect, rSegOuter))
            using (var mgBg = new SolidBrush(segTrayBg))
            using (var mgPen = new Pen(pal.PanelBorder, Math.Max(1f, 1f * s)))
            {
                g.FillPath(mgBg, mgPath);
                g.DrawPath(mgPen, mgPath);
            }

            PaintSegmentItem(g, L.AutoSegRect, ScrollCaptureLocale.AutoBadge(langId), !isManual,
                hoverBtn == ButtonId.ModeAuto, pressedBtn == ButtonId.ModeAuto, rSegInner, s, pal, segFont, fmtCenter);
            PaintSegmentItem(g, L.ManualSegRect, ScrollCaptureLocale.ManualBadge(langId), isManual,
                hoverBtn == ButtonId.ModeManual, pressedBtn == ButtonId.ModeManual, rSegInner, s, pal, segFont, fmtCenter);

            PaintUtilityPauseButton(g, L.PauseBtnRect, paused, langId,
                hoverBtn == ButtonId.TogglePause, pressedBtn == ButtonId.TogglePause, rSegOuter, s, pal, segFont, fmtCenter);

            // Footer Action Buttons: Secondary [Cancel / Esc] + Primary [Done / Enter]
            PaintSecondaryCancelButton(g, L.CancelBtnRect, ui.ScrollCancelBtn,
                hoverBtn == ButtonId.Cancel, pressedBtn == ButtonId.Cancel, rIn, s, pal, btnFont, fmtCenter);
            PaintPrimaryDoneButton(g, L.DoneBtnRect, ui.ScrollDoneBtn,
                hoverBtn == ButtonId.Done, pressedBtn == ButtonId.Done, rIn, s, pal, btnFont, fmtCenter);
        }
    }

    static void PaintPreviewViewport(
        Graphics g,
        PanelLayout L,
        SnipThemePalette pal,
        ScrollCaptureStatus status,
        Bitmap previewBmp,
        float scrollRatio,
        bool paused,
        float radius,
        float s)
    {
        using (GraphicsPath outerPath = MakeRoundPath(L.PreviewOuterRect, radius))
        using (var wellBg = new SolidBrush(pal.PanelSubtleBg))
        {
            g.FillPath(wellBg, outerPath);
        }

        GraphicsState clipState = g.Save();
        using (GraphicsPath innerPath = MakeRoundPath(L.PreviewInnerRect, Math.Max(2f, radius - 1.5f * s)))
        {
            g.SetClip(innerPath);
            if (previewBmp != null)
            {
                float scale = L.PreviewInnerRect.Width / Math.Max(1f, (float)status.StitchedWidth);
                float fullScaledH = status.StitchedHeight * scale;
                bool tallerThanViewport = fullScaledH > L.PreviewInnerRect.Height + 1f;

                if (tallerThanViewport)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(previewBmp, L.PreviewInnerRect);

                    // Soft top edge fade signals stitched history above the live bottom window.
                    float fadeH = 22f * s;
                    RectangleF fadeRect = new RectangleF(L.PreviewInnerRect.X, L.PreviewInnerRect.Y, L.PreviewInnerRect.Width, fadeH);
                    Color fadeTop = Color.FromArgb(pal.IsDark ? 195 : 175, pal.PanelSubtleBg);
                    Color fadeBot = Color.FromArgb(0, pal.PanelSubtleBg);
                    using (var fadeBr = new LinearGradientBrush(fadeRect, fadeTop, fadeBot, LinearGradientMode.Vertical))
                        g.FillRectangle(fadeBr, fadeRect);

                    // Proportional vertical scrollbar thumb anchored at live bottom edge.
                    float trackPad = 4f * s;
                    float thumbW = 4f * s;
                    float trackH = Math.Max(20f * s, L.PreviewInnerRect.Height - trackPad * 2f);
                    float thumbH = Math.Max(20f * s, Math.Min(trackH, trackH * (L.PreviewInnerRect.Height / fullScaledH)));
                    float thumbY = L.PreviewInnerRect.Y + trackPad + (trackH - thumbH) * (1f - Math.Max(0f, Math.Min(1f, scrollRatio)));
                    RectangleF thumbRect = new RectangleF(L.PreviewInnerRect.Right - thumbW - trackPad, thumbY, thumbW, thumbH);
                    using (GraphicsPath tPath = MakeRoundPath(thumbRect, thumbW * 0.5f))
                    using (var tBr = new SolidBrush(Color.FromArgb(pal.IsDark ? 180 : 140, pal.TextPrimary)))
                        g.FillPath(tBr, tPath);
                }
                else
                {
                    float drawH = Math.Min(L.PreviewInnerRect.Height, Math.Max(1f, previewBmp.Height));
                    RectangleF dst = new RectangleF(L.PreviewInnerRect.X, L.PreviewInnerRect.Y, L.PreviewInnerRect.Width, drawH);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(previewBmp, dst);
                }

                // Active bottom attachment hairline showing where incoming frames stitch.
                if (!paused && !status.HitBottomOrLimit)
                {
                    float edgeY = tallerThanViewport
                        ? L.PreviewInnerRect.Bottom - 1.5f * s
                        : Math.Min(L.PreviewInnerRect.Bottom - 1.5f * s, L.PreviewInnerRect.Y + Math.Max(1f, previewBmp.Height));
                    using (var edgePen = new Pen(pal.Accent, 2f * s))
                        g.DrawLine(edgePen, L.PreviewInnerRect.Left, edgeY, L.PreviewInnerRect.Right, edgeY);
                }
            }
            else
            {
                // Clean skeleton placeholder while Frame 0 grabs (~60ms).
                float cx = L.PreviewInnerRect.X + 18f * s;
                float cy = L.PreviewInnerRect.Y + 24f * s;
                float bw = L.PreviewInnerRect.Width - 36f * s;
                using (var skBr = new SolidBrush(pal.PanelBorder))
                {
                    g.FillRectangle(skBr, cx, cy, bw * 0.65f, 10f * s);
                    g.FillRectangle(skBr, cx, cy + 20f * s, bw, 8f * s);
                    g.FillRectangle(skBr, cx, cy + 36f * s, bw * 0.82f, 8f * s);
                }
            }
        }
        g.Restore(clipState);

        using (GraphicsPath outerPath = MakeRoundPath(L.PreviewOuterRect, radius))
        using (var wellPen = new Pen(pal.PanelBorder, Math.Max(1f, 1f * s)))
            g.DrawPath(wellPen, outerPath);
    }

    static void PaintSegmentItem(
        Graphics g,
        RectangleF rect,
        string text,
        bool selected,
        bool hover,
        bool pressed,
        float radius,
        float s,
        SnipThemePalette pal,
        Font font,
        StringFormat fmt)
    {
        RectangleF r = pressed ? ScaleRectAroundCenter(rect, 0.97f) : rect;
        if (selected)
        {
            // Dark mode elevated controls must be lighter than the recessed tray; light mode uses crisp white.
            Color pillFill = pal.IsDark ? Color.FromArgb(54, 52, 68) : Color.FromArgb(255, 255, 255);
            Color pillBorder = pal.IsDark ? Color.FromArgb(78, 76, 98) : pal.PanelBorder;
            using (GraphicsPath p = MakeRoundPath(r, radius))
            using (var bg = new SolidBrush(pillFill))
            using (var pen = new Pen(pillBorder, Math.Max(1f, 1f * s)))
            {
                g.FillPath(bg, p);
                g.DrawPath(pen, p);
            }
        }
        else if (hover)
        {
            using (GraphicsPath p = MakeRoundPath(r, radius))
            using (var bg = new SolidBrush(pal.BtnHoverBg))
                g.FillPath(bg, p);
        }
        using (var fg = new SolidBrush(selected ? pal.TextPrimary : pal.TextMuted))
            g.DrawString(text, font, fg, r, fmt);
    }

    static void PaintUtilityPauseButton(
        Graphics g,
        RectangleF rect,
        bool paused,
        int langId,
        bool hover,
        bool pressed,
        float radius,
        float s,
        SnipThemePalette pal,
        Font font,
        StringFormat fmt)
    {
        RectangleF r = pressed ? ScaleRectAroundCenter(rect, 0.97f) : rect;
        Color bgCol = pressed ? pal.BtnPressedBg : (hover ? pal.BtnHoverBg : pal.PanelSubtleBg);
        Color fgCol = paused ? pal.ActiveIcon : pal.TextPrimary;
        if (paused && !hover && !pressed) bgCol = pal.ActiveBg;

        using (GraphicsPath p = MakeRoundPath(r, radius))
        using (var bg = new SolidBrush(bgCol))
        using (var pen = new Pen(paused ? pal.ActiveBorder : pal.PanelBorder, Math.Max(1f, 1f * s)))
        {
            g.FillPath(bg, p);
            g.DrawPath(pen, p);
        }

        string label = paused ? ScrollCaptureLocale.ResumeBtn(langId) : ScrollCaptureLocale.PauseBtn(langId);
        SizeF txtSz = g.MeasureString(label, font, 160, fmt);
        float iconSz = 10f * s;
        float gap = 5f * s;
        float totalW = iconSz + gap + Math.Min(txtSz.Width, r.Width - iconSz - 14f * s);
        float iconX = r.X + Math.Max(7f * s, (r.Width - totalW) * 0.5f);
        float iconY = r.Y + (r.Height - iconSz) * 0.5f;
        if (paused)
            DrawPlayIcon(g, new RectangleF(iconX, iconY, iconSz, iconSz), fgCol);
        else
            DrawPauseIcon(g, new RectangleF(iconX, iconY, iconSz, iconSz), fgCol, s);

        RectangleF txtRect = new RectangleF(iconX + iconSz + gap, r.Y, Math.Max(16f, r.Right - (iconX + iconSz + gap + 4f * s)), r.Height);
        using (var fg = new SolidBrush(fgCol))
        using (var fmtNear = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            g.DrawString(label, font, fg, txtRect, fmtNear);
    }

    static void PaintSecondaryCancelButton(
        Graphics g,
        RectangleF rect,
        string label,
        bool hover,
        bool pressed,
        float radius,
        float s,
        SnipThemePalette pal,
        Font font,
        StringFormat fmt)
    {
        RectangleF r = pressed ? ScaleRectAroundCenter(rect, 0.97f) : rect;
        Color bgCol = pressed ? pal.CancelHoverBg : (hover ? pal.CancelHoverBg : pal.PanelSubtleBg);
        Color borderCol = hover ? pal.CancelIcon : pal.PanelBorder;
        Color iconCol = hover ? pal.CancelIcon : pal.TextMuted;
        Color textCol = hover ? pal.CancelIcon : pal.TextPrimary;

        using (GraphicsPath p = MakeRoundPath(r, radius))
        using (var bg = new SolidBrush(bgCol))
        using (var pen = new Pen(borderCol, Math.Max(1f, 1f * s)))
        {
            g.FillPath(bg, p);
            g.DrawPath(pen, p);
        }

        SizeF txtSz = g.MeasureString(label, font, 200, fmt);
        float iconSz = 11f * s;
        float gap = 6f * s;
        float totalW = iconSz + gap + Math.Min(txtSz.Width, r.Width - iconSz - 16f * s);
        float startX = r.X + Math.Max(8f * s, (r.Width - totalW) * 0.5f);

        DrawCrossIcon(g, new RectangleF(startX, r.Y + (r.Height - iconSz) * 0.5f, iconSz, iconSz), iconCol, 1.75f * s);
        RectangleF txtRect = new RectangleF(startX + iconSz + gap, r.Y, Math.Max(16f, r.Right - (startX + iconSz + gap + 4f * s)), r.Height);
        using (var fg = new SolidBrush(textCol))
        using (var fmtNear = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            g.DrawString(label, font, fg, txtRect, fmtNear);
    }

    static void PaintPrimaryDoneButton(
        Graphics g,
        RectangleF rect,
        string label,
        bool hover,
        bool pressed,
        float radius,
        float s,
        SnipThemePalette pal,
        Font font,
        StringFormat fmt)
    {
        RectangleF r = pressed ? ScaleRectAroundCenter(rect, 0.97f) : rect;
        Color fill = ResolvePrimaryButtonFill(pal);
        if (hover) fill = AdjustBrightness(fill, pal.IsDark ? 1.07f : 0.92f);
        if (pressed) fill = AdjustBrightness(fill, pal.IsDark ? 0.93f : 0.85f);
        Color ink = ResolvePrimaryButtonText(pal);

        using (GraphicsPath p = MakeRoundPath(r, radius))
        using (var bg = new SolidBrush(fill))
            g.FillPath(bg, p);

        SizeF txtSz = g.MeasureString(label, font, 200, fmt);
        float iconSz = 12f * s;
        float gap = 6f * s;
        float keyW = 20f * s;
        float keyH = 16f * s;
        float keyGap = 7f * s;
        bool showKeycap = (iconSz + gap + txtSz.Width + keyGap + keyW + 14f * s) <= r.Width;
        float totalW = iconSz + gap + Math.Min(txtSz.Width, r.Width - iconSz - 16f * s) + (showKeycap ? (keyGap + keyW) : 0f);
        float startX = r.X + Math.Max(8f * s, (r.Width - totalW) * 0.5f);

        DrawCheckIcon(g, new RectangleF(startX, r.Y + (r.Height - iconSz) * 0.5f, iconSz, iconSz), ink, 1.9f * s);
        float txtX = startX + iconSz + gap;
        float txtMaxW = showKeycap ? (txtSz.Width + 2f * s) : Math.Max(16f, r.Right - txtX - 6f * s);
        using (var fg = new SolidBrush(ink))
        using (var fmtNear = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            g.DrawString(label, font, fg, new RectangleF(txtX, r.Y, txtMaxW, r.Height), fmtNear);

        if (showKeycap)
        {
            RectangleF cap = new RectangleF(txtX + txtSz.Width + keyGap - 2f * s, r.Y + (r.Height - keyH) * 0.5f, keyW, keyH);
            using (GraphicsPath cp = MakeRoundPath(cap, 4f * s))
            using (var cBg = new SolidBrush(Color.FromArgb(pal.IsDark ? 42 : 48, ink)))
                g.FillPath(cBg, cp);
            DrawEnterArrowIcon(g, cap, ink, 1.35f * s);
        }
    }

    static void PaintCardShadow(Graphics g, RectangleF card, float radius, SnipThemePalette pal, float s)
    {
        float[] spreads = { 1.5f * s, 4f * s, 8f * s };
        float[] dys = { 1f * s, 3f * s, 6f * s };
        Color[] cols = { pal.ShadowNear, pal.ShadowMid, pal.ShadowFar };
        for (int i = 2; i >= 0; i--)
        {
            RectangleF sr = new RectangleF(
                card.X - spreads[i],
                card.Y - spreads[i] * 0.5f + dys[i],
                card.Width + spreads[i] * 2f,
                card.Height + spreads[i] * 1.5f);
            using (GraphicsPath sp = MakeRoundPath(sr, radius + spreads[i] * 0.5f))
            using (var br = new SolidBrush(cols[i]))
                g.FillPath(br, sp);
        }
    }

    static void DrawScrollHeaderIcon(Graphics g, RectangleF r, Color color, float stroke)
    {
        using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            RectangleF frame = new RectangleF(r.X + r.Width * 0.14f, r.Y + r.Height * 0.08f, r.Width * 0.72f, r.Height * 0.84f);
            using (GraphicsPath fp = MakeRoundPath(frame, r.Width * 0.16f))
                g.DrawPath(pen, fp);

            float cx = r.X + r.Width * 0.5f;
            float y0 = r.Y + r.Height * 0.28f;
            float y1 = r.Y + r.Height * 0.72f;
            float aw = r.Width * 0.15f;
            g.DrawLine(pen, cx, y0, cx, y1);
            g.DrawLine(pen, cx - aw, y0 + aw, cx, y0);
            g.DrawLine(pen, cx + aw, y0 + aw, cx, y0);
            g.DrawLine(pen, cx - aw, y1 - aw, cx, y1);
            g.DrawLine(pen, cx + aw, y1 - aw, cx, y1);
        }
    }

    static void DrawCheckIcon(Graphics g, RectangleF r, Color color, float stroke)
    {
        using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            PointF p1 = new PointF(r.X + r.Width * 0.15f, r.Y + r.Height * 0.54f);
            PointF p2 = new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.80f);
            PointF p3 = new PointF(r.X + r.Width * 0.88f, r.Y + r.Height * 0.22f);
            g.DrawLines(pen, new PointF[] { p1, p2, p3 });
        }
    }

    static void DrawCrossIcon(Graphics g, RectangleF r, Color color, float stroke)
    {
        using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float pad = r.Width * 0.18f;
            g.DrawLine(pen, r.Left + pad, r.Top + pad, r.Right - pad, r.Bottom - pad);
            g.DrawLine(pen, r.Right - pad, r.Top + pad, r.Left + pad, r.Bottom - pad);
        }
    }

    static void DrawPauseIcon(Graphics g, RectangleF r, Color color, float s)
    {
        float barW = Math.Max(2f, 2.4f * s);
        float h = r.Height * 0.84f;
        float y = r.Y + (r.Height - h) * 0.5f;
        using (var br = new SolidBrush(color))
        {
            g.FillRectangle(br, r.X + r.Width * 0.18f, y, barW, h);
            g.FillRectangle(br, r.Right - r.Width * 0.18f - barW, y, barW, h);
        }
    }

    static void DrawPlayIcon(Graphics g, RectangleF r, Color color)
    {
        PointF[] tri =
        {
            new PointF(r.X + r.Width * 0.20f, r.Y + r.Height * 0.12f),
            new PointF(r.X + r.Width * 0.88f, r.Y + r.Height * 0.50f),
            new PointF(r.X + r.Width * 0.20f, r.Y + r.Height * 0.88f)
        };
        using (var br = new SolidBrush(color))
            g.FillPolygon(br, tri);
    }

    static void DrawEnterArrowIcon(Graphics g, RectangleF r, Color color, float stroke)
    {
        using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            float xR = r.X + r.Width * 0.72f;
            float xL = r.X + r.Width * 0.28f;
            float yT = r.Y + r.Height * 0.28f;
            float yB = r.Y + r.Height * 0.64f;
            float aw = r.Height * 0.16f;
            g.DrawLines(pen, new PointF[] { new PointF(xR, yT), new PointF(xR, yB), new PointF(xL, yB) });
            g.DrawLine(pen, xL + aw, yB - aw, xL, yB);
            g.DrawLine(pen, xL + aw, yB + aw, xL, yB);
        }
    }

    static RectangleF ScaleRectAroundCenter(RectangleF r, float factor)
    {
        float nw = r.Width * factor;
        float nh = r.Height * factor;
        return new RectangleF(r.X + (r.Width - nw) * 0.5f, r.Y + (r.Height - nh) * 0.5f, nw, nh);
    }

    static Color AdjustBrightness(Color c, float factor)
    {
        int r = Math.Max(0, Math.Min(255, (int)Math.Round(c.R * factor)));
        int g = Math.Max(0, Math.Min(255, (int)Math.Round(c.G * factor)));
        int b = Math.Max(0, Math.Min(255, (int)Math.Round(c.B * factor)));
        return Color.FromArgb(c.A, r, g, b);
    }

    static GraphicsPath MakeRoundPath(RectangleF r, float rad)
    {
        float d = Math.Max(2f, Math.Min(rad * 2f, Math.Min(r.Width, r.Height)));
        var gp = new GraphicsPath();
        gp.AddArc(r.X, r.Y, d, d, 180, 90);
        gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }

    static float DetectMonitorDpi(Rectangle region)
    {
        try
        {
            uint dx, dy;
            Point center = new Point(region.Left + region.Width / 2, region.Top + region.Height / 2);
            IntPtr mon = MonitorFromPoint(center, 2);
            if (GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx > 0)
                return Math.Max(1f, Math.Min(2.5f, dx / 96f));
        }
        catch (Exception) { }
        return 1f;
    }

    public static Bitmap RenderPreviewDemo(bool darkMode, float dpi = 1.25f)
    {
        return RenderPreviewDemo(darkMode, dpi, ScrollCaptureMode.AutoScroll, 0, 0);
    }

    public static Bitmap RenderPreviewDemo(bool darkMode, float dpi, ScrollCaptureMode mode, int langId, int studioTheme)
    {
        float s = Math.Max(1f, Math.Min(2.5f, dpi));
        int lang = (langId >= 0 && langId < SnipUiStrings.Count) ? langId : 0;
        SnipThemePalette pal = SnipThemePalette.Create(darkMode, studioTheme);
        SnipUiStrings ui = SnipUiStrings.ForLang(lang);

        int pad = (int)Math.Round(18f * s);
        int cardW = (int)Math.Round(LogicalPanelWidth * s);
        int cardH = (int)Math.Round(LogicalPanelHeight * s);
        int outW = cardW + pad * 2;
        int outH = cardH + pad * 2;

        PanelLayout L = BuildLayout(new RectangleF(pad, pad, cardW, cardH), s);

        var status = new ScrollCaptureStatus
        {
            Phase = mode == ScrollCaptureMode.ManualScroll ? ScrollCapturePhase.WaitingForManualScroll : ScrollCapturePhase.Running,
            Mode = mode,
            FrameCount = mode == ScrollCaptureMode.ManualScroll ? 9 : 6,
            StitchedWidth = 820,
            StitchedHeight = mode == ScrollCaptureMode.ManualScroll ? 3840 : 2640,
            MaxHeightLimit = ScrollCaptureEngineV2.MaxStitchedHeight,
            MaxFrameLimit = ScrollCaptureEngineV2.MaxFrames,
            LastOverlapPx = 196,
            StatusMessage = mode == ScrollCaptureMode.ManualScroll ? ui.ScrollManualHint : ui.ScrollAutoHint
        };

        var canvas = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
        using (Bitmap demoPreview = BuildDemoStitchedPreview(
            Math.Max(64, (int)Math.Round(L.PreviewInnerRect.Width)),
            Math.Max(64, (int)Math.Round(L.PreviewInnerRect.Height)),
            darkMode,
            lang,
            ui.FontFamily,
            s))
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(darkMode ? Color.FromArgb(20, 21, 28) : Color.FromArgb(241, 236, 228));
            PaintPanel(g, L, pal, ui, lang, s, status, demoPreview, 0f, false, ButtonId.None, ButtonId.None, true);
        }
        return canvas;
    }

    static Bitmap BuildDemoStitchedPreview(int width, int height, bool darkMode, int langId, string fontFamily, float s)
    {
        var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color pageBg = darkMode ? Color.FromArgb(28, 30, 39) : Color.FromArgb(255, 255, 255);
            Color cardBg = darkMode ? Color.FromArgb(38, 41, 52) : Color.FromArgb(248, 246, 242);
            Color cardBorder = darkMode ? Color.FromArgb(56, 60, 74) : Color.FromArgb(230, 224, 216);
            Color inkMain = darkMode ? Color.FromArgb(234, 232, 228) : Color.FromArgb(38, 34, 30);
            Color inkSub = darkMode ? Color.FromArgb(148, 152, 168) : Color.FromArgb(128, 120, 112);
            Color accent = darkMode ? Color.FromArgb(240, 140, 70) : Color.FromArgb(224, 116, 48);
            Color tagGreen = darkMode ? Color.FromArgb(56, 198, 122) : Color.FromArgb(28, 148, 86);

            g.Clear(pageBg);

            string[] titles;
            switch (langId)
            {
                case 0:
                    titles = new string[] { "1. Báo cáo hiệu năng quý IV", "2. Tổng hợp phản hồi người dùng", "3. Lộ trình tối ưu hệ thống", "4. Kiểm định độ ổn định bản phát hành" };
                    break;
                case 2:
                    titles = new string[] { "1. 第四季度性能摘要", "2. 用户体验反馈整理", "3. 系统优化实施路线", "4. 发布版本稳定性核验" };
                    break;
                case 3:
                    titles = new string[] { "1. 第四季度效能摘要", "2. 使用者回饋整理", "3. 系統最佳化實施路線", "4. 發布版本穩定性核驗" };
                    break;
                case 4:
                    titles = new string[] { "1. 四半期パフォーマンス概要", "2. フィードバック集計レポート", "3. システム最適化ロードマップ", "4. リリース安定性の検証結果" };
                    break;
                case 5:
                    titles = new string[] { "1. 분기별 성능 요약 보고서", "2. 사용자 피드백 정리", "3. 시스템 최적화 로드맵", "4. 릴리스 안정성 검증 결과" };
                    break;
                default:
                    titles = new string[] { "1. Q4 Performance Summary", "2. User Feedback Digest", "3. System Optimization Plan", "4. Release Stability Verification" };
                    break;
            }

            float mx = 10f * s;
            float cw = width - mx * 2f;
            float ch = 58f * s;
            float y = -26f * s;

            using (var hFont = new Font(fontFamily, 9.6f * s, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                for (int i = 0; i < titles.Length; i++)
                {
                    RectangleF card = new RectangleF(mx, y, cw, ch);
                    using (GraphicsPath cp = MakeRoundPath(card, 6f * s))
                    using (var cbg = new SolidBrush(cardBg))
                    using (var cpen = new Pen(cardBorder, 1f))
                    {
                        g.FillPath(cbg, cp);
                        g.DrawPath(cpen, cp);
                    }

                    using (var ab = new SolidBrush((i % 2 == 0) ? accent : tagGreen))
                        g.FillEllipse(ab, card.X + 8f * s, card.Y + 11f * s, 6f * s, 6f * s);
                    using (var tb = new SolidBrush(inkMain))
                        g.DrawString(titles[i], hFont, tb, new RectangleF(card.X + 19f * s, card.Y + 7f * s, card.Width - 26f * s, 14f * s), fmt);

                    using (var lb = new SolidBrush(Color.FromArgb(darkMode ? 120 : 145, inkSub)))
                    {
                        g.FillRectangle(lb, card.X + 10f * s, card.Y + 26f * s, card.Width - 24f * s, 4f * s);
                        g.FillRectangle(lb, card.X + 10f * s, card.Y + 35f * s, (card.Width - 24f * s) * (0.76f + (i % 2) * 0.14f), 4f * s);
                        g.FillRectangle(lb, card.X + 10f * s, card.Y + 44f * s, (card.Width - 24f * s) * 0.58f, 4f * s);
                    }

                    y += ch + 8f * s;
                    if (y > height) break;
                }
            }
        }
        return bmp;
    }

    public static void RunSelfTest()
    {
        // 1. Verify monitor clamping & flipping on all edges (right, left, bottom, top, fullscreen).
        Rectangle work = new Rectangle(0, 0, 1920, 1040);
        int pw = 360, ph = 555;

        Rectangle rightPref = ComputePanelBounds(new Rectangle(200, 180, 600, 500), work, pw, ph, 1.25f);
        if (rightPref.Left < 800 || !work.Contains(rightPref))
            throw new InvalidDataException("Expected panel to place on right side inside WorkingArea");

        Rectangle leftFlip = ComputePanelBounds(new Rectangle(1200, 180, 680, 500), work, pw, ph, 1.25f);
        if (leftFlip.Right > 1200 || !work.Contains(leftFlip))
            throw new InvalidDataException("Expected panel to flip to left side near right monitor edge");

        Rectangle bottomFlip = ComputePanelBounds(new Rectangle(120, 60, 1680, 320), work, pw, ph, 1.25f);
        if (bottomFlip.Top < 380 || !work.Contains(bottomFlip))
            throw new InvalidDataException("Expected panel to flip below wide capture region");

        Rectangle fullFallback = ComputePanelBounds(new Rectangle(0, 0, 1920, 1040), work, pw, ph, 1.25f);
        if (!work.Contains(fullFallback))
            throw new InvalidDataException("Fullscreen fallback panel escaped monitor WorkingArea");

        // 2. Verify primary button contrast ratio >= 4.5:1 across all Light/Dark studio themes.
        for (int theme = 0; theme < 3; theme++)
        {
            for (int d = 0; d < 2; d++)
            {
                SnipThemePalette pal = SnipThemePalette.Create(d == 1, theme);
                double ratio = SnipThemePalette.ContrastRatio(ResolvePrimaryButtonText(pal), ResolvePrimaryButtonFill(pal));
                if (ratio < 4.5)
                    throw new InvalidDataException("Primary Done button contrast < 4.5: " + ratio.ToString("0.00", CultureInfo.InvariantCulture));
            }
        }

        // 3. Verify RenderPreviewDemo across Light/Dark & DPI 100%-250%.
        float[] dpis = { 1.0f, 1.25f, 2.0f, 2.5f };
        for (int i = 0; i < dpis.Length; i++)
        {
            using (Bitmap demo = RenderPreviewDemo((i & 1) == 1, dpis[i]))
            {
                if (demo == null || demo.Width < 280 || demo.Height < 400)
                    throw new InvalidDataException("RenderPreviewDemo produced invalid dimensions at DPI " + dpis[i]);
            }
        }

        // 4. Verify non-shown construction + disposal leaks nothing.
        using (var form = new ScrollCaptureSessionForm(new Rectangle(100, 100, 500, 360), new ScrollCaptureCallbacks(), 0, false, 0, 1.25f))
        {
            form.ApplyTheme(true, 1);
            form.ApplyTheme(false, 2);
        }

        // 5. Verify consecutive overlap<=0 frames auto-fallback to ManualScroll cleanly.
        using (var pipe = new ScrollCapturePipeline(16, 4000))
        {
            for (int f = 0; f < 5; f++)
            {
                using (Bitmap frame = new Bitmap(120, 140, PixelFormat.Format32bppArgb))
                {
                    using (Graphics fg = Graphics.FromImage(frame))
                    {
                        fg.Clear(Color.FromArgb(255, (f * 53) % 220 + 20, (f * 97) % 220 + 20, (f * 131) % 220 + 20));
                        using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 250 - (f * 40) % 200, (f * 61) % 200, 40)))
                            for (int y = 0; y < 140; y += 14)
                                fg.FillRectangle(br, ((f * 17 + y) % 80), y, 28, 7);
                    }
                    if (f == 0) pipe.FeedInitialFrame(frame);
                    else pipe.FeedFrame(frame);
                }
            }
            if (pipe.Mode != ScrollCaptureMode.ManualScroll)
                throw new InvalidDataException("ScrollCapturePipeline did not fall back to ManualScroll after consecutive non-overlapping frames.");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
            lock (workerSync)
            {
                cancelRequested = true;
                Monitor.PulseAll(workerSync);
            }
            if (keyPollTimer != null)
            {
                keyPollTimer.Stop();
                keyPollTimer.Dispose();
                keyPollTimer = null;
            }
            if (borderForm != null)
            {
                if (!borderForm.IsDisposed) borderForm.Dispose();
                borderForm = null;
            }
            if (previewBitmap != null)
            {
                previewBitmap.Dispose();
                previewBitmap = null;
            }
        }
        base.Dispose(disposing);
    }
}
