using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Phase 1 Interactive Dual-Pane OCR Overlay & Side Panel (C# 5 / .NET Framework 4.x):
// - OcrImageOverlayLayer: interactive screenshot canvas with translucent word/line bounding highlights,
//   Cursors.IBeam over text, direct drag-to-select & double-click line select, floating [Copy Selection | Translate] pill,
//   in-place translation overlay + [Hold to view original] comparison button.
// - OcrSidePanel: Light/Dark & Per-Monitor DPI scaled panel with Language pill bar, Tier 1/Tier 2 status chip,
//   calm manual companion OCR folder banner ([Open OCR Folder] + [Rescan / Guide] — ZERO auto-download!),
//   native multi-font RichTextBox (DirectWrite/Uniscribe Vietnamese + CJK + Japanese + Korean fallback), and bottom actions.
// - OcrInteractiveForm: Mac-grade dual-pane OCR window + RenderDemoShowcase(darkMode, dpi).

public sealed class OcrImageOverlayLayer : Control
{
    Bitmap sourceImage;
    OcrDocumentResult document;
    SnipThemePalette palette;
    SnipUiStrings ui;
    float dpi;

    RectangleF imageViewRect;
    float viewScale = 1f;

    readonly List<WordEntry> flatWords = new List<WordEntry>();
    readonly HashSet<OcrWordBox> selectedSet = new HashSet<OcrWordBox>();
    readonly List<OcrWordBox> selectedOrdered = new List<OcrWordBox>();

    int hoveredWordIndex = -1;
    bool isDragging;
    bool marqueeMode;
    int anchorWordIndex = -1;
    PointF dragStartView;
    PointF dragCurrentView;

    bool showTranslationOverlay;
    bool holdingOriginal;
    bool isScanning;

    RectangleF pillRect;
    RectangleF pillCopyRect;
    RectangleF pillTranslateRect;
    bool pillVisible;
    int pillHoverBtn; // 0 none, 1 copy, 2 translate
    int pillPressedBtn;

    RectangleF holdOrigRect;
    bool holdOrigVisible;
    bool holdOrigHover;

    bool copiedToastActive;
    readonly System.Windows.Forms.Timer copiedToastTimer;

    Font fPill;

    public event EventHandler SelectionChanged;
    public event Action<string> CopySelectionRequested;
    public event EventHandler TranslateRequested;

    struct WordEntry
    {
        public int LineIndex;
        public OcrWordBox Word;
    }

    public OcrImageOverlayLayer()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        dpi = 1f;
        palette = SnipThemePalette.Create(false, 0);
        ui = SnipUiStrings.ForLang(0);
        RebuildFonts();

        copiedToastTimer = new System.Windows.Forms.Timer { Interval = 1350 };
        copiedToastTimer.Tick += delegate
        {
            copiedToastTimer.Stop();
            copiedToastActive = false;
            Invalidate();
        };
    }

    public bool HasSelection { get { return selectedOrdered.Count > 0; } }
    public bool ShowTranslationOverlay
    {
        get { return showTranslationOverlay; }
        set { showTranslationOverlay = value; Invalidate(); }
    }
    public bool IsHoldingOriginal
    {
        get { return holdingOriginal; }
        set { holdingOriginal = value; Invalidate(); }
    }
    public bool IsScanning
    {
        get { return isScanning; }
        set { isScanning = value; Invalidate(); }
    }

    public void Configure(Bitmap image, OcrDocumentResult doc, SnipThemePalette pal, SnipUiStrings strings, float scaleDpi)
    {
        sourceImage = image;
        palette = pal ?? SnipThemePalette.Create(false, 0);
        ui = strings ?? SnipUiStrings.ForLang(0);
        dpi = Math.Max(1f, Math.Min(2.5f, scaleDpi));
        RebuildFonts();
        SetDocument(doc);
    }

    public void ApplyTheme(SnipThemePalette pal, SnipUiStrings strings, float scaleDpi)
    {
        palette = pal ?? palette;
        ui = strings ?? ui;
        dpi = Math.Max(1f, Math.Min(2.5f, scaleDpi));
        RebuildFonts();
        Invalidate();
    }

    public void SetDocument(OcrDocumentResult doc)
    {
        document = doc;
        flatWords.Clear();
        selectedSet.Clear();
        selectedOrdered.Clear();
        hoveredWordIndex = -1;
        anchorWordIndex = -1;
        isDragging = false;
        pillVisible = false;

        if (doc != null && doc.Lines != null)
        {
            for (int l = 0; l < doc.Lines.Count; l++)
            {
                OcrLineBox line = doc.Lines[l];
                if (line == null || line.Words == null) continue;
                for (int w = 0; w < line.Words.Count; w++)
                {
                    OcrWordBox wb = line.Words[w];
                    if (wb == null || string.IsNullOrWhiteSpace(wb.Text)) continue;
                    flatWords.Add(new WordEntry { LineIndex = l, Word = wb });
                }
            }
        }
        UpdateLayoutMetrics(ClientRectangle);
        Invalidate();
        RaiseSelectionChanged();
    }

    public void SelectWordRange(int startFlatIndex, int endFlatIndex)
    {
        selectedSet.Clear();
        selectedOrdered.Clear();
        if (flatWords.Count == 0)
        {
            Invalidate();
            RaiseSelectionChanged();
            return;
        }
        int a = Math.Max(0, Math.Min(flatWords.Count - 1, Math.Min(startFlatIndex, endFlatIndex)));
        int b = Math.Max(0, Math.Min(flatWords.Count - 1, Math.Max(startFlatIndex, endFlatIndex)));
        for (int i = a; i <= b; i++)
        {
            if (selectedSet.Add(flatWords[i].Word))
                selectedOrdered.Add(flatWords[i].Word);
        }
        Invalidate();
        RaiseSelectionChanged();
    }

    public void SelectAllWords()
    {
        if (flatWords.Count == 0) return;
        SelectWordRange(0, flatWords.Count - 1);
    }

    public void ClearSelection()
    {
        if (selectedOrdered.Count == 0) return;
        selectedSet.Clear();
        selectedOrdered.Clear();
        pillVisible = false;
        Invalidate();
        RaiseSelectionChanged();
    }

    public string GetSelectedText()
    {
        return OcrPostProcessor.ExtractSelectedText(document, selectedOrdered);
    }

    public void FlashCopiedFeedback()
    {
        copiedToastActive = true;
        copiedToastTimer.Stop();
        copiedToastTimer.Start();
        Invalidate();
    }

    void RebuildFonts()
    {
        if (fPill != null) fPill.Dispose();
        string fam = (ui != null && !string.IsNullOrEmpty(ui.FontFamily)) ? ui.FontFamily : "Segoe UI";
        fPill = new Font(fam, 12f * dpi, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    void RaiseSelectionChanged()
    {
        EventHandler h = SelectionChanged;
        if (h != null) h(this, EventArgs.Empty);
    }

    void UpdateLayoutMetrics(Rectangle bounds)
    {
        if (sourceImage == null || sourceImage.Width <= 0 || sourceImage.Height <= 0 || bounds.Width <= 8 || bounds.Height <= 8)
        {
            imageViewRect = RectangleF.Empty;
            viewScale = 1f;
            return;
        }

        float pad = 16f * dpi;
        float bottomReserve = (showTranslationOverlay && HasAnyTranslation()) ? (44f * dpi) : pad;
        float availW = Math.Max(32f, bounds.Width - pad * 2f);
        float availH = Math.Max(32f, bounds.Height - pad - bottomReserve);

        float sx = availW / sourceImage.Width;
        float sy = availH / sourceImage.Height;
        // Avoid blurry over-zooming tiny crops while still letting comfortable reading up to 2x
        viewScale = Math.Min(2.0f * dpi, Math.Min(sx, sy));
        if (viewScale <= 0.05f) viewScale = 0.05f;

        float drawW = sourceImage.Width * viewScale;
        float drawH = sourceImage.Height * viewScale;
        float ox = bounds.X + (bounds.Width - drawW) * 0.5f;
        float oy = bounds.Y + pad + (availH - drawH) * 0.5f;
        imageViewRect = new RectangleF(ox, oy, drawW, drawH);
    }

    public RectangleF ImageToView(RectangleF imgRect)
    {
        return new RectangleF(
            imageViewRect.X + imgRect.X * viewScale,
            imageViewRect.Y + imgRect.Y * viewScale,
            imgRect.Width * viewScale,
            imgRect.Height * viewScale);
    }

    public PointF ViewToImage(PointF viewPt)
    {
        if (viewScale <= 0f) return PointF.Empty;
        return new PointF((viewPt.X - imageViewRect.X) / viewScale, (viewPt.Y - imageViewRect.Y) / viewScale);
    }

    bool HasAnyTranslation()
    {
        if (document == null || document.Lines == null) return false;
        for (int i = 0; i < document.Lines.Count; i++)
            if (!string.IsNullOrWhiteSpace(document.Lines[i].TranslatedText)) return true;
        return false;
    }

    int HitTestWord(PointF viewPt, float marginPx)
    {
        for (int i = 0; i < flatWords.Count; i++)
        {
            RectangleF r = ImageToView(flatWords[i].Word.ImageRect);
            r.Inflate(marginPx, marginPx);
            if (r.Contains(viewPt)) return i;
        }
        return -1;
    }

    int HitTestLineIndex(PointF viewPt, float marginPx)
    {
        if (document == null || document.Lines == null) return -1;
        for (int i = 0; i < document.Lines.Count; i++)
        {
            RectangleF r = ImageToView(document.Lines[i].ImageRect);
            r.Inflate(marginPx, marginPx);
            if (r.Contains(viewPt)) return i;
        }
        return -1;
    }

    int FindNearestWord(PointF viewPt)
    {
        if (flatWords.Count == 0) return -1;
        int best = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < flatWords.Count; i++)
        {
            RectangleF r = ImageToView(flatWords[i].Word.ImageRect);
            float cx = Math.Max(r.Left, Math.Min(viewPt.X, r.Right));
            float cy = Math.Max(r.Top, Math.Min(viewPt.Y, r.Bottom));
            float dx = viewPt.X - cx;
            float dy = viewPt.Y - cy;
            float d2 = dx * dx + dy * dy;
            if (d2 < bestDist)
            {
                bestDist = d2;
                best = i;
            }
        }
        return best;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateLayoutMetrics(ClientRectangle);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;

        PointF pt = new PointF(e.X, e.Y);

        if (holdOrigVisible && holdOrigRect.Contains(pt))
        {
            holdingOriginal = true;
            Invalidate();
            return;
        }

        if (pillVisible && pillRect.Contains(pt))
        {
            if (pillCopyRect.Contains(pt)) pillPressedBtn = 1;
            else if (pillTranslateRect.Contains(pt)) pillPressedBtn = 2;
            Invalidate();
            return;
        }

        int hitWord = HitTestWord(pt, 4f * dpi);
        isDragging = true;
        dragStartView = pt;
        dragCurrentView = pt;

        if (hitWord >= 0)
        {
            marqueeMode = false;
            anchorWordIndex = hitWord;
            SelectWordRange(hitWord, hitWord);
        }
        else
        {
            marqueeMode = true;
            anchorWordIndex = -1;
            ClearSelection();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PointF pt = new PointF(e.X, e.Y);

        if (holdingOriginal) return;

        if (pillPressedBtn != 0)
        {
            Invalidate();
            return;
        }

        if (isDragging)
        {
            dragCurrentView = pt;
            if (!marqueeMode && anchorWordIndex >= 0)
            {
                int cur = HitTestWord(pt, 6f * dpi);
                if (cur < 0) cur = FindNearestWord(pt);
                if (cur >= 0) SelectWordRange(anchorWordIndex, cur);
            }
            else
            {
                UpdateMarqueeSelection(dragStartView, dragCurrentView);
            }
            return;
        }

        bool prevHoldHover = holdOrigHover;
        holdOrigHover = holdOrigVisible && holdOrigRect.Contains(pt);

        int prevPillHover = pillHoverBtn;
        pillHoverBtn = 0;
        if (pillVisible && pillRect.Contains(pt))
        {
            if (pillCopyRect.Contains(pt)) pillHoverBtn = 1;
            else if (pillTranslateRect.Contains(pt)) pillHoverBtn = 2;
        }

        int prevWord = hoveredWordIndex;
        if (pillHoverBtn != 0 || holdOrigHover)
        {
            hoveredWordIndex = -1;
            Cursor = Cursors.Hand;
        }
        else
        {
            hoveredWordIndex = HitTestWord(pt, 4f * dpi);
            bool overText = hoveredWordIndex >= 0 || HitTestLineIndex(pt, 5f * dpi) >= 0;
            Cursor = overText ? Cursors.IBeam : Cursors.Default;
        }

        if (prevWord != hoveredWordIndex || prevPillHover != pillHoverBtn || prevHoldHover != holdOrigHover)
            Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        PointF pt = new PointF(e.X, e.Y);

        if (holdingOriginal)
        {
            holdingOriginal = false;
            Invalidate();
            return;
        }

        if (pillPressedBtn != 0)
        {
            int btn = pillPressedBtn;
            pillPressedBtn = 0;
            if (btn == 1 && pillCopyRect.Contains(pt))
            {
                string sel = GetSelectedText();
                if (!string.IsNullOrEmpty(sel))
                {
                    FlashCopiedFeedback();
                    Action<string> h = CopySelectionRequested;
                    if (h != null) h(sel);
                }
            }
            else if (btn == 2 && pillTranslateRect.Contains(pt))
            {
                EventHandler h = TranslateRequested;
                if (h != null) h(this, EventArgs.Empty);
            }
            Invalidate();
            return;
        }

        if (isDragging)
        {
            isDragging = false;
            float dist = Math.Abs(pt.X - dragStartView.X) + Math.Abs(pt.Y - dragStartView.Y);
            if (marqueeMode && dist < 4f)
                ClearSelection();
            Invalidate();
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left) return;
        PointF pt = new PointF(e.X, e.Y);
        if (pillVisible && pillRect.Contains(pt)) return;

        int lineIdx = HitTestLineIndex(pt, 6f * dpi);
        if (lineIdx >= 0)
        {
            int first = -1, last = -1;
            for (int i = 0; i < flatWords.Count; i++)
            {
                if (flatWords[i].LineIndex == lineIdx)
                {
                    if (first < 0) first = i;
                    last = i;
                }
            }
            if (first >= 0) SelectWordRange(first, last);
        }
    }

    void UpdateMarqueeSelection(PointF a, PointF b)
    {
        RectangleF box = MakeRect(a, b);
        selectedSet.Clear();
        selectedOrdered.Clear();
        for (int i = 0; i < flatWords.Count; i++)
        {
            RectangleF wr = ImageToView(flatWords[i].Word.ImageRect);
            if (wr.IntersectsWith(box))
            {
                if (selectedSet.Add(flatWords[i].Word))
                    selectedOrdered.Add(flatWords[i].Word);
            }
        }
        Invalidate();
        RaiseSelectionChanged();
    }

    static RectangleF MakeRect(PointF a, PointF b)
    {
        float x = Math.Min(a.X, b.X);
        float y = Math.Min(a.Y, b.Y);
        return new RectangleF(x, y, Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        RenderToGraphics(e.Graphics, ClientRectangle);
    }

    public void RenderToGraphics(Graphics g, Rectangle bounds)
    {
        UpdateLayoutMetrics(bounds);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        // Canvas mat background (calm recessed surface matching Mac-grade hierarchy)
        Color matBg = palette.IsDark ? Color.FromArgb(255, 22, 23, 30) : Color.FromArgb(255, 238, 234, 228);
        using (SolidBrush brMat = new SolidBrush(matBg))
            g.FillRectangle(brMat, bounds);

        // Subtle checkerboard or framing shadow around image
        if (sourceImage != null && !imageViewRect.IsEmpty)
        {
            RectangleF frame = RectangleF.Inflate(imageViewRect, 1f, 1f);
            OcrUiGfx.DrawSoftShadow(g, frame, 6f * dpi, palette);

            using (GraphicsPath clipPath = OcrUiGfx.RoundedRect(imageViewRect, 6f * dpi))
            {
                GraphicsState saved = g.Save();
                g.SetClip(clipPath);
                g.DrawImage(sourceImage, imageViewRect);

                // Draw OCR word boxes OR in-place translation overlay
                if (showTranslationOverlay && !holdingOriginal && HasAnyTranslation())
                {
                    DrawTranslationOverlays(g);
                }
                else
                {
                    DrawWordOverlays(g);
                }

                g.Restore(saved);
            }

            using (GraphicsPath borderPath = OcrUiGfx.RoundedRect(imageViewRect, 6f * dpi))
            using (Pen borderPen = new Pen(palette.PanelBorder, 1f))
                g.DrawPath(borderPen, borderPath);
        }

        // Marquee drag box
        if (isDragging && marqueeMode)
        {
            RectangleF mRect = MakeRect(dragStartView, dragCurrentView);
            if (mRect.Width > 2f && mRect.Height > 2f)
            {
                using (SolidBrush br = new SolidBrush(Color.FromArgb(42, palette.OcrSelectionBorder)))
                using (Pen p = new Pen(palette.OcrSelectionBorder, 1.25f * dpi))
                {
                    p.DashStyle = DashStyle.Dash;
                    g.FillRectangle(br, mRect);
                    g.DrawRectangle(p, mRect.X, mRect.Y, mRect.Width, mRect.Height);
                }
            }
        }

        // Inline floating selection pill ([Copy Selection | Translate])
        DrawFloatingSelectionPill(g, bounds);

        // Hold-to-compare original button when translation overlay is active
        DrawHoldOriginalButton(g, bounds);

        // Scanning overlay badge
        if (isScanning)
            DrawScanningPill(g, bounds);
    }

    void DrawWordOverlays(Graphics g)
    {
        if (document == null || document.Lines == null) return;

        float boxRad = 3f * dpi;
        using (SolidBrush brIdle = new SolidBrush(palette.OcrBoxFill))
        using (Pen pIdle = new Pen(palette.OcrBoxBorder, Math.Max(1f, 1f * dpi)))
        using (SolidBrush brHover = new SolidBrush(Color.FromArgb(Math.Min(255, palette.OcrBoxFill.A + 36), palette.Accent)))
        using (SolidBrush brSel = new SolidBrush(palette.OcrSelectionFill))
        using (Pen pSel = new Pen(palette.OcrSelectionBorder, Math.Max(1.25f, 1.4f * dpi)))
        {
            // Subtle line-level framing first so reading flow is obvious
            for (int i = 0; i < document.Lines.Count; i++)
            {
                OcrLineBox line = document.Lines[i];
                if (line == null || line.ImageRect.Width <= 0f || line.ImageRect.Height <= 0f) continue;
                RectangleF lr = ImageToView(line.ImageRect);
                lr.Inflate(2f * dpi, 1.5f * dpi);
                using (GraphicsPath lp = OcrUiGfx.RoundedRect(lr, boxRad))
                {
                    g.FillPath(brIdle, lp);
                    g.DrawPath(pIdle, lp);
                }
            }

            // Word-level hover & selection highlights
            for (int i = 0; i < flatWords.Count; i++)
            {
                OcrWordBox wb = flatWords[i].Word;
                bool isSel = selectedSet.Contains(wb);
                bool isHov = (i == hoveredWordIndex);
                if (!isSel && !isHov) continue;

                RectangleF wr = ImageToView(wb.ImageRect);
                wr.Inflate(1.5f * dpi, 1.5f * dpi);
                using (GraphicsPath wp = OcrUiGfx.RoundedRect(wr, boxRad))
                {
                    if (isSel)
                    {
                        g.FillPath(brSel, wp);
                        g.DrawPath(pSel, wp);
                    }
                    else
                    {
                        g.FillPath(brHover, wp);
                    }
                }
            }
        }
    }

    void DrawTranslationOverlays(Graphics g)
    {
        if (document == null || document.Lines == null || sourceImage == null) return;

        string fam = (ui != null && !string.IsNullOrEmpty(ui.FontFamily)) ? ui.FontFamily : "Segoe UI";
        for (int i = 0; i < document.Lines.Count; i++)
        {
            OcrLineBox line = document.Lines[i];
            if (line == null || string.IsNullOrWhiteSpace(line.TranslatedText)) continue;
            if (line.ImageRect.Width <= 1f || line.ImageRect.Height <= 1f) continue;

            RectangleF vr = ImageToView(line.ImageRect);
            vr.Inflate(3f * dpi, 2f * dpi);

            Color bgSample = SampleLocalEdgeColor(sourceImage, line.ImageRect);
            int bgLuma = (77 * bgSample.R + 150 * bgSample.G + 29 * bgSample.B) >> 8;
            Color fgColor = (bgLuma < 128) ? Color.FromArgb(245, 243, 240) : Color.FromArgb(26, 24, 22);
            Color opaqueBg = Color.FromArgb(255, bgSample.R, bgSample.G, bgSample.B);
            Color strokeCol = Color.FromArgb(140, palette.Accent.R, palette.Accent.G, palette.Accent.B);

            using (GraphicsPath gp = OcrUiGfx.RoundedRect(vr, 4f * dpi))
            using (SolidBrush br = new SolidBrush(opaqueBg))
            using (Pen pen = new Pen(strokeCol, 1f))
            {
                g.FillPath(br, gp);
                g.DrawPath(pen, gp);
            }

            // Fit text cleanly inside the translated line box using GDI TextRenderer with explicit opaque backColor (crisp ClearType!)
            float fontPx = Math.Max(10f * dpi, Math.Min(vr.Height * 0.76f, 24f * dpi));
            Rectangle textBox = Rectangle.Round(RectangleF.Inflate(vr, -3f * dpi, -1f));
            for (int tries = 0; tries < 5; tries++)
            {
                using (Font f = new Font(fam, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    Size measured = TextRenderer.MeasureText(g, line.TranslatedText, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    if (measured.Width <= textBox.Width || fontPx <= 9.5f * dpi)
                    {
                        TextRenderer.DrawText(
                            g,
                            line.TranslatedText,
                            f,
                            textBox,
                            fgColor,
                            opaqueBg,
                            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                        break;
                    }
                    fontPx *= 0.86f;
                }
            }
        }
    }

    static Color SampleLocalEdgeColor(Bitmap bmp, RectangleF rect)
    {
        try
        {
            int x1 = Math.Max(0, Math.Min(bmp.Width - 1, (int)Math.Floor(rect.Left) - 2));
            int y1 = Math.Max(0, Math.Min(bmp.Height - 1, (int)Math.Floor(rect.Top) - 2));
            int x2 = Math.Max(0, Math.Min(bmp.Width - 1, (int)Math.Ceiling(rect.Right) + 2));
            int y2 = Math.Max(0, Math.Min(bmp.Height - 1, (int)Math.Ceiling(rect.Bottom) + 2));
            Color c1 = bmp.GetPixel(x1, y1);
            Color c2 = bmp.GetPixel(x2, y1);
            Color c3 = bmp.GetPixel(x1, y2);
            Color c4 = bmp.GetPixel(x2, y2);
            return Color.FromArgb(255, (c1.R + c2.R + c3.R + c4.R) >> 2, (c1.G + c2.G + c3.G + c4.G) >> 2, (c1.B + c2.B + c3.B + c4.B) >> 2);
        }
        catch (Exception)
        {
            return Color.FromArgb(30, 32, 40);
        }
    }

    void DrawFloatingSelectionPill(Graphics g, Rectangle bounds)
    {
        if (selectedOrdered.Count == 0 || (showTranslationOverlay && !holdingOriginal))
        {
            pillVisible = false;
            return;
        }

        RectangleF selUnion = ImageToView(selectedOrdered[0].ImageRect);
        for (int i = 1; i < selectedOrdered.Count; i++)
            selUnion = RectangleF.Union(selUnion, ImageToView(selectedOrdered[i].ImageRect));

        string copyLabel = copiedToastActive ? ("✓ " + ui.CopiedToast) : ui.OcrCopySelectionBtn;
        string transLabel = ui.OcrTranslateBtn;

        Size szCopy = TextRenderer.MeasureText(g, copyLabel, fPill, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        Size szTrans = TextRenderer.MeasureText(g, transLabel, fPill, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        float padX = 10f * dpi;
        float gap = 6f * dpi;
        float h = 30f * dpi;
        float copyW = Math.Max(78f * dpi, szCopy.Width + 20f * dpi);
        float transW = Math.Max(60f * dpi, szTrans.Width + 20f * dpi);
        float totalW = padX + copyW + gap + transW + padX;
        float pillH = h + 8f * dpi;

        float px = selUnion.X + (selUnion.Width - totalW) * 0.5f;
        float py = selUnion.Top - pillH - 10f * dpi;
        if (py < bounds.Top + 8f * dpi)
            py = selUnion.Bottom + 10f * dpi;

        px = Math.Max(bounds.Left + 8f * dpi, Math.Min(bounds.Right - totalW - 8f * dpi, px));
        py = Math.Max(bounds.Top + 8f * dpi, Math.Min(bounds.Bottom - pillH - 8f * dpi, py));

        pillRect = new RectangleF(px, py, totalW, pillH);
        pillCopyRect = new RectangleF(px + padX, py + 4f * dpi, copyW, h);
        pillTranslateRect = new RectangleF(pillCopyRect.Right + gap, py + 4f * dpi, transW, h);
        pillVisible = true;

        float rOut = 9f * dpi;
        float rIn = 6f * dpi;
        OcrUiGfx.DrawSoftShadow(g, pillRect, rOut, palette);
        using (GraphicsPath gp = OcrUiGfx.RoundedRect(pillRect, rOut))
        using (SolidBrush br = new SolidBrush(palette.SurfaceBg))
        using (Pen pen = new Pen(palette.SurfaceBorder, 1f))
        {
            g.FillPath(br, gp);
            g.DrawPath(pen, gp);
        }

        // Button 1: Copy Selection (Accessible primary accent >= 5.1:1 or Success green when copied)
        Color primaryFill = OcrUiGfx.PrimaryFill(palette);
        Color copyBg = copiedToastActive
            ? palette.SuccessBg
            : (pillPressedBtn == 1 ? OcrUiGfx.Darken(primaryFill, 0.14f) : (pillHoverBtn == 1 ? OcrUiGfx.Darken(primaryFill, 0.06f) : primaryFill));
        Color copyFg = copiedToastActive
            ? palette.SuccessText
            : OcrUiGfx.PrimaryText(palette);

        using (GraphicsPath gp1 = OcrUiGfx.RoundedRect(pillCopyRect, rIn))
        using (SolidBrush br1 = new SolidBrush(copyBg))
            g.FillPath(br1, gp1);
        TextRenderer.DrawText(g, copyLabel, fPill, Rectangle.Round(pillCopyRect), copyFg, OcrUiGfx.Opaque(copyBg),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        // Button 2: Translate (Secondary neutral)
        Color trBg = (pillPressedBtn == 2) ? palette.BtnPressedBg : (pillHoverBtn == 2 ? palette.BtnHoverBg : palette.PanelSubtleBg);
        using (GraphicsPath gp2 = OcrUiGfx.RoundedRect(pillTranslateRect, rIn))
        using (SolidBrush br2 = new SolidBrush(trBg))
        using (Pen p2 = new Pen(palette.PanelBorder, 1f))
        {
            g.FillPath(br2, gp2);
            g.DrawPath(p2, gp2);
        }
        TextRenderer.DrawText(g, transLabel, fPill, Rectangle.Round(pillTranslateRect), palette.TextPrimary, OcrUiGfx.Opaque(trBg),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    void DrawHoldOriginalButton(Graphics g, Rectangle bounds)
    {
        if (!showTranslationOverlay || !HasAnyTranslation())
        {
            holdOrigVisible = false;
            return;
        }
        string label = ui.OcrHoldOriginalBtn;
        Size sz = TextRenderer.MeasureText(g, label, fPill, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        float w = sz.Width + 28f * dpi;
        float h = 30f * dpi;
        holdOrigRect = new RectangleF(bounds.X + (bounds.Width - w) * 0.5f, bounds.Bottom - h - 10f * dpi, w, h);
        holdOrigVisible = true;

        float r = h * 0.5f;
        OcrUiGfx.DrawSoftShadow(g, holdOrigRect, r, palette);
        Color bg = holdingOriginal ? palette.ActiveBg : (holdOrigHover ? palette.BtnHoverBg : palette.SurfaceBg);
        Color fg = holdingOriginal ? palette.ActiveIcon : palette.TextPrimary;
        using (GraphicsPath gp = OcrUiGfx.RoundedRect(holdOrigRect, r))
        using (SolidBrush br = new SolidBrush(bg))
        using (Pen pen = new Pen(holdingOriginal ? palette.ActiveBorder : palette.SurfaceBorder, 1f))
        {
            g.FillPath(br, gp);
            g.DrawPath(pen, gp);
        }
        TextRenderer.DrawText(g, label, fPill, Rectangle.Round(holdOrigRect), fg, OcrUiGfx.Opaque(bg),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    void DrawScanningPill(Graphics g, Rectangle bounds)
    {
        string text = ui.OcrScanning;
        Size sz = TextRenderer.MeasureText(g, text, fPill, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        float w = sz.Width + 32f * dpi;
        float h = 34f * dpi;
        RectangleF r = new RectangleF(bounds.X + (bounds.Width - w) * 0.5f, bounds.Y + 14f * dpi, w, h);
        OcrUiGfx.DrawSoftShadow(g, r, 10f * dpi, palette);
        using (GraphicsPath gp = OcrUiGfx.RoundedRect(r, 10f * dpi))
        using (SolidBrush br = new SolidBrush(palette.SurfaceBg))
        using (Pen pen = new Pen(palette.Accent, 1.25f * dpi))
        {
            g.FillPath(br, gp);
            g.DrawPath(pen, gp);
        }
        TextRenderer.DrawText(g, text, fPill, Rectangle.Round(r), palette.TextPrimary, OcrUiGfx.Opaque(palette.SurfaceBg),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            copiedToastTimer.Dispose();
            if (fPill != null) fPill.Dispose();
        }
    }
}

public sealed class OcrSidePanel : Panel
{
    SnipThemePalette palette;
    SnipUiStrings ui;
    float dpi;

    OcrLangMode currentLangMode = OcrLangMode.Auto;
    OcrDocumentResult currentDoc;
    OcrPackStatus currentPackStatus;
    bool translateActive;
    bool translateBusy;
    string translateError;
    bool copiedAllActive;

    readonly OcrLangSegmentedControl langBar;
    readonly RichTextBox rtb;
    readonly Panel rtbHost;
    readonly OcrRoundedButton btnTranslate;
    readonly OcrRoundedButton btnOpenFolder;
    readonly OcrRoundedButton btnRescanGuide;
    readonly OcrRoundedButton btnGuideHelp;
    readonly OcrRoundedButton btnCopyAll;
    readonly OcrRoundedButton btnPinNote;
    readonly OcrRoundedButton btnClose;

    readonly System.Windows.Forms.Timer copiedResetTimer;

    Font fTitle, fChip, fMeta, fBanner, fEditor, fBtn, fBtnSub;
    string lastFontFamily = "";
    float lastFontDpi = -1f;
    bool rtbShowingPlaceholder;
    bool settingRtbProgrammatically;

    Rectangle headerRect;
    Rectangle chipRect;
    Rectangle metaRect;
    Rectangle bannerRect;
    bool bannerVisible;
    string bannerText = "";
    bool bannerIsError;

    public event Action<OcrLangMode> LanguageModeChanged;
    public event EventHandler TranslateClicked;
    public event EventHandler CopyAllClicked;
    public event Action<string> PinStickyNoteClicked;
    public event EventHandler CloseClicked;
    public event EventHandler OpenOcrFolderClicked;
    public event EventHandler RescanOcrPackClicked;
    public event EventHandler GuideRequested;

    public OcrSidePanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        dpi = 1f;
        palette = SnipThemePalette.Create(false, 0);
        ui = SnipUiStrings.ForLang(0);
        currentPackStatus = OcrPackStatus.CreateDefaultPaths();

        langBar = new OcrLangSegmentedControl();
        langBar.SelectedModeChanged += delegate(OcrLangMode m)
        {
            currentLangMode = m;
            Action<OcrLangMode> h = LanguageModeChanged;
            if (h != null) h(m);
        };

        btnTranslate = new OcrRoundedButton { IsPrimary = false };
        btnTranslate.Click += delegate { EventHandler h = TranslateClicked; if (h != null) h(this, EventArgs.Empty); };

        btnOpenFolder = new OcrRoundedButton { IsPrimary = false };
        btnOpenFolder.Click += delegate { EventHandler h = OpenOcrFolderClicked; if (h != null) h(this, EventArgs.Empty); };

        btnRescanGuide = new OcrRoundedButton { IsPrimary = false };
        btnRescanGuide.Click += delegate { EventHandler h = RescanOcrPackClicked; if (h != null) h(this, EventArgs.Empty); };

        btnGuideHelp = new OcrRoundedButton { IsPrimary = false };
        btnGuideHelp.Click += delegate { EventHandler h = GuideRequested; if (h != null) h(this, EventArgs.Empty); };

        rtbHost = new Panel { Padding = new Padding(1) };
        rtbHost.Paint += OnRtbHostPaint;

        rtb = new RichTextBox
        {
            BorderStyle = BorderStyle.None,
            Multiline = true,
            WordWrap = true,
            DetectUrls = false,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            HideSelection = false,
            LanguageOption = RichTextBoxLanguageOptions.AutoFont | RichTextBoxLanguageOptions.DualFont
        };
        rtb.TextChanged += delegate
        {
            if (settingRtbProgrammatically) return;
            rtbShowingPlaceholder = false;
            SyncButtonCaptions();
        };
        rtbHost.Controls.Add(rtb);

        btnCopyAll = new OcrRoundedButton { IsPrimary = true };
        btnCopyAll.Click += delegate
        {
            FlashCopiedAll();
            EventHandler h = CopyAllClicked;
            if (h != null) h(this, EventArgs.Empty);
        };

        btnPinNote = new OcrRoundedButton { IsPrimary = false };
        btnPinNote.Click += delegate
        {
            string text = GetCurrentEditorText();
            if (!string.IsNullOrWhiteSpace(text))
            {
                Action<string> h = PinStickyNoteClicked;
                if (h != null) h(text);
            }
        };

        btnClose = new OcrRoundedButton { IsPrimary = false };
        btnClose.Click += delegate { EventHandler h = CloseClicked; if (h != null) h(this, EventArgs.Empty); };

        Controls.AddRange(new Control[] { langBar, btnTranslate, btnOpenFolder, btnRescanGuide, btnGuideHelp, rtbHost, btnCopyAll, btnPinNote, btnClose });

        copiedResetTimer = new System.Windows.Forms.Timer { Interval = 1400 };
        copiedResetTimer.Tick += delegate
        {
            copiedResetTimer.Stop();
            copiedAllActive = false;
            SyncButtonCaptions();
        };

        RebuildFonts();
        ApplyVisualTheme();
        LayoutChildren();
    }

    public RichTextBox Editor { get { return rtb; } }
    public OcrLangMode SelectedLangMode { get { return currentLangMode; } }

    public string GetCurrentEditorText()
    {
        if (rtbShowingPlaceholder) return "";
        return OcrPostProcessor.NormalizeUnicode(rtb.Text ?? "");
    }

    public void SelectLanguageAndNotify(OcrLangMode mode)
    {
        currentLangMode = mode;
        langBar.SetSelectedMode(mode);
        SyncBannerState();
        LayoutChildren();
        Invalidate();
        Action<OcrLangMode> h = LanguageModeChanged;
        if (h != null) h(mode);
    }

    public void Configure(OcrLangMode mode, int langId, SnipThemePalette pal, float scaleDpi, OcrPackStatus packStatus)
    {
        ui = SnipUiStrings.ForLang(langId);
        palette = pal ?? SnipThemePalette.Create(false, 0);
        dpi = Math.Max(1f, Math.Min(2.5f, scaleDpi));
        currentLangMode = mode;
        currentPackStatus = packStatus ?? OcrPackStatus.CreateDefaultPaths();

        RebuildFonts();
        langBar.Configure(mode, ui, palette, dpi);
        ApplyVisualTheme();
        SyncBannerState();
        SyncButtonCaptions();
        LayoutChildren();
        Invalidate();
    }

    public void ApplyTheme(SnipThemePalette pal, float scaleDpi)
    {
        palette = pal ?? palette;
        dpi = Math.Max(1f, Math.Min(2.5f, scaleDpi));
        RebuildFonts();
        langBar.Configure(currentLangMode, ui, palette, dpi);
        ApplyVisualTheme();
        LayoutChildren();
        Invalidate();
    }

    public void SetLanguageMode(OcrLangMode mode)
    {
        currentLangMode = mode;
        langBar.SetSelectedMode(mode);
        SyncBannerState();
        LayoutChildren();
        Invalidate();
    }

    public void UpdatePackStatus(OcrPackStatus status)
    {
        currentPackStatus = status ?? OcrPackStatus.CreateDefaultPaths();
        SyncBannerState();
        LayoutChildren();
        Invalidate();
    }

    public void SetScanning(bool scanning)
    {
        if (scanning)
        {
            SetEditorTextInternal(ui.OcrScanning, palette.TextMuted, true);
            SyncButtonCaptions();
        }
        Invalidate();
    }

    public void SetTranslateState(bool active, bool busy, string error)
    {
        translateActive = active;
        translateBusy = busy;
        translateError = error;
        btnTranslate.IsToggled = active;
        SyncButtonCaptions();
        RefreshEditorContent();
        Invalidate();
    }

    public void ApplyDocument(OcrDocumentResult doc, OcrPackStatus updatedStatus = null)
    {
        currentDoc = doc;
        if (updatedStatus != null) currentPackStatus = updatedStatus;
        SyncBannerState();
        RefreshEditorContent();
        SyncButtonCaptions();
        LayoutChildren();
        Invalidate();
    }

    public void FlashCopiedAll()
    {
        copiedAllActive = true;
        copiedResetTimer.Stop();
        copiedResetTimer.Start();
        SyncButtonCaptions();
    }

    void SetEditorTextInternal(string text, Color foreColor, bool isPlaceholder)
    {
        settingRtbProgrammatically = true;
        try
        {
            rtbShowingPlaceholder = isPlaceholder;
            rtb.ForeColor = foreColor;
            rtb.Text = text ?? "";
        }
        finally
        {
            settingRtbProgrammatically = false;
        }
    }

    void RefreshEditorContent()
    {
        if (currentDoc == null)
        {
            SetEditorTextInternal("", palette.TextPrimary, true);
            return;
        }
        if (!string.IsNullOrEmpty(currentDoc.ErrorMessage) && !currentDoc.HasText)
        {
            SetEditorTextInternal(currentDoc.ErrorMessage, palette.DangerText, true);
            return;
        }
        if (!currentDoc.HasText)
        {
            SetEditorTextInternal(ui.OcrNoTextFound, palette.TextMuted, true);
            return;
        }

        if (translateBusy)
        {
            SetEditorTextInternal(ui.TranslateInProgress + "\r\n\r\n" + currentDoc.FullText, palette.TextPrimary, false);
            return;
        }
        if (!string.IsNullOrEmpty(translateError))
        {
            SetEditorTextInternal(ui.TranslateErrorPrefix + translateError + "\r\n\r\n" + currentDoc.FullText, palette.TextPrimary, false);
            return;
        }
        if (translateActive && !string.IsNullOrWhiteSpace(currentDoc.TranslatedFullText))
        {
            SetEditorTextInternal(
                "[" + ui.TranslateResultLabel + "]\r\n"
                + currentDoc.TranslatedFullText
                + "\r\n\r\n[" + ui.TranslateOriginalLabel + "]\r\n"
                + currentDoc.FullText,
                palette.TextPrimary,
                false);
            return;
        }
        SetEditorTextInternal(currentDoc.FullText, palette.TextPrimary, false);
    }

    void SyncBannerState()
    {
        bool installed = currentPackStatus != null && currentPackStatus.IsInstalled;
        string integrity = (currentPackStatus != null) ? (currentPackStatus.IntegrityError ?? "") : "";
        string docWarn = (currentDoc != null) ? (currentDoc.WarningBanner ?? "") : "";

        if (!string.IsNullOrEmpty(integrity))
        {
            bannerVisible = true;
            bannerIsError = true;
            bannerText = string.Format(ui.OcrPackCorruptFormat, integrity);
        }
        else if (!installed)
        {
            bannerVisible = true;
            bannerIsError = false;
            if (!string.IsNullOrEmpty(docWarn))
                bannerText = docWarn;
            else if (currentLangMode == OcrLangMode.Vietnamese)
                bannerText = ui.OcrTier2PromptVi;
            else
                bannerText = string.Format(ui.OcrPackMissingFormat, ShortFolderDisplay(currentPackStatus));
        }
        else if (!string.IsNullOrEmpty(docWarn))
        {
            bannerVisible = true;
            bannerIsError = false;
            bannerText = docWarn;
        }
        else
        {
            bannerVisible = false;
            bannerIsError = false;
            bannerText = "";
        }

        btnOpenFolder.Visible = bannerVisible;
        btnRescanGuide.Visible = bannerVisible;
        btnGuideHelp.Visible = bannerVisible;
    }

    static string ShortFolderDisplay(OcrPackStatus status)
    {
        if (status == null) return "ocr\\";
        string path = !string.IsNullOrEmpty(status.PreferredDropFolderPath)
            ? status.PreferredDropFolderPath
            : status.PortableFolderPath;
        if (string.IsNullOrEmpty(path)) return "ocr\\";
        if (path.Length > 38) return "…" + path.Substring(path.Length - 35);
        return path;
    }

    void SyncButtonCaptions()
    {
        btnTranslate.Text = translateBusy ? "…" : ui.OcrTranslateBtn;
        btnOpenFolder.Text = ui.OcrOpenFolderBtn;
        btnRescanGuide.Text = ui.OcrRescanBtn;
        btnGuideHelp.Text = "?";
        btnCopyAll.Text = copiedAllActive ? ("✓ " + ui.CopiedShort) : ui.OcrCopyAllBtn;
        btnCopyAll.IsSuccess = copiedAllActive;
        btnPinNote.Text = ui.OcrPinNoteBtn;
        btnClose.Text = ui.OcrCloseBtn;

        bool hasText = currentDoc != null && currentDoc.HasText;
        bool hasEditableText = !rtbShowingPlaceholder && !string.IsNullOrWhiteSpace(rtb.Text);
        btnCopyAll.Enabled = hasText || hasEditableText;
        btnPinNote.Enabled = hasText || hasEditableText;
        btnTranslate.Enabled = hasText && !translateBusy;
    }

    void RebuildFonts()
    {
        string fam = (ui != null && !string.IsNullOrEmpty(ui.FontFamily)) ? ui.FontFamily : "Segoe UI";
        if (fEditor != null && string.Equals(fam, lastFontFamily, StringComparison.Ordinal) && Math.Abs(dpi - lastFontDpi) < 0.001f)
            return;

        Font nfTitle = new Font(fam, 15f * dpi, FontStyle.Bold, GraphicsUnit.Pixel);
        Font nfChip = new Font(fam, 11f * dpi, FontStyle.Bold, GraphicsUnit.Pixel);
        Font nfMeta = new Font(fam, 11.5f * dpi, FontStyle.Regular, GraphicsUnit.Pixel);
        Font nfBanner = new Font(fam, 11.5f * dpi, FontStyle.Regular, GraphicsUnit.Pixel);
        Font nfEditor = new Font(fam, 13.5f * dpi, FontStyle.Regular, GraphicsUnit.Pixel);
        Font nfBtn = new Font(fam, 12.5f * dpi, FontStyle.Bold, GraphicsUnit.Pixel);
        Font nfBtnSub = new Font(fam, 11.5f * dpi, FontStyle.Regular, GraphicsUnit.Pixel);

        // Assign new fonts to every child control BEFORE disposing previous Font handles so WinForms never keeps a disposed Font!
        rtb.Font = nfEditor;
        btnTranslate.Font = nfBtnSub;
        btnOpenFolder.Font = nfBtnSub;
        btnRescanGuide.Font = nfBtnSub;
        btnGuideHelp.Font = nfBtn;
        btnCopyAll.Font = nfBtn;
        btnPinNote.Font = nfBtnSub;
        btnClose.Font = nfBtnSub;

        DisposeFont(ref fTitle);
        DisposeFont(ref fChip);
        DisposeFont(ref fMeta);
        DisposeFont(ref fBanner);
        DisposeFont(ref fEditor);
        DisposeFont(ref fBtn);
        DisposeFont(ref fBtnSub);

        fTitle = nfTitle;
        fChip = nfChip;
        fMeta = nfMeta;
        fBanner = nfBanner;
        fEditor = nfEditor;
        fBtn = nfBtn;
        fBtnSub = nfBtnSub;
        lastFontFamily = fam;
        lastFontDpi = dpi;
    }

    static void DisposeFont(ref Font f)
    {
        if (f != null) { f.Dispose(); f = null; }
    }

    Color ResolveEditorWellBg()
    {
        return palette.IsDark ? Color.FromArgb(255, 24, 23, 31) : Color.White;
    }

    void ApplyVisualTheme()
    {
        BackColor = palette.PanelBg;
        ForeColor = palette.TextPrimary;
        Color wellBg = ResolveEditorWellBg();
        rtbHost.BackColor = wellBg;
        rtb.BackColor = wellBg;
        rtb.ForeColor = rtbShowingPlaceholder ? palette.TextMuted : palette.TextPrimary;

        btnTranslate.ApplyTheme(palette, dpi);
        btnOpenFolder.ApplyTheme(palette, dpi);
        btnRescanGuide.ApplyTheme(palette, dpi);
        btnGuideHelp.ApplyTheme(palette, dpi);
        btnCopyAll.ApplyTheme(palette, dpi);
        btnPinNote.ApplyTheme(palette, dpi);
        btnClose.ApplyTheme(palette, dpi);
        rtbHost.Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChildren();
        Invalidate();
    }

    void LayoutChildren()
    {
        if (langBar == null || rtbHost == null || btnCopyAll == null) return;
        int pad = S(16);
        int innerW = Math.Max(S(200), Width - pad * 2);
        int y = S(14);

        // 1. Header row (Title + compact Tier status chip with guaranteed room for full title)
        headerRect = new Rectangle(pad, y, innerW, S(26));
        string chipText = GetBackendChipText();
        Size chipSz = TextRenderer.MeasureText(chipText, fChip, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        int maxChipW = Math.Max(S(88), (int)Math.Round(innerW * 0.42f));
        int chipW = Math.Min(maxChipW, chipSz.Width + S(16));
        chipRect = new Rectangle(pad + innerW - chipW, y + S(2), chipW, S(22));
        y += S(34);

        // 2. Language Segmented Bar
        langBar.Bounds = new Rectangle(pad, y, innerW, S(32));
        y += S(40);

        // 3. Meta + Translate action row
        int transW = S(86);
        metaRect = new Rectangle(pad, y, innerW - transW - S(8), S(28));
        btnTranslate.Bounds = new Rectangle(pad + innerW - transW, y, transW, S(28));
        y += S(36);

        // 4. Optional Manual Tier 2 Companion Folder Banner
        if (bannerVisible)
        {
            Size textSz = TextRenderer.MeasureText(bannerText, fBanner, new Size(innerW - S(20), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            int textH = Math.Max(S(30), Math.Min(S(84), textSz.Height + S(6)));
            int btnH = S(28);
            int cardH = S(10) + textH + S(10) + btnH + S(10);
            bannerRect = new Rectangle(pad, y, innerW, cardH);

            int btnY = y + S(10) + textH + S(10);
            int helpW = S(28);
            int gap = S(6);
            int availBtnW = innerW - S(20) - helpW - gap * 2;
            int openW = (int)Math.Round(availBtnW * 0.56f);
            int rescanW = Math.Max(S(68), availBtnW - openW);

            btnOpenFolder.Bounds = new Rectangle(pad + S(10), btnY, openW, btnH);
            btnRescanGuide.Bounds = new Rectangle(btnOpenFolder.Right + gap, btnY, rescanW, btnH);
            btnGuideHelp.Bounds = new Rectangle(btnRescanGuide.Right + gap, btnY, helpW, btnH);

            y += cardH + S(12);
        }
        else
        {
            bannerRect = Rectangle.Empty;
        }

        // 5. Footer action buttons (Primary Copy All + Secondary Pin Note + Close)
        int footerH = S(36);
        int footerY = Math.Max(y + S(80), Height - pad - footerH);
        int gapF = S(8);
        int closeW = S(68);
        int pinW = S(102);
        int copyW = Math.Max(S(100), innerW - closeW - pinW - gapF * 2);

        btnCopyAll.Bounds = new Rectangle(pad, footerY, copyW, footerH);
        btnPinNote.Bounds = new Rectangle(btnCopyAll.Right + gapF, footerY, pinW, footerH);
        btnClose.Bounds = new Rectangle(btnPinNote.Right + gapF, footerY, closeW, footerH);

        // 6. RichTextBox editor card occupies all remaining vertical space
        int rtbH = Math.Max(S(64), footerY - S(12) - y);
        rtbHost.Bounds = new Rectangle(pad, y, innerW, rtbH);
        int rPad = S(10);
        rtb.Bounds = new Rectangle(rPad, rPad, Math.Max(32, rtbHost.Width - rPad * 2), Math.Max(32, rtbHost.Height - rPad * 2));
    }

    string GetBackendChipText()
    {
        if (currentDoc != null && currentDoc.TierUsed == OcrTierKind.Tier2NeuralOffline)
            return ui.OcrTier2ChipShort;
        if (currentPackStatus != null && currentPackStatus.IsInstalled)
            return ui.OcrTier2ChipShort;
        return ui.OcrTier1ChipShort;
    }

    string GetMetaSummaryText()
    {
        if (currentDoc == null) return "";
        int lines = (currentDoc.Lines != null) ? currentDoc.Lines.Count : 0;
        int words = 0;
        if (currentDoc.Lines != null)
        {
            for (int i = 0; i < currentDoc.Lines.Count; i++)
                if (currentDoc.Lines[i].Words != null) words += currentDoc.Lines[i].Words.Count;
        }
        string langTag = !string.IsNullOrEmpty(currentDoc.DetectedLanguageTag) ? (" · " + currentDoc.DetectedLanguageTag) : "";
        return string.Format(CultureInfo.InvariantCulture, "{0} L · {1} W · {2} ms{3}", lines, words, currentDoc.ElapsedMs, langTag);
    }

    void OnRtbHostPaint(object sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF r = new RectangleF(0.5f, 0.5f, rtbHost.Width - 1f, rtbHost.Height - 1f);
        using (GraphicsPath gp = OcrUiGfx.RoundedRect(r, 8f * dpi))
        using (SolidBrush br = new SolidBrush(ResolveEditorWellBg()))
        using (Pen pen = new Pen(palette.PanelBorder, 1f))
        {
            g.FillPath(br, gp);
            g.DrawPath(pen, gp);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (SolidBrush brBg = new SolidBrush(palette.PanelBg))
            g.FillRectangle(brBg, ClientRectangle);

        // Left hairline separator
        using (Pen sep = new Pen(palette.PanelBorder, 1f))
            g.DrawLine(sep, 0, 0, 0, Height);

        // Title
        Rectangle titleClip = new Rectangle(headerRect.X, headerRect.Y, Math.Max(40, chipRect.Left - headerRect.X - S(8)), headerRect.Height);
        TextRenderer.DrawText(g, ui.OcrPanelTitle, fTitle, titleClip, palette.TextPrimary, OcrUiGfx.Opaque(palette.PanelBg),
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

        // Tier status chip
        bool isTier2 = (currentDoc != null && currentDoc.TierUsed == OcrTierKind.Tier2NeuralOffline)
            || (currentPackStatus != null && currentPackStatus.IsInstalled);
        Color chipBg = isTier2 ? palette.SuccessBg : palette.PanelSubtleBg;
        Color chipFg = isTier2 ? palette.SuccessText : palette.TextMuted;
        using (GraphicsPath gpChip = OcrUiGfx.RoundedRect(chipRect, chipRect.Height * 0.5f))
        using (SolidBrush brChip = new SolidBrush(chipBg))
        using (Pen pChip = new Pen(isTier2 ? Color.FromArgb(90, chipFg) : palette.PanelBorder, 1f))
        {
            g.FillPath(brChip, gpChip);
            g.DrawPath(pChip, gpChip);
        }
        Rectangle chipTextClip = new Rectangle(chipRect.X + S(4), chipRect.Y, Math.Max(16, chipRect.Width - S(8)), chipRect.Height);
        TextRenderer.DrawText(g, GetBackendChipText(), fChip, chipTextClip, chipFg, OcrUiGfx.Opaque(chipBg),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Meta line
        TextRenderer.DrawText(g, GetMetaSummaryText(), fMeta, metaRect, palette.TextMuted, OcrUiGfx.Opaque(palette.PanelBg),
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

        // Optional Manual Tier 2 Companion Folder Banner Card
        if (bannerVisible && !bannerRect.IsEmpty)
        {
            Color cardBg = bannerIsError ? palette.WarningBg : (currentLangMode == OcrLangMode.Vietnamese ? palette.WarningBg : palette.PanelSubtleBg);
            Color cardBorder = bannerIsError ? palette.DangerText : (currentLangMode == OcrLangMode.Vietnamese ? palette.WarningBorder : palette.PanelBorder);
            Color cardFg = bannerIsError ? palette.DangerText : (currentLangMode == OcrLangMode.Vietnamese ? palette.WarningText : palette.TextMuted);

            using (GraphicsPath gpCard = OcrUiGfx.RoundedRect(bannerRect, 8f * dpi))
            using (SolidBrush brCard = new SolidBrush(cardBg))
            using (Pen pCard = new Pen(cardBorder, 1f))
            {
                g.FillPath(brCard, gpCard);
                g.DrawPath(pCard, gpCard);
            }

            Rectangle textBounds = new Rectangle(
                bannerRect.X + S(10),
                bannerRect.Y + S(9),
                bannerRect.Width - S(20),
                Math.Max(S(24), btnOpenFolder.Top - bannerRect.Y - S(15)));
            TextRenderer.DrawText(g, bannerText, fBanner, textBounds, cardFg, OcrUiGfx.Opaque(cardBg),
                TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
        }
    }

    int S(float v) { return (int)Math.Round(v * dpi); }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            copiedResetTimer.Dispose();
            DisposeFont(ref fTitle);
            DisposeFont(ref fChip);
            DisposeFont(ref fMeta);
            DisposeFont(ref fBanner);
            DisposeFont(ref fEditor);
            DisposeFont(ref fBtn);
            DisposeFont(ref fBtnSub);
        }
    }
}

sealed class OcrLangSegmentedControl : Control
{
    OcrLangMode selected = OcrLangMode.Auto;
    SnipThemePalette palette;
    SnipUiStrings ui;
    float dpi = 1f;
    Font fSeg;
    string lastSegFam = "";
    float lastSegDpi = -1f;
    int hoverIdx = -1;
    readonly RectangleF[] segRects = new RectangleF[4];

    public event Action<OcrLangMode> SelectedModeChanged;

    public OcrLangSegmentedControl()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        palette = SnipThemePalette.Create(false, 0);
        ui = SnipUiStrings.ForLang(0);
        RebuildFont();
    }

    public void Configure(OcrLangMode mode, SnipUiStrings strings, SnipThemePalette pal, float scaleDpi)
    {
        selected = mode;
        ui = strings ?? ui;
        palette = pal ?? palette;
        dpi = Math.Max(1f, Math.Min(2.5f, scaleDpi));
        RebuildFont();
        Invalidate();
    }

    public void SetSelectedMode(OcrLangMode mode)
    {
        selected = mode;
        Invalidate();
    }

    void RebuildFont()
    {
        string fam = (ui != null && !string.IsNullOrEmpty(ui.FontFamily)) ? ui.FontFamily : "Segoe UI";
        if (fSeg != null && string.Equals(fam, lastSegFam, StringComparison.Ordinal) && Math.Abs(dpi - lastSegDpi) < 0.001f)
            return;
        Font next = new Font(fam, 11.5f * dpi, FontStyle.Bold, GraphicsUnit.Pixel);
        Font prev = fSeg;
        fSeg = next;
        lastSegFam = fam;
        lastSegDpi = dpi;
        if (prev != null) prev.Dispose();
    }

    void ComputeSegmentRects()
    {
        float pad = 3f * dpi;
        float availW = Math.Max(16f, Width - pad * 2f);
        float segH = Math.Max(8f, Height - pad * 2f);
        string[] labels = { ui.OcrLangAuto, ui.OcrLangVietnamese, ui.OcrLangChinese, ui.OcrLangEnglish };
        float[] weights = new float[4];
        float totalWeight = 0f;
        for (int i = 0; i < 4; i++)
        {
            Size sz = TextRenderer.MeasureText(labels[i], fSeg, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            weights[i] = Math.Max(34f * dpi, sz.Width + 14f * dpi);
            totalWeight += weights[i];
        }
        float curX = pad;
        for (int i = 0; i < 4; i++)
        {
            float w = (i == 3) ? Math.Max(8f, pad + availW - curX) : (availW * (weights[i] / Math.Max(1f, totalWeight)));
            segRects[i] = new RectangleF(curX, pad, w, segH);
            curX += w;
        }
    }

    int IndexAt(int x)
    {
        if (Width <= 4) return -1;
        ComputeSegmentRects();
        for (int i = 0; i < 4; i++)
            if (x >= segRects[i].Left && x <= segRects[i].Right) return i;
        return Math.Max(0, Math.Min(3, (int)((x * 4L) / Width)));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int idx = IndexAt(e.X);
        if (idx != hoverIdx) { hoverIdx = idx; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverIdx != -1) { hoverIdx = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        int idx = IndexAt(e.X);
        if (idx < 0 || idx > 3) return;
        OcrLangMode next = (OcrLangMode)idx;
        if (next != selected)
        {
            selected = next;
            Invalidate();
            Action<OcrLangMode> h = SelectedModeChanged;
            if (h != null) h(selected);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        RectangleF track = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        float rOut = 8f * dpi;
        float pad = 3f * dpi;
        float rIn = Math.Max(3f, rOut - pad);

        using (GraphicsPath gpTrack = OcrUiGfx.RoundedRect(track, rOut))
        using (SolidBrush brTrack = new SolidBrush(palette.PanelSubtleBg))
        using (Pen pTrack = new Pen(palette.PanelBorder, 1f))
        {
            g.FillPath(brTrack, gpTrack);
            g.DrawPath(pTrack, gpTrack);
        }

        string[] labels = { ui.OcrLangAuto, ui.OcrLangVietnamese, ui.OcrLangChinese, ui.OcrLangEnglish };
        ComputeSegmentRects();

        for (int i = 0; i < 4; i++)
        {
            RectangleF segRect = segRects[i];
            bool isSel = ((int)selected == i);
            bool isHov = (hoverIdx == i && !isSel);

            if (isSel)
            {
                using (GraphicsPath gpSel = OcrUiGfx.RoundedRect(segRect, rIn))
                using (SolidBrush brSel = new SolidBrush(palette.PanelBg))
                using (Pen pSel = new Pen(palette.ActiveBorder, 1f))
                {
                    g.FillPath(brSel, gpSel);
                    g.DrawPath(pSel, gpSel);
                }
            }
            else if (isHov)
            {
                using (GraphicsPath gpHov = OcrUiGfx.RoundedRect(segRect, rIn))
                using (SolidBrush brHov = new SolidBrush(palette.BtnHoverBg))
                    g.FillPath(brHov, gpHov);
            }

            Color segBg = isSel ? palette.PanelBg : (isHov ? palette.BtnHoverBg : palette.PanelSubtleBg);
            Color fg = isSel ? palette.ActiveIcon : palette.TextMuted;
            TextRenderer.DrawText(g, labels[i], fSeg, Rectangle.Round(segRect), fg, OcrUiGfx.Opaque(segBg),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && fSeg != null) fSeg.Dispose();
    }
}

sealed class OcrRoundedButton : Control
{
    SnipThemePalette palette;
    float dpi = 1f;
    bool hovered;
    bool pressed;

    public bool IsPrimary { get; set; }
    public bool IsToggled { get; set; }
    public bool IsSuccess { get; set; }

    public OcrRoundedButton()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        palette = SnipThemePalette.Create(false, 0);
    }

    public void ApplyTheme(SnipThemePalette pal, float scaleDpi)
    {
        palette = pal ?? palette;
        dpi = Math.Max(1f, Math.Min(2.5f, scaleDpi));
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            OnClick(EventArgs.Empty);
            e.Handled = true;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float inset = pressed ? 0.8f * dpi : 0.5f;
        RectangleF r = new RectangleF(inset, inset, Width - inset * 2f, Height - inset * 2f);
        float rad = 7f * dpi;

        Color bg, border, fg;
        if (!Enabled)
        {
            bg = palette.PanelSubtleBg;
            border = palette.PanelBorder;
            fg = palette.IconDisabled;
        }
        else if (IsSuccess)
        {
            bg = palette.SuccessBg;
            border = Color.FromArgb(120, palette.SuccessText);
            fg = palette.SuccessText;
        }
        else if (IsPrimary)
        {
            Color pFill = OcrUiGfx.PrimaryFill(palette);
            bg = pressed ? OcrUiGfx.Darken(pFill, 0.14f) : (hovered ? OcrUiGfx.Darken(pFill, 0.06f) : pFill);
            border = bg;
            fg = OcrUiGfx.PrimaryText(palette);
        }
        else if (IsToggled)
        {
            bg = palette.ActiveBg;
            border = palette.ActiveBorder;
            fg = palette.ActiveIcon;
        }
        else
        {
            bg = pressed ? palette.BtnPressedBg : (hovered ? palette.BtnHoverBg : palette.PanelSubtleBg);
            border = palette.PanelBorder;
            fg = palette.TextPrimary;
        }

        using (GraphicsPath gp = OcrUiGfx.RoundedRect(r, rad))
        using (SolidBrush br = new SolidBrush(bg))
        using (Pen p = new Pen(border, 1f))
        {
            g.FillPath(br, gp);
            g.DrawPath(p, gp);
        }

        TextRenderer.DrawText(g, Text ?? "", Font, Rectangle.Round(r), fg, OcrUiGfx.Opaque(bg),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

sealed class OcrPackGuideDialog : Form
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    readonly Font fTitle, fBody, fMono, fBtn;
    readonly bool isDarkTheme;

    public OcrPackGuideDialog(
        OcrPackStatus status,
        int uiLangId,
        SnipThemePalette pal,
        float dpi,
        Action onOpenFolder,
        Func<OcrPackStatus> onRescan)
    {
        float d = Math.Max(1f, Math.Min(2.5f, dpi));
        SnipUiStrings ui = SnipUiStrings.ForLang(uiLangId);
        OcrPackStatus st = status ?? OcrPackStatus.CreateDefaultPaths();
        isDarkTheme = pal != null && pal.IsDark;

        Text = ui.OcrTier2Badge;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = pal.PanelBg;
        ForeColor = pal.TextPrimary;

        fTitle = new Font(ui.FontFamily, 14.5f * d, FontStyle.Bold, GraphicsUnit.Pixel);
        fBody = new Font(ui.FontFamily, 12f * d, FontStyle.Regular, GraphicsUnit.Pixel);
        fMono = new Font("Consolas", 11.5f * d, FontStyle.Regular, GraphicsUnit.Pixel);
        fBtn = new Font(ui.FontFamily, 12f * d, FontStyle.Bold, GraphicsUnit.Pixel);

        int pad = S(18, d);
        int dlgW = S(540, d);
        int innerW = dlgW - pad * 2;

        Size descMeasure = TextRenderer.MeasureText(
            ui.OcrPackGuideBody,
            fBody,
            new Size(innerW, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        int descH = Math.Max(S(46, d), descMeasure.Height + S(12, d));
        int boxY = S(44, d) + descH + S(8, d);
        int boxH = S(236, d);
        int btnY = boxY + boxH + S(12, d);
        int btnH = S(32, d);
        ClientSize = new Size(dlgW, btnY + btnH + S(14, d));

        Label lblTitle = new Label
        {
            Text = ui.OcrTier2Badge,
            UseMnemonic = false,
            Font = fTitle,
            ForeColor = pal.TextPrimary,
            BackColor = Color.Transparent,
            Bounds = new Rectangle(pad, S(14, d), innerW, S(24, d))
        };

        Label lblDesc = new Label
        {
            Text = ui.OcrPackGuideBody,
            UseMnemonic = false,
            Font = fBody,
            ForeColor = pal.TextMuted,
            BackColor = Color.Transparent,
            Bounds = new Rectangle(pad, S(42, d), innerW, descH)
        };

        RichTextBox box = new RichTextBox
        {
            ReadOnly = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = pal.PanelSubtleBg,
            ForeColor = pal.TextPrimary,
            Font = fMono,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            LanguageOption = RichTextBoxLanguageOptions.AutoFont | RichTextBoxLanguageOptions.DualFont,
            Bounds = new Rectangle(pad, boxY, innerW, boxH),
            Text = BuildGuideDetails(st, ui)
        };

        OcrRoundedButton btnOpen = new OcrRoundedButton { Text = ui.OcrOpenFolderBtn, Font = fBtn, IsPrimary = true, Bounds = new Rectangle(pad, btnY, S(162, d), btnH) };
        btnOpen.ApplyTheme(pal, d);
        btnOpen.Click += delegate { if (onOpenFolder != null) onOpenFolder(); };

        OcrRoundedButton btnScan = new OcrRoundedButton { Text = ui.OcrRescanBtn, Font = fBtn, IsPrimary = false, Bounds = new Rectangle(btnOpen.Right + S(10, d), btnY, S(144, d), btnH) };
        btnScan.ApplyTheme(pal, d);
        btnScan.Click += delegate
        {
            if (onRescan != null)
            {
                OcrPackStatus next = onRescan();
                if (next != null)
                {
                    box.Text = BuildGuideDetails(next, ui);
                    if (next.IsInstalled)
                    {
                        DialogResult = DialogResult.OK;
                        Close();
                    }
                }
            }
        };

        OcrRoundedButton btnClose = new OcrRoundedButton { Text = ui.OcrCloseBtn, Font = fBody, IsPrimary = false, Bounds = new Rectangle(ClientSize.Width - pad - S(86, d), btnY, S(86, d), btnH) };
        btnClose.ApplyTheme(pal, d);
        btnClose.Click += delegate { Close(); };

        Controls.AddRange(new Control[] { lblTitle, lblDesc, box, btnOpen, btnScan, btnClose });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int dark = isDarkTheme ? 1 : 0;
            if (DwmSetWindowAttribute(Handle, 20, ref dark, 4) != 0)
                DwmSetWindowAttribute(Handle, 19, ref dark, 4);
        }
        catch (Exception) { }
    }

    static string BuildGuideDetails(OcrPackStatus st, SnipUiStrings ui)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine(ui.OcrGuideHeaderFolders);
        sb.AppendLine("  1. " + st.PortableFolderPath);
        sb.AppendLine("  2. " + st.LocalAppDataFolderPath);
        sb.AppendLine();
        sb.AppendLine(ui.OcrGuideHeaderOnnx);
        sb.AppendLine("  - onnxruntime.dll (x64, ORT API >= 10)");
        sb.AppendLine("  - ch_PP-OCRv4_det_infer.onnx");
        sb.AppendLine("  - latin_g2.onnx (or itext-EasyOCR-latin_g2.onnx) + latin_g2_dict.txt");
        sb.AppendLine("  - ch_PP-OCRv4_rec_infer.onnx + ppocr_keys_v1.txt");
        sb.AppendLine();
        sb.AppendLine(ui.OcrGuideHeaderTess);
        sb.AppendLine("  - tesseract50.dll (or libtesseract-5.dll)");
        sb.AppendLine("  - tessdata\\vie.traineddata (optional: chi_sim, chi_tra, eng)");
        if (!string.IsNullOrEmpty(st.IntegrityError))
        {
            sb.AppendLine();
            sb.AppendLine(ui.OcrGuideHeaderIntegrity + " " + st.IntegrityError);
        }
        if (st.MissingFiles != null && st.MissingFiles.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(ui.OcrGuideHeaderMissing + " " + string.Join(", ", st.MissingFiles.ToArray()));
        }
        return OcrPostProcessor.NormalizeUnicode(sb.ToString());
    }

    static int S(float v, float dpi) { return (int)Math.Round(v * dpi); }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            fTitle.Dispose();
            fBody.Dispose();
            fMono.Dispose();
            fBtn.Dispose();
        }
    }
}

public sealed class OcrInteractiveForm : Form
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    readonly Bitmap ownedSourceImage;
    readonly OcrImageOverlayLayer canvas;
    readonly OcrSidePanel sidePanel;

    readonly OcrCoordinator coordinator;
    readonly Action<OcrLangMode> onLanguageChanged;
    readonly Action<OcrDocumentResult, Action<OcrDocumentResult, string>> onTranslateRequested;
    readonly Action<string> onPinStickyNote;
    readonly Action onOpenOcrFolder;
    readonly Func<OcrPackStatus> onRescanOcrPack;
    readonly Action<OcrTranslationConfig> onSaveTranslationConfig;
    readonly int[] formTranslateSeqSlot = new int[1];

    OcrTranslationConfig translationConfig;
    OcrDocumentResult currentResult;
    OcrPackStatus packStatus;
    OcrLangMode currentLangMode;
    SnipThemePalette palette;
    SnipUiStrings ui;
    int uiLangId;
    bool isDarkTheme;
    int studioTheme;
    float dpi;
    bool translateOverlayActive;

    public OcrInteractiveForm(
        Bitmap sourceImage,
        OcrDocumentResult initialResult,
        OcrLangMode initialLangMode,
        int uiLangId,
        bool isDarkTheme,
        int studioTheme,
        float dpi,
        OcrPackStatus packStatus = null,
        bool autoCopyOnOpen = false,
        Action<OcrLangMode> onLanguageChanged = null,
        Action<OcrDocumentResult, Action<OcrDocumentResult, string>> onTranslateRequested = null,
        Action<string> onPinStickyNote = null,
        Action onOpenOcrFolder = null,
        Func<OcrPackStatus> onRescanOcrPack = null,
        OcrTranslationConfig translationConfig = null,
        Action<OcrTranslationConfig> onSaveTranslationConfig = null,
        OcrCoordinator coordinator = null)
    {
        if (sourceImage == null) throw new ArgumentNullException("sourceImage");
        ownedSourceImage = (Bitmap)sourceImage.Clone();
        this.coordinator = coordinator;
        this.onLanguageChanged = onLanguageChanged;
        this.onTranslateRequested = onTranslateRequested;
        this.onPinStickyNote = onPinStickyNote;
        this.onOpenOcrFolder = onOpenOcrFolder;
        this.onRescanOcrPack = onRescanOcrPack;
        this.onSaveTranslationConfig = onSaveTranslationConfig;
        this.translationConfig = translationConfig != null ? translationConfig.Clone() : new OcrTranslationConfig { TargetLangCode = OcrTranslationConfig.DefaultTargetForUiLang(uiLangId) };

        this.uiLangId = uiLangId;
        this.isDarkTheme = isDarkTheme;
        this.studioTheme = studioTheme;
        this.dpi = Math.Max(1f, Math.Min(2.5f, dpi));
        this.currentLangMode = initialLangMode;
        this.currentResult = initialResult;
        this.packStatus = packStatus ?? (coordinator != null ? coordinator.GetPackStatus() : OcrPackStatus.CreateDefaultPaths());
        this.ui = SnipUiStrings.ForLang(uiLangId);
        this.palette = SnipThemePalette.Create(isDarkTheme, studioTheme);

        Text = ui.OcrPanelTitle;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        KeyPreview = true;
        TopMost = true;
        BackColor = palette.PanelBg;
        ForeColor = palette.TextPrimary;

        int sideW = S(372);
        int leftW = Math.Max(S(460), Math.Min(S(780), (int)Math.Round(ownedSourceImage.Width * 1.1f) + S(48)));
        int winH = Math.Max(S(500), Math.Min(S(760), (int)Math.Round(ownedSourceImage.Height * 1.15f) + S(72)));
        ClientSize = new Size(leftW + sideW, winH);
        MinimumSize = new Size(S(700), S(440));

        canvas = new OcrImageOverlayLayer();
        sidePanel = new OcrSidePanel();

        canvas.Configure(ownedSourceImage, initialResult, palette, ui, this.dpi);
        sidePanel.Configure(initialLangMode, uiLangId, palette, this.dpi, this.packStatus);
        if (initialResult != null)
            sidePanel.ApplyDocument(initialResult, this.packStatus);

        WireEvents();
        Controls.Add(canvas);
        Controls.Add(sidePanel);
        LayoutPanes();

        // Decision 2A: NEVER silently overwrite Clipboard on open unless autoCopyOnOpen == true
        if (autoCopyOnOpen && initialResult != null && initialResult.HasText)
        {
            TryCopyToClipboard(initialResult.FullText);
            sidePanel.FlashCopiedAll();
        }
    }

    public OcrImageOverlayLayer CanvasLayer { get { return canvas; } }
    public OcrSidePanel SidePanelControl { get { return sidePanel; } }

    void WireEvents()
    {
        canvas.CopySelectionRequested += delegate(string sel)
        {
            TryCopyToClipboard(sel);
        };

        canvas.TranslateRequested += delegate
        {
            TriggerTranslateFlow();
        };

        sidePanel.LanguageModeChanged += delegate(OcrLangMode mode)
        {
            currentLangMode = mode;
            translateOverlayActive = false;
            canvas.ShowTranslationOverlay = false;
            sidePanel.SetTranslateState(false, false, null);

            if (onLanguageChanged != null)
            {
                SetScanning(true);
                onLanguageChanged(mode);
            }
            else if (coordinator != null)
            {
                SetScanning(true);
                Bitmap clone = (Bitmap)ownedSourceImage.Clone();
                coordinator.RecognizeAsync(clone, mode, delegate(OcrDocumentResult res)
                {
                    ApplyResult(res, coordinator.GetPackStatus());
                }, this);
            }
        };

        sidePanel.TranslateClicked += delegate
        {
            if (translateOverlayActive)
            {
                translateOverlayActive = false;
                canvas.ShowTranslationOverlay = false;
                sidePanel.SetTranslateState(false, false, null);
                return;
            }
            TriggerTranslateFlow();
        };

        sidePanel.CopyAllClicked += delegate
        {
            string txt = sidePanel.GetCurrentEditorText();
            if (!string.IsNullOrEmpty(txt)) TryCopyToClipboard(txt);
        };

        sidePanel.PinStickyNoteClicked += delegate(string noteText)
        {
            if (onPinStickyNote != null && !string.IsNullOrWhiteSpace(noteText))
                onPinStickyNote(noteText);
        };

        sidePanel.CloseClicked += delegate { Close(); };

        sidePanel.OpenOcrFolderClicked += delegate
        {
            if (onOpenOcrFolder != null) onOpenOcrFolder();
            else if (coordinator != null) coordinator.OpenOcrFolder();
            else OcrCoordinator.OpenDefaultOcrFolder();
        };

        sidePanel.RescanOcrPackClicked += delegate
        {
            OcrPackStatus next = InvokeRescan();
            if (next != null && next.IsInstalled)
            {
                // Hot-reload live without restarting MyCursorPet!
                if (onLanguageChanged != null)
                {
                    SetScanning(true);
                    onLanguageChanged(currentLangMode);
                }
                else if (coordinator != null)
                {
                    SetScanning(true);
                    Bitmap clone = (Bitmap)ownedSourceImage.Clone();
                    coordinator.RecognizeAsync(clone, currentLangMode, delegate(OcrDocumentResult res)
                    {
                        ApplyResult(res, next);
                    }, this);
                }
            }
            else
            {
                ShowPackGuideDialog();
            }
        };

        sidePanel.GuideRequested += delegate
        {
            ShowPackGuideDialog();
        };
    }

    OcrPackStatus InvokeRescan()
    {
        OcrPackStatus next = null;
        if (onRescanOcrPack != null) next = onRescanOcrPack();
        else if (coordinator != null) next = coordinator.RescanPack();
        if (next != null)
        {
            packStatus = next;
            sidePanel.UpdatePackStatus(next);
        }
        return next;
    }

    void ShowPackGuideDialog()
    {
        using (OcrPackGuideDialog dlg = new OcrPackGuideDialog(
            packStatus,
            uiLangId,
            palette,
            dpi,
            delegate
            {
                if (onOpenOcrFolder != null) onOpenOcrFolder();
                else if (coordinator != null) coordinator.OpenOcrFolder();
                else OcrCoordinator.OpenDefaultOcrFolder();
            },
            InvokeRescan))
        {
            if (dlg.ShowDialog(this) == DialogResult.OK && packStatus != null && packStatus.IsInstalled)
            {
                if (onLanguageChanged != null)
                {
                    SetScanning(true);
                    onLanguageChanged(currentLangMode);
                }
                else if (coordinator != null)
                {
                    SetScanning(true);
                    Bitmap clone = (Bitmap)ownedSourceImage.Clone();
                    coordinator.RecognizeAsync(clone, currentLangMode, delegate(OcrDocumentResult res)
                    {
                        ApplyResult(res, packStatus);
                    }, this);
                }
            }
        }
    }

    void TriggerTranslateFlow()
    {
        if (currentResult == null || !currentResult.HasText) return;

        // If already translated, just toggle overlay back on
        if (!string.IsNullOrWhiteSpace(currentResult.TranslatedFullText))
        {
            translateOverlayActive = true;
            canvas.SetDocument(currentResult);
            canvas.ShowTranslationOverlay = true;
            sidePanel.SetTranslateState(true, false, null);
            return;
        }

        // Opt-in privacy consent gate (STRICTLY no network call before user clicks Allow & Translate!)
        if (!QuickTranslateClient.CanSendNetworkRequest(translationConfig))
        {
            if (!QuickTranslateClient.EnsureUserConsent(this, translationConfig, uiLangId, palette, dpi))
                return;
            if (onSaveTranslationConfig != null)
                onSaveTranslationConfig(translationConfig.Clone());
        }

        sidePanel.SetTranslateState(false, true, null);

        Action<OcrDocumentResult, string> onDone = delegate(OcrDocumentResult translated, string err)
        {
            if (IsDisposed) return;
            if (translated != null && string.IsNullOrEmpty(err))
            {
                currentResult = translated;
                translateOverlayActive = true;
                canvas.SetDocument(translated);
                canvas.ShowTranslationOverlay = true;
                sidePanel.ApplyDocument(translated, packStatus);
                sidePanel.SetTranslateState(true, false, null);
            }
            else
            {
                translateOverlayActive = false;
                canvas.ShowTranslationOverlay = false;
                sidePanel.SetTranslateState(false, false, err ?? "Unknown error");
            }
        };

        if (onTranslateRequested != null)
            onTranslateRequested(currentResult, onDone);
        else
            QuickTranslateClient.TranslateDocumentAsync(currentResult, translationConfig, uiLangId, onDone, this, formTranslateSeqSlot);
    }

    public void RequestTranslate()
    {
        TriggerTranslateFlow();
    }

    public void SetScanning(bool scanning)
    {
        // A translation still on its way belongs to the text being replaced.
        System.Threading.Interlocked.Increment(ref formTranslateSeqSlot[0]);
        if (scanning) sidePanel.SetTranslateState(false, false, null);
        canvas.IsScanning = scanning;
        sidePanel.SetScanning(scanning);
    }

    public void ApplyResult(OcrDocumentResult result, OcrPackStatus updatedPackStatus = null)
    {
        System.Threading.Interlocked.Increment(ref formTranslateSeqSlot[0]);
        currentResult = result;
        if (updatedPackStatus != null) packStatus = updatedPackStatus;
        canvas.IsScanning = false;
        canvas.SetDocument(result);
        sidePanel.ApplyDocument(result, packStatus);
    }

    public void UpdatePackStatus(OcrPackStatus status)
    {
        packStatus = status ?? packStatus;
        sidePanel.UpdatePackStatus(packStatus);
    }

    public void ApplyTheme(bool dark, int theme)
    {
        isDarkTheme = dark;
        studioTheme = theme;
        palette = SnipThemePalette.Create(dark, theme);
        BackColor = palette.PanelBg;
        ForeColor = palette.TextPrimary;
        canvas.ApplyTheme(palette, ui, dpi);
        sidePanel.ApplyTheme(palette, dpi);
        ApplyDwmTitleBarTheme();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDwmTitleBarTheme();
    }

    void ApplyDwmTitleBarTheme()
    {
        if (!IsHandleCreated) return;
        try
        {
            int dark = isDarkTheme ? 1 : 0;
            if (DwmSetWindowAttribute(Handle, 20, ref dark, 4) != 0)
                DwmSetWindowAttribute(Handle, 19, ref dark, 4);
        }
        catch (Exception) { }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutPanes();
    }

    void LayoutPanes()
    {
        if (canvas == null || sidePanel == null) return;
        int sideW = Math.Min(ClientSize.Width / 2, S(372));
        int leftW = Math.Max(S(240), ClientSize.Width - sideW);
        canvas.Bounds = new Rectangle(0, 0, leftW, ClientSize.Height);
        sidePanel.Bounds = new Rectangle(leftW, 0, ClientSize.Width - leftW, ClientSize.Height);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape)
        {
            Close();
            e.Handled = true;
            return;
        }
        if (e.Control && e.KeyCode == Keys.C)
        {
            if (canvas.HasSelection && !sidePanel.Editor.Focused)
            {
                string sel = canvas.GetSelectedText();
                if (!string.IsNullOrEmpty(sel))
                {
                    TryCopyToClipboard(sel);
                    canvas.FlashCopiedFeedback();
                    e.Handled = true;
                }
            }
            else if (!sidePanel.Editor.Focused)
            {
                string all = sidePanel.GetCurrentEditorText();
                if (!string.IsNullOrEmpty(all))
                {
                    TryCopyToClipboard(all);
                    sidePanel.FlashCopiedAll();
                    e.Handled = true;
                }
            }
            return;
        }
        if (e.Control && e.KeyCode == Keys.A && !sidePanel.Editor.Focused)
        {
            canvas.SelectAllWords();
            e.Handled = true;
            return;
        }
        if (e.Control && !sidePanel.Editor.Focused)
        {
            if (e.KeyCode == Keys.D1) { SwitchLang(OcrLangMode.Auto); e.Handled = true; }
            else if (e.KeyCode == Keys.D2) { SwitchLang(OcrLangMode.Vietnamese); e.Handled = true; }
            else if (e.KeyCode == Keys.D3) { SwitchLang(OcrLangMode.Chinese); e.Handled = true; }
            else if (e.KeyCode == Keys.D4) { SwitchLang(OcrLangMode.English); e.Handled = true; }
        }
        if (e.KeyCode == Keys.Space && translateOverlayActive && !sidePanel.Editor.Focused)
        {
            canvas.IsHoldingOriginal = true;
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.KeyCode == Keys.Space && canvas.IsHoldingOriginal)
        {
            canvas.IsHoldingOriginal = false;
            e.Handled = true;
        }
    }

    void SwitchLang(OcrLangMode mode)
    {
        if (currentLangMode == mode) return;
        // Route Ctrl+1..4 through the exact same path as clicking the segmented bar so translation overlay resets and ocr_lang persists!
        sidePanel.SelectLanguageAndNotify(mode);
    }

    public static void RunUiLifecycleSelfTest()
    {
        // Regression test for P0 OcrSidePanel.RebuildFonts() disposed-font crash at 100% DPI (vi/en) and live theme switch at 125% DPI,
        // plus empty-state Copy/Pin disable check and Ctrl+1..4 language switch translation-overlay reset.
        OcrDocumentResult sampleDoc = new OcrDocumentResult
        {
            RequestId = 1,
            TierUsed = OcrTierKind.Tier1WinRt,
            LanguageMode = OcrLangMode.Auto,
            FullText = "Nguyễn Thị Minh Nguyệt · 你好世界",
            TranslatedFullText = "Translated line"
        };
        using (Bitmap bmp = new Bitmap(240, 120, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp)) g.Clear(Color.FromArgb(24, 24, 34));
            int[] testLangs = { 0, 1, 2, 3, 4, 5 };
            for (int li = 0; li < testLangs.Length; li++)
            {
                using (OcrInteractiveForm f = new OcrInteractiveForm(bmp, sampleDoc, OcrLangMode.Auto, testLangs[li], false, 0, 1.0f))
                {
                    f.CreateControl();
                    using (Bitmap paintCheck = new Bitmap(f.Width, f.Height))
                        f.DrawToBitmap(paintCheck, new Rectangle(0, 0, f.Width, f.Height));
                    IntPtr hf = f.SidePanelControl.Editor.Font.ToHfont();
                    if (hf == IntPtr.Zero) throw new InvalidOperationException("OcrInteractiveForm Editor Font handle invalid at 100% DPI.");
                    DeleteObjectGdi(hf);
                }
            }

            using (OcrInteractiveForm liveThemeForm = new OcrInteractiveForm(bmp, sampleDoc, OcrLangMode.Auto, 0, false, 0, 1.25f))
            {
                liveThemeForm.CreateControl();
                liveThemeForm.ApplyTheme(true, 0);
                liveThemeForm.ApplyTheme(false, 1);
                using (Bitmap paintCheck = new Bitmap(liveThemeForm.Width, liveThemeForm.Height))
                    liveThemeForm.DrawToBitmap(paintCheck, new Rectangle(0, 0, liveThemeForm.Width, liveThemeForm.Height));
                IntPtr hf = liveThemeForm.SidePanelControl.Editor.Font.ToHfont();
                if (hf == IntPtr.Zero) throw new InvalidOperationException("OcrInteractiveForm Editor Font invalid after ApplyTheme.");
                DeleteObjectGdi(hf);
                foreach (Control c in liveThemeForm.SidePanelControl.Controls)
                {
                    if (c is OcrRoundedButton)
                    {
                        IntPtr bh = c.Font.ToHfont();
                        if (bh == IntPtr.Zero) throw new InvalidOperationException("OcrRoundedButton Font invalid after ApplyTheme.");
                        DeleteObjectGdi(bh);
                    }
                }

                // Empty OCR result must NOT allow copying placeholder text
                OcrDocumentResult emptyDoc = new OcrDocumentResult { RequestId = 2, FullText = "" };
                liveThemeForm.ApplyResult(emptyDoc);
                if (!string.IsNullOrEmpty(liveThemeForm.SidePanelControl.GetCurrentEditorText()))
                    throw new InvalidOperationException("Empty OCR placeholder leaked into GetCurrentEditorText.");

                // Ctrl+2 language switch must clear ShowTranslationOverlay and fire LanguageModeChanged
                bool notified = false;
                liveThemeForm.SidePanelControl.LanguageModeChanged += delegate(OcrLangMode m) { if (m == OcrLangMode.Vietnamese) notified = true; };
                liveThemeForm.CanvasLayer.ShowTranslationOverlay = true;
                liveThemeForm.SwitchLang(OcrLangMode.Vietnamese);
                if (liveThemeForm.CanvasLayer.ShowTranslationOverlay || !notified)
                    throw new InvalidOperationException("SwitchLang failed to clear translation overlay or notify persistence.");
            }
        }
    }

    [DllImport("gdi32.dll", EntryPoint = "DeleteObject")]
    static extern bool DeleteObjectGdi(IntPtr hObject);

    static void TryCopyToClipboard(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try { Clipboard.SetText(OcrPostProcessor.NormalizeUnicode(text)); }
        catch (Exception) { }
    }

    int S(float v) { return (int)Math.Round(v * dpi); }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && ownedSourceImage != null)
            ownedSourceImage.Dispose();
    }

    // ===================== HIGH-FIDELITY DEMO SHOWCASE RENDERER =====================

    public static Bitmap RenderDemoShowcase(bool darkMode, float dpi = 1.25f)
    {
        float d = Math.Max(1f, Math.Min(2.5f, dpi));
        SnipThemePalette pal = SnipThemePalette.Create(darkMode, 0);
        SnipUiStrings ui = SnipUiStrings.ForLang(0); // Vietnamese showcase demonstrating full stacked diacritics + CJK

        OcrDocumentResult demoDoc;
        using (Bitmap sampleShot = CreateRealisticMixedScreenshot(out demoDoc))
        {
            int leftW = (int)Math.Round(560f * d);
            int rightW = (int)Math.Round(356f * d);
            int titleH = (int)Math.Round(36f * d);
            int bodyH = (int)Math.Round(496f * d);
            int totalW = leftW + rightW;
            int totalH = titleH + bodyH;

            Bitmap output = new Bitmap(totalW, totalH, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(output))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                // 1. Window Chrome Title Bar
                Color barBg = darkMode ? Color.FromArgb(255, 26, 25, 33) : Color.FromArgb(255, 246, 243, 238);
                using (SolidBrush brBar = new SolidBrush(barBg))
                    g.FillRectangle(brBar, 0, 0, totalW, titleH);
                using (Pen pSep = new Pen(pal.PanelBorder, 1f))
                    g.DrawLine(pSep, 0, titleH - 1, totalW, titleH - 1);

                using (Font fWinTitle = new Font(ui.FontFamily, 12.5f * d, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    Rectangle tRect = new Rectangle((int)(14 * d), 0, totalW - (int)(120 * d), titleH);
                    TextRenderer.DrawText(g, "MyCursorPet — " + ui.OcrPanelTitle, fWinTitle, tRect, pal.TextPrimary, OcrUiGfx.Opaque(barBg),
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }

                // Subtle window controls on top-right
                DrawWindowCaptionIcons(g, totalW, titleH, pal, d);

                // 2. Left Interactive Canvas (uses the REAL OcrImageOverlayLayer renderer!)
                Rectangle leftBounds = new Rectangle(0, titleH, leftW, bodyH);
                using (OcrImageOverlayLayer layer = new OcrImageOverlayLayer())
                {
                    layer.Bounds = leftBounds;
                    layer.Configure(sampleShot, demoDoc, pal, ui, d);
                    // Select mixed Vietnamese + Chinese phrase right on the screenshot
                    layer.SelectWordRange(0, 7);
                    layer.RenderToGraphics(g, leftBounds);
                }

                // 3. Right Side Panel (exact layout tokens + Uniscribe multi-font rendering for crisp Vietnamese & CJK)
                Rectangle rightBounds = new Rectangle(leftW, titleH, rightW, bodyH);
                RenderSidePanelShowcase(g, rightBounds, demoDoc, pal, ui, d);

                // Outer 1px border
                using (Pen outerPen = new Pen(pal.PanelBorder, 1f))
                    g.DrawRectangle(outerPen, 0, 0, totalW - 1, totalH - 1);
            }
            return output;
        }
    }

    static Bitmap CreateRealisticMixedScreenshot(out OcrDocumentResult doc)
    {
        int w = 520, h = 368;
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        doc = new OcrDocumentResult
        {
            RequestId = 1,
            TierUsed = OcrTierKind.Tier1WinRt,
            BackendDisplayName = "Windows OCR (Tier 1)",
            LanguageMode = OcrLangMode.Vietnamese,
            DetectedLanguageTag = "en-US",
            SuggestTier2Pack = true,
            ElapsedMs = 38,
            SourceWidth = w,
            SourceHeight = h
        };

        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            // Realistic dark-mode IDE / chat card (#181820)
            Color cardBg = Color.FromArgb(255, 24, 24, 32);
            Color hdrBg = Color.FromArgb(255, 32, 33, 44);
            g.Clear(cardBg);
            using (SolidBrush brTop = new SolidBrush(hdrBg))
                g.FillRectangle(brTop, 0, 0, w, 34);
            using (Pen pLine = new Pen(Color.FromArgb(255, 48, 50, 66), 1f))
                g.DrawLine(pLine, 0, 34, w, 34);

            // Subtle traffic dots on sample dark IDE header
            using (SolidBrush d1 = new SolidBrush(Color.FromArgb(230, 96, 96))) g.FillEllipse(d1, 14, 12, 10, 10);
            using (SolidBrush d2 = new SolidBrush(Color.FromArgb(236, 186, 76))) g.FillEllipse(d2, 30, 12, 10, 10);
            using (SolidBrush d3 = new SolidBrush(Color.FromArgb(72, 196, 118))) g.FillEllipse(d3, 46, 12, 10, 10);

            using (Font fTab = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                Rectangle tabR = new Rectangle(w - 230, 0, 214, 34);
                TextRenderer.DrawText(g, "ocr_sample_dark.ts", fTab, tabR, Color.FromArgb(154, 160, 182), hdrBg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }

            // Render 6 crisp lines of mixed Vietnamese stacked accents + Simplified Chinese + English and record EXACT word bounding boxes
            var lineSpecs = new[]
            {
                new { Y = 62, FontPx = 19f, Bold = true, Color = Color.FromArgb(242, 244, 248), Tokens = new[] { "Nguyễn", "Thị", "Minh", "Nguyệt", "—", "Hệ", "thống", "OCR" } },
                new { Y = 110, FontPx = 17f, Bold = false, Color = Color.FromArgb(134, 224, 194), Tokens = new[] { "Dấu", "chồng:", "ệ,", "ộ,", "ữ,", "ẳ,", "đ,", "Đ,", "ư,", "ơ" } },
                new { Y = 160, FontPx = 19f, Bold = false, Color = Color.FromArgb(248, 212, 134), Tokens = new[] { "你", "好", "世", "界", "！", "微", "信", "截", "图", "测", "试" } },
                new { Y = 212, FontPx = 17f, Bold = false, Color = Color.FromArgb(148, 196, 250), Tokens = new[] { "WeChat", "4.2", "测", "试", "·", "Zalo", "26.12", "Ngoại", "tuyến" } },
                new { Y = 264, FontPx = 16f, Bold = false, Color = Color.FromArgb(204, 208, 224), Tokens = new[] { "const", "mode", "=", "\"Sẵn", "sàng", "trích", "xuất", "văn", "bản\";" } },
                new { Y = 314, FontPx = 15f, Bold = false, Color = Color.FromArgb(168, 174, 194), Tokens = new[] { "Tier", "2", "folder:", "MyCursorPet\\ocr\\", "(~2", "MB", "core)" } }
            };

            for (int i = 0; i < lineSpecs.Length; i++)
            {
                var spec = lineSpecs[i];
                OcrLineBox line = new OcrLineBox { Confidence = 0.96f };
                float curX = 24f;
                bool hasUnion = false;
                RectangleF union = RectangleF.Empty;

                using (Font f = new Font("Segoe UI", spec.FontPx, spec.Bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    for (int t = 0; t < spec.Tokens.Length; t++)
                    {
                        string tok = spec.Tokens[t];
                        if (t > 0 && OcrPostProcessor.NeedsSpaceBetween(spec.Tokens[t - 1], tok))
                            curX += spec.FontPx * 0.34f;

                        Size sz = TextRenderer.MeasureText(g, tok, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                        TextRenderer.DrawText(g, tok, f, new Point((int)Math.Round(curX), spec.Y), spec.Color, cardBg, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

                        RectangleF wbRect = new RectangleF(curX, spec.Y, sz.Width, sz.Height);
                        line.Words.Add(new OcrWordBox { Text = tok, ImageRect = wbRect, Confidence = 0.96f });
                        if (!hasUnion) { union = wbRect; hasUnion = true; }
                        else union = RectangleF.Union(union, wbRect);

                        curX += sz.Width + (OcrPostProcessor.IsCjkScript(tok[0]) ? 1f : 0f);
                    }
                }

                line.ImageRect = union;
                line.Text = OcrPostProcessor.JoinWords(line.Words);
                doc.Lines.Add(line);
            }
        }

        OcrPostProcessor.NormalizeDocument(doc);
        return bmp;
    }

    static void DrawWindowCaptionIcons(Graphics g, int totalW, int titleH, SnipThemePalette pal, float d)
    {
        int cy = titleH / 2;
        using (Pen p = new Pen(pal.TextMuted, Math.Max(1f, 1.3f * d)))
        {
            // Close X
            int x3 = totalW - (int)(22 * d);
            int r = (int)(4.5f * d);
            g.DrawLine(p, x3 - r, cy - r, x3 + r, cy + r);
            g.DrawLine(p, x3 + r, cy - r, x3 - r, cy + r);
            // Maximize square
            int x2 = totalW - (int)(54 * d);
            g.DrawRectangle(p, x2 - r, cy - r, r * 2, r * 2);
            // Minimize dash
            int x1 = totalW - (int)(86 * d);
            g.DrawLine(p, x1 - r, cy, x1 + r, cy);
        }
    }

    static void RenderSidePanelShowcase(Graphics g, Rectangle bounds, OcrDocumentResult doc, SnipThemePalette pal, SnipUiStrings ui, float d)
    {
        using (SolidBrush brBg = new SolidBrush(pal.PanelBg))
            g.FillRectangle(brBg, bounds);
        using (Pen sep = new Pen(pal.PanelBorder, 1f))
            g.DrawLine(sep, bounds.Left, bounds.Top, bounds.Left, bounds.Bottom);

        int pad = (int)Math.Round(16 * d);
        int x = bounds.X + pad;
        int innerW = bounds.Width - pad * 2;
        int y = bounds.Y + (int)Math.Round(14 * d);

        using (Font fTitle = new Font(ui.FontFamily, 15f * d, FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font fChip = new Font(ui.FontFamily, 11f * d, FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font fSeg = new Font(ui.FontFamily, 11.5f * d, FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font fMeta = new Font(ui.FontFamily, 11.5f * d, FontStyle.Regular, GraphicsUnit.Pixel))
        using (Font fBanner = new Font(ui.FontFamily, 11.5f * d, FontStyle.Regular, GraphicsUnit.Pixel))
        using (Font fEditor = new Font(ui.FontFamily, 13.5f * d, FontStyle.Regular, GraphicsUnit.Pixel))
        using (Font fBtn = new Font(ui.FontFamily, 12.5f * d, FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font fBtnSub = new Font(ui.FontFamily, 11.5f * d, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            // 1. Header + Tier 1 Badge
            Size chipSz = TextRenderer.MeasureText(g, ui.OcrTier1Badge, fChip, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int chipW = chipSz.Width + (int)Math.Round(16 * d);
            Rectangle chipR = new Rectangle(x + innerW - chipW, y + (int)Math.Round(2 * d), chipW, (int)Math.Round(22 * d));

            TextRenderer.DrawText(g, ui.OcrPanelTitle, fTitle, new Rectangle(x, y, chipR.Left - x - (int)(8 * d), (int)(26 * d)), pal.TextPrimary, OcrUiGfx.Opaque(pal.PanelBg),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            using (GraphicsPath gpChip = OcrUiGfx.RoundedRect(chipR, chipR.Height * 0.5f))
            using (SolidBrush brChip = new SolidBrush(pal.PanelSubtleBg))
            using (Pen pChip = new Pen(pal.PanelBorder, 1f))
            {
                g.FillPath(brChip, gpChip);
                g.DrawPath(pChip, gpChip);
            }
            TextRenderer.DrawText(g, ui.OcrTier1Badge, fChip, chipR, pal.TextMuted, OcrUiGfx.Opaque(pal.PanelSubtleBg),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            y += (int)Math.Round(34 * d);

            // 2. Language Segmented Control (Tiếng Việt selected)
            Rectangle segTrack = new Rectangle(x, y, innerW, (int)Math.Round(32 * d));
            using (GraphicsPath gpTr = OcrUiGfx.RoundedRect(segTrack, 8f * d))
            using (SolidBrush brTr = new SolidBrush(pal.PanelSubtleBg))
            using (Pen pTr = new Pen(pal.PanelBorder, 1f))
            {
                g.FillPath(brTr, gpTr);
                g.DrawPath(pTr, gpTr);
            }
            string[] langs = { ui.OcrLangAuto, ui.OcrLangVietnamese, ui.OcrLangChinese, ui.OcrLangEnglish };
            float sPad = 3f * d;
            float segW = (segTrack.Width - sPad * 2f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                RectangleF sr = new RectangleF(segTrack.X + sPad + i * segW, segTrack.Y + sPad, segW, segTrack.Height - sPad * 2f);
                bool active = (i == 1); // Tiếng Việt active
                if (active)
                {
                    using (GraphicsPath gpS = OcrUiGfx.RoundedRect(sr, 5f * d))
                    using (SolidBrush brS = new SolidBrush(pal.PanelBg))
                    using (Pen pS = new Pen(pal.ActiveBorder, 1f))
                    {
                        g.FillPath(brS, gpS);
                        g.DrawPath(pS, gpS);
                    }
                }
                Color segBg = active ? pal.PanelBg : pal.PanelSubtleBg;
                TextRenderer.DrawText(g, langs[i], fSeg, Rectangle.Round(sr), active ? pal.ActiveIcon : pal.TextMuted, OcrUiGfx.Opaque(segBg),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
            y += (int)Math.Round(40 * d);

            // 3. Meta + Opt-in Translate button
            int trW = (int)Math.Round(84 * d);
            Rectangle trRect = new Rectangle(x + innerW - trW, y, trW, (int)Math.Round(28 * d));
            TextRenderer.DrawText(g, "6 L · 48 W · 38 ms · en-US", fMeta, new Rectangle(x, y, innerW - trW - (int)(8 * d), (int)(28 * d)), pal.TextMuted, OcrUiGfx.Opaque(pal.PanelBg),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            DrawStaticButton(g, trRect, ui.OcrTranslateBtn, fBtnSub, pal.PanelSubtleBg, pal.PanelBorder, pal.TextPrimary, 7f * d);
            y += (int)Math.Round(36 * d);

            // 4. Calm Manual Tier 2 Companion Folder Banner Card (dynamic text height with comfortable breathing room)
            Size warnSz = TextRenderer.MeasureText(g, ui.OcrTier2PromptVi, fBanner, new Size(innerW - (int)(20 * d), int.MaxValue), TextFormatFlags.WordBreak);
            int warnH = Math.Max((int)Math.Round(42 * d), warnSz.Height + (int)Math.Round(6 * d));
            int bH = (int)Math.Round(28 * d);
            int cardH = (int)Math.Round(10 * d) + warnH + (int)Math.Round(10 * d) + bH + (int)Math.Round(10 * d);
            Rectangle cardR = new Rectangle(x, y, innerW, cardH);
            using (GraphicsPath gpC = OcrUiGfx.RoundedRect(cardR, 8f * d))
            using (SolidBrush brC = new SolidBrush(pal.WarningBg))
            using (Pen pC = new Pen(pal.WarningBorder, 1f))
            {
                g.FillPath(brC, gpC);
                g.DrawPath(pC, gpC);
            }
            Rectangle warnTextR = new Rectangle(x + (int)(10 * d), y + (int)(10 * d), innerW - (int)(20 * d), warnH);
            TextRenderer.DrawText(g, ui.OcrTier2PromptVi, fBanner, warnTextR, pal.WarningText, OcrUiGfx.Opaque(pal.WarningBg),
                TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);

            int bY = y + (int)Math.Round(10 * d) + warnH + (int)Math.Round(10 * d);
            int helpW = (int)Math.Round(28 * d);
            int gap = (int)Math.Round(6 * d);
            int availW = innerW - (int)(20 * d) - helpW - gap * 2;
            int openW = (int)Math.Round(availW * 0.56f);
            int rescanW = availW - openW;
            Rectangle rOpen = new Rectangle(x + (int)(10 * d), bY, openW, bH);
            Rectangle rRescan = new Rectangle(rOpen.Right + gap, bY, rescanW, bH);
            Rectangle rHelp = new Rectangle(rRescan.Right + gap, bY, helpW, bH);
            DrawStaticButton(g, rOpen, ui.OcrOpenFolderBtn, fBtnSub, pal.PanelBg, pal.WarningBorder, pal.TextPrimary, 6f * d);
            DrawStaticButton(g, rRescan, ui.OcrRescanBtn, fBtnSub, pal.PanelBg, pal.WarningBorder, pal.TextPrimary, 6f * d);
            DrawStaticButton(g, rHelp, "?", fBtn, pal.PanelBg, pal.WarningBorder, pal.TextPrimary, 6f * d);
            y += cardH + (int)Math.Round(12 * d);

            // 5. Footer buttons (1 primary Copy All + Pin Note + Close)
            int footH = (int)Math.Round(36 * d);
            int footY = bounds.Bottom - pad - footH;
            int gapF = (int)Math.Round(8 * d);
            int closeW = (int)Math.Round(68 * d);
            int pinW = (int)Math.Round(102 * d);
            int copyW = innerW - closeW - pinW - gapF * 2;
            Rectangle rCopy = new Rectangle(x, footY, copyW, footH);
            Rectangle rPin = new Rectangle(rCopy.Right + gapF, footY, pinW, footH);
            Rectangle rClose = new Rectangle(rPin.Right + gapF, footY, closeW, footH);

            Color primaryFill = OcrUiGfx.PrimaryFill(pal);
            Color primaryFg = OcrUiGfx.PrimaryText(pal);
            DrawStaticButton(g, rCopy, ui.OcrCopyAllBtn, fBtn, primaryFill, primaryFill, primaryFg, 7f * d);
            DrawStaticButton(g, rPin, ui.OcrPinNoteBtn, fBtnSub, pal.PanelSubtleBg, pal.PanelBorder, pal.TextPrimary, 7f * d);
            DrawStaticButton(g, rClose, ui.OcrCloseBtn, fBtnSub, pal.PanelSubtleBg, pal.PanelBorder, pal.TextPrimary, 7f * d);

            // 6. Editable RichTextBox preview box (crisp multi-font Vietnamese + CJK + English)
            Color edBg = pal.IsDark ? Color.FromArgb(255, 26, 25, 34) : Color.White;
            Rectangle edR = new Rectangle(x, y, innerW, Math.Max((int)(80 * d), footY - (int)(12 * d) - y));
            using (GraphicsPath gpEd = OcrUiGfx.RoundedRect(edR, 8f * d))
            using (SolidBrush brEd = new SolidBrush(edBg))
            using (Pen pEd = new Pen(pal.PanelBorder, 1f))
            {
                g.FillPath(brEd, gpEd);
                g.DrawPath(pEd, gpEd);
            }
            Rectangle edTextR = Rectangle.Inflate(edR, -(int)(10 * d), -(int)(10 * d));
            TextRenderer.DrawText(g, doc.FullText, fEditor, edTextR, pal.TextPrimary, edBg,
                TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
        }
    }

    static void DrawStaticButton(Graphics g, Rectangle r, string text, Font f, Color bg, Color border, Color fg, float radius)
    {
        using (GraphicsPath gp = OcrUiGfx.RoundedRect(r, radius))
        using (SolidBrush br = new SolidBrush(bg))
        using (Pen p = new Pen(border, 1f))
        {
            g.FillPath(br, gp);
            g.DrawPath(p, gp);
        }
        TextRenderer.DrawText(g, text, f, r, fg, OcrUiGfx.Opaque(bg),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

static class OcrUiGfx
{
    public static Color Opaque(Color c)
    {
        return Color.FromArgb(255, c.R, c.G, c.B);
    }

    // DESIGN.md contrast-guaranteed primary button fill (>= 5.1:1 in Light Mode, >= 7.9:1 in Dark Mode)
    public static Color PrimaryFill(SnipThemePalette pal)
    {
        return pal.IsDark ? pal.Accent : pal.ActiveIcon;
    }

    public static Color PrimaryText(SnipThemePalette pal)
    {
        return pal.IsDark ? Color.FromArgb(255, 30, 21, 13) : Color.White;
    }
    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        GraphicsPath gp = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0.5f)
        {
            gp.AddRectangle(r);
            return gp;
        }
        gp.AddArc(r.X, r.Y, d, d, 180f, 90f);
        gp.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
        gp.CloseFigure();
        return gp;
    }

    public static void DrawSoftShadow(Graphics g, RectangleF r, float radius, SnipThemePalette pal)
    {
        DrawShadowLayer(g, new RectangleF(r.X - 3f, r.Y + 4f, r.Width + 6f, r.Height + 6f), radius + 3f, pal.ShadowFar);
        DrawShadowLayer(g, new RectangleF(r.X - 1.5f, r.Y + 2f, r.Width + 3f, r.Height + 3f), radius + 1.5f, pal.ShadowMid);
        DrawShadowLayer(g, new RectangleF(r.X, r.Y + 1f, r.Width, r.Height + 1f), radius, pal.ShadowNear);
    }

    static void DrawShadowLayer(Graphics g, RectangleF r, float radius, Color c)
    {
        using (GraphicsPath gp = RoundedRect(r, radius))
        using (SolidBrush br = new SolidBrush(c))
            g.FillPath(br, gp);
    }

    public static Color Darken(Color c, float amount)
    {
        int r = Math.Max(0, (int)Math.Round(c.R * (1f - amount)));
        int g = Math.Max(0, (int)Math.Round(c.G * (1f - amount)));
        int b = Math.Max(0, (int)Math.Round(c.B * (1f - amount)));
        return Color.FromArgb(c.A, r, g, b);
    }
}
