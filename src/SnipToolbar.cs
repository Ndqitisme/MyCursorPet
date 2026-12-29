using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

// Minimalist Mac/WeChat/Zalo-grade 1-row floating Snip V2 toolbar + contextual Sub-toolbar
// + localized hotkey Tooltip renderer + Light/Dark comparison sheet & self-test.
// Strictly C# 5 compatible (.NET Framework 4.x csc.exe /warn:4 /unsafe).
public static class SnipToolbarRenderer
{
    const float MainBarHeight = 40f;
    const float MainOuterRadius = 10f;
    const float MainPadX = 8f;
    const float MainPadY = 4f;
    const float MainBtnSize = 32f;
    const float MainBtnRadius = 6f; // Parallel to MainOuterRadius (10 - 4 = 6)
    const float MainBtnGap = 4f;
    const float MainIconSize = 18f;
    const float PetPortraitSize = 24f;
    const float MainDividerMargin = 6f;
    const float MainDividerHeight = 18f;

    const float SubBarHeight = 36f;
    const float SubOuterRadius = 9f;
    const float SubPadX = 8f;
    const float SubPadY = 4f;
    const float SubBtnHeight = 28f;
    const float SubBtnRadius = 5f; // Parallel to SubOuterRadius (9 - 4 = 5)
    const float SubVariantWidth = 28f;
    const float SubVariantGap = 3f;
    const float SubIconSize = 16f;
    const float SubDotSlotWidth = 24f;
    const float SubDotGap = 2f;
    const float SubSwatchSlotWidth = 24f;
    const float SubSwatchGap = 2f;
    const float SubTextSizePillW = 26f;
    const float SubDividerMargin = 6f;
    const float SubDividerHeight = 16f;

    const float SelGap = 8f;
    const float SubGap = 6f;
    const float EdgeMargin = 8f;

    const float TooltipHeight = 26f;
    const float TooltipRadius = 6f;

    public static SnipToolbarLayout ComputeLayout(SnipToolbarState state, Rectangle selRect, Rectangle monitorClientRect)
    {
        if (state == null) state = new SnipToolbarState();
        float dpi = ClampDpi(state.Dpi);
        SnipUiStrings str = SnipUiStrings.ForLang(state.LangId);

        Rectangle mon = monitorClientRect;
        if (mon.Width <= 0 || mon.Height <= 0)
            mon = new Rectangle(Math.Min(0, selRect.Left - 200), Math.Min(0, selRect.Top - 200), Math.Max(1280, selRect.Right + 200), Math.Max(720, selRect.Bottom + 200));

        var layout = new SnipToolbarLayout();

        // 1. Measure main bar logical width
        float padX = MainPadX * dpi;
        float padY = MainPadY * dpi;
        float btnSz = MainBtnSize * dpi;
        float btnGap = MainBtnGap * dpi;
        float divSlot = (MainDividerMargin * 2f + 1f) * dpi;

        int smartCount = state.StandaloneEditMode ? 2 : 4;
        float mainW = padX * 2f
            + btnSz                                  // Pet badge toggle
            + divSlot                                // Divider 0
            + (6 * btnSz + 5 * btnGap)               // Group 1: 6 annotations
            + divSlot                                // Divider 1
            + (smartCount * btnSz + (smartCount - 1) * btnGap) // Group 2: Smart/Capture
            + divSlot                                // Divider 2
            + (7 * btnSz + 6 * btnGap);              // Group 3: Actions
        float mainH = MainBarHeight * dpi;

        // 2. Measure contextual sub-toolbar if active or annotation selected
        SnipPrimaryGroup subGroup = state.EffectiveSubBarGroup();
        bool subVisible = (subGroup != SnipPrimaryGroup.None);
        float subW = subVisible ? MeasureSubBarWidth(subGroup, dpi) : 0f;
        float subH = SubBarHeight * dpi;

        // 3. Smart vertical & horizontal clamping strictly inside monitorClientRect
        float margin = EdgeMargin * dpi;
        float selGap = SelGap * dpi;
        float subGap = SubGap * dpi;

        float mainX = selRect.Right - mainW;
        mainX = ClampHorizontal(mainX, mainW, mon, margin);

        float mainY;
        bool subAbove = false;

        float belowMainY = selRect.Bottom + selGap;
        float belowStackBottom = belowMainY + mainH + (subVisible ? subGap + subH : 0f);
        float aboveMainY = selRect.Top - selGap - mainH;
        float aboveStackTop = aboveMainY - (subVisible ? subGap + subH : 0f);

        float monTopSafe = mon.Top + margin;
        float monBottomSafe = mon.Bottom - margin;

        if (belowMainY >= monTopSafe && belowStackBottom <= monBottomSafe)
        {
            // Preferred: below selection, sub-toolbar below main bar
            mainY = belowMainY;
            subAbove = false;
        }
        else if (aboveStackTop >= monTopSafe && (aboveMainY + mainH) <= monBottomSafe)
        {
            // Second choice: above selection, sub-toolbar above main bar (never covers selection)
            mainY = aboveMainY;
            subAbove = true;
        }
        else if (!subVisible && belowMainY >= monTopSafe && (belowMainY + mainH) <= monBottomSafe)
        {
            mainY = belowMainY;
            subAbove = false;
        }
        else if (!subVisible && aboveMainY >= monTopSafe && (aboveMainY + mainH) <= monBottomSafe)
        {
            mainY = aboveMainY;
            subAbove = true;
        }
        else
        {
            // Fallback (full-screen or edge-pinned selection): place inside bottom of selRect / monitor
            float insideY = Math.Min(selRect.Bottom - margin - mainH, monBottomSafe - mainH);
            insideY = Math.Max(monTopSafe, insideY);
            if (subVisible)
            {
                if (insideY - subGap - subH >= monTopSafe)
                {
                    mainY = insideY;
                    subAbove = true;
                }
                else if (insideY + mainH + subGap + subH <= monBottomSafe)
                {
                    mainY = insideY;
                    subAbove = false;
                }
                else
                {
                    // Very cramped vertical monitor: pin main bar near top and sub bar below it
                    mainY = monTopSafe;
                    subAbove = false;
                }
            }
            else
            {
                mainY = insideY;
                subAbove = false;
            }
        }

        // Final hard clamp for main bar within monitorClientRect
        if (mainY + mainH > mon.Bottom) mainY = mon.Bottom - mainH;
        if (mainY < mon.Top) mainY = mon.Top;

        layout.MainBarRect = new RectangleF(mainX, mainY, mainW, mainH);

        // 4. Populate main bar items left-to-right
        float x = mainX + padX;
        float btnY = mainY + padY;

        // Pet badge toggle
        var petBtnRect = new RectangleF(x, btnY, btnSz, btnSz);
        float portraitInset = (btnSz - PetPortraitSize * dpi) * 0.5f;
        layout.PetBadgeRect = new RectangleF(petBtnRect.X + portraitInset, petBtnRect.Y + portraitInset, PetPortraitSize * dpi, PetPortraitSize * dpi);
        layout.MainItems.Add(new SnipToolbarHit
        {
            Kind = SnipToolbarHitKind.Action,
            Action = SnipActionId.TogglePetInCapture,
            Bounds = petBtnRect,
            Enabled = true,
            Active = state.IncludePetInCapture,
            TooltipTitle = state.IncludePetInCapture ? str.TipPetIncludeOn : str.TipPetIncludeOff,
            TooltipShortcut = ""
        });
        x += btnSz;

        // Divider 0
        x += MainDividerMargin * dpi;
        layout.MainDividerXs.Add(x + 0.5f * dpi);
        x += (1f + MainDividerMargin) * dpi;

        // Group 1: 6 Annotation buttons
        float activeGroupCenterX = mainX + mainW * 0.35f;
        SnipPrimaryGroup[] groups =
        {
            SnipPrimaryGroup.Shape,
            SnipPrimaryGroup.Arrow,
            SnipPrimaryGroup.Pen,
            SnipPrimaryGroup.Privacy,
            SnipPrimaryGroup.Step,
            SnipPrimaryGroup.Text
        };
        for (int i = 0; i < groups.Length; i++)
        {
            SnipPrimaryGroup grp = groups[i];
            var br = new RectangleF(x, btnY, btnSz, btnSz);
            bool isGrpActive = (state.ActiveGroup == grp);
            if (subVisible && subGroup == grp)
                activeGroupCenterX = br.X + br.Width * 0.5f;

            layout.MainItems.Add(new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.PrimaryGroup,
                Group = grp,
                Icon = ResolvePrimaryGroupIcon(grp, state),
                Bounds = br,
                Enabled = true,
                Active = isGrpActive,
                HasSubMenuIndicator = HasGroupedSubVariants(grp),
                TooltipTitle = ResolvePrimaryGroupTitle(grp, str),
                TooltipShortcut = ResolvePrimaryGroupShortcut(grp)
            });
            x += btnSz + (i < groups.Length - 1 ? btnGap : 0f);
        }

        // Divider 1
        x += MainDividerMargin * dpi;
        layout.MainDividerXs.Add(x + 0.5f * dpi);
        x += (1f + MainDividerMargin) * dpi;

        // Group 2: Smart / Capture
        AddMainAction(layout, ref x, btnY, btnSz, btnGap, true, SnipActionId.Ocr, SnipIconId.Ocr, true, state.OcrModeActive, str.TipActionOcr, "O");
        AddMainAction(layout, ref x, btnY, btnSz, btnGap, !state.StandaloneEditMode, SnipActionId.Translate, SnipIconId.Translate, true, state.TranslateModeActive, str.TipActionTranslate, "L");
        if (!state.StandaloneEditMode)
        {
            AddMainAction(layout, ref x, btnY, btnSz, btnGap, true, SnipActionId.ScrollCapture, SnipIconId.ScrollCapture, true, false, str.TipActionScroll, "S");
            AddMainAction(layout, ref x, btnY, btnSz, btnGap, false, SnipActionId.GifRecord, SnipIconId.Gif, true, false, str.TipActionGif, "G");
        }

