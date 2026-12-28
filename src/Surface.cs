using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading.Tasks;

internal sealed partial class Cat
{
    const int Width = 224, Height = 232, X0 = 112, Y0 = 168;
    readonly int w, h, samples, radius, radiusThin, softD;
    readonly float[] depth;
    readonly byte[] parts, partsCopy;
    readonly int[] pixels, rim, rimThin, integral;
    readonly bool[] sampledCols, sampledRows; // source pixels the DrawDirect downscale actually reads this frame
    Bitmap surface;
    int xMin, xMax, yMin, yMax;
    int dirtyX0, dirtyX1, dirtyY0, dirtyY1;
    int surfDirtyX0, surfDirtyX1, surfDirtyY0, surfDirtyY1;

    public Cat(int density)
    {
        samples = density; w = Width * samples; h = Height * samples;
        depth = new float[w * h];
        parts = new byte[w * h];
        partsCopy = new byte[w * h];
        pixels = new int[w * h];
        integral = new int[w * h];
        sampledCols = new bool[w];
        sampledRows = new bool[h];
        radius = (int)Math.Round(3.15 * samples);
        radiusThin = Math.Max(2, (int)Math.Round(1.70 * samples));
        softD = (int)Math.Round(2.05 * samples);
        rim = new int[radius + 1];
        for (int i = 0; i <= radius; i++) rim[i] = (int)Math.Round(Math.Sqrt(radius * radius - i * i));
        rimThin = new int[radiusThin + 1];
        for (int i = 0; i <= radiusThin; i++) rimThin[i] = (int)Math.Round(Math.Sqrt(radiusThin * radiusThin - i * i));
        dirtyX0 = 0; dirtyX1 = -1; dirtyY0 = 0; dirtyY1 = -1;
        surfDirtyX0 = 0; surfDirtyX1 = -1; surfDirtyY0 = 0; surfDirtyY1 = -1;
    }

    public void Dispose()
    {
        if (surface != null) { surface.Dispose(); surface = null; }
        surfDirtyX0 = 0; surfDirtyX1 = -1; surfDirtyY0 = 0; surfDirtyY1 = -1;
        DisposeAccents();
    }

    unsafe void Clear()
    {
        if (dirtyX1 >= dirtyX0 && dirtyY1 >= dirtyY0)
        {
            int x0 = Math.Max(0, dirtyX0), x1 = Math.Min(w - 1, dirtyX1);
            int y0 = Math.Max(0, dirtyY0), y1 = Math.Min(h - 1, dirtyY1);
            int rowSpan = x1 - x0 + 1;
            fixed (byte* pParts = parts)
            fixed (int* pPix = pixels)
            {
                for (int y = y0; y <= y1; y++)
                {
                    int off = y * w + x0;
                    byte* bp = pParts + off;
                    int* ip = pPix + off;
                    int n = rowSpan;
                    while (n >= 8)
                    {
                        *(long*)bp = 0; bp += 8;
                        ip[0] = 0; ip[1] = 0; ip[2] = 0; ip[3] = 0; ip[4] = 0; ip[5] = 0; ip[6] = 0; ip[7] = 0; ip += 8;
                        n -= 8;
                    }
                    while (n-- > 0) { *bp++ = 0; *ip++ = 0; }
                }
            }
        }
        xMin = w; yMin = h; xMax = yMax = 0;
    }

    void Round(V center, double size, int part)
    {
        double y = center.Dot(Axes.Camera.up) - p.offset.y;
        if (y < size - .3 && part < Tail)
        {
            double fraction = Ease.Bound(y / size, .24, 1);
            double r = size * Math.Pow(fraction, .26);
            Oval(center, Axes.Camera, r, size * fraction, r, part);
        }
        else Ball(center, (float)size, part);
    }

    void Oval(V center, Axes axes, double a, double b, double c, int part)
    {
        double ia = 1 / a, ib = 1 / b, ic = 1 / c;
        V u = axes.side * ia, v = axes.up * ib, q = axes.nose * ic;
        float xx = (float)(u.x * u.x + v.x * v.x + q.x * q.x);
        float yy = (float)(u.y * u.y + v.y * v.y + q.y * q.y);
        float zz = (float)(u.z * u.z + v.z * v.z + q.z * q.z);
        float izz = 1f / zz;
        float xy = (float)(u.x * u.y + v.x * v.y + q.x * q.y);
        float xz = (float)(u.x * u.z + v.x * v.z + q.x * q.z);
        float yz = (float)(u.y * u.z + v.y * v.z + q.y * q.z);
        Span(center, (float)Math.Max(a, Math.Max(b, c)), part,
            xx - xz * xz * izz, yy - yz * yz * izz, 2 * (xy - xz * yz * izz), -xz * izz, -yz * izz, izz);
    }

    void Ball(V center, float size, int part)
    {
        float k = size * size;
        Span(center, size, part, 1f / k, 1f / k, 0, 0, 0, k);
    }

