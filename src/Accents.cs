using System;
using System.Drawing;
using System.Drawing.Drawing2D;

internal sealed partial class Cat
{
    SolidBrush shadowBrush;
    int shadowBrushAlpha = -1;
    Font meowFont;
    string meowFontName = "";
    StringFormat meowFmt;
    StringFormat meowWrapFmt;
    Font[] snoozeFonts;
    Font musicNoteFont;
    SolidBrush musicNoteBrush;
    SolidBrush glassesLensBrush;
    Pen glassesRimPen;
    GraphicsPath sweatPath;
    SolidBrush sweatBrush;
    Pen sweatPen;
    readonly PointF[] starPtsBuf = new PointF[10];
    int accentLang;
    int accentTheme;
    float accentUnit = 1f;

    void DisposeAccents()
    {
        DisposeKeyboard();
        if (shadowBrush != null) { shadowBrush.Dispose(); shadowBrush = null; }
        if (meowFont != null) { meowFont.Dispose(); meowFont = null; }
        if (meowFmt != null) { meowFmt.Dispose(); meowFmt = null; }
        if (meowWrapFmt != null) { meowWrapFmt.Dispose(); meowWrapFmt = null; }
        if (musicNoteFont != null) { musicNoteFont.Dispose(); musicNoteFont = null; }
        if (musicNoteBrush != null) { musicNoteBrush.Dispose(); musicNoteBrush = null; }
        if (glassesLensBrush != null) { glassesLensBrush.Dispose(); glassesLensBrush = null; }
        if (glassesRimPen != null) { glassesRimPen.Dispose(); glassesRimPen = null; }
        if (sweatPath != null) { sweatPath.Dispose(); sweatPath = null; }
        if (sweatBrush != null) { sweatBrush.Dispose(); sweatBrush = null; }
        if (sweatPen != null) { sweatPen.Dispose(); sweatPen = null; }
        if (snoozeFonts != null)
        {
            for (int i = 0; i < snoozeFonts.Length; i++)
                if (snoozeFonts[i] != null) { snoozeFonts[i].Dispose(); snoozeFonts[i] = null; }
            snoozeFonts = null;
        }
    }

    void Shadow(Graphics g)
    {
        V a = hips, b = chest;
        double l = a.Dot(Axes.Camera.up), r = b.Dot(Axes.Camera.up);
        float x1 = (float)(a.x + l * .23), y1 = (float)(Axes.Below * (a.Dot(Axes.Camera.nose) + l * .08));
        float x2 = (float)(b.x + r * .23), y2 = (float)(Axes.Below * (b.Dot(Axes.Camera.nose) + r * .08));
        double alt = Math.Max(0, Math.Min(l, r) - 22);
        double shrink = 1 / (1 + alt * .012);
        int shadeA = Math.Max(2, (int)Math.Round(4 * shrink));
        if (shadowBrush == null || shadowBrushAlpha != shadeA)
        {
            if (shadowBrush != null) shadowBrush.Dispose();
            shadowBrush = new SolidBrush(Color.FromArgb(shadeA, 45, 32, 31));
            shadowBrushAlpha = shadeA;
        }
        var ink = shadowBrush;
        float bx0 = Math.Min(x1, x2), by0 = Math.Min(y1, y2), bdx = Math.Abs(x1 - x2), bdy = Math.Abs(y1 - y2);
        float[] fx = new float[4], fy = new float[4];
        bool[] fvis = new bool[4];
        for (int k = 0; k < 4; k++)
        {
            V foot = paws[k];
            if (foot.Dot(Axes.Camera.up) <= 14)
            {
                fvis[k] = true;
                fx[k] = (float)foot.x;
                fy[k] = (float)(Axes.Below * foot.Dot(Axes.Camera.nose));
            }
        }
        bool hasYarn = yarnRadius > 2;
        float yx = (float)yarnPos.x, yy = hasYarn ? (float)(Axes.Below * yarnPos.Dot(Axes.Camera.nose)) : 0;
        for (int i = 0; i < 5; i++)
        {
            float width = (float)((13 + i * 1.5f) * shrink);
            g.FillEllipse(ink, bx0 - width, by0 - width * .35f, bdx + width * 2, bdy + width * .7f);
            float size = 5 + i * .9f, sy = size * .4f, s2 = 2 * size, sy2 = .8f * size;
            for (int k = 0; k < 4; k++)
                if (fvis[k]) g.FillEllipse(ink, fx[k] - size, fy[k] - sy, s2, sy2);
            if (hasYarn)
            {
                float ys = (float)(yarnRadius * .92 + i * 1.1);
                g.FillEllipse(ink, yx - ys, yy - ys * .38f, 2 * ys, .76f * ys);
            }
        }
    }

