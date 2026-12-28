using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Pure C# 5 Animated GIF89a Encoder (5-bit RGB Median-Cut 256-Color Quantizer + Strict Spec LZW Compressor)
// + Lightweight Region Screen Recorder Overlay (5-30s GIF with Click Ripples & WDA_EXCLUDEFROMCAPTURE).
static class Gif89aEncoder
{
    sealed class ColorBox
    {
        public int R0, R1, G0, G1, B0, B1;
        public int Count;
    }

    public static void Encode(IList<Bitmap> frames, int delayCentiseconds, Stream output)
    {
        if (frames == null || frames.Count == 0) throw new ArgumentException("No GIF frames");
        Bitmap first = null;
        for (int i = 0; i < frames.Count; i++) { if (frames[i] != null) { first = frames[i]; break; } }
        if (first == null) throw new ArgumentException("All GIF frames null");
        int w = first.Width;
        int h = first.Height;
        if (w <= 0 || h <= 0 || w > 4096 || h > 4096) throw new ArgumentOutOfRangeException("Invalid GIF dimensions");

        byte[] palette;
        byte[] lut = BuildGlobalPalette(frames, out palette);

        WriteAscii(output, "GIF89a");
        WriteU16(output, (ushort)w);
        WriteU16(output, (ushort)h);
        output.WriteByte(0xF7);
        output.WriteByte(0x00);
        output.WriteByte(0x00);
        output.Write(palette, 0, 768);

        // Netscape 2.0 loop extension
        output.WriteByte(0x21);
        output.WriteByte(0xFF);
        output.WriteByte(0x0B);
        WriteAscii(output, "NETSCAPE2.0");
        output.WriteByte(0x03);
        output.WriteByte(0x01);
        WriteU16(output, 0);
        output.WriteByte(0x00);

        byte[] indices = new byte[w * h];
        ushort delay = (ushort)Math.Max(2, Math.Min(65535, delayCentiseconds));

        for (int f = 0; f < frames.Count; f++)
        {
            Bitmap bmp = frames[f];
            if (bmp == null || bmp.Width != w || bmp.Height != h) continue;
            MapFrameToIndices(bmp, lut, indices);

            output.WriteByte(0x21);
            output.WriteByte(0xF9);
            output.WriteByte(0x04);
            output.WriteByte(0x04);
            WriteU16(output, delay);
            output.WriteByte(0x00);
            output.WriteByte(0x00);

            output.WriteByte(0x2C);
            WriteU16(output, 0);
            WriteU16(output, 0);
            WriteU16(output, (ushort)w);
            WriteU16(output, (ushort)h);
            output.WriteByte(0x00);

            WriteLzwData(output, indices, 8);
        }

        output.WriteByte(0x3B);
    }