    unsafe void Span(V center, float r, int part, float xx, float yy, float xy, float zx, float zy, float zz)
    {
        float cx = (float)((center.x + X0) * samples - .5f), cy = (float)((center.y + Y0) * samples - .5f);
        int x0 = Math.Max(radius + 1, (int)Math.Floor(cx - r * samples));
        int x1 = Math.Min(w - radius - 2, (int)Math.Ceiling(cx + r * samples));
        int y0 = Math.Max(radius + 1, (int)Math.Floor(cy - r * samples));
        int y1 = Math.Min(h - radius - 2, (int)Math.Ceiling(cy + r * samples));
        if (x0 > x1 || y0 > y1) return;
        if (x0 < xMin) xMin = x0;
        if (x1 > xMax) xMax = x1;
        if (y0 < yMin) yMin = y0;
        if (y1 > yMax) yMax = y1;

        float k = 1f / samples;
        float rZ = (float)Math.Sqrt(zz);
        float cz = (float)center.z;
        float inv2xx = 0.5f / xx;
        float fourXX = 4f * xx;
        byte bPart = (byte)part;
        bool mayFuse = part == Trunk || (part >= Leg && part < Tip);

        fixed (byte* pParts = parts)
        fixed (float* pDepth = depth)
        {
            if (!mayFuse)
            {
                for (int y = y0; y <= y1; y++)
                {
                    float dy = (y - cy) * k;
                    float line = 1f - yy * dy * dy;
                    float skew = dy * xy;
                    float disc = skew * skew + fourXX * line;
                    if (disc <= 0f) continue;
                    float half = (float)Math.Sqrt(disc) * inv2xx;
                    float mid = -skew * inv2xx;
                    int rx0 = (int)Math.Ceiling(cx + (mid - half) * samples);
                    int rx1 = (int)Math.Floor(cx + (mid + half) * samples);
                    if (rx0 < x0) rx0 = x0;
                    if (rx1 > x1) rx1 = x1;
                    if (rx0 > rx1) continue;

                    float z0 = cz + dy * zy;
                    int row = y * w;
                    byte* bp = pParts + row + rx0;
                    float* dp = pDepth + row + rx0;
                    float dx = (rx0 - cx) * k;
                    for (int x = rx0; x <= rx1; x++, dx += k, bp++, dp++)
                    {
                        float inside = line - dx * (xx * dx + skew);
                        if (inside <= 0f) continue;
                        float zBase = z0 + dx * zx;
                        byte old = *bp;
                        if (old != 0 && zBase + rZ <= *dp) continue;
                        float z = zBase + (float)Math.Sqrt(inside * zz);
                        if (old != 0 && z <= *dp) continue;
                        *bp = bPart;
                        *dp = z;
                    }
                }
            }
            else
            {
                const float fuseK = 7.2f;
                const float invFuseK = 1f / fuseK;
                bool isTrunk = part == Trunk;
                for (int y = y0; y <= y1; y++)
                {
                    float dy = (y - cy) * k;
                    float line = 1f - yy * dy * dy;
                    float skew = dy * xy;
                    float disc = skew * skew + fourXX * line;
                    if (disc <= 0f) continue;
                    float half = (float)Math.Sqrt(disc) * inv2xx;
                    float mid = -skew * inv2xx;
                    int rx0 = (int)Math.Ceiling(cx + (mid - half) * samples);
                    int rx1 = (int)Math.Floor(cx + (mid + half) * samples);
                    if (rx0 < x0) rx0 = x0;
                    if (rx1 > x1) rx1 = x1;
                    if (rx0 > rx1) continue;

                    float z0 = cz + dy * zy;
                    int row = y * w;
                    byte* bp = pParts + row + rx0;
                    float* dp = pDepth + row + rx0;
                    float dx = (rx0 - cx) * k;
                    for (int x = rx0; x <= rx1; x++, dx += k, bp++, dp++)
                    {
                        float inside = line - dx * (xx * dx + skew);
                        if (inside <= 0f) continue;
                        float zBase = z0 + dx * zx;
                        byte old = *bp;
                        if (old != 0)
                        {
                            float zOld = *dp;
                            bool fuse = isTrunk ? (old >= Leg && old < Tip) : (old == Trunk);
                            if (zBase + rZ <= (fuse ? zOld - fuseK : zOld)) continue;
                            float z = zBase + (float)Math.Sqrt(inside * zz);
                            if (fuse)
                            {
                                float diff = z - zOld;
                                float adiff = diff < 0 ? -diff : diff;
                                if (adiff < fuseK)
                                {
                                    float f = (fuseK - adiff) * invFuseK;
                                    *dp = (diff > 0 ? z : zOld) + f * f * (fuseK * .25f);
                                    if (diff > 0) *bp = bPart;
                                    continue;
                                }
                            }
                            if (z <= zOld) continue;
                            *bp = bPart;
                            *dp = z;
                        }
                        else
                        {
                            *bp = bPart;
                            *dp = zBase + (float)Math.Sqrt(inside * zz);
                        }
                    }
                }
            }
        }
    }