    static Color FadeColor(Color c, double alpha)
    {
        int a = (int)Math.Round(Ease.Limit(alpha) * c.A);
        return Color.FromArgb(a, c.R, c.G, c.B);
    }

    void DrawSlap(Graphics g, V foot, double power, bool both)
    {
        if (power <= .02) return;
        float gx = (float)(foot.x + body.nose.x * 4.5);
        float gy = (float)(Axes.Below * (foot.Dot(Axes.Camera.nose) + 4.5));
        double spread = 1 - power;
        double baseAngle = Math.Atan2(body.nose.y * .45 + .2, body.nose.x);
        int alpha = (int)Math.Round(235 * Ease.Limit(power * 1.25));
        Color ink = coat == Siamese ? Color.FromArgb(alpha, 78, 52, 55)
                  : coat == Characters.Snowball ? Color.FromArgb(alpha, 232, 240, 252)
                  : Color.FromArgb(alpha, 32, 26, 30);
        using (var pen = new Pen(ink, 2.05f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            int count = both ? 6 : 5;
            double span = both ? 2.65 : 2.35;
            for (int k = 0; k < count; k++)
            {
                double u = (double)k / (count - 1) - .5;
                double ang = baseAngle + u * span;
                double r0 = (both ? 10.5 : 7.5) + spread * 5.5 + (k % 2 == 0 ? 1.1 : 0);
                double r1 = r0 + (both ? 5.6 : 4.8) + 1.8 * power;
                float x0 = gx + (float)(Math.Cos(ang) * r0);
                float y0 = gy + (float)(Math.Sin(ang) * r0 * .52);
                float x1 = gx + (float)(Math.Cos(ang) * r1);
                float y1 = gy + (float)(Math.Sin(ang) * r1 * .52);
                g.DrawLine(pen, x0, y0, x1, y1);
            }
        }
        if (power > .35)
        {
            double a = Ease.Ramp(power, .35, .85);
            using (var br = new SolidBrush(Color.FromArgb((int)(165 * a), 255, 214, 112)))
            {
                float sx = gx + (float)(Math.Cos(baseAngle - 1.2) * (14 + spread * 6));
                float sy = gy + (float)(Math.Sin(baseAngle - 1.2) * (7.5 + spread * 3));
                g.FillEllipse(br, sx - 2.1f, sy - 2.1f, 4.2f, 4.2f);
            }
        }
    }

    static bool HasCjk(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= 0x2E80 && c <= 0xD7FF) return true;
        }
        return false;
    }

    // Bold CJK-aware speech bubble (converted from cat-cursor Mac update 37a8d54!) with dynamic width & safe clamping.
    void DrawMeow(Graphics g, double alpha)
    {
        if (alpha <= .02) return;
        string word = !string.IsNullOrEmpty(p.customBubble)
            ? p.customBubble
            : Locale.LocalizeCallWord(accentLang, Characters.Get(coat).CallWord);
        bool cjk = HasCjk(word);
        string locFont = Locale.FontFamilyOf(accentLang);
        string wantFont = cjk
            ? (accentLang == 4 ? "Meiryo UI" : accentLang == 5 ? "Malgun Gothic" : "Microsoft YaHei UI")
            : (!string.IsNullOrEmpty(locFont) ? locFont : "Segoe UI");
        if (meowFont == null || !string.Equals(meowFontName, wantFont, StringComparison.Ordinal))
        {
            if (meowFont != null) meowFont.Dispose();
            meowFont = new Font(wantFont, cjk ? 12.2f : 11.4f, FontStyle.Bold, GraphicsUnit.Pixel);
            meowFontName = wantFont;
        }
        if (meowFmt == null) meowFmt = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        if (meowWrapFmt == null) meowWrapFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };

        bool isCustom = !string.IsNullOrEmpty(p.customBubble);
        float bw, bh;
        StringFormat activeFmt;
        if (isCustom)
        {
            SizeF wrapped = g.MeasureString(word, meowFont, 156, meowWrapFmt);
            bool multiLine = wrapped.Height > 18f;
            bw = Math.Max(72f, Math.Min(178f, wrapped.Width + 22f));
            bh = multiLine ? 40f : 27f;
            activeFmt = meowWrapFmt;
        }
        else
        {
            SizeF textSz = g.MeasureString(word, meowFont);
            bw = Math.Max(64f, Math.Min(116f, textSz.Width + 20f));
            bh = 27f;
            activeFmt = meowFmt;
        }

        double pop = .86 + .14 * Ease.Smooth(Math.Min(1, alpha * 1.6));
        // Keep speech bubble legible even on Tiny size without clipping canvas edges!
        if (accentUnit > 0.05f && accentUnit < 0.72f)
            pop *= Math.Min(isCustom ? 1.20 : 1.55, 0.72 / accentUnit);
        bool tallEars = spec != null && (spec.Ears == EarKind.SnowballEars || spec.Ears == EarKind.UsagiBunny || spec.Ears == EarKind.BunnyTall || spec.Accessory == AccKind.HeroPrismCrown);
        float maxBx = Math.Max(0f, 108f - bw * 0.5f * (float)pop);
        float bx = (float)Ease.Bound(head.x + (tallEars ? 46 : 16), -maxBx, maxBx);
        float by = (float)Ease.Bound(head.y - (tallEars ? 62 : 52), -122, -46) + (float)(Math.Sin(p.phase * Math.PI * 2) * 1.5);
        int a = (int)Math.Round(250 * Ease.Limit(alpha));
        int strokeA = (int)Math.Round(244 * Ease.Limit(alpha));

        var state = g.Save();
        g.TranslateTransform(bx, by);
        g.ScaleTransform((float)pop, (float)pop);

        using (var fill = new SolidBrush(Color.FromArgb(a, 255, 253, 250)))
        using (var edge = new Pen(Color.FromArgb(strokeA, 28, 22, 28), 2.15f))
        {
            float tx = (float)Ease.Bound((head.x - bx) * (tallEars ? .42 : .55), -24, 24);
            float tyBase = bh * 0.5f + (tallEars ? 3.0f : 2.0f);
            g.FillEllipse(fill, tx * .56f - 3.5f, tyBase, 7.0f, 5.6f);
            g.DrawEllipse(edge, tx * .56f - 3.5f, tyBase, 7.0f, 5.6f);
            g.FillEllipse(fill, tx * .84f - 2.2f, tyBase + 7.6f, 4.4f, 3.8f);
            g.DrawEllipse(edge, tx * .84f - 2.2f, tyBase + 7.6f, 4.4f, 3.8f);

            var rect = new RectangleF(-bw * 0.5f, -bh * 0.5f, bw, bh);
            float cornerD = Math.Min(bh, 27f);
            using (var path = new GraphicsPath())
            {
                path.AddArc(rect.X, rect.Y, cornerD, cornerD, 180, 90);
                path.AddArc(rect.Right - cornerD, rect.Y, cornerD, cornerD, 270, 90);
                path.AddArc(rect.Right - cornerD, rect.Bottom - cornerD, cornerD, cornerD, 0, 90);
                path.AddArc(rect.X, rect.Bottom - cornerD, cornerD, cornerD, 90, 90);
                path.CloseFigure();
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }
            var textRect = new RectangleF(-bw * 0.5f + 6f, -bh * 0.5f + 1.0f, bw - 12f, bh - 2f);
            using (var textBrush = new SolidBrush(Color.FromArgb(strokeA, 20, 16, 20)))
            {
                // Extra bold weight pass for CJK so shouting bubbles pop like macOS .black!
                if (cjk)
                {
                    g.DrawString(word, meowFont, textBrush, new RectangleF(textRect.X + 0.45f, textRect.Y, textRect.Width, textRect.Height), activeFmt);
                }
                g.DrawString(word, meowFont, textBrush, textRect, activeFmt);
            }
        }
        g.Restore(state);
    }

    void DrawSnooze(Graphics g, double alpha)
    {
        if (alpha <= .02) return;
        float ox = (float)(head.x + 16);
        float oy = (float)(head.y - 18);
        for (int k = 0; k < 3; k++)
        {
            double u = Ease.Fraction(beat * .32 + k / 3.0);
            double fade = Ease.Window(u, 0, .18, .75, 1) * alpha;
            if (fade <= .02) continue;
            float x = ox + (float)(u * 15 + Math.Sin(u * Math.PI * 2) * 1.8);
            float y = oy - (float)(u * 36);
            int szIdx = Math.Max(0, Math.Min(7, (int)Math.Round(u * 7.0)));
            if (snoozeFonts == null)
            {
                snoozeFonts = new Font[8];
                for (int si = 0; si < 8; si++)
                    snoozeFonts[si] = new Font("Arial", 7.5f + si, FontStyle.Bold, GraphicsUnit.Pixel);
            }
            int a = (int)Math.Round(195 * fade);
            if (coat == Characters.Snowball)
            {
                // Clean anti-aliased vector Zzz with soft cool-slate rim & snowy-blue core (zero dark GDI+ text fringe!)
                float zs = 5.2f + (float)(u * 4.6);
                float zw = zs * 0.78f;
                using (var zRim = new Pen(Color.FromArgb((int)(a * 0.72), 110, 127, 153), 2.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var zCore = new Pen(Color.FromArgb(a, 236, 244, 255), 1.45f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    PointF[] zPts = { new PointF(x, y), new PointF(x + zw, y), new PointF(x, y + zs), new PointF(x + zw, y + zs) };
                    for (int seg = 0; seg < 3; seg++) g.DrawLine(zRim, zPts[seg], zPts[seg + 1]);
                    for (int seg = 0; seg < 3; seg++) g.DrawLine(zCore, zPts[seg], zPts[seg + 1]);
                }
            }
            else
            {
                using (var ink = new SolidBrush(Color.FromArgb(a, 94, 90, 98)))
                    g.DrawString("Z", snoozeFonts[szIdx], ink, x, y);
            }
        }
    }

    static void DrawHeart(Graphics g, float x, float y, float size, Color fill, Color stroke)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        using (var path = new GraphicsPath())
        {
            float s = size;
            path.AddBezier(0, s * .9f, -s * 1.2f, s * .1f, -s * 1.15f, -s * .85f, 0, -s * .25f);
            path.AddBezier(0, -s * .25f, s * 1.15f, -s * .85f, s * 1.2f, s * .1f, 0, s * .9f);
            path.CloseFigure();
            using (var br = new SolidBrush(fill)) g.FillPath(br, path);
            if (stroke.A > 0)
                using (var pen = new Pen(stroke, 1.1f)) g.DrawPath(pen, path);
        }
        g.Restore(state);
    }

    void DrawHearts(Graphics g, double alpha)
    {
        if (alpha <= .02) return;
        float liftY = (spec != null && (spec.Accessory == AccKind.CapyYuzu || spec.Accessory == AccKind.HeroPrismCrown || spec.Ears == EarKind.CrabEyeStalk)) ? 32f : 22f;
        float cx = (float)head.x, cy = (float)head.y - liftY;
        Color gold = Color.FromArgb(245, 232, 191, 72);
        Color pink = Color.FromArgb(245, 255, 142, 162);
        for (int k = 0; k < 3; k++)
        {
            double u = Ease.Fraction(p.phase * .55 + k * .333);
            double fade = Ease.Window(u, 0, .16, .74, 1) * alpha;
            if (fade <= .02) continue;
            float side = k == 0 ? -19f : k == 1 ? 21f : 14f;
            float hx = cx + side + (float)(Math.Sin(u * Math.PI * 2 + k) * 3.5);
            float hy = cy - (float)(u * 24) + (k == 2 ? 6 : 0);
            float sz = 3.8f + (float)(Math.Sin(u * Math.PI) * 2.0);
            Color baseCol = k != 1 ? pink : gold;
            DrawHeart(g, hx, hy, sz, FadeColor(baseCol, fade), Color.FromArgb((int)(90 * fade), 255, 255, 255));
        }
        if (alpha > .5)
        {
            double vib = Ease.Ramp(alpha, .5, .85);
            int a = (int)Math.Round(125 * vib);
            float mx = (float)((hips.x + chest.x) * .5);
            float my = (float)((hips.y + chest.y) * .5 - 2);
            using (var pen = new Pen(Color.FromArgb(a, 130, 126, 134), 1.45f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                for (int s = -1; s <= 1; s += 2)
                {
                    for (int ring = 0; ring < 2; ring++)
                    {
                        float r = 25f + ring * 4.5f;
                        float start = s < 0 ? 152f : -28f;
                        g.DrawArc(pen, mx - r, my - r * .82f, 2 * r, 1.64f * r, start, 56f);
                    }
                }
            }
        }
    }

    void DrawStar(Graphics g, float x, float y, float outer, Color fill, Color edge)
    {
        float inner = outer * .44f;
        for (int i = 0; i < 10; i++)
        {
            double ang = -Math.PI * .5 + i * Math.PI / 5.0;
            float r = (i % 2 == 0) ? outer : inner;
            starPtsBuf[i] = new PointF(x + (float)(Math.Cos(ang) * r), y + (float)(Math.Sin(ang) * r));
        }
        using (var br = new SolidBrush(fill)) g.FillPolygon(br, starPtsBuf);
        if (edge.A > 0)
            using (var pen = new Pen(edge, .9f)) g.DrawPolygon(pen, starPtsBuf);
    }

    void DrawStars(Graphics g, double alpha)
    {
        if (alpha <= .02) return;
        float cx = (float)(head.x * .65 + chest.x * .35);
        float topY = (float)Math.Min(Math.Min(head.y, chest.y), Math.Min(paws[0].y, paws[1].y));
        float crownClear = (spec != null && (spec.Accessory == AccKind.CapyYuzu || spec.Accessory == AccKind.HeroPrismCrown || spec.Ears == EarKind.CrabEyeStalk)) ? 32f : 22f;
        float cy = Math.Min((float)Math.Min(head.y, chest.y) - crownClear, topY - 12f);
        for (int k = 0; k < 4; k++)
        {
            double ang = p.phase * 2.4 + k * Math.PI * .5;
            float sx = cx + (float)(Math.Cos(ang) * 22);
            float sy = cy + (float)(Math.Sin(ang) * 7.5);
            float depth = .82f + .22f * (float)Math.Sin(ang);
            int a = (int)Math.Round(240 * alpha * (.72 + .28 * Math.Sin(ang)));
            Color fill = Color.FromArgb(a, 244, 200, 66);
            Color rim = Color.FromArgb((int)(a * .55), 168, 120, 24);
            DrawStar(g, sx, sy, 4.3f * depth, fill, rim);
        }
    }

    void DrawSpinner(Graphics g, double alpha)
    {
        if (alpha <= .02) return;
        double sz = (spec != null && spec.Body == BodyArchetype.Crab) ? 20.5 : 17.2;
        V spot = face.nose.z > .15
            ? head + face.Project(0, 6.8, sz) * headSize
            : head + Axes.Camera.up * 26;
        float cx = (float)spot.x, cy = (float)spot.y;
        double phase = Ease.Fraction(beat * 1.25);
        const int dots = 8;
        using (var halo = new SolidBrush(Color.Black))
        using (var dot = new SolidBrush(Color.White))
        {
            for (int k = 0; k < dots; k++)
            {
                double ang = k * Ease.Tau / dots - Math.PI * .5;
                double dist = Ease.Fraction(phase - (double)k / dots);
                double weight = Ease.Limit(1 - dist * 1.15);
                float r = 1.15f + .75f * (float)weight;
                float dx = cx + (float)(Math.Cos(ang) * 4.8);
                float dy = cy + (float)(Math.Sin(ang) * 4.8);
                int bgA = (int)Math.Round((40 + 105 * weight) * alpha);
                int fgA = (int)Math.Round((65 + 190 * weight) * alpha);
                halo.Color = Color.FromArgb(bgA, 48, 42, 48);
                g.FillEllipse(halo, dx - r - .55f, dy - r - .55f, 2 * (r + .55f), 2 * (r + .55f));
                dot.Color = Color.FromArgb(fgA, 255, 255, 255);
                g.FillEllipse(dot, dx - r, dy - r, 2 * r, 2 * r);
            }
        }
    }

    void DrawYarnThread(Graphics g)
    {
        if (yarnRadius < 3) return;
        if (yarnPos.z < Math.Max(head.z, chest.z) - 12) return;
        float x = (float)yarnPos.x, y = (float)yarnPos.y + (float)(yarnRadius * .68);
        float dir = body.nose.x >= 0 ? 1f : -1f;
        float wag = (float)Math.Sin(beat * 3.6) * 2.4f;
        using (var thread = new Pen(Color.FromArgb(205, 190, 45, 89), 1.65f))
        {
            thread.StartCap = LineCap.Round; thread.EndCap = LineCap.Round;
            g.DrawBezier(thread,
                x + dir * 4, y,
                x + dir * 11, y + 6 + wag,
                x + dir * 15, y - 2 - wag,
                x + dir * 23, y + 4 + wag * .5f);
        }
    }

    void DrawScholarGlasses(Graphics g)
    {
        if (!p.wearGlasses || face.nose.z <= 0.18) return;
        // Project lenses directly from species-accurate leftEye / rightEye computed in Fur.cs (zero sink/drift across all 30 pets!)
        V lEye = head + face.Project(leftEye.x, leftEye.y, leftEye.z + 1.4) * headSize;
        V rEye = head + face.Project(rightEye.x, rightEye.y, rightEye.z + 1.4) * headSize;
        float r = (float)Ease.Bound(eyeSize * 1.18 * headSize, 3.8, 6.8);
        if (glassesLensBrush == null) glassesLensBrush = new SolidBrush(Color.FromArgb(46, 175, 224, 255));
        if (glassesRimPen == null) glassesRimPen = new Pen(Color.FromArgb(230, 52, 44, 38), 1.65f);
        g.FillEllipse(glassesLensBrush, (float)lEye.x - r, (float)lEye.y - r, r * 2f, r * 2f);
        g.FillEllipse(glassesLensBrush, (float)rEye.x - r, (float)rEye.y - r, r * 2f, r * 2f);
        g.DrawEllipse(glassesRimPen, (float)lEye.x - r, (float)lEye.y - r, r * 2f, r * 2f);
        g.DrawEllipse(glassesRimPen, (float)rEye.x - r, (float)rEye.y - r, r * 2f, r * 2f);
        float dx = (float)(lEye.x - rEye.x), dy = (float)(lEye.y - rEye.y);
        float dist = (float)Math.Sqrt(dx * dx + dy * dy);
        if (dist > 2f * r + 0.6f)
        {
            float ux = dx / dist, uy = dy / dist;
            g.DrawLine(glassesRimPen, (float)rEye.x + ux * r, (float)rEye.y + uy * r, (float)lEye.x - ux * r, (float)lEye.y - uy * r);
        }
    }

    void DrawSweatDrop(Graphics g)
    {
        if (!p.sweatDrop) return;
        double u = Ease.Fraction(beat * 0.85);
        double hrX, hrY, hrZ;
        HeadDims(out hrX, out hrY, out hrZ);
        float sx = (float)(head.x + hrX * headSize * 0.85);
        float sy = (float)(head.y - hrY * headSize * 0.78 + u * 8.0);
        int a = (int)(225 * Ease.Window(u, 0, 0.15, 0.75, 1.0));
        if (a < 12) return;
        if (sweatPath == null) sweatPath = new GraphicsPath();
        if (sweatBrush == null) sweatBrush = new SolidBrush(Color.FromArgb(a, 78, 178, 252));
        if (sweatPen == null) sweatPen = new Pen(Color.FromArgb(a, 34, 96, 165), 1.1f);
        sweatPath.Reset();
        sweatPath.AddBezier(sx, sy - 5.5f, sx + 4.2f, sy + 0.5f, sx + 3.4f, sy + 5.5f, sx, sy + 5.5f);
        sweatPath.AddBezier(sx, sy + 5.5f, sx - 3.4f, sy + 5.5f, sx - 4.2f, sy + 0.5f, sx, sy - 5.5f);
        sweatPath.CloseFigure();
        sweatBrush.Color = Color.FromArgb(a, 78, 178, 252);
        sweatPen.Color = Color.FromArgb(a, 34, 96, 165);
        g.FillPath(sweatBrush, sweatPath);
        g.DrawPath(sweatPen, sweatPath);
    }

    void DrawMusicNotes(Graphics g)
    {
        if (p.musicPeak <= 0.05) return;
        if (musicNoteFont == null) musicNoteFont = new Font("Segoe UI Symbol", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        if (musicNoteBrush == null) musicNoteBrush = new SolidBrush(Color.White);
        for (int k = 0; k < 2; k++)
        {
            double u = Ease.Fraction(beat * 0.72 + k * 0.5);
            double fade = Ease.Window(u, 0, 0.15, 0.75, 1.0) * Ease.Limit(p.musicPeak * 2.2);
            int a = (int)(235 * fade);
            if (a < 12) continue;
            float nx = (float)(head.x + (k == 0 ? -24.0 : 18.0) + Math.Sin(u * Math.PI * 2) * 4.5);
            float ny = (float)(head.y - 22.0 - u * 26.0);
            musicNoteBrush.Color = k == 0 ? Color.FromArgb(a, 234, 126, 54) : Color.FromArgb(a, 54, 152, 245);
            g.DrawString(k == 0 ? "♪" : "♫", musicNoteFont, musicNoteBrush, nx, ny);
        }
    }

    void DrawSnowballEffects(Graphics g)
    {
        if (coat != Characters.Snowball) return;

        // 1) Fluffy warm-ivory multi-lobe bunny hop & stomp dust clouds drifting OUTWARD behind his feet!
        if (p.snowDust > 0.04)
        {
            double d = Ease.Limit(p.snowDust);
            float gx = (float)((paws[2].x + paws[3].x) * 0.5);
            float gy = (float)(Axes.Below * ((paws[2].Dot(Axes.Camera.nose) + paws[3].Dot(Axes.Camera.nose)) * 0.5) + 0.5);
            int aHalo = (int)Math.Round(135 * d);
            int aMain = (int)Math.Round(215 * d);
            int aHi = (int)Math.Round(240 * d);
            using (var puffHalo = new SolidBrush(Color.FromArgb(aHalo, 198, 212, 230)))
            using (var puffMain = new SolidBrush(Color.FromArgb(aMain, 240, 246, 254)))
            using (var puffHi = new SolidBrush(Color.FromArgb(aHi, 255, 255, 255)))
            {
                // Spread clearly OUTSIDE the hind feet (15..29u) and billow slightly upward!
                float spread = (float)(16.5 + (1.0 - d) * 12.5);
                for (int s = -1; s <= 1; s += 2)
                {
                    float bx = gx + s * spread;
                    float by = gy - (float)(2.2 + (1.0 - d) * 7.5);
                    float r0 = (float)(5.2 + 2.4 * d);
                    float r1 = r0 * 0.76f;
                    float r2 = r0 * 0.54f;
                    // Outer soft cloud lobe
                    g.FillEllipse(puffHalo, bx - r0 - 1f, by - r0 * 0.72f, (r0 + 1f) * 2f, r0 * 1.48f);
                    g.FillEllipse(puffMain, bx - r0, by - r0 * 0.76f, r0 * 2f, r0 * 1.42f);
                    // Secondary upper-outer puff
                    g.FillEllipse(puffMain, bx + s * 4.5f - r1, by - 2.8f - r1 * 0.78f, r1 * 2f, r1 * 1.44f);
                    // Bright crisp snowy top highlight
                    g.FillEllipse(puffHi, bx - s * 1.2f - r2, by - 1.4f - r2 * 0.75f, r2 * 2f, r2 * 1.35f);
                }
            }
        }

        // 2) Clean 3D-cohesive curved Sonic Scream Ripples clearly OUTSIDE the mouth/cheek silhouette!
        if (p.snowAngerFx > 0.06)
        {
            double fx = Ease.Limit(p.snowAngerFx);
            double pulse = 0.90 + 0.10 * Math.Sin(beat * 24.0);
            float dirX = Math.Abs(face.nose.x) > 0.14 ? (face.nose.x > 0 ? 1f : -1f) : 1f;
            float mx = (float)(head.x + dirX * 26.5 + face.nose.x * 6.5);
            float my = (float)(head.y + 6.5);
            float baseAng = dirX > 0 ? -34f : 146f;
            for (int ring = 0; ring < 2; ring++)
            {
                float r = (float)((8.5 + ring * 6.0 + (1.0 - fx) * 3.5) * pulse);
                int a = (int)Math.Round((ring == 0 ? 220 : 150) * fx);
                using (var glowPen = new Pen(Color.FromArgb((int)(a * 0.45), 148, 198, 252), ring == 0 ? 3.2f : 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var corePen = new Pen(Color.FromArgb(a, 255, 253, 248), ring == 0 ? 1.65f : 1.15f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(glowPen, mx - r, my - r * 0.85f, r * 2f, r * 1.70f, baseAng, 68f);
                    g.DrawArc(corePen, mx - r, my - r * 0.85f, r * 2f, r * 1.70f, baseAng, 68f);
                }
            }
        }

        // 3) Luminous Pure-White & Warm-Gold Angelic Sparkles outside head on "Follow me!" whiplash switch!
        if (p.snowSparkle > 0.06)
        {
            double sp = Ease.Limit(p.snowSparkle);
            float[] ox = { -30f, 31f, -24f };
            float[] oy = { -16f, -12f, 6f };
            float[] sz = { 6.2f, 5.2f, 4.0f };
            for (int k = 0; k < 3; k++)
            {
                double tw = 0.62 + 0.38 * Math.Sin(beat * 9.0 + k * 2.1);
                int a = (int)Math.Round(245 * sp * tw);
                if (a < 20) continue;
                float sx = (float)head.x + ox[k];
                float sy = (float)head.y + oy[k] - (float)(Math.Sin(beat * 4.5 + k) * 2.0);
                float r = sz[k] * (float)(0.80 + 0.28 * tw);
                float ri = r * 0.24f;
                PointF[] pts =
                {
                    new PointF(sx, sy - r), new PointF(sx + ri, sy - ri),
                    new PointF(sx + r, sy), new PointF(sx + ri, sy + ri),
                    new PointF(sx, sy + r), new PointF(sx - ri, sy + ri),
                    new PointF(sx - r, sy), new PointF(sx - ri, sy - ri)
                };
                using (var halo = new SolidBrush(Color.FromArgb((int)(a * 0.48), 255, 236, 152)))
                    g.FillEllipse(halo, sx - r * 0.72f, sy - r * 0.72f, r * 1.44f, r * 1.44f);
                using (var br = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                using (var pen = new Pen(Color.FromArgb((int)(a * 0.75), 255, 224, 120), 0.9f))
                {
                    g.FillPolygon(br, pts);
                    g.DrawPolygon(pen, pts);
                }
            }
        }
    }

    void Accents(Graphics g)
    {
        if (KeyboardOut) DrawKeyCaps(g);
        DrawYarnThread(g);
        if (p.idleToyShow > .02)
        {
            Color yCol = accentTheme == 1 ? Color.FromArgb(194, 58, 84) : accentTheme == 2 ? Color.FromArgb(229, 180, 55) : Color.FromArgb(234, 126, 54);
            IdleToys.DrawInScene(g, p.idleToyKind, p.idleToyTime, p.idleToyShow, center, body, yCol);
        }
        DrawScholarGlasses(g);
        DrawSweatDrop(g);
        DrawMusicNotes(g);
        DrawSnowballEffects(g);
        if (p.slapL > .02 && p.slapR > .02) DrawSlap(g, (paws[0] + paws[1]) * .5, Math.Max(p.slapL, p.slapR), true);
        else
        {
            if (p.slapL > .02) DrawSlap(g, paws[0], p.slapL, false);
            if (p.slapR > .02) DrawSlap(g, paws[1], p.slapR, false);
        }
        if (p.spinner > .02) DrawSpinner(g, p.spinner);
        if (p.snooze > .02) DrawSnooze(g, p.snooze);
        if (p.hearts > .02) DrawHearts(g, p.hearts);
        if (p.stars > .02) DrawStars(g, p.stars);
        if (p.call > .02) DrawMeow(g, p.call);
    }
}
