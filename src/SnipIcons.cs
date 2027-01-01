using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Pure-GDI+ vector icon system for Snip V2 toolbar (24x24 normalized grid, 1.75px * dpi stroke,
// rounded caps/joins, optical centering, zero emoji or system symbol fonts).
// Strictly C# 5 compatible (.NET Framework 4.x csc.exe /warn:4 /unsafe).
public static class SnipIcons
{
    public const float GridSize = 24f;
    public const float DefaultStrokePx = 1.75f;

    public static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        if (rect.Width <= 0.01f || rect.Height <= 0.01f)
            return path;

        float maxR = Math.Min(rect.Width, rect.Height) * 0.5f;
        float r = Math.Max(0f, Math.Min(radius, maxR));
        if (r <= 0.1f)
        {
            path.AddRectangle(rect);
            return path;
        }

        float d = r * 2f;
        path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    public static void DrawIcon(Graphics g, SnipIconId id, RectangleF destRect, Color color, float dpi)
    {
        DrawIcon(g, id, destRect, color, dpi, 1);
    }

    public static void DrawIcon(Graphics g, SnipIconId id, RectangleF destRect, Color color, float dpi, int stepNumber)
    {
        if (g == null || destRect.Width <= 0.5f || destRect.Height <= 0.5f)
            return;

        if (id == SnipIconId.StepNumber)
        {
            DrawStepNumberIcon(g, destRect, stepNumber, color, dpi);
            return;
        }

        float effDpi = ClampDpi(dpi);
        float strokeW = DefaultStrokePx * effDpi;
        float thinStrokeW = 1.45f * effDpi;

        GraphicsState sv = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (Matrix xform = BuildGridTransform(destRect))
            using (Pen pen = CreateRoundPen(color, strokeW))
            using (Pen thinPen = CreateRoundPen(color, thinStrokeW))
            using (SolidBrush brush = new SolidBrush(color))
            {
                switch (id)
                {
                    case SnipIconId.Rect:
                        DrawTransformedPath(g, xform, pen, CreateRoundedRectPath(new RectangleF(4f, 5f, 16f, 14f), 1.4f));
                        break;

                    case SnipIconId.RoundRect:
                        DrawTransformedPath(g, xform, pen, CreateRoundedRectPath(new RectangleF(4f, 5f, 16f, 14f), 4.6f));
                        break;

                    case SnipIconId.Ellipse:
                        using (var p = new GraphicsPath())
                        {
                            p.AddEllipse(4f, 5f, 16f, 14f);
                            DrawTransformedPath(g, xform, pen, p);
                        }
                        break;

                    case SnipIconId.Line:
                        using (var p = new GraphicsPath())
                        {
                            p.AddLine(5.2f, 18.8f, 18.8f, 5.2f);
                            DrawTransformedPath(g, xform, pen, p);
                        }
                        break;

                    case SnipIconId.Arrow:
                        DrawArrow(g, xform, pen);
                        break;

                    case SnipIconId.CurvedArrow:
                        DrawCurvedArrow(g, xform, pen);
                        break;

                    case SnipIconId.Pen:
                        DrawPen(g, xform, pen, thinPen);
                        break;

                    case SnipIconId.Highlighter:
                        DrawHighlighter(g, xform, pen, color);
                        break;

                    case SnipIconId.BrushMosaic:
                        DrawBrushMosaic(g, xform, thinPen, brush);
                        break;

                    case SnipIconId.Mosaic:
                        DrawMosaic(g, xform, pen, brush);
                        break;

                    case SnipIconId.Blur:
                        DrawBlurHalftone(g, xform, brush);
                        break;

                    case SnipIconId.Redact:
                        DrawRedact(g, xform, pen, brush);
                        break;

                    case SnipIconId.Text:
                        DrawTextGlyph(g, xform, pen, 5.5f, 18.5f, 5.0f, 19.0f, true);
                        break;

                    case SnipIconId.TextOutlined:
                        DrawTextOutlined(g, xform, pen, color);
                        break;

                    case SnipIconId.TextCard:
                        DrawTextCard(g, xform, pen, thinPen, color);
                        break;

                    case SnipIconId.Ocr:
                        DrawOcr(g, xform, pen, thinPen);
                        break;

                    case SnipIconId.Translate:
                        DrawTranslate(g, xform, thinPen);
                        break;

                    case SnipIconId.ScrollCapture:
                        DrawScrollCapture(g, xform, pen, thinPen);
                        break;

                    case SnipIconId.Gif:
                        DrawGif(g, xform, thinPen, color, effDpi);
                        break;

                    case SnipIconId.Undo:
                        DrawUndoRedo(g, xform, pen, false);
                        break;

                    case SnipIconId.Redo:
                        DrawUndoRedo(g, xform, pen, true);
                        break;

                    case SnipIconId.Save:
                        DrawSave(g, xform, pen);
                        break;

                    case SnipIconId.Pin:
                        DrawPin(g, xform, pen);
                        break;

                    case SnipIconId.Qr:
                        DrawQr(g, xform, thinPen, brush);
                        break;

                    case SnipIconId.Copy:
                        DrawCopy(g, xform, pen);
                        break;

                    case SnipIconId.Cancel:
                        using (var p = new GraphicsPath())
                        {
                            p.AddLine(6.5f, 6.5f, 17.5f, 17.5f);
                            p.StartFigure();
                            p.AddLine(17.5f, 6.5f, 6.5f, 17.5f);
                            DrawTransformedPath(g, xform, pen, p);
                        }
                        break;

                    case SnipIconId.Confirm:
                        using (var p = new GraphicsPath())
                        {
                            p.AddLines(new PointF[]
                            {
                                new PointF(5.0f, 12.6f),
                                new PointF(9.8f, 17.4f),
                                new PointF(19.2f, 7.0f)
                            });
                            DrawTransformedPath(g, xform, pen, p);
                        }
                        break;

                    case SnipIconId.ResetStep:
                        DrawResetStep(g, xform, pen, thinPen);
                        break;
                }
            }
        }
        finally
        {
            g.Restore(sv);
        }
    }

    public static void DrawStepNumberIcon(Graphics g, RectangleF destRect, int stepNumber, Color color, float dpi)
    {
        if (g == null || destRect.Width <= 0.5f || destRect.Height <= 0.5f)
            return;

        int num = stepNumber < 1 ? 1 : (stepNumber > 99 ? 99 : stepNumber);
        float effDpi = ClampDpi(dpi);
        float circleStroke = DefaultStrokePx * effDpi;
        float digitStroke = (num >= 10 ? 1.45f : 1.65f) * effDpi;

        GraphicsState sv = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (Matrix xform = BuildGridTransform(destRect))
            using (Pen circlePen = CreateRoundPen(color, circleStroke))
            using (Pen digitPen = CreateRoundPen(color, digitStroke))
            {
                using (var circle = new GraphicsPath())
                {
                    circle.AddEllipse(3.5f, 3.5f, 17f, 17f);
                    DrawTransformedPath(g, xform, circlePen, circle);
                }

                using (var digits = new GraphicsPath())
                {
                    if (num < 10)
                    {
                        AddVectorDigit(digits, num, 9.6f, 8.2f, 4.8f, 7.6f);
                    }
                    else
                    {
                        int tens = num / 10;
                        int ones = num % 10;
                        AddVectorDigit(digits, tens, 7.2f, 8.7f, 4.0f, 6.6f);
                        AddVectorDigit(digits, ones, 12.8f, 8.7f, 4.0f, 6.6f);
                    }
                    DrawTransformedPath(g, xform, digitPen, digits);
                }
            }
        }
        finally
        {
            g.Restore(sv);
        }
    }

    public static void DrawSubMenuTriangle(Graphics g, RectangleF btnRect, Color col, float dpi)
    {
        if (g == null || btnRect.Width <= 4f || btnRect.Height <= 4f)
            return;

        float effDpi = ClampDpi(dpi);
        float tri = 3.5f * effDpi;
        float inset = 2.8f * effDpi;
        float r = btnRect.Right - inset;
        float b = btnRect.Bottom - inset;

        GraphicsState sv = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            PointF[] pts =
            {
                new PointF(r, b - tri),
                new PointF(r, b),
                new PointF(r - tri, b)
            };
            using (var br = new SolidBrush(col))
                g.FillPolygon(br, pts);
        }
        finally
        {
            g.Restore(sv);
        }
    }

    // Minimalist vector cat head silhouette used only if no rendered petBadge Bitmap is provided.
    public static void DrawFallbackPetGlyph(Graphics g, RectangleF destRect, Color color, float dpi)
    {
        if (g == null || destRect.Width <= 1f || destRect.Height <= 1f)
            return;

        float effDpi = ClampDpi(dpi);
        GraphicsState sv = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (Matrix xform = BuildGridTransform(destRect))
            using (Pen pen = CreateRoundPen(color, 1.55f * effDpi))
            using (SolidBrush br = new SolidBrush(color))
            {
                using (var head = new GraphicsPath())
                {
                    head.AddLines(new PointF[]
                    {
                        new PointF(5.5f, 12.2f),
                        new PointF(5.8f, 5.2f),
                        new PointF(9.8f, 8.2f),
                        new PointF(14.2f, 8.2f),
                        new PointF(18.2f, 5.2f),
                        new PointF(18.5f, 12.2f)
                    });
                    head.AddBezier(18.5f, 12.2f, 18.8f, 17.8f, 15.6f, 19.6f, 12f, 19.6f);
                    head.AddBezier(12f, 19.6f, 8.4f, 19.6f, 5.2f, 17.8f, 5.5f, 12.2f);
                    head.CloseFigure();
                    DrawTransformedPath(g, xform, pen, head);
                }

                FillTransformedCircle(g, xform, br, 9.3f, 13.0f, 1.15f);
                FillTransformedCircle(g, xform, br, 14.7f, 13.0f, 1.15f);

                using (var mouth = new GraphicsPath())
                {
                    mouth.AddLines(new PointF[]
                    {
                        new PointF(11.0f, 15.6f),
                        new PointF(12.0f, 16.4f),
                        new PointF(13.0f, 15.6f)
                    });
                    DrawTransformedPath(g, xform, pen, mouth);
                }
            }
        }
        finally
        {
            g.Restore(sv);
        }
    }

    static void DrawArrow(Graphics g, Matrix xform, Pen pen)
    {
        using (var p = new GraphicsPath())
        {
            p.AddLine(5.2f, 18.8f, 18.4f, 5.6f);
            p.StartFigure();
            p.AddLines(new PointF[]
            {
                new PointF(11.2f, 5.6f),
                new PointF(18.4f, 5.6f),
                new PointF(18.4f, 12.8f)
            });
            DrawTransformedPath(g, xform, pen, p);
        }
    }

    static void DrawCurvedArrow(Graphics g, Matrix xform, Pen pen)
    {
        using (var p = new GraphicsPath())
        {
            p.AddBezier(5.2f, 18.8f, 5.6f, 9.4f, 12.2f, 6.4f, 18.8f, 8.2f);
            AddArrowHead(p, new PointF(18.8f, 8.2f), 6.6f, 1.8f, 5.4f, 38f);
            DrawTransformedPath(g, xform, pen, p);
        }
    }

    static void DrawPen(Graphics g, Matrix xform, Pen pen, Pen thinPen)
    {
        using (var body = new GraphicsPath())
        {
            body.AddPolygon(new PointF[]
            {
                new PointF(4.8f, 19.2f),
                new PointF(6.2f, 14.3f),
                new PointF(15.2f, 5.3f),
                new PointF(18.7f, 8.8f),
                new PointF(9.7f, 17.8f)
            });
            DrawTransformedPath(g, xform, pen, body);
        }

        using (var details = new GraphicsPath())
        {
            details.AddLine(13.2f, 7.3f, 16.7f, 10.8f);
            details.StartFigure();
            details.AddLine(12.8f, 19.2f, 19.4f, 19.2f);
            DrawTransformedPath(g, xform, thinPen, details);
        }
    }

    static void DrawHighlighter(Graphics g, Matrix xform, Pen pen, Color color)
    {
        // Rich translucent highlight band underneath the wide chisel nib
        using (var band = CreateRoundedRectPath(new RectangleF(3.6f, 16.6f, 16.8f, 3.8f), 1.6f))
        using (var tint = new SolidBrush(Color.FromArgb(Math.Max(72, (int)(color.A * 0.44f)), color)))
        {
            band.Transform(xform);
            g.FillPath(tint, band);
        }

        // Broad flat marker barrel + angled flat chisel tip
        using (var p = new GraphicsPath())
        {
            p.AddPolygon(new PointF[]
            {
                new PointF(7.6f, 12.2f),
                new PointF(14.4f, 4.6f),
                new PointF(19.6f, 9.8f),
                new PointF(12.4f, 16.4f)
            });
            p.StartFigure();
            p.AddLines(new PointF[]
            {
                new PointF(7.6f, 12.2f),
                new PointF(5.2f, 16.4f),
                new PointF(9.6f, 16.4f),
                new PointF(12.4f, 16.4f)
            });
            DrawTransformedPath(g, xform, pen, p);
        }
    }

    static void DrawBrushMosaic(Graphics g, Matrix xform, Pen thinPen, SolidBrush brush)
    {
        // Unframed organic mosaic tile cluster (immediately distinct from Pen and framed RectMosaic)
        float cell = 3.55f;
        float[,] solidTiles =
        {
            { 4.2f, 4.8f },
            { 11.4f, 4.8f },
            { 7.8f, 8.4f },
            { 4.2f, 12.0f },
            { 11.4f, 12.0f },
            { 7.8f, 15.6f },
            { 15.0f, 15.6f }
        };
        for (int i = 0; i < solidTiles.GetLength(0); i++)
        {
            using (var tile = CreateRoundedRectPath(new RectangleF(solidTiles[i, 0], solidTiles[i, 1], cell, cell), 0.65f))
            {
                tile.Transform(xform);
                g.FillPath(brush, tile);
            }
        }

        // Subtle outlined trailing tiles for freehand brush feel (no rectangular outer box)
        float[,] faintTiles =
        {
            { 15.0f, 8.4f },
            { 4.2f, 15.6f }
        };
        using (var faint = new SolidBrush(Color.FromArgb(Math.Max(60, (int)(brush.Color.A * 0.36f)), brush.Color)))
        {
            for (int i = 0; i < faintTiles.GetLength(0); i++)
            {
                using (var tile = CreateRoundedRectPath(new RectangleF(faintTiles[i, 0], faintTiles[i, 1], cell, cell), 0.65f))
                {
                    tile.Transform(xform);
                    g.FillPath(faint, tile);
                }
            }
        }

        // Compact sparkling brush trail cue in top-right
        using (var cue = new GraphicsPath())
        {
            cue.AddLine(16.6f, 4.4f, 19.6f, 4.4f);
            cue.StartFigure();
            cue.AddLine(18.1f, 2.9f, 18.1f, 5.9f);
            DrawTransformedPath(g, xform, thinPen, cue);
        }
    }

    static void DrawMosaic(Graphics g, Matrix xform, Pen pen, SolidBrush brush)
    {
        using (var frame = CreateRoundedRectPath(new RectangleF(4.2f, 4.5f, 15.6f, 15.0f), 2.2f))
            DrawTransformedPath(g, xform, pen, frame);

        // 3x3 crisp alternating checkerboard cells inside frame
        float ox = 6.2f;
        float oy = 6.4f;
        float cw = 3.85f;
        float ch = 3.72f;
        int[,] cells = { { 0, 0 }, { 2, 0 }, { 1, 1 }, { 0, 2 }, { 2, 2 } };
        for (int i = 0; i < cells.GetLength(0); i++)
        {
            float cx = ox + cells[i, 0] * cw;
            float cy = oy + cells[i, 1] * ch;
            using (var sq = new GraphicsPath())
            {
                sq.AddRectangle(new RectangleF(cx, cy, cw, ch));
                sq.Transform(xform);
                g.FillPath(brush, sq);
            }
        }
    }

    static void DrawBlurHalftone(Graphics g, Matrix xform, SolidBrush brush)
    {
        // Zalo-inspired 3x3 halftone dot cluster: large center, medium cardinals, delicate corners
        float[] coords = { 6.0f, 12.0f, 18.0f };
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                int manhattan = Math.Abs(r - 1) + Math.Abs(c - 1);
                float radius = (manhattan == 0) ? 2.55f : (manhattan == 1 ? 1.85f : 1.15f);
                FillTransformedCircle(g, xform, brush, coords[c], coords[r], radius);
            }
        }
    }

    static void DrawRedact(Graphics g, Matrix xform, Pen pen, SolidBrush brush)
    {
        // Crisp outer selection frame enclosing a solid blackout block (unmistakable redact-area icon)
        using (var frame = CreateRoundedRectPath(new RectangleF(4.0f, 5.2f, 16.0f, 13.6f), 2.2f))
            DrawTransformedPath(g, xform, pen, frame);

        using (var core = CreateRoundedRectPath(new RectangleF(6.8f, 8.0f, 10.4f, 8.0f), 1.0f))
        {
            core.Transform(xform);
            g.FillPath(brush, core);
        }
    }

    static void DrawTextGlyph(Graphics g, Matrix xform, Pen pen, float x0, float x1, float y0, float y1, bool serifs)
    {
        float cx = (x0 + x1) * 0.5f;
        using (var p = new GraphicsPath())
        {
            if (serifs)
            {
                p.AddLines(new PointF[]
                {
                    new PointF(x0, y0 + 2.1f),
                    new PointF(x0, y0),
                    new PointF(x1, y0),
                    new PointF(x1, y0 + 2.1f)
                });
            }
            else
            {
                p.AddLine(x0, y0, x1, y0);
            }

            p.StartFigure();
            p.AddLine(cx, y0, cx, y1);
            p.StartFigure();
            float foot = (x1 - x0) * 0.24f;
            p.AddLine(cx - foot, y1, cx + foot, y1);
            DrawTransformedPath(g, xform, pen, p);
        }
    }

    static void DrawTextOutlined(Graphics g, Matrix xform, Pen pen, Color color)
    {
        // Clean halo-style open T with soft ghost outline glow to distinguish from TextCard
        using (Pen halo = CreateRoundPen(Color.FromArgb(Math.Max(40, (int)(color.A * 0.24f)), color), pen.Width * 2.1f))
            DrawTextGlyph(g, xform, halo, 5.6f, 18.4f, 5.2f, 18.8f, true);
        DrawTextGlyph(g, xform, pen, 5.6f, 18.4f, 5.2f, 18.8f, true);
    }

    static void DrawTextCard(Graphics g, Matrix xform, Pen pen, Pen thinPen, Color color)
    {
        using (var card = CreateRoundedRectPath(new RectangleF(3.6f, 5.2f, 16.8f, 13.6f), 3.4f))
        {
            using (var fill = new SolidBrush(Color.FromArgb(Math.Max(28, (int)(color.A * 0.14f)), color)))
            using (var clone = (GraphicsPath)card.Clone())
            {
                clone.Transform(xform);
                g.FillPath(fill, clone);
            }
            DrawTransformedPath(g, xform, thinPen, card);
        }

        DrawTextGlyph(g, xform, pen, 8.2f, 15.8f, 8.8f, 15.4f, false);
    }

    static void DrawOcr(Graphics g, Matrix xform, Pen pen, Pen thinPen)
    {
        // 4 crisp viewfinder corners + 3 aligned text rows inside
        using (var corners = new GraphicsPath())
        {
            corners.AddLines(new PointF[] { new PointF(4.0f, 8.4f), new PointF(4.0f, 4.0f), new PointF(8.4f, 4.0f) });
            corners.StartFigure();
            corners.AddLines(new PointF[] { new PointF(15.6f, 4.0f), new PointF(20.0f, 4.0f), new PointF(20.0f, 8.4f) });
            corners.StartFigure();
            corners.AddLines(new PointF[] { new PointF(4.0f, 15.6f), new PointF(4.0f, 20.0f), new PointF(8.4f, 20.0f) });
            corners.StartFigure();
            corners.AddLines(new PointF[] { new PointF(15.6f, 20.0f), new PointF(20.0f, 20.0f), new PointF(20.0f, 15.6f) });
            DrawTransformedPath(g, xform, pen, corners);
        }

        using (var rows = new GraphicsPath())
        {
            rows.AddLine(7.6f, 9.0f, 16.4f, 9.0f);
            rows.StartFigure();
            rows.AddLine(7.6f, 12.0f, 16.4f, 12.0f);
            rows.StartFigure();
            rows.AddLine(7.6f, 15.0f, 13.6f, 15.0f);
            DrawTransformedPath(g, xform, thinPen, rows);
        }
    }

    static void DrawTranslate(Graphics g, Matrix xform, Pen thinPen)
    {
        // Pure-vector "文" (top-left) + "A" (bottom-right) in Lucide Languages balance
        using (var p = new GraphicsPath())
        {
            // 文
            p.AddLine(8.0f, 4.2f, 8.0f, 6.2f);
            p.StartFigure();
            p.AddLine(4.0f, 6.8f, 12.2f, 6.8f);
            p.StartFigure();
            p.AddBezier(10.6f, 6.8f, 9.8f, 10.6f, 7.6f, 13.0f, 4.4f, 14.4f);
            p.StartFigure();
            p.AddBezier(6.0f, 8.8f, 7.6f, 11.2f, 9.6f, 12.8f, 11.8f, 13.8f);

            // A
            p.StartFigure();
            p.AddLines(new PointF[]
            {
                new PointF(12.2f, 19.6f),
                new PointF(15.8f, 10.4f),
                new PointF(19.4f, 19.6f)
            });
            p.StartFigure();
            p.AddLine(13.5f, 16.6f, 18.1f, 16.6f);

            DrawTransformedPath(g, xform, thinPen, p);
        }
    }

    static void DrawScrollCapture(Graphics g, Matrix xform, Pen pen, Pen thinPen)
    {
        // Vertical frame side rails (open top/bottom like scrolling viewport) + center bidirectional arrow
        using (var rails = new GraphicsPath())
        {
            rails.AddLines(new PointF[] { new PointF(7.2f, 4.2f), new PointF(4.6f, 4.2f), new PointF(4.6f, 19.8f), new PointF(7.2f, 19.8f) });
            rails.StartFigure();
            rails.AddLines(new PointF[] { new PointF(16.8f, 4.2f), new PointF(19.4f, 4.2f), new PointF(19.4f, 19.8f), new PointF(16.8f, 19.8f) });
            DrawTransformedPath(g, xform, thinPen, rails);
        }

        using (var arrow = new GraphicsPath())
        {
            arrow.AddLine(12.0f, 5.8f, 12.0f, 18.2f);
            arrow.StartFigure();
            arrow.AddLines(new PointF[] { new PointF(9.1f, 8.7f), new PointF(12.0f, 5.8f), new PointF(14.9f, 8.7f) });
            arrow.StartFigure();
            arrow.AddLines(new PointF[] { new PointF(9.1f, 15.3f), new PointF(12.0f, 18.2f), new PointF(14.9f, 15.3f) });
            DrawTransformedPath(g, xform, pen, arrow);
        }
    }

    static void DrawGif(Graphics g, Matrix xform, Pen thinPen, Color color, float dpi)
    {
        using (var frame = CreateRoundedRectPath(new RectangleF(3.2f, 5.4f, 17.6f, 13.2f), 3.0f))
            DrawTransformedPath(g, xform, thinPen, frame);

        // Pure-vector crisp "GIF" micro-letters centered inside frame
        using (Pen glyphPen = CreateRoundPen(color, 1.32f * dpi))
        using (var text = new GraphicsPath())
        {
            // G (x: 5.8..9.5, y: 9.0..15.0)
            text.AddLines(new PointF[]
            {
                new PointF(9.4f, 9.5f),
                new PointF(8.6f, 9.0f),
                new PointF(6.8f, 9.0f),
                new PointF(5.9f, 10.0f),
                new PointF(5.9f, 14.0f),
                new PointF(6.8f, 15.0f),
                new PointF(8.7f, 15.0f),
                new PointF(9.5f, 14.1f),
                new PointF(9.5f, 12.3f),
                new PointF(8.0f, 12.3f)
            });

            // I (x: 12.1, y: 9.0..15.0)
            text.StartFigure();
            text.AddLine(12.1f, 9.0f, 12.1f, 15.0f);

            // F (x: 14.6..17.9, y: 9.0..15.0)
            text.StartFigure();
            text.AddLines(new PointF[]
            {
                new PointF(14.7f, 15.0f),
                new PointF(14.7f, 9.0f),
                new PointF(17.9f, 9.0f)
            });
            text.StartFigure();
            text.AddLine(14.7f, 12.1f, 17.2f, 12.1f);

            DrawTransformedPath(g, xform, glyphPen, text);
        }
    }

    static void DrawUndoRedo(Graphics g, Matrix xform, Pen pen, bool isRedo)
    {
        using (var p = new GraphicsPath())
        {
            if (!isRedo)
            {
                p.AddLines(new PointF[]
                {
                    new PointF(8.6f, 6.2f),
                    new PointF(4.8f, 9.8f),
                    new PointF(8.6f, 13.4f)
                });
                p.StartFigure();
                p.AddLine(5.2f, 9.8f, 14.4f, 9.8f);
                p.AddArc(10.0f, 9.8f, 8.8f, 8.6f, 270f, 180f);
                p.AddLine(14.4f, 18.4f, 9.4f, 18.4f);
            }
            else
            {
                p.AddLines(new PointF[]
                {
                    new PointF(15.4f, 6.2f),
                    new PointF(19.2f, 9.8f),
                    new PointF(15.4f, 13.4f)
                });
                p.StartFigure();
                p.AddLine(18.8f, 9.8f, 9.6f, 9.8f);
                p.AddArc(5.2f, 9.8f, 8.8f, 8.6f, 270f, -180f);
                p.AddLine(9.6f, 18.4f, 14.6f, 18.4f);
            }
            DrawTransformedPath(g, xform, pen, p);
        }
    }

    static void DrawSave(Graphics g, Matrix xform, Pen pen)
    {
        using (var p = new GraphicsPath())
        {
            // Downward arrow
            p.AddLine(12.0f, 4.4f, 12.0f, 14.6f);
            p.StartFigure();
            p.AddLines(new PointF[]
            {
                new PointF(8.4f, 11.2f),
                new PointF(12.0f, 14.8f),
                new PointF(15.6f, 11.2f)
            });
            // Clean tray
            p.StartFigure();
            p.AddLines(new PointF[]
            {
                new PointF(4.8f, 14.8f),
                new PointF(4.8f, 17.6f)
            });
            p.AddArc(4.8f, 15.8f, 3.2f, 3.2f, 180f, -90f);
            p.AddLine(6.4f, 19.0f, 17.6f, 19.0f);
            p.AddArc(16.0f, 15.8f, 3.2f, 3.2f, 90f, -90f);
            p.AddLine(19.2f, 17.6f, 19.2f, 14.8f);
            DrawTransformedPath(g, xform, pen, p);
        }
    }

    static void DrawPin(Graphics g, Matrix xform, Pen pen)
    {
        // Classic 45-degree tilted thumbtack (WeChat/Lucide Pin)
        using (var p = new GraphicsPath())
        {
            // Head cap
            p.AddLine(13.6f, 4.6f, 19.4f, 10.4f);
            // Tapered body connecting head to flange
            p.StartFigure();
            p.AddLine(14.6f, 5.6f, 10.6f, 9.6f);
            p.StartFigure();
            p.AddLine(18.4f, 9.4f, 14.4f, 13.4f);
            // Flange bar
            p.StartFigure();
            p.AddLine(8.2f, 9.2f, 14.8f, 15.8f);
            // Needle
            p.StartFigure();
            p.AddLine(11.3f, 12.7f, 5.0f, 19.0f);
            DrawTransformedPath(g, xform, pen, p);
        }
    }

    static void DrawQr(Graphics g, Matrix xform, Pen thinPen, SolidBrush brush)
    {
        // 3 corner finder squares
        using (var finders = new GraphicsPath())
        {
            AddSmallRoundedBox(finders, 4.4f, 4.4f, 5.4f, 5.4f, 0.9f);
            AddSmallRoundedBox(finders, 14.2f, 4.4f, 5.4f, 5.4f, 0.9f);
            AddSmallRoundedBox(finders, 4.4f, 14.2f, 5.4f, 5.4f, 0.9f);
            DrawTransformedPath(g, xform, thinPen, finders);
        }

        // Bottom-right QR matrix pattern + tiny center dots in finder boxes
        float[,] dots =
        {
            { 6.3f, 6.3f, 1.6f },
            { 16.1f, 6.3f, 1.6f },
            { 6.3f, 16.1f, 1.6f },
            { 13.8f, 13.8f, 2.3f },
            { 17.4f, 13.8f, 2.3f },
            { 13.8f, 17.4f, 2.3f },
            { 17.4f, 17.4f, 2.3f }
        };
        for (int i = 0; i < dots.GetLength(0); i++)
        {
            // Leave one module empty (skip index 4) for authentic asymmetric QR texture
            if (i == 4) continue;
            using (var sq = new GraphicsPath())
            {
                sq.AddRectangle(new RectangleF(dots[i, 0], dots[i, 1], dots[i, 2], dots[i, 2]));
                sq.Transform(xform);
                g.FillPath(brush, sq);
            }
        }
    }

    static void DrawCopy(Graphics g, Matrix xform, Pen pen)
    {
        using (var front = CreateRoundedRectPath(new RectangleF(8.8f, 8.6f, 10.6f, 11.0f), 2.1f))
            DrawTransformedPath(g, xform, pen, front);

        using (var back = new GraphicsPath())
        {
            back.AddLine(6.6f, 15.2f, 6.0f, 15.2f);
            back.AddArc(4.6f, 12.4f, 2.8f, 2.8f, 90f, 90f);
            back.AddLine(4.6f, 13.8f, 4.6f, 6.0f);
            back.AddArc(4.6f, 4.6f, 2.8f, 2.8f, 180f, 90f);
            back.AddLine(6.0f, 4.6f, 13.8f, 4.6f);
            back.AddArc(12.4f, 4.6f, 2.8f, 2.8f, 270f, 90f);
            back.AddLine(15.2f, 6.0f, 15.2f, 6.6f);
            DrawTransformedPath(g, xform, pen, back);
        }
    }

    static void DrawResetStep(Graphics g, Matrix xform, Pen pen, Pen thinPen)
    {
        // Mathematically tangent CCW circular reset arrow ending cleanly at 215 deg + vector "1"
        using (var arc = new GraphicsPath())
        {
            float r = 7.8f;
            arc.AddArc(12f - r, 12f - r, r * 2f, r * 2f, 135f, -280f);
            double endRad = 215.0 * Math.PI / 180.0;
            float ex = 12f + r * (float)Math.Cos(endRad);
            float ey = 12f + r * (float)Math.Sin(endRad);
            // CCW tangent direction at angle theta in Y-down screen space: (sin theta, -cos theta)
            AddArrowHead(arc, new PointF(ex, ey), (float)Math.Sin(endRad), -(float)Math.Cos(endRad), 3.6f, 40f);
            DrawTransformedPath(g, xform, pen, arc);
        }

        using (var one = new GraphicsPath())
        {
            AddVectorDigit(one, 1, 10.2f, 8.9f, 3.6f, 6.2f);
            DrawTransformedPath(g, xform, thinPen, one);
        }
    }

    static void AddArrowHead(GraphicsPath path, PointF tip, float dirX, float dirY, float wingLen, float halfAngleDeg)
    {
        float len = (float)Math.Sqrt(dirX * dirX + dirY * dirY);
        if (len < 0.001f) return;
        float bx = -dirX / len;
        float by = -dirY / len;
        double rad = halfAngleDeg * Math.PI / 180.0;
        float cos = (float)Math.Cos(rad);
        float sin = (float)Math.Sin(rad);

        PointF w1 = new PointF(tip.X + (bx * cos - by * sin) * wingLen, tip.Y + (bx * sin + by * cos) * wingLen);
        PointF w2 = new PointF(tip.X + (bx * cos + by * sin) * wingLen, tip.Y + (-bx * sin + by * cos) * wingLen);
        path.StartFigure();
        path.AddLines(new PointF[] { w1, tip, w2 });
    }

    static void AddSmallRoundedBox(GraphicsPath path, float x, float y, float w, float h, float r)
    {
        using (var box = CreateRoundedRectPath(new RectangleF(x, y, w, h), r))
            path.AddPath(box, false);
    }

    // Pure-vector crisp geometric digits 0..9 on any normalized box (zero font jitter across DPIs).
    static void AddVectorDigit(GraphicsPath path, int digit, float x, float y, float w, float h)
    {
        float xMid = x + w * 0.5f;
        float xR = x + w;
        float yMid = y + h * 0.5f;
        float yB = y + h;

        path.StartFigure();
        switch (digit)
        {
            case 0:
                path.AddEllipse(x + w * 0.05f, y, w * 0.90f, h);
                break;

            case 1:
                path.AddLines(new PointF[]
                {
                    new PointF(x + w * 0.22f, y + h * 0.24f),
                    new PointF(xMid + w * 0.04f, y),
                    new PointF(xMid + w * 0.04f, yB)
                });
                path.StartFigure();
                path.AddLine(x + w * 0.14f, yB, xR - w * 0.10f, yB);
                break;

            case 2:
                path.AddArc(x + w * 0.05f, y, w * 0.90f, h * 0.46f, 195f, 195f);
                path.AddLine(x + w * 0.06f, yB, xR, yB);
                break;

            case 3:
                path.AddArc(x + w * 0.08f, y, w * 0.84f, h * 0.48f, 215f, 235f);
                path.StartFigure();
                path.AddArc(x + w * 0.04f, yMid - h * 0.01f, w * 0.92f, h * 0.51f, 270f, 230f);
                break;

            case 4:
                path.AddLines(new PointF[]
                {
                    new PointF(xR - w * 0.16f, yB),
                    new PointF(xR - w * 0.16f, y),
                    new PointF(x, y + h * 0.65f),
                    new PointF(xR, y + h * 0.65f)
                });
                break;

            case 5:
                path.AddLines(new PointF[]
                {
                    new PointF(xR - w * 0.04f, y),
                    new PointF(x + w * 0.10f, y),
                    new PointF(x + w * 0.06f, y + h * 0.44f)
                });
                path.AddArc(x + w * 0.04f, y + h * 0.42f, w * 0.92f, h * 0.58f, 245f, 240f);
                break;

            case 6:
                path.AddBezier(xR - w * 0.12f, y + h * 0.04f, x + w * 0.12f, y + h * 0.06f, x, y + h * 0.42f, x + w * 0.04f, y + h * 0.72f);
                path.StartFigure();
                path.AddEllipse(x + w * 0.04f, y + h * 0.44f, w * 0.92f, h * 0.56f);
                break;

            case 7:
                path.AddLines(new PointF[]
                {
                    new PointF(x + w * 0.04f, y),
                    new PointF(xR, y),
                    new PointF(x + w * 0.30f, yB)
                });
                break;

            case 8:
                path.AddEllipse(x + w * 0.10f, y, w * 0.80f, h * 0.47f);
                path.StartFigure();
                path.AddEllipse(x + w * 0.04f, y + h * 0.47f, w * 0.92f, h * 0.53f);
                break;

            case 9:
                path.AddEllipse(x + w * 0.04f, y, w * 0.92f, h * 0.54f);
                path.StartFigure();
                path.AddBezier(xR - w * 0.04f, y + h * 0.28f, xR, y + h * 0.72f, x + w * 0.76f, yB, x + w * 0.16f, yB - h * 0.04f);
                break;
        }
    }

    static Matrix BuildGridTransform(RectangleF destRect)
    {
        float side = Math.Min(destRect.Width, destRect.Height);
        float ox = destRect.X + (destRect.Width - side) * 0.5f;
        float oy = destRect.Y + (destRect.Height - side) * 0.5f;
        float sc = side / GridSize;
        var m = new Matrix();
        m.Translate(ox, oy);
        m.Scale(sc, sc);
        return m;
    }

    static Pen CreateRoundPen(Color color, float width)
    {
        var p = new Pen(color, Math.Max(1.0f, width));
        p.StartCap = LineCap.Round;
        p.EndCap = LineCap.Round;
        p.LineJoin = LineJoin.Round;
        return p;
    }

    static void DrawTransformedPath(Graphics g, Matrix xform, Pen pen, GraphicsPath path)
    {
        path.Transform(xform);
        g.DrawPath(pen, path);
    }

    static void FillTransformedCircle(Graphics g, Matrix xform, SolidBrush brush, float cx, float cy, float r)
    {
        using (var p = new GraphicsPath())
        {
            p.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
            p.Transform(xform);
            g.FillPath(brush, p);
        }
    }

    internal static float ClampDpi(float dpi)
    {
        if (dpi < 0.75f) return 1f;
        if (dpi > 4f) return 4f;
        return dpi;
    }

    public static void RunSelfTest()
    {
        Array allIds = Enum.GetValues(typeof(SnipIconId));
        if (allIds.Length != 29)
            throw new InvalidOperationException("Expected 29 SnipIconId values, got " + allIds.Length);

        float[] dpis = { 1.0f, 1.5f, 2.0f };
        for (int d = 0; d < dpis.Length; d++)
        {
            float dpi = dpis[d];
            int sz = (int)Math.Round(32f * dpi);
            float pad = 7f * dpi;
            var iconRect = new RectangleF(pad, pad, sz - pad * 2f, sz - pad * 2f);

            for (int i = 0; i < allIds.Length; i++)
            {
                SnipIconId id = (SnipIconId)allIds.GetValue(i);
                using (var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        DrawIcon(g, id, iconRect, Color.FromArgb(255, 38, 35, 32), dpi, 3);
                    }

                    int litPixels;
                    float cx, cy;
                    MeasureRenderedCoverage(bmp, out litPixels, out cx, out cy);
                    if (litPixels < (int)(18 * dpi * dpi))
                        throw new InvalidOperationException("SnipIcon " + id + " at dpi " + dpi + " rendered too few pixels (" + litPixels + ")");

                    float center = sz * 0.5f;
                    float maxDrift = 5.0f * dpi;
                    if (Math.Abs(cx - center) > maxDrift || Math.Abs(cy - center) > maxDrift)
                        throw new InvalidOperationException("SnipIcon " + id + " center-of-mass drifted: (" + cx + "," + cy + ") vs " + center);
                }
            }
        }

        // Verify dynamic step numbers 1, 2, 12, 99 render distinct non-empty bitmaps
        byte[] hash1 = RenderStepSignature(1, 1.5f);
        byte[] hash2 = RenderStepSignature(2, 1.5f);
        byte[] hash12 = RenderStepSignature(12, 1.5f);
        byte[] hash99 = RenderStepSignature(99, 1.5f);
        if (BytesEqual(hash1, hash2) || BytesEqual(hash1, hash12) || BytesEqual(hash12, hash99))
            throw new InvalidOperationException("Dynamic StepNumber icon failed to differentiate step numbers");

        // Verify sub-menu triangle renders strictly in the bottom-right quadrant
        using (var triBmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(triBmp))
            {
                g.Clear(Color.Transparent);
                DrawSubMenuTriangle(g, new RectangleF(0, 0, 32, 32), Color.FromArgb(255, 38, 35, 32), 1.0f);
            }
            int lit;
            float cx, cy;
            MeasureRenderedCoverage(triBmp, out lit, out cx, out cy);
            if (lit < 4 || cx < 24f || cy < 24f)
                throw new InvalidOperationException("DrawSubMenuTriangle did not render in bottom-right corner (" + lit + ", " + cx + "," + cy + ")");
        }
    }

    static byte[] RenderStepSignature(int step, float dpi)
    {
        int sz = (int)Math.Round(32f * dpi);
        using (var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                DrawStepNumberIcon(g, new RectangleF(7f * dpi, 7f * dpi, 18f * dpi, 18f * dpi), step, Color.Black, dpi);
            }
            byte[] alpha = new byte[sz * sz];
            int idx = 0;
            for (int y = 0; y < sz; y++)
                for (int x = 0; x < sz; x++)
                    alpha[idx++] = bmp.GetPixel(x, y).A;
            return alpha;
        }
    }

    static bool BytesEqual(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    static void MeasureRenderedCoverage(Bitmap bmp, out int count, out float cx, out float cy)
    {
        count = 0;
        double sumX = 0.0;
        double sumY = 0.0;
        double sumW = 0.0;
        int w = bmp.Width;
        int h = bmp.Height;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                byte a = bmp.GetPixel(x, y).A;
                if (a > 24)
                {
                    count++;
                    sumX += (x + 0.5) * a;
                    sumY += (y + 0.5) * a;
                    sumW += a;
                }
            }
        }
        if (sumW > 0.0)
        {
            cx = (float)(sumX / sumW);
            cy = (float)(sumY / sumW);
        }
        else
        {
            cx = 0f;
            cy = 0f;
        }
    }
}