    static unsafe void StampSoftEllipse(int* dstBase, int dstW, int dstH, float cx, float cy, float rx, float ry, int maxAlpha, ref int dMinX, ref int dMinY, ref int dMaxX, ref int dMaxY)
    {
        if (rx < 1f || ry < 1f || maxAlpha <= 0) return;
        int x0 = Math.Max(0, (int)Math.Floor(cx - rx));
        int x1 = Math.Min(dstW - 1, (int)Math.Ceiling(cx + rx));
        int y0 = Math.Max(0, (int)Math.Floor(cy - ry));
        int y1 = Math.Min(dstH - 1, (int)Math.Ceiling(cy + ry));
        if (x0 > x1 || y0 > y1) return;
        if (x0 < dMinX) dMinX = x0; if (x1 > dMaxX) dMaxX = x1;
        if (y0 < dMinY) dMinY = y0; if (y1 > dMaxY) dMaxY = y1;

        float invRx2 = 1f / (rx * rx), invRy2 = 1f / (ry * ry);
        for (int y = y0; y <= y1; y++)
        {
            float dy = (y + 0.5f) - cy;
            float dy2 = dy * dy * invRy2;
            if (dy2 >= 1f) continue;
            float maxDx = rx * (float)Math.Sqrt(1f - dy2);
            int rx0 = Math.Max(x0, (int)Math.Floor(cx - maxDx));
            int rx1 = Math.Min(x1, (int)Math.Ceiling(cx + maxDx));
            int* dst = dstBase + y * dstW + rx0;
            for (int x = rx0; x <= rx1; x++, dst++)
            {
                float dx = (x + 0.5f) - cx;
                float r2 = dx * dx * invRx2 + dy2;
                if (r2 >= 1f) continue;
                float fall = 1f - r2;
                int sa = (int)(maxAlpha * fall * fall + 0.5f);
                if (sa <= 0) continue;
                int sr = (45 * sa + 127) / 255;
                int sg = (32 * sa + 127) / 255;
                int sb = (31 * sa + 127) / 255;
                int bg = *dst;
                if (bg == 0)
                {
                    *dst = (sa << 24) | (sr << 16) | (sg << 8) | sb;
                }
                else
                {
                    int isa = 255 - sa;
                    int da = sa + ((((bg >> 24) & 255) * isa + 127) / 255);
                    int dr = sr + ((((bg >> 16) & 255) * isa + 127) / 255);
                    int dg = sg + ((((bg >> 8) & 255) * isa + 127) / 255);
                    int db = sb + (((bg & 255) * isa + 127) / 255);
                    if (da > 255) da = 255; if (dr > 255) dr = 255; if (dg > 255) dg = 255; if (db > 255) db = 255;
                    *dst = (da << 24) | (dr << 16) | (dg << 8) | db;
                }
            }
        }
    }

    unsafe void ShadowDirect(int* pDstBase, int dstW, int dstH, float drawX, float drawY, float unit, ref int dMinX, ref int dMinY, ref int dMaxX, ref int dMaxY)
    {
        V a = hips, b = chest;
        double l = a.Dot(Axes.Camera.up), r = b.Dot(Axes.Camera.up);
        float x1 = (float)(a.x + l * .23), y1 = (float)(Axes.Below * (a.Dot(Axes.Camera.nose) + l * .08));
        float x2 = (float)(b.x + r * .23), y2 = (float)(Axes.Below * (b.Dot(Axes.Camera.nose) + r * .08));
        double alt = Math.Max(0, Math.Min(l, r) - 22);
        double shrink = 1.0 / (1.0 + alt * .012);
        int bodyAlpha = Math.Max(8, (int)Math.Round(22 * shrink));
        float cx = drawX + (x1 + x2) * .5f * unit;
        float cy = drawY + (y1 + y2) * .5f * unit;
        float rx = (Math.Abs(x1 - x2) * .5f + (float)(19.5 * shrink)) * unit;
        float ry = (Math.Abs(y1 - y2) * .5f + (float)(6.8 * shrink)) * unit;
        StampSoftEllipse(pDstBase, dstW, dstH, cx, cy, rx, ry, bodyAlpha, ref dMinX, ref dMinY, ref dMaxX, ref dMaxY);

        int footAlpha = Math.Max(6, (int)Math.Round(18 * shrink));
        for (int k = 0; k < 4; k++)
        {
            V foot = paws[k];
            if (foot.Dot(Axes.Camera.up) > 14) continue;
            float fx = drawX + (float)foot.x * unit;
            float fy = drawY + (float)(Axes.Below * foot.Dot(Axes.Camera.nose)) * unit;
            StampSoftEllipse(pDstBase, dstW, dstH, fx, fy, 8.6f * unit, 3.4f * unit, footAlpha, ref dMinX, ref dMinY, ref dMaxX, ref dMaxY);
        }
        if (yarnRadius > 2)
        {
            float yx = drawX + (float)yarnPos.x * unit;
            float yy = drawY + (float)(Axes.Below * yarnPos.Dot(Axes.Camera.nose)) * unit;
            float ys = (float)(yarnRadius * 1.25) * unit;
            StampSoftEllipse(pDstBase, dstW, dstH, yx, yy, ys, ys * .38f, 20, ref dMinX, ref dMinY, ref dMaxX, ref dMaxY);
        }
    }