    static unsafe byte[] BuildGlobalPalette(IList<Bitmap> frames, out byte[] paletteRgb)
    {
        int[] hist = new int[32768];
        int stepF = Math.Max(1, frames.Count / 12);
        for (int fi = 0; fi < frames.Count; fi += stepF)
        {
            Bitmap bmp = frames[fi];
            if (bmp == null) continue;
            int w = bmp.Width, h = bmp.Height;
            int stepP = Math.Max(1, (w * h) / 40000);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte* scan0 = (byte*)bd.Scan0;
                int stride = bd.Stride;
                int idx = 0;
                for (int y = 0; y < h; y++)
                {
                    byte* row = scan0 + y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        if ((idx++ % stepP) != 0) continue;
                        int b = row[x * 4] >> 3;
                        int g = row[x * 4 + 1] >> 3;
                        int r = row[x * 4 + 2] >> 3;
                        hist[(r << 10) | (g << 5) | b]++;
                    }
                }
            }
            finally { bmp.UnlockBits(bd); }
        }

        var boxes = new List<ColorBox>(256);
        ColorBox root = FitBox(hist, 0, 31, 0, 31, 0, 31);
        if (root != null) boxes.Add(root);

        while (boxes.Count < 256)
        {
            int bestIdx = -1;
            int bestScore = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                ColorBox bx = boxes[i];
                int span = Math.Max(bx.R1 - bx.R0, Math.Max(bx.G1 - bx.G0, bx.B1 - bx.B0));
                if (span <= 0 || bx.Count < 2) continue;
                int score = bx.Count * span;
                if (score > bestScore) { bestScore = score; bestIdx = i; }
            }
            if (bestIdx < 0) break;
            ColorBox split = boxes[bestIdx];
            ColorBox a, bBox;
            if (!SplitBox(hist, split, out a, out bBox)) break;
            boxes[bestIdx] = a;
            boxes.Add(bBox);
        }

        paletteRgb = new byte[768];
        int[] palR = new int[256], palG = new int[256], palB = new int[256];
        int used = boxes.Count;
        for (int i = 0; i < used; i++)
        {
            ColorBox bx = boxes[i];
            long sr = 0, sg = 0, sb = 0, total = 0;
            for (int r = bx.R0; r <= bx.R1; r++)
                for (int g = bx.G0; g <= bx.G1; g++)
                    for (int b = bx.B0; b <= bx.B1; b++)
                    {
                        int c = hist[(r << 10) | (g << 5) | b];
                        if (c == 0) continue;
                        sr += (long)r * c; sg += (long)g * c; sb += (long)b * c; total += c;
                    }
            int ar = total > 0 ? (int)((sr * 255) / (total * 31)) : 0;
            int ag = total > 0 ? (int)((sg * 255) / (total * 31)) : 0;
            int ab = total > 0 ? (int)((sb * 255) / (total * 31)) : 0;
            palR[i] = ar; palG[i] = ag; palB[i] = ab;
            paletteRgb[i * 3] = (byte)ar;
            paletteRgb[i * 3 + 1] = (byte)ag;
            paletteRgb[i * 3 + 2] = (byte)ab;
        }
        if (used == 0) used = 1;

        byte[] lut = new byte[32768];
        for (int r = 0; r < 32; r++)
        {
            int rr = (r << 3) | (r >> 2);
            for (int g = 0; g < 32; g++)
            {
                int gg = (g << 3) | (g >> 2);
                for (int b = 0; b < 32; b++)
                {
                    int bb = (b << 3) | (b >> 2);
                    int best = 0, bestD = int.MaxValue;
                    for (int i = 0; i < used; i++)
                    {
                        int dr = rr - palR[i], dg = gg - palG[i], db = bb - palB[i];
                        int d = dr * dr * 3 + dg * dg * 4 + db * db * 2;
                        if (d < bestD) { bestD = d; best = i; if (d == 0) break; }
                    }
                    lut[(r << 10) | (g << 5) | b] = (byte)best;
                }
            }
        }
        return lut;
    }

    static ColorBox FitBox(int[] hist, int r0, int r1, int g0, int g1, int b0, int b1)
    {
        int mr0 = 31, mr1 = 0, mg0 = 31, mg1 = 0, mb0 = 31, mb1 = 0, cnt = 0;
        for (int r = r0; r <= r1; r++)
            for (int g = g0; g <= g1; g++)
                for (int b = b0; b <= b1; b++)
                {
                    int c = hist[(r << 10) | (g << 5) | b];
                    if (c == 0) continue;
                    cnt += c;
                    if (r < mr0) mr0 = r; if (r > mr1) mr1 = r;
                    if (g < mg0) mg0 = g; if (g > mg1) mg1 = g;
                    if (b < mb0) mb0 = b; if (b > mb1) mb1 = b;
                }
        if (cnt == 0) return null;
        return new ColorBox { R0 = mr0, R1 = mr1, G0 = mg0, G1 = mg1, B0 = mb0, B1 = mb1, Count = cnt };
    }

    static bool SplitBox(int[] hist, ColorBox bx, out ColorBox a, out ColorBox bOut)
    {
        a = null; bOut = null;
        int dr = bx.R1 - bx.R0, dg = bx.G1 - bx.G0, db = bx.B1 - bx.B0;
        int axis = (dg >= dr && dg >= db) ? 1 : (dr >= db ? 0 : 2);
        int lo = axis == 0 ? bx.R0 : axis == 1 ? bx.G0 : bx.B0;
        int hi = axis == 0 ? bx.R1 : axis == 1 ? bx.G1 : bx.B1;
        if (hi <= lo) return false;

        int half = bx.Count / 2;
        int acc = 0;
        int cut = lo;
        for (int v = lo; v < hi; v++)
        {
            int slice = 0;
            if (axis == 0)
            {
                for (int g = bx.G0; g <= bx.G1; g++)
                    for (int b = bx.B0; b <= bx.B1; b++) slice += hist[(v << 10) | (g << 5) | b];
            }
            else if (axis == 1)
            {
                for (int r = bx.R0; r <= bx.R1; r++)
                    for (int b = bx.B0; b <= bx.B1; b++) slice += hist[(r << 10) | (v << 5) | b];
            }
            else
            {
                for (int r = bx.R0; r <= bx.R1; r++)
                    for (int g = bx.G0; g <= bx.G1; g++) slice += hist[(r << 10) | (g << 5) | v];
            }
            acc += slice;
            cut = v;
            if (acc >= half) break;
        }
        if (axis == 0)
        {
            a = FitBox(hist, bx.R0, cut, bx.G0, bx.G1, bx.B0, bx.B1);
            bOut = FitBox(hist, cut + 1, bx.R1, bx.G0, bx.G1, bx.B0, bx.B1);
        }
        else if (axis == 1)
        {
            a = FitBox(hist, bx.R0, bx.R1, bx.G0, cut, bx.B0, bx.B1);
            bOut = FitBox(hist, bx.R0, bx.R1, cut + 1, bx.G1, bx.B0, bx.B1);
        }
        else
        {
            a = FitBox(hist, bx.R0, bx.R1, bx.G0, bx.G1, bx.B0, cut);
            bOut = FitBox(hist, bx.R0, bx.R1, bx.G0, bx.G1, cut + 1, bx.B1);
        }
        return a != null && bOut != null;
    }

    static unsafe void MapFrameToIndices(Bitmap bmp, byte[] lut, byte[] indices)
    {
        int w = bmp.Width, h = bmp.Height;
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte* scan0 = (byte*)bd.Scan0;
            int stride = bd.Stride;
            fixed (byte* pLut = lut)
            fixed (byte* pDst = indices)
            {
                int di = 0;
                for (int y = 0; y < h; y++)
                {
                    byte* row = scan0 + y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int b = row[x * 4] >> 3;
                        int g = row[x * 4 + 1] >> 3;
                        int r = row[x * 4 + 2] >> 3;
                        pDst[di++] = pLut[(r << 10) | (g << 5) | b];
                    }
                }
            }
        }
        finally { bmp.UnlockBits(bd); }
    }

    // Strict GIF89a Variable-Width LZW Compressor (including exact EOI codeSize bump sync!)
    static void WriteLzwData(Stream output, byte[] pixels, int minCodeSize)
    {
        output.WriteByte((byte)minCodeSize);
        int clearCode = 1 << minCodeSize;
        int eoiCode = clearCode + 1;
        int codeSize = minCodeSize + 1;
        int nextCode = eoiCode + 1;

        byte[] block = new byte[255];
        int blockLen = 0;
        int bitBuf = 0;
        int bitCount = 0;

        Action<int, int> emit = delegate(int code, int bits)
        {
            bitBuf |= (code << bitCount);
            bitCount += bits;
            while (bitCount >= 8)
            {
                block[blockLen++] = (byte)(bitBuf & 0xFF);
                bitBuf >>= 8;
                bitCount -= 8;
                if (blockLen == 255)
                {
                    output.WriteByte(255);
                    output.Write(block, 0, 255);
                    blockLen = 0;
                }
            }
        };

        emit(clearCode, codeSize);
        if (pixels == null || pixels.Length == 0)
        {
            emit(eoiCode, codeSize);
        }
        else
        {
            const int HashSize = 5003;
            int[] keys = new int[HashSize];
            short[] vals = new short[HashSize];
            for (int i = 0; i < HashSize; i++) keys[i] = -1;

            int prefix = pixels[0];
            for (int i = 1; i < pixels.Length; i++)
            {
                int k = pixels[i];
                int key = (prefix << 8) | k;
                int slot = ((k << 4) ^ prefix) % HashSize;
                if (slot < 0) slot += HashSize;
                int step = slot == 0 ? 1 : HashSize - slot;

                bool found = false;
                while (keys[slot] != -1)
                {
                    if (keys[slot] == key)
                    {
                        prefix = vals[slot];
                        found = true;
                        break;
                    }
                    slot -= step;
                    if (slot < 0) slot += HashSize;
                }

                if (!found)
                {
                    emit(prefix, codeSize);
                    if (nextCode < 4096)
                    {
                        keys[slot] = key;
                        vals[slot] = (short)nextCode;
                        if (nextCode == (1 << codeSize) && codeSize < 12) codeSize++;
                        nextCode++;
                    }
                    else
                    {
                        emit(clearCode, codeSize);
                        for (int c = 0; c < HashSize; c++) keys[c] = -1;
                        codeSize = minCodeSize + 1;
                        nextCode = eoiCode + 1;
                    }
                    prefix = k;
                }
            }

            emit(prefix, codeSize);
            // Match strict GIF89a decoder: emitting prefix advances decoder's nextCode by 1 before reading EOI!
            if (nextCode == (1 << codeSize) && codeSize < 12) codeSize++;
            emit(eoiCode, codeSize);
        }

        if (bitCount > 0) block[blockLen++] = (byte)(bitBuf & 0xFF);
        if (blockLen > 0)
        {
            output.WriteByte((byte)blockLen);
            output.Write(block, 0, blockLen);
        }
        output.WriteByte(0x00);
    }

    static void WriteAscii(Stream s, string text)
    {
        for (int i = 0; i < text.Length; i++) s.WriteByte((byte)text[i]);
    }

    static void WriteU16(Stream s, ushort v)
    {
        s.WriteByte((byte)(v & 0xFF));
        s.WriteByte((byte)((v >> 8) & 0xFF));
    }

    public static void RunSelfTest()
    {
        var frames = new List<Bitmap>();
        Color[] cols = { Color.FromArgb(230, 80, 60), Color.FromArgb(50, 175, 110), Color.FromArgb(60, 125, 235), Color.FromArgb(245, 195, 50) };
        try
        {
            // Include a frame large enough to exercise codeSize transitions 9 -> 10 -> 11 -> 12
            for (int i = 0; i < 4; i++)
            {
                var b = new Bitmap(96, 72, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(b))
                {
                    g.Clear(Color.FromArgb(28, 30, 38));
                    using (var br = new SolidBrush(cols[i])) g.FillEllipse(br, 6 + i * 14, 10, 32, 32);
                    for (int x = 0; x < 96; x += 3)
                        using (var p = new Pen(Color.FromArgb((x * 5 + i * 37) & 255, (x * 3) & 255, 180)))
                            g.DrawLine(p, x, 50, x, 71);
                }
                frames.Add(b);
            }
            using (var ms = new MemoryStream())
            {
                Encode(frames, 10, ms);
                if (ms.Length < 400) throw new InvalidDataException("Encoded GIF too small: " + ms.Length);
                ms.Position = 0;
                using (var img = Image.FromStream(ms))
                {
                    int fc = img.GetFrameCount(FrameDimension.Time);
                    if (fc != 4 || img.Width != 96 || img.Height != 72)
                        throw new InvalidDataException("GIF89a readback mismatch: frames=" + fc);
                }
            }
        }
        finally
        {
            for (int i = 0; i < frames.Count; i++) frames[i].Dispose();
        }
    }
}