        // Divider 2
        x += MainDividerMargin * dpi;
        layout.MainDividerXs.Add(x + 0.5f * dpi);
        x += (1f + MainDividerMargin) * dpi;

        // Group 3: Actions
        AddMainAction(layout, ref x, btnY, btnSz, btnGap, true, SnipActionId.Undo, SnipIconId.Undo, state.CanUndo, false, str.TipActionUndo, "Ctrl+Z");
        AddMainAction(layout, ref x, btnY, btnSz, btnGap, true, SnipActionId.Redo, SnipIconId.Redo, state.CanRedo, false, str.TipActionRedo, "Ctrl+Y");
        AddMainAction(layout, ref x, btnY, btnSz, btnGap, true, SnipActionId.Save, SnipIconId.Save, true, false, str.TipActionSave, "Ctrl+S");
        AddMainAction(layout, ref x, btnY, btnSz, btnGap, true, SnipActionId.Pin, SnipIconId.Pin, true, false, str.TipActionPin, "Ctrl+T");
        AddMainAction(layout, ref x, btnY, btnSz, btnGap, true, SnipActionId.QrShare, SnipIconId.Qr, true, false, str.TipActionQr, "Q");
        AddMainAction(layout, ref x, btnY, btnSz, btnGap, true, SnipActionId.Cancel, SnipIconId.Cancel, true, false, str.TipActionCancel, "Esc");
        AddMainAction(layout, ref x, btnY, btnSz, btnGap, false, SnipActionId.ConfirmCopy, SnipIconId.Confirm, true, false, str.TipActionConfirm, "Enter");

        // 5. Populate contextual sub-toolbar if visible
        layout.SubBarVisible = subVisible;
        layout.SubBarAboveMain = subAbove;
        if (subVisible)
        {
            // Align smoothly near the active annotation tool button, nested cleanly within main bar bounds
            float preferredSubX = activeGroupCenterX - subW * 0.35f;
            float minNestedX = layout.MainBarRect.Left;
            float maxNestedX = Math.Max(minNestedX, layout.MainBarRect.Right - subW);
            float subX = Math.Max(minNestedX, Math.Min(preferredSubX, maxNestedX));
            subX = ClampHorizontal(subX, subW, mon, margin);

            float subY = subAbove
                ? (layout.MainBarRect.Top - subGap - subH)
                : (layout.MainBarRect.Bottom + subGap);

            // Guarantee sub-toolbar stays inside monitor without overlapping main bar
            if (subAbove && subY < mon.Top)
            {
                float altBelow = layout.MainBarRect.Bottom + subGap;
                if (altBelow + subH <= mon.Bottom)
                {
                    subY = altBelow;
                    layout.SubBarAboveMain = false;
                }
                else
                {
                    subY = mon.Top;
                }
            }
            else if (!subAbove && subY + subH > mon.Bottom)
            {
                float altAbove = layout.MainBarRect.Top - subGap - subH;
                if (altAbove >= mon.Top)
                {
                    subY = altAbove;
                    layout.SubBarAboveMain = true;
                }
                else
                {
                    subY = Math.Max(mon.Top, mon.Bottom - subH);
                }
            }

            layout.SubBarRect = new RectangleF(subX, subY, subW, subH);
            PopulateSubBarItems(layout, subGroup, state, str, dpi);
        }
        else
        {
            layout.SubBarRect = RectangleF.Empty;
        }