    // Below 1:1 the bilinear downscale reads only 2x2 of every source cell, so only those pixels are outlined and coloured.
    // Direct zero-copy DIBSection path returning the tight dirty screen rect so ClearDib clears ~75% fewer pixels!
    public unsafe Rectangle DrawDirect(IntPtr dibPixels, int dstW, int dstH, Graphics g, float drawX, float drawY, float unit, int id, Posture pose, double clock, bool showBones = false, int langId = 0, int theme = 0, PetLookOptions look = default(PetLookOptions))
    {
        p = pose;
        coat = id; beat = clock;
        this.look = look;
        accentLang = langId; accentTheme = theme;
        Clear();
        Solve();
        Palette();
        Build();

        if (KeyboardOut && g != null)
        {
            g.ResetTransform();
            g.TranslateTransform(drawX, drawY);
            g.ScaleTransform(unit, unit);
            DrawKeyboard(g);
            g.Flush(FlushIntention.Sync); // the pet is blended straight into the same pixels next
        }

        int dMinX = dstW, dMinY = dstH, dMaxX = -1, dMaxY = -1;
        ShadowDirect((int*)dibPixels, dstW, dstH, drawX, drawY, unit, ref dMinX, ref dMinY, ref dMaxX, ref dMaxY);

        if (xMin <= xMax && yMin <= yMax)
        {
            Soften();
            int outPad = look.OutlineStyle == 3 ? 0 : radius;
            int sxMin = Math.Max(0, xMin - outPad - 2);
            int syMin = Math.Max(0, yMin - outPad - 2);
            int sxMax = Math.Min(w - 2, xMax + outPad + 2);
            int syMax = Math.Min(h - 2, yMax + outPad + 2);

            float scaleToScreen = unit / samples;
            int dx0 = Math.Max(0, (int)Math.Floor(drawX + (sxMin - X0 * samples) * scaleToScreen));
            int dy0 = Math.Max(0, (int)Math.Floor(drawY + (syMin - Y0 * samples) * scaleToScreen));
            int dx1 = Math.Min(dstW - 1, (int)Math.Ceiling(drawX + (sxMax - X0 * samples) * scaleToScreen));
            int dy1 = Math.Min(dstH - 1, (int)Math.Ceiling(drawY + (syMax - Y0 * samples) * scaleToScreen));

            double invScale = samples / (double)unit;
            int stepX16 = (int)Math.Round(invScale * 65536.0);
            double baseSx = ((dx0 + 0.5 - drawX) * invScale + X0 * samples - 0.5);
            double baseSy = ((dy0 + 0.5 - drawY) * invScale + Y0 * samples - 0.5);
            int startSx16 = (int)Math.Round(baseSx * 65536.0);
            int maxSx = w - 2, maxSy = h - 2;
            Array.Clear(sampledCols, 0, w);
            Array.Clear(sampledRows, 0, h);
            for (int dx = dx0, sx16 = startSx16; dx <= dx1; dx++, sx16 += stepX16)
            {
                int sx = sx16 >> 16;
                if (sx >= 0 && sx <= maxSx) sampledCols[sx] = sampledCols[sx + 1] = true;
            }
            for (int dy = dy0; dy <= dy1; dy++)
            {
                int sy = (int)Math.Round((baseSy + (dy - dy0) * invScale) * 65536.0) >> 16;
                if (sy >= 0 && sy <= maxSy) sampledRows[sy] = sampledRows[sy + 1] = true;
            }

            if (look.OutlineStyle != 3) Outline(border, sampledRows);
            int pad = outPad + softD + 2;
            dirtyX0 = xMin - pad; dirtyX1 = xMax + pad;
            dirtyY0 = yMin - pad; dirtyY1 = yMax + pad;

            float k = 1f / samples;
            int gap = Math.Max(1, (int)Math.Round(.6 * samples));
            int gapW = gap * w;
            float nz = 2f * k;
            int spanY = yMax - yMin + 1;
            int area = spanY * (xMax - xMin + 1);
            // High threshold eliminates ThreadPool wakeups on standard sizes (60-144Hz win!)
            if (area >= 72000 && Environment.ProcessorCount >= 4)
            {
                int chunks = Math.Min(4, spanY / 16);
                int step = (spanY + chunks - 1) / chunks;
                Parallel.For(0, chunks, c =>
                {
                    int ys = yMin + c * step;
                    int ye = Math.Min(yMax, ys + step - 1);
                    if (ys <= ye) PaintRows(ys, ye, gap, gapW, k, nz, sampledCols, sampledRows);
                });
            }
            else
            {
                PaintRows(yMin, yMax, gap, gapW, k, nz, sampledCols, sampledRows);
            }

            if (dx0 <= dx1 && dy0 <= dy1)
            {
                if (dx0 < dMinX) dMinX = dx0; if (dx1 > dMaxX) dMaxX = dx1;
                if (dy0 < dMinY) dMinY = dy0; if (dy1 > dMaxY) dMaxY = dy1;

                fixed (int* pSrc = pixels)
                {
                    int* pDstBase = (int*)dibPixels;
                    for (int dy = dy0; dy <= dy1; dy++)
                    {
                        int sy16 = (int)Math.Round((baseSy + (dy - dy0) * invScale) * 65536.0);
                        int sy = sy16 >> 16;
                        if (sy < 0 || sy > maxSy) continue;
                        int fy = (sy16 >> 8) & 255;
                        int ify = 256 - fy;
                        int* row0 = pSrc + sy * w;
                        int* row1 = row0 + w;
                        int* dst = pDstBase + dy * dstW + dx0;
                        int sx16 = startSx16;
                        for (int dx = dx0; dx <= dx1; dx++, sx16 += stepX16, dst++)
                        {
                            int sx = sx16 >> 16;
                            if (sx < 0 || sx > maxSx) continue;
                            int c00 = row0[sx], c10 = row0[sx + 1], c01 = row1[sx], c11 = row1[sx + 1];
                            if ((c00 | c10 | c01 | c11) == 0) continue;

                            int fx = (sx16 >> 8) & 255;
                            int ifx = 256 - fx;
                            int w00 = (ifx * ify) >> 8;
                            int w10 = (fx * ify) >> 8;
                            int w01 = (ifx * fy) >> 8;
                            int w11 = (fx * fy) >> 8;

                            int sa = (((c00 >> 24) & 255) * w00 + ((c10 >> 24) & 255) * w10 + ((c01 >> 24) & 255) * w01 + ((c11 >> 24) & 255) * w11 + 128) >> 8;
                            if (sa == 0) continue;
                            int sr = (((c00 >> 16) & 255) * w00 + ((c10 >> 16) & 255) * w10 + ((c01 >> 16) & 255) * w01 + ((c11 >> 16) & 255) * w11 + 128) >> 8;
                            int sg = (((c00 >> 8) & 255) * w00 + ((c10 >> 8) & 255) * w10 + ((c01 >> 8) & 255) * w01 + ((c11 >> 8) & 255) * w11 + 128) >> 8;
                            int sb = ((c00 & 255) * w00 + (c10 & 255) * w10 + (c01 & 255) * w01 + (c11 & 255) * w11 + 128) >> 8;

                            if (sa >= 255)
                            {
                                *dst = unchecked((int)0xff000000) | (sr << 16) | (sg << 8) | sb;
                            }
                            else
                            {
                                int bg = *dst;
                                if (bg == 0)
                                {
                                    *dst = (sa << 24) | (sr << 16) | (sg << 8) | sb;
                                }
                                else
                                {
                                    int isa = 255 - sa;
                                    int da = sa + ((((bg >> 24) & 255) * isa + 127) / 255);
                                    int dr = sr + ((((bg >> 16) & 255) * isa + 127) / 255);
                                    int dg = sg + ((((bg >> 8) & 255) * isa + 127) / 255);
                                    int db = sb + (((bg & 255) * isa + 127) / 255);
                                    if (da > 255) da = 255; if (dr > 255) dr = 255; if (dg > 255) dg = 255; if (db > 255) db = 255;
                                    *dst = (da << 24) | (dr << 16) | (dg << 8) | db;
                                }
                            }
                        }
                    }
                }
            }
        }

        bool hasAccents = showBones || KeyboardOut || p.slapL > .02 || p.slapR > .02 || p.spinner > .02 || p.snooze > .02 ||
            p.hearts > .02 || p.stars > .02 || p.call > .02 || yarnRadius >= 3 || p.idleToyShow > .02 ||
            p.wearGlasses || p.sweatDrop || p.musicPeak > .05 || !string.IsNullOrEmpty(p.customBubble) ||
            p.snowDust > .02 || p.snowAngerFx > .02 || p.snowSparkle > .02;
        if (hasAccents && g != null)
        {
            accentUnit = unit;
            g.ResetTransform();
            g.TranslateTransform(drawX, drawY);
            g.ScaleTransform(unit, unit);
            Accents(g);
            if (showBones) DrawBones(g);
            return new Rectangle(0, 0, dstW, dstH);
        }
        if (dMaxX < dMinX || dMaxY < dMinY) return Rectangle.Empty;
        int ex0 = Math.Max(0, dMinX - 2), ey0 = Math.Max(0, dMinY - 2);
        int ex1 = Math.Min(dstW - 1, dMaxX + 2), ey1 = Math.Min(dstH - 1, dMaxY + 2);
        return new Rectangle(ex0, ey0, ex1 - ex0 + 1, ey1 - ey0 + 1);
    }