// Region GIF Recorder (5-30s, 10 FPS, WDA_EXCLUDEFROMCAPTURE so bar never pollutes GIF, click ripples)
sealed class GifRecorderForm : Form
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

    readonly Rectangle captureRect;
    readonly int langId;
    readonly Action<string> onSaved;
    readonly System.Windows.Forms.Timer capTimer = new System.Windows.Forms.Timer();
    readonly Stopwatch watch = new Stopwatch();
    readonly List<Bitmap> frames = new List<Bitmap>();
    readonly Label lblTimer = new Label();
    readonly Button btnToggle = new Button();
    readonly CheckBox chkRipple = new CheckBox();
    readonly Button btnCancel = new Button();
    readonly Font uiBoldFont, uiRegFont;

    bool recording, encoding, prevLDown, prevRDown;
    Point lastRipplePt;
    double lastRippleAt = -10;
    Color lastRippleCol = Color.FromArgb(240, 234, 126, 54);
    const int MaxSeconds = 30;
    const int Fps = 10;

    public GifRecorderForm(Rectangle region, int lang, Action<string> savedCallback)
    {
        if (region.Width < 16) region.Width = 16;
        if (region.Height < 16) region.Height = 16;
        captureRect = region;
        langId = lang;
        onSaved = savedCallback;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(30, 32, 42);
        ForeColor = Color.White;
        DoubleBuffered = true;
        KeyPreview = true;
        Text = "MyCursorPet GIF Recorder";

        int barW = 368, barH = 44;
        Rectangle work = Screen.FromPoint(new Point(region.Left + region.Width / 2, Math.Max(region.Top, region.Bottom - 1))).WorkingArea;
        int x = Math.Max(work.Left + 8, Math.Min(work.Right - barW - 8, region.Left + (region.Width - barW) / 2));
        int y = region.Bottom + 8;
        if (y + barH > work.Bottom) y = region.Top - barH - 8;
        if (y < work.Top) y = work.Top + 8;
        Bounds = new Rectangle(x, y, barW, barH);

        Locale loc = Locale.Get(langId);
        uiBoldFont = new Font(loc.FontFamily, 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        uiRegFont = new Font(loc.FontFamily, 10.5f, FontStyle.Regular, GraphicsUnit.Pixel);

        lblTimer.SetBounds(10, 10, 108, 24);
        lblTimer.Font = uiBoldFont;
        lblTimer.ForeColor = Color.FromArgb(255, 115, 115);
        lblTimer.TextAlign = ContentAlignment.MiddleLeft;
        lblTimer.Text = string.Format("● 00:00 / {0}s", MaxSeconds);

        chkRipple.SetBounds(120, 11, 88, 22);
        chkRipple.Font = uiRegFont;
        chkRipple.ForeColor = Color.FromArgb(225, 228, 238);
        chkRipple.Checked = true;
        chkRipple.Text = langId == 0 ? "Vòng click" : "Ripples";

        btnToggle.SetBounds(212, 8, 86, 28);
        btnToggle.FlatStyle = FlatStyle.Flat;
        btnToggle.FlatAppearance.BorderSize = 0;
        btnToggle.BackColor = Color.FromArgb(224, 72, 72);
        btnToggle.ForeColor = Color.White;
        btnToggle.Font = uiBoldFont;
        btnToggle.Text = langId == 0 ? "Bắt đầu" : "Record";
        btnToggle.Click += delegate { ToggleRecording(); };

        btnCancel.SetBounds(304, 8, 56, 28);
        btnCancel.FlatStyle = FlatStyle.Flat;
        btnCancel.FlatAppearance.BorderSize = 0;
        btnCancel.BackColor = Color.FromArgb(58, 62, 76);
        btnCancel.ForeColor = Color.White;
        btnCancel.Font = uiBoldFont;
        btnCancel.Text = langId == 0 ? "Hủy" : "Esc";
        btnCancel.Click += delegate { if (!encoding) Close(); };

        Controls.Add(lblTimer);
        Controls.Add(chkRipple);
        Controls.Add(btnToggle);
        Controls.Add(btnCancel);

        capTimer.Interval = 1000 / Fps;
        capTimer.Tick += OnCaptureTick;
        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && !encoding) Close();
            else if (e.KeyCode == Keys.Space && !encoding) ToggleRecording();
        };

        Shown += delegate
        {
            // Exclude recorder bar itself from CopyFromScreen on Win10 2004+ so full-screen GIFs stay clean!
            try { SetWindowDisplayAffinity(Handle, 0x11u); } catch (Exception) { }
            ToggleRecording();
        };
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (encoding && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            return;
        }
        base.OnFormClosing(e);
    }

    static readonly ManualResetEvent ExportIdle = new ManualResetEvent(true);

    // Called on app exit: the export thread dies with the process, so give a running export time to finish.
    public static void WaitForExport(int maxMs)
    {
        ExportIdle.WaitOne(maxMs);
    }

    void ToggleRecording()
    {
        if (encoding) return;
        if (!recording)
        {
            ClearFrames();
            recording = true;
            watch.Restart();
            btnToggle.BackColor = Color.FromArgb(46, 168, 112);
            btnToggle.Text = langId == 0 ? "Dừng & Lưu" : "Stop";
            capTimer.Start();
        }
        else
        {
            FinishAndExport();
        }
    }

    void OnCaptureTick(object sender, EventArgs e)
    {
        if (!recording) return;
        double sec = watch.Elapsed.TotalSeconds;
        lblTimer.Text = string.Format("● {0:00}:{1:00} / {2}s", (int)sec / 60, (int)sec % 60, MaxSeconds);

        bool lDown = (GetAsyncKeyState(1) & 0x8000) != 0;
        bool rDown = (GetAsyncKeyState(2) & 0x8000) != 0;
        if (chkRipple.Checked)
        {
            if (lDown && !prevLDown) { lastRipplePt = Cursor.Position; lastRippleAt = sec; lastRippleCol = Color.FromArgb(245, 234, 126, 54); }
            else if (rDown && !prevRDown) { lastRipplePt = Cursor.Position; lastRippleAt = sec; lastRippleCol = Color.FromArgb(245, 58, 178, 224); }
        }
        prevLDown = lDown; prevRDown = rDown;

        try
        {
            int dstW = captureRect.Width, dstH = captureRect.Height;
            double scaleDown = Math.Min(1.0, Math.Min(800.0 / dstW, 600.0 / dstH));
            dstW = Math.Max(16, (int)Math.Round(dstW * scaleDown));
            dstH = Math.Max(16, (int)Math.Round(dstH * scaleDown));

            Bitmap raw = new Bitmap(captureRect.Width, captureRect.Height, PixelFormat.Format32bppArgb);
            try
            {
                using (var g = Graphics.FromImage(raw))
                {
                    g.CopyFromScreen(captureRect.Location, Point.Empty, captureRect.Size, CopyPixelOperation.SourceCopy);
                    if (chkRipple.Checked && sec - lastRippleAt < 0.35 && captureRect.Contains(lastRipplePt))
                    {
                        float p = (float)((sec - lastRippleAt) / 0.35);
                        float rad = 6f + 22f * p;
                        int a = Math.Max(0, (int)(220 * (1f - p)));
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var pen = new Pen(Color.FromArgb(a, lastRippleCol.R, lastRippleCol.G, lastRippleCol.B), 2.5f))
                            g.DrawEllipse(pen, lastRipplePt.X - captureRect.X - rad, lastRipplePt.Y - captureRect.Y - rad, rad * 2f, rad * 2f);
                    }
                }
                if (dstW == captureRect.Width && dstH == captureRect.Height)
                {
                    frames.Add(raw);
                    raw = null; // Ownership transferred
                }
                else
                {
                    var scaled = new Bitmap(dstW, dstH, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(scaled))
                    {
                        g.InterpolationMode = InterpolationMode.Bilinear;
                        g.DrawImage(raw, 0, 0, dstW, dstH);
                    }
                    frames.Add(scaled);
                }
            }
            finally
            {
                if (raw != null) raw.Dispose();
            }
        }
        catch (Exception) { }

        if (sec >= MaxSeconds || frames.Count >= MaxSeconds * Fps)
            FinishAndExport();
    }

    void FinishAndExport()
    {
        capTimer.Stop();
        recording = false;
        if (frames.Count < 2) { Close(); return; }
        encoding = true;
        btnToggle.Enabled = false;
        btnCancel.Enabled = false;
        lblTimer.ForeColor = Color.FromArgb(130, 215, 255);
        lblTimer.Text = langId == 0 ? "Đang xuất GIF…" : "Encoding…";

        List<Bitmap> snap = new List<Bitmap>(frames);
        frames.Clear();

        ExportIdle.Reset();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string outPath = null, tmp = null;
            string err = null;
            try
            {
                Directory.CreateDirectory(CaptureStore.CaptureDir);
                outPath = CaptureStore.NextFilePath("gif");
                tmp = outPath + ".tmp"; // a cut-off export must never look like a finished GIF
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    Gif89aEncoder.Encode(snap, 100 / Fps, fs);
                File.Move(tmp, outPath);
            }
            catch (Exception ex)
            {
                err = ex.Message;
                try { if (tmp != null) File.Delete(tmp); } catch (Exception) { }
            }
            finally
            {
                for (int i = 0; i < snap.Count; i++) snap[i].Dispose();
                ExportIdle.Set();
            }

            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action(delegate
                    {
                        encoding = false;
                        if (IsDisposed) return;
                        if (!string.IsNullOrEmpty(err))
                            MessageBox.Show(err, "MyCursorPet GIF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        else if (!string.IsNullOrEmpty(outPath))
                        {
                            DailyStats.RecordCapture();
                            if (onSaved != null) onSaved(outPath);
                        }
                        Close();
                    }));
                }
            }
            catch (Exception) { encoding = false; }
        });
    }

    void ClearFrames()
    {
        for (int i = 0; i < frames.Count; i++) frames[i].Dispose();
        frames.Clear();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1f))
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            capTimer.Stop();
            capTimer.Dispose();
            ClearFrames();
            uiBoldFont.Dispose();
            uiRegFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