        return layout;
    }

    public static SnipToolbarLayout Render(
        Graphics g,
        SnipToolbarState state,
        Rectangle selRect,
        Rectangle monitorClientRect,
        Point mouseClient,
        bool mouseDown,
        Bitmap petBadge)
    {
        if (state == null) state = new SnipToolbarState();
        SnipToolbarLayout layout = ComputeLayout(state, selRect, monitorClientRect);
        if (g == null) return layout;

        float dpi = ClampDpi(state.Dpi);
        SnipThemePalette pal = SnipThemePalette.Create(state.IsDarkTheme, state.StudioTheme);

        GraphicsState sv = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // Draw sub-toolbar first if behind/adjacent, then main bar so main bar shadow/surface feels primary
            if (layout.SubBarVisible)
                DrawSubBar(g, layout, state, pal, mouseClient, mouseDown, dpi);

            DrawMainBar(g, layout, state, pal, mouseClient, mouseDown, petBadge, dpi);
        }
        finally
        {
            g.Restore(sv);
        }

        return layout;
    }

    public static void DrawTooltip(Graphics g, SnipToolbarHit hit, SnipToolbarState state, Rectangle monitorClientRect)
    {
        DrawTooltip(g, hit, state, monitorClientRect, null);
    }

    public static void DrawTooltip(Graphics g, SnipToolbarHit hit, SnipToolbarState state, Rectangle monitorClientRect, SnipToolbarLayout layout)
    {
        if (g == null || hit.IsEmpty || string.IsNullOrEmpty(hit.TooltipTitle))
            return;

        if (state == null) state = new SnipToolbarState();
        float dpi = ClampDpi(state.Dpi);
        SnipThemePalette pal = SnipThemePalette.Create(state.IsDarkTheme, state.StudioTheme);
        SnipUiStrings str = SnipUiStrings.ForLang(state.LangId);

        string title = hit.TooltipTitle;
        string shortcut = hit.TooltipShortcut ?? "";
        bool hasShortcut = !string.IsNullOrEmpty(shortcut);

        GraphicsState sv = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            float padX = 9f * dpi;
            float gap = 6f * dpi;
            float badgePadX = 5f * dpi;
            float tipH = TooltipHeight * dpi;
            float tipR = TooltipRadius * dpi;

            using (Font titleFont = CreateUiFont(str.FontFamily, 12f * dpi, FontStyle.Regular))
            using (Font keyFont = CreateUiFont(str.FontFamily, 11f * dpi, FontStyle.Bold))
            using (StringFormat fmt = CreateCenteredStringFormat())
            {
                SizeF titleSz = MeasureTextTight(g, title, titleFont);
                SizeF keySz = hasShortcut ? MeasureTextTight(g, shortcut, keyFont) : SizeF.Empty;
                float badgeW = hasShortcut ? (keySz.Width + badgePadX * 2f) : 0f;
                float tipW = padX * 2f + titleSz.Width + (hasShortcut ? gap + badgeW : 0f);

                float gapY = 6f * dpi;
                float margin = 6f * dpi;
                float tipX = hit.Bounds.X + (hit.Bounds.Width - tipW) * 0.5f;
                float aboveY = hit.Bounds.Top - gapY - tipH;
                float belowY = hit.Bounds.Bottom + gapY;
                float tipY = aboveY;

                Rectangle mon = monitorClientRect;
                bool hasMon = (mon.Width > 0 && mon.Height > 0);
                if (hasMon)
                    tipX = ClampHorizontal(tipX, tipW, mon, margin);

                // Avoid overlapping the companion bar when Sub-toolbar sits above/below Main bar
                var aboveRect = new RectangleF(tipX, aboveY, tipW, tipH);
                var belowRect = new RectangleF(tipX, belowY, tipW, tipH);
                bool aboveBlocked = (hasMon && aboveY < mon.Top + margin) || OverlapsOtherBar(aboveRect, hit.Bounds, layout);
                bool belowBlocked = (hasMon && belowY + tipH > mon.Bottom - margin) || OverlapsOtherBar(belowRect, hit.Bounds, layout);
                if (aboveBlocked && !belowBlocked)
                    tipY = belowY;
                else if (hasMon && tipY < mon.Top + margin)
                    tipY = belowY;

                if (hasMon && tipY + tipH > mon.Bottom - margin)
                    tipY = Math.Max(mon.Top + margin, mon.Bottom - margin - tipH);

                var tipRect = new RectangleF(tipX, tipY, tipW, tipH);

                // Soft elevation shadow beneath tooltip
                DrawElevationShadow(g, tipRect, tipR, pal, dpi, 0.72f);

                using (GraphicsPath bgPath = SnipIcons.CreateRoundedRectPath(tipRect, tipR))
                using (SolidBrush bgBrush = new SolidBrush(pal.TooltipBg))
                using (Pen borderPen = new Pen(pal.IsDark ? Color.FromArgb(46, 0, 0, 0) : Color.FromArgb(32, 255, 255, 255), Math.Max(1f, 1f * dpi)))
                {
                    g.FillPath(bgBrush, bgPath);
                    g.DrawPath(borderPen, bgPath);
                }

                // Title text
                var titleRect = new RectangleF(tipRect.X + padX, tipRect.Y, titleSz.Width + 2f * dpi, tipRect.Height);
                using (SolidBrush tb = new SolidBrush(pal.TooltipText))
                    g.DrawString(title, titleFont, tb, titleRect, fmt);

                // Highlighted hotkey pill badge
                if (hasShortcut)
                {
                    float badgeH = 18f * dpi;
                    var badgeRect = new RectangleF(
                        tipRect.X + padX + titleSz.Width + gap,
                        tipRect.Y + (tipRect.Height - badgeH) * 0.5f,
                        badgeW,
                        badgeH);
                    Color badgeBg = pal.IsDark
                        ? Color.FromArgb(18, 28, 30, 38)
                        : Color.FromArgb(26, 255, 255, 255);
                    using (GraphicsPath bp = SnipIcons.CreateRoundedRectPath(badgeRect, 4f * dpi))
                    using (SolidBrush bb = new SolidBrush(badgeBg))
                        g.FillPath(bb, bp);

                    using (SolidBrush kb = new SolidBrush(pal.TooltipShortcut))
                        g.DrawString(shortcut, keyFont, kb, badgeRect, fmt);
                }
            }
        }
        finally
        {
            g.Restore(sv);
        }
    }

    static void DrawMainBar(
        Graphics g,
        SnipToolbarLayout layout,
        SnipToolbarState state,
        SnipThemePalette pal,
        Point mouseClient,
        bool mouseDown,
        Bitmap petBadge,
        float dpi)
    {
        float radius = MainOuterRadius * dpi;
        DrawFloatingSurface(g, layout.MainBarRect, radius, pal.SurfaceBg, pal.SurfaceBorder, pal, dpi);

        // Hairline group dividers (1 x 18 px)
        float divTop = layout.MainBarRect.Y + (layout.MainBarRect.Height - MainDividerHeight * dpi) * 0.5f;
        float divBot = divTop + MainDividerHeight * dpi;
        using (Pen divPen = new Pen(pal.GroupDivider, Math.Max(1f, 1f * dpi)))
        {
            for (int i = 0; i < layout.MainDividerXs.Count; i++)
            {
                float dx = layout.MainDividerXs[i];
                g.DrawLine(divPen, dx, divTop, dx, divBot);
            }
        }

        // Buttons
        for (int i = 0; i < layout.MainItems.Count; i++)
        {
            SnipToolbarHit item = layout.MainItems[i];
            bool hovered = item.Enabled && item.Bounds.Contains(mouseClient);
            bool pressed = hovered && mouseDown;

            if (item.Kind == SnipToolbarHitKind.Action && item.Action == SnipActionId.TogglePetInCapture)
            {
                DrawPetBadgeButton(g, item, layout.PetBadgeRect, state, pal, hovered, pressed, petBadge, dpi);
                continue;
            }

            DrawMainButton(g, item, state, pal, hovered, pressed, dpi);
        }
    }

    static void DrawPetBadgeButton(
        Graphics g,
        SnipToolbarHit item,
        RectangleF portraitRect,
        SnipToolbarState state,
        SnipThemePalette pal,
        bool hovered,
        bool pressed,
        Bitmap petBadge,
        float dpi)
    {
        GraphicsState sv = g.Save();
        try
        {
            if (pressed) ApplyPressScale(g, item.Bounds, 0.96f);

            if (hovered)
            {
                using (GraphicsPath pill = SnipIcons.CreateRoundedRectPath(item.Bounds, MainBtnRadius * dpi))
                using (SolidBrush br = new SolidBrush(pressed ? pal.BtnPressedBg : pal.BtnHoverBg))
                    g.FillPath(br, pill);
            }

            // Circular portrait or vector cat silhouette fallback
            using (var clip = new GraphicsPath())
            {
                clip.AddEllipse(portraitRect);
                if (petBadge != null)
                {
                    GraphicsState clipSv = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    if (state.IncludePetInCapture)
                    {
                        g.DrawImage(petBadge, portraitRect);
                    }
                    else
                    {
                        // Gently desaturated when pet capture is turned off, with soft backing so dark coats remain crisp in Dark Mode
                        Color backing = pal.IsDark ? Color.FromArgb(255, 52, 56, 70) : Color.FromArgb(255, 232, 227, 220);
                        using (var backB = new SolidBrush(backing))
                            g.FillPath(backB, clip);

                        using (var ia = new ImageAttributes())
                        {
                            float lift = pal.IsDark ? 0.08f : 0f;
                            float[][] mat =
                            {
                                new float[] { 0.48f, 0.24f, 0.24f, 0f, 0f },
                                new float[] { 0.24f, 0.48f, 0.24f, 0f, 0f },
                                new float[] { 0.24f, 0.24f, 0.48f, 0f, 0f },
                                new float[] { 0f,    0f,    0f,    0.84f, 0f },
                                new float[] { lift,  lift,  lift,  0f, 1f }
                            };
                            ia.SetColorMatrix(new ColorMatrix(mat));
                            g.DrawImage(
                                petBadge,
                                new PointF[]
                                {
                                    new PointF(portraitRect.Left, portraitRect.Top),
                                    new PointF(portraitRect.Right, portraitRect.Top),
                                    new PointF(portraitRect.Left, portraitRect.Bottom)
                                },
                                new RectangleF(0, 0, petBadge.Width, petBadge.Height),
                                GraphicsUnit.Pixel,
                                ia);
                        }
                    }
                    g.Restore(clipSv);
                }
                else
                {
                    Color fill = state.IncludePetInCapture ? pal.ActiveBg : (pal.IsDark ? Color.FromArgb(255, 44, 48, 60) : Color.FromArgb(255, 238, 233, 226));
                    using (var fb = new SolidBrush(fill))
                        g.FillPath(fb, clip);
                    float inset = 3.5f * dpi;
                    var glyphRect = new RectangleF(portraitRect.X + inset, portraitRect.Y + inset, portraitRect.Width - inset * 2f, portraitRect.Height - inset * 2f);
                    SnipIcons.DrawFallbackPetGlyph(g, glyphRect, state.IncludePetInCapture ? pal.ActiveIcon : pal.IconPrimary, dpi);
                }
            }

            // Crisp ring around portrait (with subtle inner contrast rim in Dark Mode)
            Color ringCol = state.IncludePetInCapture ? pal.Accent : (pal.IsDark ? Color.FromArgb(255, 92, 98, 118) : pal.SurfaceBorder);
            float ringW = (state.IncludePetInCapture ? 1.6f : 1.15f) * dpi;
            using (Pen ringPen = new Pen(ringCol, ringW))
                g.DrawEllipse(ringPen, portraitRect);

            // Tiny semantic dot on bottom-right rim when IncludePetInCapture is ON
            if (state.IncludePetInCapture)
            {
                float dotD = 6.2f * dpi;
                var dotR = new RectangleF(portraitRect.Right - dotD * 0.85f, portraitRect.Bottom - dotD * 0.85f, dotD, dotD);
                using (SolidBrush halo = new SolidBrush(pal.SurfaceBg))
                    g.FillEllipse(halo, dotR.X - 1.2f * dpi, dotR.Y - 1.2f * dpi, dotR.Width + 2.4f * dpi, dotR.Height + 2.4f * dpi);
                using (SolidBrush dotB = new SolidBrush(pal.ConfirmIcon))
                    g.FillEllipse(dotB, dotR);
            }
        }
        finally
        {
            g.Restore(sv);
        }
    }

    static void DrawMainButton(
        Graphics g,
        SnipToolbarHit item,
        SnipToolbarState state,
        SnipThemePalette pal,
        bool hovered,
        bool pressed,
        float dpi)
    {
        bool isCancel = item.Kind == SnipToolbarHitKind.Action && item.Action == SnipActionId.Cancel;
        bool isConfirm = item.Kind == SnipToolbarHitKind.Action && item.Action == SnipActionId.ConfirmCopy;

        GraphicsState sv = g.Save();
        try
        {
            if (pressed) ApplyPressScale(g, item.Bounds, 0.96f);

            float btnR = MainBtnRadius * dpi;
            if (item.Active)
            {
                using (GraphicsPath pill = SnipIcons.CreateRoundedRectPath(item.Bounds, btnR))
                using (SolidBrush bg = new SolidBrush(pressed ? BlendColor(pal.ActiveBg, pal.ActiveBorder, 0.25f) : pal.ActiveBg))
                using (Pen border = new Pen(pal.ActiveBorder, Math.Max(1f, 1f * dpi)))
                {
                    g.FillPath(bg, pill);
                    g.DrawPath(border, pill);
                }
            }
            else if (hovered)
            {
                Color hoverBg = isCancel ? pal.CancelHoverBg
                    : (isConfirm ? pal.ConfirmHoverBg
                    : (pressed ? pal.BtnPressedBg : pal.BtnHoverBg));
                if (pressed && (isCancel || isConfirm))
                    hoverBg = BlendColor(hoverBg, isCancel ? pal.CancelIcon : pal.ConfirmIcon, 0.14f);

                using (GraphicsPath pill = SnipIcons.CreateRoundedRectPath(item.Bounds, btnR))
                using (SolidBrush bg = new SolidBrush(hoverBg))
                    g.FillPath(bg, pill);
            }

            Color iconCol;
            if (!item.Enabled)
                iconCol = pal.IconDisabled;
            else if (isCancel)
                iconCol = pal.CancelIcon;
            else if (isConfirm)
                iconCol = pal.ConfirmIcon;
            else if (item.Active)
                iconCol = pal.ActiveIcon;
            else
                iconCol = pal.IconPrimary;

            float iconSz = MainIconSize * dpi;
            var iconRect = new RectangleF(
                item.Bounds.X + (item.Bounds.Width - iconSz) * 0.5f,
                item.Bounds.Y + (item.Bounds.Height - iconSz) * 0.5f,
                iconSz,
                iconSz);

            SnipIcons.DrawIcon(g, item.Icon, iconRect, iconCol, dpi, state.NextStepNumber);

            if (item.HasSubMenuIndicator)
            {
                Color triCol = item.Active
                    ? Color.FromArgb(220, pal.ActiveIcon)
                    : Color.FromArgb(140, iconCol);
                SnipIcons.DrawSubMenuTriangle(g, item.Bounds, triCol, dpi);
            }
        }
        finally
        {
            g.Restore(sv);
        }
    }

    static void DrawSubBar(
        Graphics g,
        SnipToolbarLayout layout,
        SnipToolbarState state,
        SnipThemePalette pal,
        Point mouseClient,
        bool mouseDown,
        float dpi)
    {
        float radius = SubOuterRadius * dpi;
        DrawFloatingSurface(g, layout.SubBarRect, radius, pal.SubSurfaceBg, pal.SurfaceBorder, pal, dpi);

        // Sub-bar dividers (1 x 16 px)
        float divTop = layout.SubBarRect.Y + (layout.SubBarRect.Height - SubDividerHeight * dpi) * 0.5f;
        float divBot = divTop + SubDividerHeight * dpi;
        using (Pen divPen = new Pen(pal.GroupDivider, Math.Max(1f, 1f * dpi)))
        {
            for (int i = 0; i < layout.SubDividerXs.Count; i++)
            {
                float dx = layout.SubDividerXs[i];
                g.DrawLine(divPen, dx, divTop, dx, divBot);
            }
        }

        SnipPrimaryGroup subGroup = state.EffectiveSubBarGroup();
        SnipUiStrings str = SnipUiStrings.ForLang(state.LangId);

        for (int i = 0; i < layout.SubItems.Count; i++)
        {
            SnipToolbarHit item = layout.SubItems[i];
            bool hovered = item.Enabled && item.Bounds.Contains(mouseClient);
            bool pressed = hovered && mouseDown;

            GraphicsState sv = g.Save();
            try
            {
                if (pressed) ApplyPressScale(g, item.Bounds, 0.96f);

                switch (item.Kind)
                {
                    case SnipToolbarHitKind.SubVariant:
                    case SnipToolbarHitKind.SubAction:
                        DrawSubIconButton(g, item, pal, hovered, pressed, dpi);
                        break;

                    case SnipToolbarHitKind.StrokeStep:
                        if (subGroup == SnipPrimaryGroup.Text)
                            DrawTextSizePill(g, item, pal, str, hovered, pressed, dpi);
                        else
                            DrawStrokeDotButton(g, item, subGroup == SnipPrimaryGroup.Privacy, pal, hovered, pressed, dpi);
                        break;

                    case SnipToolbarHitKind.ColorSwatch:
                        DrawColorSwatch(g, item, pal, hovered, pressed, dpi);
                        break;
                }
            }
            finally
            {
                g.Restore(sv);
            }
        }
    }

    static void DrawSubIconButton(Graphics g, SnipToolbarHit item, SnipThemePalette pal, bool hovered, bool pressed, float dpi)
    {
        float btnR = SubBtnRadius * dpi;
        if (item.Active)
        {
            using (GraphicsPath pill = SnipIcons.CreateRoundedRectPath(item.Bounds, btnR))
            using (SolidBrush bg = new SolidBrush(pal.ActiveBg))
            using (Pen border = new Pen(pal.ActiveBorder, Math.Max(1f, 1f * dpi)))
            {
                g.FillPath(bg, pill);
                g.DrawPath(border, pill);
            }
        }
        else if (hovered)
        {
            using (GraphicsPath pill = SnipIcons.CreateRoundedRectPath(item.Bounds, btnR))
            using (SolidBrush bg = new SolidBrush(pressed ? pal.BtnPressedBg : pal.BtnHoverBg))
                g.FillPath(bg, pill);
        }

        Color iconCol = item.Active ? pal.ActiveIcon : pal.IconPrimary;
        float iconSz = SubIconSize * dpi;
        var iconRect = new RectangleF(
            item.Bounds.X + (item.Bounds.Width - iconSz) * 0.5f,
            item.Bounds.Y + (item.Bounds.Height - iconSz) * 0.5f,
            iconSz,
            iconSz);
        SnipIcons.DrawIcon(g, item.Icon, iconRect, iconCol, dpi);
    }

    static void DrawStrokeDotButton(Graphics g, SnipToolbarHit item, bool isPrivacyBrush, SnipThemePalette pal, bool hovered, bool pressed, float dpi)
    {
        float btnR = SubBtnRadius * dpi;
        if (item.Active)
        {
            using (GraphicsPath pill = SnipIcons.CreateRoundedRectPath(item.Bounds, btnR))
            using (SolidBrush bg = new SolidBrush(pal.ActiveBg))
            using (Pen border = new Pen(pal.ActiveBorder, Math.Max(1f, 1f * dpi)))
            {
                g.FillPath(bg, pill);
                g.DrawPath(border, pill);
            }
        }
        else if (hovered)
        {
            using (GraphicsPath pill = SnipIcons.CreateRoundedRectPath(item.Bounds, btnR))
            using (SolidBrush bg = new SolidBrush(pressed ? pal.BtnPressedBg : pal.BtnHoverBg))
                g.FillPath(bg, pill);
        }

        float[] diameters = isPrivacyBrush ? new float[] { 6.0f, 9.5f, 13.0f } : new float[] { 5.0f, 8.2f, 11.6f };
        int idx = (item.VariantIndex >= 0 && item.VariantIndex < diameters.Length) ? item.VariantIndex : 1;
        float d = diameters[idx] * dpi;
        float cx = item.Bounds.X + item.Bounds.Width * 0.5f;
        float cy = item.Bounds.Y + item.Bounds.Height * 0.5f;
        Color dotCol = item.Active ? pal.ActiveIcon : pal.IconPrimary;

        using (SolidBrush br = new SolidBrush(dotCol))
            g.FillEllipse(br, cx - d * 0.5f, cy - d * 0.5f, d, d);
    }

    static void DrawTextSizePill(Graphics g, SnipToolbarHit item, SnipThemePalette pal, SnipUiStrings str, bool hovered, bool pressed, float dpi)
    {
        float btnR = SubBtnRadius * dpi;
        if (item.Active)
        {
            using (GraphicsPath pill = SnipIcons.CreateRoundedRectPath(item.Bounds, btnR))
            using (SolidBrush bg = new SolidBrush(pal.ActiveBg))
            using (Pen border = new Pen(pal.ActiveBorder, Math.Max(1f, 1f * dpi)))
            {
                g.FillPath(bg, pill);
                g.DrawPath(border, pill);
            }
        }
        else if (hovered)
        {
            using (GraphicsPath pill = SnipIcons.CreateRoundedRectPath(item.Bounds, btnR))
            using (SolidBrush bg = new SolidBrush(pressed ? pal.BtnPressedBg : pal.BtnHoverBg))
                g.FillPath(bg, pill);
        }

        string[] labels = { "S", "M", "L" };
        int idx = (item.VariantIndex >= 0 && item.VariantIndex < labels.Length) ? item.VariantIndex : 1;
        using (Font f = CreateUiFont(str.FontFamily, 11.5f * dpi, FontStyle.Bold))
        using (SolidBrush tb = new SolidBrush(item.Active ? pal.ActiveIcon : pal.IconPrimary))
        using (StringFormat fmt = CreateCenteredStringFormat())
            g.DrawString(labels[idx], f, tb, item.Bounds, fmt);
    }

    static void DrawColorSwatch(Graphics g, SnipToolbarHit item, SnipThemePalette pal, bool hovered, bool pressed, float dpi)
    {
        Color[] swatches = SnipThemePalette.AnnotationColors;
        int idx = (item.VariantIndex >= 0 && item.VariantIndex < swatches.Length) ? item.VariantIndex : 0;
        Color swatch = swatches[idx];

        float cx = item.Bounds.X + item.Bounds.Width * 0.5f;
        float cy = item.Bounds.Y + item.Bounds.Height * 0.5f;
        float d = (hovered && !pressed ? 15.6f : 14.4f) * dpi;
        var swatchRect = new RectangleF(cx - d * 0.5f, cy - d * 0.5f, d, d);

        if (item.Active)
        {
            float ringD = 19.4f * dpi;
            var ringRect = new RectangleF(cx - ringD * 0.5f, cy - ringD * 0.5f, ringD, ringD);
            Color ringCol = SnipThemePalette.ContrastRatio(pal.Accent, swatch) > 1.35 ? pal.Accent : pal.IconPrimary;
            using (Pen ringPen = new Pen(ringCol, 1.75f * dpi))
                g.DrawEllipse(ringPen, ringRect);
        }
        else if (hovered)
        {
            float ringD = 19.0f * dpi;
            var ringRect = new RectangleF(cx - ringD * 0.5f, cy - ringD * 0.5f, ringD, ringD);
            using (Pen ringPen = new Pen(pal.SurfaceBorder, 1.25f * dpi))
                g.DrawEllipse(ringPen, ringRect);
        }

        using (SolidBrush sb = new SolidBrush(swatch))
            g.FillEllipse(sb, swatchRect);

        // Contrast hairline rim for very light swatches on light surface or very dark swatches on dark surface
        if (SnipThemePalette.ContrastRatio(swatch, pal.SubSurfaceBg) < 1.8)
        {
            Color rimCol = pal.IsDark ? Color.FromArgb(135, 220, 224, 236) : Color.FromArgb(115, 60, 54, 48);
            using (Pen rim = new Pen(rimCol, Math.Max(1f, 1.0f * dpi)))
                g.DrawEllipse(rim, swatchRect);
        }
    }

    static void DrawFloatingSurface(Graphics g, RectangleF rect, float radius, Color bg, Color border, SnipThemePalette pal, float dpi)
    {
        DrawElevationShadow(g, rect, radius, pal, dpi, 1.0f);

        using (GraphicsPath path = SnipIcons.CreateRoundedRectPath(rect, radius))
        using (SolidBrush bgBrush = new SolidBrush(bg))
        using (Pen borderPen = new Pen(border, Math.Max(1f, 1f * dpi)))
        {
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);
        }

        // Subtle tactile top specular edge inside the surface
        Color topHi = pal.IsDark ? Color.FromArgb(16, 255, 255, 255) : Color.FromArgb(150, 255, 255, 255);
        float inset = Math.Max(radius * 0.65f, 4f * dpi);
        using (Pen hiPen = new Pen(topHi, Math.Max(1f, 1f * dpi)))
            g.DrawLine(hiPen, rect.Left + inset, rect.Top + 1f * dpi, rect.Right - inset, rect.Top + 1f * dpi);
    }

    static void DrawElevationShadow(Graphics g, RectangleF rect, float radius, SnipThemePalette pal, float dpi, float intensity)
    {
        DrawShadowLayer(g, rect, radius + 4.0f * dpi, 4.5f * dpi, 5.5f * dpi, ScaleAlpha(pal.ShadowFar, intensity));
        DrawShadowLayer(g, rect, radius + 2.0f * dpi, 2.2f * dpi, 2.8f * dpi, ScaleAlpha(pal.ShadowMid, intensity));
        DrawShadowLayer(g, rect, radius + 0.6f * dpi, 0.8f * dpi, 1.0f * dpi, ScaleAlpha(pal.ShadowNear, intensity));
    }

    static void DrawShadowLayer(Graphics g, RectangleF rect, float radius, float spread, float offsetY, Color color)
    {
        var r = new RectangleF(rect.X - spread, rect.Y - spread * 0.45f + offsetY, rect.Width + spread * 2f, rect.Height + spread * 1.45f);
        using (GraphicsPath p = SnipIcons.CreateRoundedRectPath(r, radius))
        using (SolidBrush b = new SolidBrush(color))
            g.FillPath(b, p);
    }

    static float MeasureSubBarWidth(SnipPrimaryGroup group, float dpi)
    {
        float padX = SubPadX * dpi;
        float varW = SubVariantWidth * dpi;
        float varGap = SubVariantGap * dpi;
        float dotW = SubDotSlotWidth * dpi;
        float dotGap = SubDotGap * dpi;
        float swW = SubSwatchSlotWidth * dpi;
        float swGap = SubSwatchGap * dpi;
        float pillW = SubTextSizePillW * dpi;
        float divSlot = (SubDividerMargin * 2f + 1f) * dpi;

        float dotsBlock = 3 * dotW + 2 * dotGap;
        float swatchesBlock = 8 * swW + 7 * swGap;

        switch (group)
        {
            case SnipPrimaryGroup.Shape:
                return padX * 2f + (4 * varW + 3 * varGap) + divSlot + dotsBlock + divSlot + swatchesBlock;

            case SnipPrimaryGroup.Arrow:
            case SnipPrimaryGroup.Pen:
                return padX * 2f + (2 * varW + varGap) + divSlot + dotsBlock + divSlot + swatchesBlock;

            case SnipPrimaryGroup.Privacy:
                return padX * 2f + (4 * varW + 3 * varGap) + divSlot + dotsBlock;

            case SnipPrimaryGroup.Step:
                return padX * 2f + dotsBlock + divSlot + swatchesBlock + divSlot + varW;

            case SnipPrimaryGroup.Text:
                return padX * 2f + (2 * varW + varGap) + divSlot + (3 * pillW + 2 * varGap) + divSlot + swatchesBlock;

            default:
                return 0f;
        }
    }

    static void PopulateSubBarItems(SnipToolbarLayout layout, SnipPrimaryGroup group, SnipToolbarState state, SnipUiStrings str, float dpi)
    {
        float x = layout.SubBarRect.X + SubPadX * dpi;
        float y = layout.SubBarRect.Y + SubPadY * dpi;
        float h = SubBtnHeight * dpi;
        float varW = SubVariantWidth * dpi;
        float varGap = SubVariantGap * dpi;

        if (group == SnipPrimaryGroup.Shape)
        {
            SnipIconId[] icons = { SnipIconId.Rect, SnipIconId.RoundRect, SnipIconId.Ellipse, SnipIconId.Line };
            string[] tips = { str.TipShapeRect, str.TipShapeRoundRect, str.TipShapeEllipse, str.TipShapeLine };
            AddVariantButtons(layout, ref x, y, varW, h, varGap, group, icons, tips, (int)state.ShapeVar);
            AddSubDivider(layout, ref x, dpi);
            AddStrokeDots(layout, ref x, y, h, group, state.StrokeStep, str, dpi);
            AddSubDivider(layout, ref x, dpi);
            AddColorSwatches(layout, ref x, y, h, group, state.ColorIndex, dpi);
        }
        else if (group == SnipPrimaryGroup.Arrow)
        {
            SnipIconId[] icons = { SnipIconId.Arrow, SnipIconId.CurvedArrow };
            string[] tips = { str.TipArrowStraight, str.TipArrowCurved };
            AddVariantButtons(layout, ref x, y, varW, h, varGap, group, icons, tips, (int)state.ArrowVar);
            AddSubDivider(layout, ref x, dpi);
            AddStrokeDots(layout, ref x, y, h, group, state.StrokeStep, str, dpi);
            AddSubDivider(layout, ref x, dpi);
            AddColorSwatches(layout, ref x, y, h, group, state.ColorIndex, dpi);
        }
        else if (group == SnipPrimaryGroup.Pen)
        {
            SnipIconId[] icons = { SnipIconId.Pen, SnipIconId.Highlighter };
            string[] tips = { str.TipPenFreehand, str.TipPenHighlighter };
            AddVariantButtons(layout, ref x, y, varW, h, varGap, group, icons, tips, (int)state.PenVar);
            AddSubDivider(layout, ref x, dpi);
            AddStrokeDots(layout, ref x, y, h, group, state.StrokeStep, str, dpi);
            AddSubDivider(layout, ref x, dpi);
            AddColorSwatches(layout, ref x, y, h, group, state.ColorIndex, dpi);
        }
        else if (group == SnipPrimaryGroup.Privacy)
        {
            SnipIconId[] icons = { SnipIconId.BrushMosaic, SnipIconId.Mosaic, SnipIconId.Blur, SnipIconId.Redact };
            string[] tips = { str.TipPrivacyBrushMosaic, str.TipPrivacyRectMosaic, str.TipPrivacyRectBlur, str.TipPrivacyRectBlackout };
            AddVariantButtons(layout, ref x, y, varW, h, varGap, group, icons, tips, (int)state.PrivacyVar);
            AddSubDivider(layout, ref x, dpi);
            AddStrokeDots(layout, ref x, y, h, group, state.StrokeStep, str, dpi);
            // Intentionally no color swatches for Privacy tools
        }
        else if (group == SnipPrimaryGroup.Step)
        {
            AddStrokeDots(layout, ref x, y, h, group, state.StrokeStep, str, dpi);
            AddSubDivider(layout, ref x, dpi);
            AddColorSwatches(layout, ref x, y, h, group, state.ColorIndex, dpi);
            AddSubDivider(layout, ref x, dpi);
            layout.SubItems.Add(new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.SubAction,
                Group = group,
                Action = SnipActionId.ResetStepCounter,
                Icon = SnipIconId.ResetStep,
                Bounds = new RectangleF(x, y, varW, h),
                Enabled = true,
                Active = false,
                TooltipTitle = str.TipStepReset,
                TooltipShortcut = ""
            });
        }
        else if (group == SnipPrimaryGroup.Text)
        {
            SnipIconId[] icons = { SnipIconId.TextOutlined, SnipIconId.TextCard };
            string[] tips = { str.TipTextOutlined, str.TipTextCard };
            AddVariantButtons(layout, ref x, y, varW, h, varGap, group, icons, tips, (int)state.TextVar);
            AddSubDivider(layout, ref x, dpi);

            float pillW = SubTextSizePillW * dpi;
            string[] szTips = { str.TipSizeSmall, str.TipSizeMedium, str.TipSizeLarge };
            for (int i = 0; i < 3; i++)
            {
                layout.SubItems.Add(new SnipToolbarHit
                {
                    Kind = SnipToolbarHitKind.StrokeStep,
                    Group = group,
                    VariantIndex = i,
                    Bounds = new RectangleF(x, y, pillW, h),
                    Enabled = true,
                    Active = (state.StrokeStep == i),
                    TooltipTitle = szTips[i],
                    TooltipShortcut = ""
                });
                x += pillW + (i < 2 ? varGap : 0f);
            }

            AddSubDivider(layout, ref x, dpi);
            AddColorSwatches(layout, ref x, y, h, group, state.ColorIndex, dpi);
        }
    }

    static void AddVariantButtons(
        SnipToolbarLayout layout,
        ref float x,
        float y,
        float w,
        float h,
        float gap,
        SnipPrimaryGroup group,
        SnipIconId[] icons,
        string[] tips,
        int activeVariant)
    {
        for (int i = 0; i < icons.Length; i++)
        {
            layout.SubItems.Add(new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.SubVariant,
                Group = group,
                VariantIndex = i,
                Icon = icons[i],
                Bounds = new RectangleF(x, y, w, h),
                Enabled = true,
                Active = (activeVariant == i),
                TooltipTitle = tips[i],
                TooltipShortcut = ""
            });
            x += w + (i < icons.Length - 1 ? gap : 0f);
        }
    }

    static void AddStrokeDots(
        SnipToolbarLayout layout,
        ref float x,
        float y,
        float h,
        SnipPrimaryGroup group,
        int activeStep,
        SnipUiStrings str,
        float dpi)
    {
        float dotW = SubDotSlotWidth * dpi;
        float dotGap = SubDotGap * dpi;
        string[] tips = { str.TipSizeSmall, str.TipSizeMedium, str.TipSizeLarge };
        for (int i = 0; i < 3; i++)
        {
            layout.SubItems.Add(new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.StrokeStep,
                Group = group,
                VariantIndex = i,
                Bounds = new RectangleF(x, y, dotW, h),
                Enabled = true,
                Active = (activeStep == i),
                TooltipTitle = tips[i],
                TooltipShortcut = ""
            });
            x += dotW + (i < 2 ? dotGap : 0f);
        }
    }

    static void AddColorSwatches(
        SnipToolbarLayout layout,
        ref float x,
        float y,
        float h,
        SnipPrimaryGroup group,
        int activeColorIdx,
        float dpi)
    {
        float swW = SubSwatchSlotWidth * dpi;
        float swGap = SubSwatchGap * dpi;
        int count = SnipThemePalette.AnnotationColors.Length;
        for (int i = 0; i < count; i++)
        {
            layout.SubItems.Add(new SnipToolbarHit
            {
                Kind = SnipToolbarHitKind.ColorSwatch,
                Group = group,
                VariantIndex = i,
                Bounds = new RectangleF(x, y, swW, h),
                Enabled = true,
                Active = (activeColorIdx == i),
                TooltipTitle = "",
                TooltipShortcut = ""
            });
            x += swW + (i < count - 1 ? swGap : 0f);
        }
    }

    static void AddSubDivider(SnipToolbarLayout layout, ref float x, float dpi)
    {
        x += SubDividerMargin * dpi;
        layout.SubDividerXs.Add(x + 0.5f * dpi);
        x += (1f + SubDividerMargin) * dpi;
    }

    static void AddMainAction(
        SnipToolbarLayout layout,
        ref float x,
        float y,
        float btnSz,
        float gap,
        bool addGapAfter,
        SnipActionId action,
        SnipIconId icon,
        bool enabled,
        bool active,
        string tip,
        string shortcut)
    {
        layout.MainItems.Add(new SnipToolbarHit
        {
            Kind = SnipToolbarHitKind.Action,
            Action = action,
            Icon = icon,
            Bounds = new RectangleF(x, y, btnSz, btnSz),
            Enabled = enabled,
            Active = active,
            TooltipTitle = tip,
            TooltipShortcut = shortcut
        });
        x += btnSz + (addGapAfter ? gap : 0f);
    }

    static bool HasGroupedSubVariants(SnipPrimaryGroup grp)
    {
        return grp == SnipPrimaryGroup.Shape
            || grp == SnipPrimaryGroup.Arrow
            || grp == SnipPrimaryGroup.Pen
            || grp == SnipPrimaryGroup.Privacy;
    }

    static SnipIconId ResolvePrimaryGroupIcon(SnipPrimaryGroup grp, SnipToolbarState state)
    {
        switch (grp)
        {
            case SnipPrimaryGroup.Shape:
                if (state.ShapeVar == SnipShapeVariant.RoundRect) return SnipIconId.RoundRect;
                if (state.ShapeVar == SnipShapeVariant.Ellipse) return SnipIconId.Ellipse;
                if (state.ShapeVar == SnipShapeVariant.Line) return SnipIconId.Line;
                return SnipIconId.Rect;

            case SnipPrimaryGroup.Arrow:
                return state.ArrowVar == SnipArrowVariant.Curved ? SnipIconId.CurvedArrow : SnipIconId.Arrow;

            case SnipPrimaryGroup.Pen:
                return state.PenVar == SnipPenVariant.Highlighter ? SnipIconId.Highlighter : SnipIconId.Pen;

            case SnipPrimaryGroup.Privacy:
                if (state.PrivacyVar == SnipPrivacyVariant.RectMosaic) return SnipIconId.Mosaic;
                if (state.PrivacyVar == SnipPrivacyVariant.RectBlur) return SnipIconId.Blur;
                if (state.PrivacyVar == SnipPrivacyVariant.RectBlackout) return SnipIconId.Redact;
                return SnipIconId.BrushMosaic;

            case SnipPrimaryGroup.Step:
                return SnipIconId.StepNumber;

            case SnipPrimaryGroup.Text:
                return SnipIconId.Text;

            default:
                return SnipIconId.Rect;
        }
    }

    static string ResolvePrimaryGroupTitle(SnipPrimaryGroup grp, SnipUiStrings str)
    {
        switch (grp)
        {
            case SnipPrimaryGroup.Shape: return str.TipGroupShape;
            case SnipPrimaryGroup.Arrow: return str.TipGroupArrow;
            case SnipPrimaryGroup.Pen: return str.TipGroupPen;
            case SnipPrimaryGroup.Privacy: return str.TipGroupPrivacy;
            case SnipPrimaryGroup.Step: return str.TipGroupStep;
            case SnipPrimaryGroup.Text: return str.TipGroupText;
            default: return "";
        }
    }

    static string ResolvePrimaryGroupShortcut(SnipPrimaryGroup grp)
    {
        switch (grp)
        {
            case SnipPrimaryGroup.Shape: return "R";
            case SnipPrimaryGroup.Arrow: return "A";
            case SnipPrimaryGroup.Pen: return "P";
            case SnipPrimaryGroup.Privacy: return "M";
            case SnipPrimaryGroup.Step: return "N";
            case SnipPrimaryGroup.Text: return "T";
            default: return "";
        }
    }

    static float ClampHorizontal(float x, float width, Rectangle mon, float margin)
    {
        if (width >= mon.Width)
            return mon.Left;
        float maxX = mon.Right - margin - width;
        float minX = mon.Left + margin;
        if (minX > maxX)
            return mon.Left + (mon.Width - width) * 0.5f;
        if (x > maxX) x = maxX;
        if (x < minX) x = minX;
        return x;
    }

    static void ApplyPressScale(Graphics g, RectangleF bounds, float scale)
    {
        float cx = bounds.X + bounds.Width * 0.5f;
        float cy = bounds.Y + bounds.Height * 0.5f;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-cx, -cy);
    }

    static Color BlendColor(Color a, Color b, float t)
    {
        if (t < 0f) t = 0f;
        if (t > 1f) t = 1f;
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * t),
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    static Color ScaleAlpha(Color c, float factor)
    {
        int a = (int)Math.Round(c.A * factor);
        if (a < 0) a = 0;
        if (a > 255) a = 255;
        return Color.FromArgb(a, c.R, c.G, c.B);
    }

    static Font CreateUiFont(string preferredFamily, float pxSize, FontStyle style)
    {
        string fam = string.IsNullOrEmpty(preferredFamily) ? "Segoe UI" : preferredFamily;
        try { return new Font(fam, Math.Max(8f, pxSize), style, GraphicsUnit.Pixel); }
        catch (Exception) { return new Font("Segoe UI", Math.Max(8f, pxSize), style, GraphicsUnit.Pixel); }
    }

    static StringFormat CreateCenteredStringFormat()
    {
        var fmt = new StringFormat(StringFormat.GenericTypographic);
        fmt.Alignment = StringAlignment.Center;
        fmt.LineAlignment = StringAlignment.Center;
        fmt.FormatFlags |= StringFormatFlags.NoWrap;
        return fmt;
    }

    static SizeF MeasureTextTight(Graphics g, string text, Font font)
    {
        using (var fmt = new StringFormat(StringFormat.GenericTypographic))
        {
            fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            return g.MeasureString(text, font, 2000, fmt);
        }
    }

    static bool OverlapsOtherBar(RectangleF tipRect, RectangleF sourceBtnRect, SnipToolbarLayout layout)
    {
        if (layout == null || !layout.SubBarVisible)
            return false;
        bool fromMain = layout.MainBarRect.IntersectsWith(sourceBtnRect);
        RectangleF otherBar = fromMain ? layout.SubBarRect : layout.MainBarRect;
        return tipRect.IntersectsWith(otherBar);
    }

    static float ClampDpi(float dpi)
    {
        if (dpi < 0.75f) return 1f;
        if (dpi > 4f) return 4f;
        return dpi;
    }

    // ===================== VISUAL COMPARISON SHEET =====================

    public static Bitmap RenderDemoComparison(int coatId, float dpi = 1.25f)
    {
        float d = ClampDpi(dpi);
        int width = (int)Math.Round(960f * d);
        int halfH = (int)Math.Round(332f * d);
        int galleryH = (int)Math.Round(188f * d);
        int height = halfH * 2 + galleryH;

        var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        Bitmap petBadge = null;
        try
        {
            try
            {
                int badgePx = Math.Max(32, (int)Math.Round(48f * d));
                petBadge = StudioWindow.RenderRoundPortrait(coatId, badgePx);
            }
            catch (Exception)
            {
                petBadge = null;
            }

            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // Top band: Light Mode comparison (Idle 1-row + Shape sub-toolbar expanded + Tooltip)
                var lightBand = new Rectangle(0, 0, width, halfH);
                DrawDemoBand(g, lightBand, false, d, petBadge);

                // Middle band: Dark Mode comparison (Idle 1-row + Privacy sub-toolbar expanded + Tooltip)
                var darkBand = new Rectangle(0, halfH, width, halfH);
                DrawDemoBand(g, darkBand, true, d, petBadge);

                // Bottom band: All 29 vector icons crispness check (Light & Dark rows)
                var iconBand = new Rectangle(0, halfH * 2, width, galleryH);
                DrawIconSpecimenStrip(g, iconBand, d);
            }
        }
        finally
        {
            if (petBadge != null) petBadge.Dispose();
        }
        return bmp;
    }

    static void DrawDemoBand(Graphics g, Rectangle band, bool isDark, float dpi, Bitmap petBadge)
    {
        SnipThemePalette pal = SnipThemePalette.Create(isDark, 0);
        Color canvasBg = isDark ? Color.FromArgb(255, 22, 24, 31) : Color.FromArgb(255, 241, 238, 232);
        Color cardBg = isDark ? Color.FromArgb(255, 30, 33, 42) : Color.FromArgb(255, 255, 254, 251);
        Color gridLine = isDark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(16, 40, 34, 28);
        Color labelCol = isDark ? Color.FromArgb(255, 224, 220, 214) : Color.FromArgb(255, 48, 42, 38);
        Color subCol = isDark ? Color.FromArgb(255, 148, 152, 168) : Color.FromArgb(255, 110, 100, 92);

        using (var bg = new SolidBrush(canvasBg))
            g.FillRectangle(bg, band);

        // Subtle background architectural grid so floating bar transparency & shadows read naturally
        float step = 24f * dpi;
        using (var gp = new Pen(gridLine, 1f))
        {
            for (float gx = band.Left + step; gx < band.Right; gx += step)
                g.DrawLine(gp, gx, band.Top, gx, band.Bottom);
            for (float gy = band.Top + step; gy < band.Bottom; gy += step)
                g.DrawLine(gp, band.Left, gy, band.Right, gy);
        }

        // Mock selection area at top of band
        int pad = (int)Math.Round(24f * dpi);
        using (Font hdrFont = CreateUiFont("Segoe UI", 13.5f * dpi, FontStyle.Bold))
        using (Font subFont = CreateUiFont("Segoe UI", 11f * dpi, FontStyle.Regular))
        using (SolidBrush lb = new SolidBrush(labelCol))
        using (SolidBrush sb = new SolidBrush(subCol))
        {
            string title = isDark
                ? "DARK MODE  ·  1-Row Main Bar (Idle) + Contextual Privacy Sub-Toolbar"
                : "LIGHT MODE  ·  1-Row Main Bar (Idle) + Contextual Shape Sub-Toolbar";
            g.DrawString(title, hdrFont, lb, band.Left + pad, band.Top + (int)Math.Round(12f * dpi));

            // Row 1: Idle bar (Sub-toolbar hidden!) + hovered button + tooltip
            int row1SelY = band.Top + (int)Math.Round(40f * dpi);
            int selH = (int)Math.Round(46f * dpi);
            var sel1 = new Rectangle(band.Left + pad, row1SelY, (int)Math.Round(860f * dpi), selH);
            DrawMockSelectionStrip(g, sel1, cardBg, pal, isDark ? "Idle: Sub-toolbar hidden (OCR hovered + Tooltip)" : "Idle: Sub-toolbar hidden (Shapes hovered + Tooltip)", subFont, sb, dpi);

            var idleState = new SnipToolbarState
            {
                ActiveGroup = SnipPrimaryGroup.None,
                CanUndo = true,
                CanRedo = false,
                IncludePetInCapture = !isDark,
                IsDarkTheme = isDark,
                Dpi = dpi,
                LangId = 0,
                NextStepNumber = 1
            };

            // Compute first to get exact button coordinate to hover
            SnipToolbarLayout preIdle = ComputeLayout(idleState, sel1, band);
            SnipToolbarHit hoverTarget = isDark ? FindActionHit(preIdle, SnipActionId.Ocr) : FindGroupHit(preIdle, SnipPrimaryGroup.Shape);
            Point mouseIdle = new Point((int)Math.Round(hoverTarget.Bounds.X + hoverTarget.Bounds.Width * 0.5f), (int)Math.Round(hoverTarget.Bounds.Y + hoverTarget.Bounds.Height * 0.5f));
            SnipToolbarLayout idleLayout = Render(g, idleState, sel1, band, mouseIdle, false, petBadge);
            SnipToolbarHit hoveredHit = idleLayout.HitTest(mouseIdle);
            DrawTooltip(g, hoveredHit, idleState, band, idleLayout);

            // Row 2: Active annotation tool with contextual Sub-toolbar expanded
            int row2SelY = band.Top + (int)Math.Round(162f * dpi);
            var sel2 = new Rectangle(band.Left + pad, row2SelY, (int)Math.Round(860f * dpi), (int)Math.Round(34f * dpi));
            DrawMockSelectionStrip(
                g,
                sel2,
                cardBg,
                pal,
                isDark
                    ? "Active Privacy Group (4 variants + 3 brush dots · ZERO useless color swatches)"
                    : "Active Shape Group (4 variants + 3 stroke dots + 8 color swatches)",
                subFont,
                sb,
                dpi);

            var expandedState = new SnipToolbarState
            {
                ActiveGroup = isDark ? SnipPrimaryGroup.Privacy : SnipPrimaryGroup.Shape,
                ShapeVar = SnipShapeVariant.RoundRect,
                PrivacyVar = SnipPrivacyVariant.BrushMosaic,
                StrokeStep = 1,
                ColorIndex = 1,
                NextStepNumber = 3,
                CanUndo = true,
                CanRedo = true,
                IncludePetInCapture = true,
                IsDarkTheme = isDark,
                Dpi = dpi,
                LangId = 0
            };

            SnipToolbarLayout preExp = ComputeLayout(expandedState, sel2, band);
            SnipToolbarHit expHover = FindActionHit(preExp, SnipActionId.ConfirmCopy);
            Point mouseExp = new Point((int)Math.Round(expHover.Bounds.X + expHover.Bounds.Width * 0.5f), (int)Math.Round(expHover.Bounds.Y + expHover.Bounds.Height * 0.5f));
            Render(g, expandedState, sel2, band, mouseExp, false, petBadge);
        }

        // Clean band separator line
        using (var sep = new Pen(isDark ? Color.FromArgb(255, 48, 52, 66) : Color.FromArgb(255, 218, 212, 204), 1f))
            g.DrawLine(sep, band.Left, band.Bottom - 1, band.Right, band.Bottom - 1);
    }

    static void DrawMockSelectionStrip(Graphics g, Rectangle selRect, Color fill, SnipThemePalette pal, string caption, Font font, Brush brush, float dpi)
    {
        using (var fb = new SolidBrush(fill))
            g.FillRectangle(fb, selRect);
        using (var bp = new Pen(pal.SelectionBorder, 1.5f * dpi))
            g.DrawRectangle(bp, selRect);

        // Corner handles
        float hs = 6f * dpi;
        PointF[] corners =
        {
            new PointF(selRect.Left, selRect.Top),
            new PointF(selRect.Right, selRect.Top),
            new PointF(selRect.Left, selRect.Bottom),
            new PointF(selRect.Right, selRect.Bottom)
        };
        using (var hb = new SolidBrush(pal.HandleFill))
        using (var hp = new Pen(pal.HandleBorder, 1.4f * dpi))
        {
            for (int i = 0; i < corners.Length; i++)
            {
                var hr = new RectangleF(corners[i].X - hs * 0.5f, corners[i].Y - hs * 0.5f, hs, hs);
                g.FillEllipse(hb, hr);
                g.DrawEllipse(hp, hr);
            }
        }

        g.DrawString(caption, font, brush, selRect.Left + 12f * dpi, selRect.Top + 7f * dpi);
    }

    static void DrawIconSpecimenStrip(Graphics g, Rectangle band, float dpi)
    {
        using (var bg = new SolidBrush(Color.FromArgb(255, 248, 246, 242)))
            g.FillRectangle(bg, band);

        int padX = (int)Math.Round(24f * dpi);
        using (Font hdrFont = CreateUiFont("Segoe UI", 12.5f * dpi, FontStyle.Bold))
        using (Font idxFont = CreateUiFont("Segoe UI", 9.0f * dpi, FontStyle.Regular))
        using (SolidBrush hdrB = new SolidBrush(Color.FromArgb(255, 42, 38, 34)))
        using (StringFormat fmt = CreateCenteredStringFormat())
        {
            g.DrawString("ALL 29 PURE-GDI+ VECTOR ICONS (24×24 Grid · 1.75px Round Stroke · Light & Dark)", hdrFont, hdrB, band.Left + padX, band.Top + 10f * dpi);

            Array allIds = Enum.GetValues(typeof(SnipIconId));
            int cols = 15;
            float cellW = (band.Width - padX * 2f) / cols;
            float rowStartY = band.Top + 34f * dpi;
            float rowH = 68f * dpi;

            SnipThemePalette lightPal = SnipThemePalette.Create(false, 0);
            SnipThemePalette darkPal = SnipThemePalette.Create(true, 0);

            for (int i = 0; i < allIds.Length; i++)
            {
                SnipIconId id = (SnipIconId)allIds.GetValue(i);
                int row = i / cols;
                int col = i % cols;
                float cx = band.Left + padX + col * cellW;
                float cy = rowStartY + row * rowH;

                float tileSz = 26f * dpi;
                float iconSz = 17f * dpi;

                // Light chip
                var lightTile = new RectangleF(cx + 2f * dpi, cy, tileSz, tileSz);
                using (var lp = SnipIcons.CreateRoundedRectPath(lightTile, 6f * dpi))
                using (var lb = new SolidBrush(lightPal.SurfaceBg))
                using (var lpen = new Pen(lightPal.SurfaceBorder, 1f))
                {
                    g.FillPath(lb, lp);
                    g.DrawPath(lpen, lp);
                }
                Color lIconCol = (id == SnipIconId.Cancel) ? lightPal.CancelIcon : ((id == SnipIconId.Confirm) ? lightPal.ConfirmIcon : lightPal.IconPrimary);
                SnipIcons.DrawIcon(g, id, CenterRect(lightTile, iconSz), lIconCol, dpi, 3);

                // Dark chip right beside it
                var darkTile = new RectangleF(lightTile.Right + 2f * dpi, cy, tileSz, tileSz);
                using (var dp = SnipIcons.CreateRoundedRectPath(darkTile, 6f * dpi))
                using (var db = new SolidBrush(darkPal.SurfaceBg))
                using (var dpen = new Pen(darkPal.SurfaceBorder, 1f))
                {
                    g.FillPath(db, dp);
                    g.DrawPath(dpen, dp);
                }
                Color dIconCol = (id == SnipIconId.Cancel) ? darkPal.CancelIcon : ((id == SnipIconId.Confirm) ? darkPal.ConfirmIcon : darkPal.IconPrimary);
                SnipIcons.DrawIcon(g, id, CenterRect(darkTile, iconSz), dIconCol, dpi, 3);

                var lblR = new RectangleF(cx, lightTile.Bottom + 2f * dpi, cellW - 2f * dpi, 24f * dpi);
                using (var lb = new SolidBrush(Color.FromArgb(255, 92, 84, 78)))
                    g.DrawString(id.ToString(), idxFont, lb, lblR, fmt);
            }
        }
    }

    static RectangleF CenterRect(RectangleF outer, float size)
    {
        return new RectangleF(
            outer.X + (outer.Width - size) * 0.5f,
            outer.Y + (outer.Height - size) * 0.5f,
            size,
            size);
    }

    static SnipToolbarHit FindGroupHit(SnipToolbarLayout layout, SnipPrimaryGroup grp)
    {
        for (int i = 0; i < layout.MainItems.Count; i++)
            if (layout.MainItems[i].Kind == SnipToolbarHitKind.PrimaryGroup && layout.MainItems[i].Group == grp)
                return layout.MainItems[i];
        return new SnipToolbarHit();
    }

    static SnipToolbarHit FindActionHit(SnipToolbarLayout layout, SnipActionId action)
    {
        for (int i = 0; i < layout.MainItems.Count; i++)
            if (layout.MainItems[i].Kind == SnipToolbarHitKind.Action && layout.MainItems[i].Action == action)
                return layout.MainItems[i];
        return new SnipToolbarHit();
    }

    // ===================== SELF-TEST SUITE =====================

    public static void RunSelfTest()
    {
        // 1. Verify all 29 vector icons, dynamic step numbers, and sub-menu triangle
        SnipIcons.RunSelfTest();

        Rectangle mon = new Rectangle(0, 0, 1920, 1080);
        Rectangle centerSel = new Rectangle(400, 260, 720, 360);

        // 2. Verify main bar buttons (normal mode = 18 items, standalone mode = 16 items) & hit-testing
        var idleState = new SnipToolbarState { ActiveGroup = SnipPrimaryGroup.None, CanUndo = false, CanRedo = true, Dpi = 1.0f };
        SnipToolbarLayout idleLayout = ComputeLayout(idleState, centerSel, mon);
        if (idleLayout.SubBarVisible || idleLayout.SubItems.Count != 0)
            throw new InvalidOperationException("Sub-toolbar must be hidden when ActiveGroup == None");
        if (idleLayout.MainItems.Count != 18)
            throw new InvalidOperationException("Expected 18 main toolbar items in normal mode, got " + idleLayout.MainItems.Count);

        VerifyAllItemsHitTest(idleLayout, idleLayout.MainItems, "MainNormal");
        if (FindActionHit(idleLayout, SnipActionId.Undo).Enabled)
            throw new InvalidOperationException("Undo button should be disabled when CanUndo == false");
        if (!FindActionHit(idleLayout, SnipActionId.Redo).Enabled)
            throw new InvalidOperationException("Redo button should be enabled when CanRedo == true");

        // Standalone edit mode must omit ScrollCapture & GifRecord
        var standState = new SnipToolbarState { StandaloneEditMode = true, Dpi = 1.0f };
        SnipToolbarLayout standLayout = ComputeLayout(standState, centerSel, mon);
        if (standLayout.MainItems.Count != 16)
            throw new InvalidOperationException("Expected 16 main toolbar items in StandaloneEditMode, got " + standLayout.MainItems.Count);
        if (!FindActionHit(standLayout, SnipActionId.ScrollCapture).IsEmpty || !FindActionHit(standLayout, SnipActionId.GifRecord).IsEmpty)
            throw new InvalidOperationException("ScrollCapture and GifRecord must be omitted in StandaloneEditMode");

        // 3. Verify contextual sub-toolbar contents for ALL 6 groups
        AssertSubBarCounts(SnipPrimaryGroup.Shape, 4, 3, 8, 0, centerSel, mon);
        AssertSubBarCounts(SnipPrimaryGroup.Arrow, 2, 3, 8, 0, centerSel, mon);
        AssertSubBarCounts(SnipPrimaryGroup.Pen, 2, 3, 8, 0, centerSel, mon);
        AssertSubBarCounts(SnipPrimaryGroup.Privacy, 4, 3, 0, 0, centerSel, mon); // Zero color swatches!
        AssertSubBarCounts(SnipPrimaryGroup.Step, 0, 3, 8, 1, centerSel, mon);
        AssertSubBarCounts(SnipPrimaryGroup.Text, 2, 3, 8, 0, centerSel, mon);

        // Verify selected annotation activates contextual sub-bar even when ActiveGroup == None
        var selAnnotState = new SnipToolbarState
        {
            ActiveGroup = SnipPrimaryGroup.None,
            HasSelectedAnnotation = true,
            SelectedAnnotationGroup = SnipPrimaryGroup.Arrow,
            Dpi = 1.0f
        };
        SnipToolbarLayout selAnnotLayout = ComputeLayout(selAnnotState, centerSel, mon);
        if (!selAnnotLayout.SubBarVisible || selAnnotLayout.SubItems.Count != 13)
            throw new InvalidOperationException("Selected annotation should open Arrow contextual sub-toolbar");

        // 4. Verify 100%, 150%, 200% DPI clamping at ALL 4 monitor corners + full-screen + negative multi-monitor
        float[] testDpis = { 1.0f, 1.5f, 2.0f };
        Rectangle[] monitors =
        {
            new Rectangle(0, 0, 1920, 1080),
            new Rectangle(-1920, 0, 1920, 1080)
        };

        for (int m = 0; m < monitors.Length; m++)
        {
            Rectangle mRect = monitors[m];
            Rectangle[] testSels =
            {
                new Rectangle(mRect.Left + 8, mRect.Top + 8, 180, 120),                             // Top-left corner
                new Rectangle(mRect.Right - 188, mRect.Top + 8, 180, 120),                          // Top-right corner
                new Rectangle(mRect.Left + 8, mRect.Bottom - 128, 180, 120),                        // Bottom-left corner
                new Rectangle(mRect.Right - 188, mRect.Bottom - 128, 180, 120),                     // Bottom-right corner
                new Rectangle(mRect.Left, mRect.Top, mRect.Width, mRect.Height)                     // Full-screen selection
            };

            for (int d = 0; d < testDpis.Length; d++)
            {
                float dpi = testDpis[d];
                for (int s = 0; s < testSels.Length; s++)
                {
                    var st = new SnipToolbarState
                    {
                        ActiveGroup = SnipPrimaryGroup.Shape,
                        Dpi = dpi,
                        IsDarkTheme = (s % 2 == 1)
                    };
                    SnipToolbarLayout lay = ComputeLayout(st, testSels[s], mRect);
                    AssertRectInsideMonitor(lay.MainBarRect, mRect, "MainBar dpi=" + dpi + " sel=" + s);
                    if (!lay.SubBarVisible)
                        throw new InvalidOperationException("SubBar expected visible for Shape");
                    AssertRectInsideMonitor(lay.SubBarRect, mRect, "SubBar dpi=" + dpi + " sel=" + s);
                    if (lay.MainBarRect.IntersectsWith(lay.SubBarRect))
                        throw new InvalidOperationException("MainBar and SubBar overlap at dpi=" + dpi + " sel=" + s);
                }
            }
        }

        // 5. Render smoke test across all 6 languages, Light/Dark, mouseDown press scale & Tooltip
        using (var canvas = new Bitmap(960, 260, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(canvas))
        {
            for (int lang = 0; lang < SnipUiStrings.Count; lang++)
            {
                var st = new SnipToolbarState
                {
                    ActiveGroup = SnipPrimaryGroup.Text,
                    IsDarkTheme = (lang % 2 == 1),
                    LangId = lang,
                    Dpi = 1.25f,
                    CanUndo = true,
                    CanRedo = true,
                    IncludePetInCapture = true
                };
                Rectangle localMon = new Rectangle(0, 0, canvas.Width, canvas.Height);
                Rectangle localSel = new Rectangle(40, 20, 840, 60);
                SnipToolbarLayout pre = ComputeLayout(st, localSel, localMon);
                SnipToolbarHit first = pre.MainItems[1];
                Point hoverPt = new Point((int)(first.Bounds.X + first.Bounds.Width * 0.5f), (int)(first.Bounds.Y + first.Bounds.Height * 0.5f));

                g.Clear(Color.Transparent);
                SnipToolbarLayout drawn = Render(g, st, localSel, localMon, hoverPt, true, null);
                DrawTooltip(g, drawn.HitTest(hoverPt), st, localMon);
            }
        }

        // 6. Demo comparison sheet render smoke test
        using (Bitmap demo = RenderDemoComparison(0, 1.0f))
        {
            if (demo == null || demo.Width < 800 || demo.Height < 600)
                throw new InvalidOperationException("RenderDemoComparison returned invalid bitmap");
        }
    }

    static void AssertSubBarCounts(
        SnipPrimaryGroup grp,
        int expectedVariants,
        int expectedStrokes,
        int expectedSwatches,
        int expectedSubActions,
        Rectangle sel,
        Rectangle mon)
    {
        var st = new SnipToolbarState { ActiveGroup = grp, Dpi = 1.25f };
        SnipToolbarLayout layout = ComputeLayout(st, sel, mon);
        if (!layout.SubBarVisible)
            throw new InvalidOperationException("SubBar not visible for " + grp);

        int variants = 0, strokes = 0, swatches = 0, subActions = 0;
        for (int i = 0; i < layout.SubItems.Count; i++)
        {
            SnipToolbarHit h = layout.SubItems[i];
            if (h.Kind == SnipToolbarHitKind.SubVariant) variants++;
            else if (h.Kind == SnipToolbarHitKind.StrokeStep) strokes++;
            else if (h.Kind == SnipToolbarHitKind.ColorSwatch) swatches++;
            else if (h.Kind == SnipToolbarHitKind.SubAction) subActions++;
        }

        if (variants != expectedVariants || strokes != expectedStrokes || swatches != expectedSwatches || subActions != expectedSubActions)
            throw new InvalidOperationException(
                "SubBar item count mismatch for " + grp
                + ": got (" + variants + "," + strokes + "," + swatches + "," + subActions + ")"
                + " expected (" + expectedVariants + "," + expectedStrokes + "," + expectedSwatches + "," + expectedSubActions + ")");

        VerifyAllItemsHitTest(layout, layout.SubItems, "Sub/" + grp);
    }

    static void VerifyAllItemsHitTest(SnipToolbarLayout layout, List<SnipToolbarHit> items, string tag)
    {
        for (int i = 0; i < items.Count; i++)
        {
            RectangleF r = items[i].Bounds;
            if (r.Width < 20f || r.Height < 20f)
                throw new InvalidOperationException(tag + " item #" + i + " too small: " + r);

            for (int j = i + 1; j < items.Count; j++)
            {
                if (r.IntersectsWith(items[j].Bounds))
                    throw new InvalidOperationException(tag + " items #" + i + " and #" + j + " overlap");
            }

            PointF center = new PointF(r.X + r.Width * 0.5f, r.Y + r.Height * 0.5f);
            SnipToolbarHit hit = layout.HitTest(center);
            if (hit.IsEmpty || hit.Kind != items[i].Kind || hit.Action != items[i].Action || hit.Group != items[i].Group || hit.VariantIndex != items[i].VariantIndex)
                throw new InvalidOperationException(tag + " hit-test mismatch on item #" + i);
        }
    }

    static void AssertRectInsideMonitor(RectangleF r, Rectangle mon, string tag)
    {
        const float eps = 0.5f;
        if (r.Left < mon.Left - eps || r.Top < mon.Top - eps || r.Right > mon.Right + eps || r.Bottom > mon.Bottom + eps)
            throw new InvalidOperationException(tag + " clipped outside monitor " + mon + ": " + r);
    }
}