    // Grow the union of all parts once — skipping interior pixels already covered by parts (~75% fewer RAM writes!).
    // Group 2 (Illumination Secret Life of Pets) uses a sleek thin CGI contour (1.70px) instead of chunky 3.15px comic ink!
    unsafe void Outline(int color, bool[] onlyRows)
    {
        if (look.OutlineStyle == 3) return;
        int rLim;
        int[] rTab;
        if (look.OutlineStyle == 1)
        {
            rLim = radius;
            rTab = rim;
            color = RGB(0xf6f6f3);
        }
        else if (look.OutlineStyle == 2)
        {
            rLim = radiusThin;
            rTab = rimThin;
            color = RGB(0x2b242c);
        }
        else
        {
            bool thinCgi = spec != null && spec.Group == 2;
            rLim = thinCgi ? radiusThin : radius;
            rTab = thinCgi ? rimThin : rim;
            if (coat == Characters.Snowball)
            {
                // Soft semi-translucent feathery rim for Snowball (zero chunky vinyl-sticker shell, still legible on white desktop!)
                rLim = Math.Max(1, radiusThin - 1);
                const int aRim = 152;
                int cr = (((color >> 16) & 255) * aRim + 127) / 255;
                int cg = (((color >> 8) & 255) * aRim + 127) / 255;
                int cb = ((color & 255) * aRim + 127) / 255;
                color = (aRim << 24) | (cr << 16) | (cg << 8) | cb;
            }
        }
        fixed (byte* pParts = parts)
        fixed (int* pPix = pixels)
        {
            for (int y = yMin; y <= yMax; y++)
            {
                int row = y * w;
                byte* pr = pParts + row;
                for (int x = xMin; x <= xMax;)
                {
                    if (pr[x] == 0) { x++; continue; }
                    int lo = x;
                    while (x <= xMax && pr[x] != 0) x++;
                    for (int j = -rLim; j <= rLim; j++)
                    {
                        if (onlyRows != null && !onlyRows[y + j]) continue;
                        int d = rTab[j < 0 ? -j : j];
                        int rOff = row + j * w;
                        byte* adj = pParts + rOff;
                        int* dst = pPix + rOff;
                        int a = lo - d, b = x + d;
                        int px = a;
                        for (; px <= b - 8; px += 8)
                        {
                            ulong v = *(ulong*)(adj + px);
                            if (((v - 0x0101010101010101UL) & ~v & 0x8080808080808080UL) == 0) continue; // all 8 covered by parts
                            for (int n = px; n < px + 8; n++)
                                if (adj[n] == 0) dst[n] = color;
                        }
                        for (; px < b; px++)
                            if (adj[px] == 0) dst[px] = color;
                    }
                }
            }
        }
    }

    // Round the union symmetrically using partsCopy (fixes in-place read/write bias!).
    unsafe void Soften()
    {
        int d = softD;
        int left = xMin - d - 1, right = xMax + d, top = yMin - d - 1, bottom = yMax + d;
        int fullArea = (2 * d + 1) * (2 * d + 1);
        int low = (int)(.472 * fullArea), up = w * (d + 1), down = w * d;

        fixed (byte* pParts = parts)
        fixed (byte* pCopy = partsCopy)
        fixed (float* pDepth = depth)
        fixed (int* pInt = integral)
        {
            int* topRow = pInt + top * w + left;
            for (int c = right - left + 1; c > 0; c--) *topRow++ = 0;
            for (int y = top + 1; y <= bottom; y++)
            {
                int sum = 0;
                int rowOff = y * w;
                int* cur = pInt + rowOff + left;
                int* prev = cur - w;
                byte* bp = pParts + rowOff + left + 1;
                byte* cp = pCopy + rowOff + left + 1;
                *cur++ = 0;
                prev++;
                for (int x = left + 1; x <= right; x++, cur++, prev++, bp++, cp++)
                {
                    byte pv = *bp;
                    *cp = pv;
                    if (pv != 0) sum++;
                    *cur = sum + *prev;
                }
            }
            for (int y = yMin; y <= yMax; y++)
            {
                int row = y * w;
                for (int x = xMin, i = row + xMin; x <= xMax; x++, i++)
                {
                    int score = pInt[i + down + d] - pInt[i + down - d - 1] - pInt[i - up + d] + pInt[i - up - d - 1];
                    if (score == fullArea && pCopy[i] != 0) continue;
                    if (score < low) { pParts[i] = 0; continue; }
                    if (pCopy[i] != 0) continue;
                    for (int n = 1; n <= d; n++)
                    {
                        int j = pCopy[i + n] != 0 ? i + n
                              : pCopy[i + w * n] != 0 ? i + w * n
                              : pCopy[i - n] != 0 ? i - n
                              : i - w * n;
                        if (pCopy[j] == 0) continue;
                        pParts[i] = pCopy[j];
                        pDepth[i] = pDepth[j];
                        break;
                    }
                }
            }
        }
    }

    static double CreaseWeightFast(byte i, byte j, float dz, bool snowFrontArm, bool gidgetFrontPaw, bool chibiFrontArm, bool heroLimb, bool whiteCatPaw, bool wildLimb)
    {
        if (j == 0 || i == j || j == Ear || i == Ear || (i >= Tail && j >= Tail)) return 0;
        if (i >= Leg && i < Acc && j >= Leg && j < Acc && ((i - Leg) & 3) == ((j - Leg) & 3)) return 0;
        if (snowFrontArm) return Ease.Ramp(dz, 1.4, 4.8) * .42;
        if (gidgetFrontPaw) return Ease.Ramp(dz, 1.4, 5.2) * .74;
        if (chibiFrontArm) return Ease.Ramp(dz, 0.20, 2.8) * .94;
        if (heroLimb && j == Trunk) return (i >= Tip ? Ease.Ramp(dz, 1.8, 5.8) * .80 : Ease.Ramp(dz, 3.2, 8.0) * .72);
        if (whiteCatPaw && j == Trunk) return Ease.Ramp(dz, 1.8, 5.8) * .64;
        if (wildLimb && j == Trunk) return Ease.Ramp(dz, 1.6, 5.2) * .74;
        if (i == Yarn || j == Yarn) return Ease.Ramp(dz, 1.8, 4.6) * .88;
        bool iAcc = i == Acc || i == Acc2 || i == Acc3;
        bool jAcc = j == Acc || j == Acc2 || j == Acc3;
        if (iAcc && jAcc) return Ease.Ramp(dz, 3.8, 7.6) * .48;
        if (iAcc || jAcc) return Ease.Ramp(dz, 2.4, 5.8) * .78;
        if (i >= Leg && i < Tip && j == Trunk) return Ease.Ramp(dz, 11.5, 16.5) * .62;
        if (i >= Tip && i < Acc && j == Trunk) return Ease.Ramp(dz, 8.5, 13.0) * .75;
        return Ease.Ramp(dz, 4.2, 7.2) * .88;
    }

    unsafe void PaintRows(int yStart, int yEnd, int gap, int gapW, float k, float nz, bool[] onlyCols, bool[] onlyRows)
    {
        int shadingMode = look.ShadingMode;
        bool isDarkCat = coat == Characters.PawBlack || coat == Characters.SantaPaws;
        bool isHero = spec.Costume != CostumeKind.None;
        double heroGearCharge = isHero
            ? Ease.Limit(Math.Max((p.wind - 0.50) * 1.35, Math.Max(p.spark * 0.85, coat == Characters.Pulsechip ? p.musicPeak * 1.2 : 0.0)))
            : 0.0;
        int heroPowerRgb = isHero ? RGB(spec.PowerColor) : 0;
        double heroPulse = isHero ? (0.78 + 0.22 * Math.Sin(beat * 6.0)) : 0.0;
        bool isPawWhite = coat == Characters.PawWhite;
        bool isSlopCgi = spec.Group == 2;
        bool isWildArticulated = coat == Characters.CoralCrab || coat == Characters.Penguin;
        fixed (byte* pParts = parts)
        fixed (float* pDepth = depth)
        fixed (int* pPix = pixels)
        {
            for (int row = yStart; row <= yEnd; row++)
            {
                if (onlyRows != null && !onlyRows[row]) continue;
                double qy = (row + .5) * k - Y0;
                int rowOff = row * w;
                byte* bp = pParts + rowOff + xMin;
                float* dp = pDepth + rowOff + xMin;
                int* ip = pPix + rowOff + xMin;
                double qx = (xMin + .5) * k - X0;
                for (int x = xMin; x <= xMax; x++, qx += k, bp++, dp++, ip++)
                {
                    byte id = *bp;
                    if (id == 0 || (onlyCols != null && !onlyCols[x])) continue;
                    float zc = *dp;
                    float zl = (bp[-1] != 0 && Math.Abs(dp[-1] - zc) < 4.5f) ? dp[-1] : zc;
                    float zr = (bp[1] != 0 && Math.Abs(dp[1] - zc) < 4.5f) ? dp[1] : zc;
                    float zu = (bp[-w] != 0 && Math.Abs(dp[-w] - zc) < 4.5f) ? dp[-w] : zc;
                    float zd = (bp[w] != 0 && Math.Abs(dp[w] - zc) < 4.5f) ? dp[w] : zc;
                    float dzx = zr - zl, dzy = zd - zu;
                    float inv = 1f / (float)Math.Sqrt(dzx * dzx + dzy * dzy + nz * nz);
                    double shade = (.24f * dzx + .62f * dzy + .74f * nz) * inv - .58;
                    int color = Pigment(qx, qy, zc, id, shade);
                    if (shadingMode != 1)
                    {
                        if (isDarkCat && id != Acc && id != Acc2 && id != Acc3 && id != Yarn)
                        {
                            // Silky moonlight-violet Fresnel rim sheen on dark velvet fur (strictly PawBlack & SantaPaws!)
                            double rim = 1.0 - nz * inv;
                            if (rim > 0.34)
                                color = Blend(color, RGB(0x5a4f88), Ease.Ramp(rim, 0.34, 0.88) * 0.42);
                        }
                        else if (isSlopCgi && id != Acc && id != Acc2 && id != Acc3 && id != Yarn)
                        {
                            // Subtle Illumination CGI fur rim-scattering & plush velvet depth strictly on Group 2!
                            double rim = 1.0 - nz * inv;
                            if (coat == Characters.Snowball)
                            {
                                // Fuzzy backlit snow-white fur halo + soft cool ambient core depth (matching movie lighting!)
                                if (rim > 0.50)
                                    color = Blend(color, RGB(0xffffff), Ease.Ramp(rim, 0.50, 0.94) * 0.42);
                                else if (rim > 0.24)
                                    color = Blend(color, RGB(0xc0d0e6), Ease.Window(rim, 0.24, 0.38, 0.44, 0.54) * 0.20);
                            }
                            else if (rim > 0.42)
                            {
                                int lumC = ((color >> 16) & 255) * 3 + ((color >> 8) & 255) * 6 + (color & 255);
                                if (lumC < 1900)
                                    color = Blend(color, RGB(0xebe4dc), Ease.Ramp(rim, 0.42, 0.92) * 0.24);
                                else
                                    color = Blend(color, RGB(0xcad5e6), Ease.Ramp(rim, 0.48, 0.95) * 0.16);
                            }
                        }
                        if (shadingMode == 2 && id != Acc && id != Acc2 && id != Acc3 && id != Yarn)
                        {
                            // Plush Velvet soft rim highlight across all character groups
                            double rimV = 1.0 - nz * inv;
                            if (rimV > 0.44)
                                color = Blend(color, shadeHi, Ease.Ramp(rimV, 0.44, 0.92) * 0.24);
                        }
                        if (isHero && (id == Acc || id == Acc2) && heroGearCharge > 0.06)
                        {
                            // Subtle 3D Fresnel elemental rim shimmer unifying hero gear with D3D11 GPU VFX (0 extra draw calls!)
                            double rimH = 1.0 - nz * inv;
                            if (rimH > 0.34)
                            {
                                double rimK = Ease.Ramp(rimH, 0.34, 0.90) * heroGearCharge * heroPulse * (id == Acc2 ? 0.36 : 0.22);
                                color = Blend(color, heroPowerRgb, rimK);
                            }
                        }
                    }
                    if (id != Trunk && id != Ear)
                    {
                        byte n1 = bp[gap], n2 = bp[-gap], n3 = bp[gapW], n4 = bp[-gapW];
                        if (n1 != id || n2 != id || n3 != id || n4 != id)
                        {
                            bool snowArm = coat == Characters.Snowball && (id == Leg || id == Leg + 1 || id == Tip || id == Tip + 1);
                            bool gidgetPaw = coat == Characters.Gidget && (id == Leg || id == Leg + 1 || id == Tip || id == Tip + 1);
                            bool chibiArm = spec.Body == BodyArchetype.Chibi && (id == Leg || id == Leg + 1 || id == Tip || id == Tip + 1);
                            bool heroLimb = isHero && (id >= Leg && id < Acc);
                            bool whiteCatPaw = isPawWhite && (id == Leg || id == Leg + 1 || id == Tip || id == Tip + 1);
                            bool wildLimb = isWildArticulated && (id == Leg || id == Leg + 1 || id == Tip || id == Tip + 1);
                            double cw = 0, t;
                            if (n1 != id) { t = CreaseWeightFast(id, n1, zc - dp[gap], snowArm, gidgetPaw, chibiArm, heroLimb, whiteCatPaw, wildLimb); if (t > cw) cw = t; }
                            if (n2 != id) { t = CreaseWeightFast(id, n2, zc - dp[-gap], snowArm, gidgetPaw, chibiArm, heroLimb, whiteCatPaw, wildLimb); if (t > cw) cw = t; }
                            if (n3 != id) { t = CreaseWeightFast(id, n3, zc - dp[gapW], snowArm, gidgetPaw, chibiArm, heroLimb, whiteCatPaw, wildLimb); if (t > cw) cw = t; }
                            if (n4 != id) { t = CreaseWeightFast(id, n4, zc - dp[-gapW], snowArm, gidgetPaw, chibiArm, heroLimb, whiteCatPaw, wildLimb); if (t > cw) cw = t; }
                            if (shadingMode == 1) cw *= 0.65;
                            if (cw > .02) color = Blend(color, whiteCatPaw ? RGB(0x9a9db4) : seam, cw);
                        }
                    }
                    *ip = color;
                }
            }
        }
    }

    unsafe void Paint(Graphics g)
    {
        if (xMin > xMax || yMin > yMax) return;
        Soften();
        int outPad = look.OutlineStyle == 3 ? 0 : radius;
        if (look.OutlineStyle != 3) Outline(border, null);
        int pad = outPad + softD + 6;
        dirtyX0 = xMin - pad; dirtyX1 = xMax + pad;
        dirtyY0 = yMin - pad; dirtyY1 = yMax + pad;

        float k = 1f / samples;
        int gap = Math.Max(1, (int)Math.Round(.6 * samples));
        int gapW = gap * w;
        float nz = 2f * k;

        int spanY = yMax - yMin + 1;
        int area = spanY * (xMax - xMin + 1);
        if (area >= 72000 && Environment.ProcessorCount >= 4)
        {
            int chunks = Math.Min(4, spanY / 16);
            int step = (spanY + chunks - 1) / chunks;
            Parallel.For(0, chunks, c =>
            {
                int ys = yMin + c * step;
                int ye = Math.Min(yMax, ys + step - 1);
                if (ys <= ye) PaintRows(ys, ye, gap, gapW, k, nz, null, null);
            });
        }
        else
        {
            PaintRows(yMin, yMax, gap, gapW, k, nz, null, null);
        }

        int padU = 4;
        int innerL = Math.Max(0, (xMin - outPad - 2) / samples);
        int innerT = Math.Max(0, (yMin - outPad - 2) / samples);
        int innerR = Math.Min(Width, (xMax + outPad + 2 + samples) / samples);
        int innerB = Math.Min(Height, (yMax + outPad + 2 + samples) / samples);
        int left = Math.Max(0, innerL - padU);
        int top = Math.Max(0, innerT - padU);
        int right = Math.Min(Width, innerR + padU);
        int bottom = Math.Min(Height, innerB + padU);
        int lx = left * samples, ly = top * samples;
        int bw = (right - left) * samples, bh = (bottom - top) * samples;
        if (bw <= 0 || bh <= 0) return;

        if (lx < dirtyX0) dirtyX0 = lx;
        if (lx + bw - 1 > dirtyX1) dirtyX1 = lx + bw - 1;
        if (ly < dirtyY0) dirtyY0 = ly;
        if (ly + bh - 1 > dirtyY1) dirtyY1 = ly + bh - 1;

        if (surface == null) surface = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        // Copy union of previous & current surface rects so reused Cat instances NEVER retain stale pixels outside innerR/innerB!
        int ux0 = lx, uy0 = ly, ux1 = lx + bw - 1, uy1 = ly + bh - 1;
        if (surfDirtyX1 >= surfDirtyX0 && surfDirtyY1 >= surfDirtyY0)
        {
            if (surfDirtyX0 < ux0) ux0 = surfDirtyX0;
            if (surfDirtyY0 < uy0) uy0 = surfDirtyY0;
            if (surfDirtyX1 > ux1) ux1 = surfDirtyX1;
            if (surfDirtyY1 > uy1) uy1 = surfDirtyY1;
        }
        ux0 = Math.Max(0, ux0); uy0 = Math.Max(0, uy0);
        ux1 = Math.Min(w - 1, ux1); uy1 = Math.Min(h - 1, uy1);
        int uw = ux1 - ux0 + 1, uh = uy1 - uy0 + 1;
        var lockRect = new Rectangle(ux0, uy0, uw, uh);
        var map = surface.LockBits(lockRect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            fixed (int* pSrc = pixels)
            {
                byte* dstBase = (byte*)map.Scan0;
                int stride = map.Stride;
                for (int y = 0; y < uh; y++)
                {
                    int* srcRow = pSrc + (uy0 + y) * w + ux0;
                    int* dstRow = (int*)(dstBase + y * stride);
                    int n = uw;
                    while (n >= 4)
                    {
                        dstRow[0] = srcRow[0]; dstRow[1] = srcRow[1];
                        dstRow[2] = srcRow[2]; dstRow[3] = srcRow[3];
                        dstRow += 4; srcRow += 4; n -= 4;
                    }
                    while (n-- > 0) *dstRow++ = *srcRow++;
                }
            }
        }
        finally { surface.UnlockBits(map); }
        surfDirtyX0 = lx; surfDirtyY0 = ly; surfDirtyX1 = lx + bw - 1; surfDirtyY1 = ly + bh - 1;

        g.DrawImage(surface,
            new RectangleF(innerL - X0, innerT - Y0, innerR - innerL, innerB - innerT),
            new RectangleF(innerL * samples, innerT * samples, (innerR - innerL) * samples, (innerB - innerT) * samples),
            GraphicsUnit.Pixel);
    }
}
