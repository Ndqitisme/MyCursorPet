using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Stage 2 (Audited & Hardened — Items 6-9):
// - Offline Windows 10/11 OCR via in-memory WinRT stream (zero temp files, MaxImageDimension safe, exact AsTask<T>)
// - Pet Drop Shelf ("Thú cưng ôm giỏ" — safe drag ownership, immediate IndexFromPoint, singleton Hide on Alt+F4)
// - Color Picker (HEX/RGB/HSL + persisted 10-color swatches, PixelOffsetMode.Half) & Fast LockBits Auto-Edge Pixel Ruler
// - Mini Clipboard History (HWND_MESSAGE, PNG-compressed low-RAM entries, password-manager exclusion, STA SendInput Ctrl+V)

// ===================== ITEM 6: OFFLINE WINDOWS OCR =====================
static class OfflineOcrEngine
{
    static object AwaitWinRt(object asyncOp, Type resultType)
    {
        Type ext = Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
        if (ext == null) throw new NotSupportedException("WindowsRuntime bridge unavailable");
        MethodInfo[] ms = ext.GetMethods(BindingFlags.Public | BindingFlags.Static);
        for (int i = 0; i < ms.Length; i++)
        {
            MethodInfo m = ms[i];
            if (m.Name == "AsTask" && m.IsGenericMethod && m.GetGenericArguments().Length == 1 && m.GetParameters().Length == 1)
            {
                Type pt = m.GetParameters()[0].ParameterType;
                if (pt.Name == "IAsyncOperation`1")
                {
                    MethodInfo closed = m.MakeGenericMethod(resultType);
                    Task t = (Task)closed.Invoke(null, new object[] { asyncOp });
                    if (!t.Wait(10000))
                    {
                        TryCancelAsyncInfo(asyncOp);
                        throw new TimeoutException("Windows OCR timed out");
                    }
                    return t.GetType().GetProperty("Result").GetValue(t, null);
                }
            }
        }
        throw new NotSupportedException("WinRT AsTask<TResult> not found");
    }

    static void TryCancelAsyncInfo(object asyncOp)
    {
        try
        {
            if (asyncOp == null) return;
            MethodInfo cancel = asyncOp.GetType().GetMethod("Cancel");
            if (cancel != null) cancel.Invoke(asyncOp, null);
            MethodInfo close = asyncOp.GetType().GetMethod("Close");
            if (close != null) close.Invoke(asyncOp, null);
        }
        catch (Exception) { }
    }

    static object StreamToWinRtRas(MemoryStream ms)
    {
        Type ext = Type.GetType("System.IO.WindowsRuntimeStreamExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
        if (ext == null) return null;
        MethodInfo m = ext.GetMethod("AsRandomAccessStream", new Type[] { typeof(Stream) });
        if (m == null) return null;
        return m.Invoke(null, new object[] { ms });
    }

    public static string RecognizeBitmap(Bitmap bmp, out string errorMsg)
    {
        errorMsg = null;
        if (bmp == null || bmp.Width <= 0 || bmp.Height <= 0) { errorMsg = "Empty bitmap"; return ""; }

        try
        {
            Type ocrEngineType = Type.GetType("Windows.Media.Ocr.OcrEngine, Windows.Media, ContentType=WindowsRuntime");
            Type streamType = Type.GetType("Windows.Storage.Streams.IRandomAccessStream, Windows.Storage, ContentType=WindowsRuntime");
            Type decoderType = Type.GetType("Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics, ContentType=WindowsRuntime");
            Type softBmpType = Type.GetType("Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics, ContentType=WindowsRuntime");
            Type ocrResType = Type.GetType("Windows.Media.Ocr.OcrResult, Windows.Media, ContentType=WindowsRuntime");

            if (ocrEngineType == null || streamType == null || decoderType == null || softBmpType == null || ocrResType == null)
            {
                errorMsg = "Windows 10/11 OCR WinRT runtime is not available on this OS.";
                return "";
            }

            object engine = ocrEngineType.GetMethod("TryCreateFromUserProfileLanguages").Invoke(null, null);
            if (engine == null)
            {
                object availObj = ocrEngineType.GetProperty("AvailableRecognizerLanguages").GetValue(null, null);
                var availEnum = availObj as System.Collections.IEnumerable;
                if (availEnum != null)
                {
                    foreach (object langObj in availEnum)
                    {
                        engine = ocrEngineType.GetMethod("TryCreateFromLanguage").Invoke(null, new object[] { langObj });
                        if (engine != null) break;
                    }
                }
            }
            if (engine == null)
            {
                errorMsg = "No Windows OCR language pack installed. Install English or Vietnamese in Windows Settings -> Time & Language -> Language.";
                return "";
            }

            int maxDim = 2500;
            try
            {
                PropertyInfo pMax = ocrEngineType.GetProperty("MaxImageDimension");
                if (pMax != null)
                {
                    uint v = Convert.ToUInt32(pMax.GetValue(null, null), CultureInfo.InvariantCulture);
                    if (v >= 512 && v < 16384) maxDim = (int)v - 16;
                }
            }
            catch (Exception) { }

            using (var ms = new MemoryStream())
            {
                SavePreparedForOcr(bmp, maxDim, ms);
                ms.Position = 0;

                object ras = StreamToWinRtRas(ms);
                if (ras == null) { errorMsg = "WinRT stream adapter unavailable."; return ""; }
                try
                {
                    object dec = AwaitWinRt(decoderType.GetMethod("CreateAsync", new Type[] { streamType }).Invoke(null, new object[] { ras }), decoderType);
                    object sbmp = AwaitWinRt(decoderType.GetMethod("GetSoftwareBitmapAsync", Type.EmptyTypes).Invoke(dec, null), softBmpType);
                    try
                    {
                        object res = AwaitWinRt(ocrEngineType.GetMethod("RecognizeAsync").Invoke(engine, new object[] { sbmp }), ocrResType);
                        object linesObj = ocrResType.GetProperty("Lines").GetValue(res, null);
                        var linesEnum = linesObj as System.Collections.IEnumerable;
                        var sb = new StringBuilder();
                        if (linesEnum != null)
                        {
                            foreach (object line in linesEnum)
                            {
                                string lt = (string)line.GetType().GetProperty("Text").GetValue(line, null);
                                if (sb.Length > 0) sb.AppendLine();
                                sb.Append(lt);
                            }
                        }
                        string text = sb.Length > 0 ? sb.ToString() : ((string)ocrResType.GetProperty("Text").GetValue(res, null) ?? "");
                        return text.Trim();
                    }
                    finally
                    {
                        if (sbmp is IDisposable) ((IDisposable)sbmp).Dispose();
                    }
                }
                finally
                {
                    if (ras is IDisposable) ((IDisposable)ras).Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            errorMsg = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
            return "";
        }
    }

    static void SavePreparedForOcr(Bitmap bmp, int maxDim, MemoryStream ms)
    {
        int w = bmp.Width, h = bmp.Height;
        if (w > maxDim || h > maxDim)
        {
            double s = Math.Min((double)maxDim / w, (double)maxDim / h);
            int nw = Math.Max(8, (int)Math.Round(w * s));
            int nh = Math.Max(8, (int)Math.Round(h * s));
            using (var scaled = new Bitmap(nw, nh, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, 0, 0, nw, nh);
                }
                scaled.Save(ms, ImageFormat.Png);
            }
            return;
        }
        // Only upscale tiny UI text crops if BOTH dimensions stay well under maxDim!
        if ((w < 200 || h < 60) && (w * 2 + 24 <= maxDim) && (h * 2 + 24 <= maxDim))
        {
            using (var big = new Bitmap(w * 2 + 24, h * 2 + 24, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(big))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, 12, 12, w * 2, h * 2);
                }
                big.Save(ms, ImageFormat.Png);
            }
            return;
        }
        bmp.Save(ms, ImageFormat.Png);
    }

    public static void RunSelfTest()
    {
        using (var bmp = new Bitmap(360, 96, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using (var f = new Font("Segoe UI", 30f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var br = new SolidBrush(Color.Black))
                    g.DrawString("CURSOR PET 2026", f, br, 20f, 24f);
            }
            string err;
            string txt = RecognizeBitmap(bmp, out err);
            if (!string.IsNullOrEmpty(err))
                throw new InvalidDataException("Offline OCR failed: " + err);
            if (txt.IndexOf("2026", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidDataException("Offline OCR unexpected output: '" + txt + "'");
        }
    }
}

sealed class OcrResultDialog : Form
{
    readonly TextBox txtBox = new TextBox();
    readonly Font fTitle, fBody, fBtn;

    public OcrResultDialog(string recognizedText, string errorMsg, int langId, Action<string> onPinStickyNote)
    {
        bool vi = langId == 0;
        Text = vi ? "Kết quả quét chữ Offline (Windows OCR)" : "Offline OCR Result";
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(468, 308);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        TopMost = true;
        BackColor = Color.FromArgb(248, 245, 240);
        ForeColor = Color.FromArgb(34, 30, 28);

        fTitle = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        fBody = new Font("Segoe UI", 12.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        fBtn = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);

        bool hasErr = !string.IsNullOrEmpty(errorMsg);
        string status = hasErr
            ? (vi ? "Không thể nhận diện: " + errorMsg : "OCR Error: " + errorMsg)
            : string.IsNullOrEmpty(recognizedText)
                ? (vi ? "Không tìm thấy chữ trong vùng chọn." : "No text detected in selected region.")
                : (vi ? "Đã tự động copy vào Clipboard (có thể chỉnh sửa bên dưới):" : "Copied to Clipboard (editable below):");

        var lbl = new Label { Text = status, Font = fTitle, ForeColor = hasErr ? Color.FromArgb(196, 56, 56) : Color.FromArgb(42, 138, 86), Bounds = new Rectangle(14, 10, 440, 48) };
        txtBox.Multiline = true;
        txtBox.ScrollBars = ScrollBars.Vertical;
        txtBox.Font = fBody;
        txtBox.Text = recognizedText ?? "";
        txtBox.Bounds = new Rectangle(14, 64, 440, 184);

        var bCopy = new Button { Text = vi ? "Copy lại" : "Copy", FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(44, 164, 104), ForeColor = Color.White, Font = fBtn, Bounds = new Rectangle(14, 260, 110, 32) };
        bCopy.FlatAppearance.BorderSize = 0;
        bCopy.Click += delegate { if (!string.IsNullOrEmpty(txtBox.Text)) { try { Clipboard.SetText(txtBox.Text); } catch (Exception) { } } };

        var bNote = new Button
        {
            Text = vi ? "Ghim Sticky Note" : "Pin as Note",
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(234, 126, 54), ForeColor = Color.White, Font = fBtn,
            Bounds = new Rectangle(132, 260, 146, 32),
            Enabled = onPinStickyNote != null && !hasErr && !string.IsNullOrWhiteSpace(recognizedText)
        };
        bNote.FlatAppearance.BorderSize = 0;
        bNote.Click += delegate
        {
            if (onPinStickyNote != null && !string.IsNullOrWhiteSpace(txtBox.Text)) onPinStickyNote(txtBox.Text);
            Close();
        };

        var bClose = new Button { Text = vi ? "Đóng" : "Close", FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(224, 218, 210), ForeColor = Color.FromArgb(34, 30, 28), Font = fBtn, Bounds = new Rectangle(364, 260, 90, 32) };
        bClose.FlatAppearance.BorderSize = 0;
        bClose.Click += delegate { Close(); };
        CancelButton = bClose;

        Controls.AddRange(new Control[] { lbl, txtBox, bCopy, bNote, bClose });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { fTitle.Dispose(); fBody.Dispose(); fBtn.Dispose(); }
    }
}

// ===================== ITEM 7: PET DROP SHELF ("Thú cưng ôm giỏ") =====================
sealed class PetDropShelfForm : Form
{
    readonly List<string> heldFiles = new List<string>();
    readonly List<string> tempFiles = new List<string>();
    readonly ListBox listBox = new ListBox();
    readonly Font fTitle, fSub, fBtn;
    readonly int langId;
    Bitmap petBadge;
    int coatId;
    bool draggingWindow;
    Point dragStart;
    int pendingDragIdx = -1;
    Point pendingDragOrigin;

    public PetDropShelfForm(int lang, int coat)
    {
        langId = lang;
        coatId = coat;
        bool vi = lang == 0;
        petBadge = StudioWindow.RenderRoundPortrait(coat, 48);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        AllowDrop = true;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.FromArgb(250, 246, 238);
        ForeColor = Color.FromArgb(34, 30, 28);
        ClientSize = new Size(268, 272);

        PositionOnActiveMonitor();

        fTitle = new Font("Segoe UI", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        fSub = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        fBtn = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel);

        var btnClose = new Button
        {
            Text = "×", FlatStyle = FlatStyle.Flat, BackColor = Color.Transparent, ForeColor = Color.FromArgb(120, 110, 102),
            Font = fTitle, Bounds = new Rectangle(Width - 30, 6, 24, 24)
        };
        btnClose.FlatAppearance.BorderSize = 0;
        btnClose.Click += delegate { Hide(); };

        listBox.Bounds = new Rectangle(12, 66, Width - 24, 152);
        listBox.BorderStyle = BorderStyle.FixedSingle;
        listBox.BackColor = Color.White;
        listBox.Font = fSub;
        listBox.AllowDrop = true;
        listBox.DragEnter += OnShelfDragEnter;
        listBox.DragDrop += OnShelfDragDrop;
        listBox.MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int idx = listBox.IndexFromPoint(e.Location);
                if (idx != ListBox.NoMatches && idx >= 0 && idx < heldFiles.Count)
                {
                    listBox.SelectedIndex = idx;
                    pendingDragIdx = idx;
                    pendingDragOrigin = e.Location;
                }
                else pendingDragIdx = -1;
            }
        };
        listBox.MouseMove += delegate(object s, MouseEventArgs e)
        {
            if (pendingDragIdx >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - pendingDragOrigin.X) >= ds.Width / 2 || Math.Abs(e.Y - pendingDragOrigin.Y) >= ds.Height / 2)
                {
                    int idx = pendingDragIdx;
                    pendingDragIdx = -1;
                    if (idx < heldFiles.Count)
                    {
                        string fp = heldFiles[idx];
                        if (File.Exists(fp) || Directory.Exists(fp))
                            DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { fp }), DragDropEffects.Copy);
                    }
                }
            }
        };
        listBox.MouseUp += delegate { pendingDragIdx = -1; };

        var bDragAll = new Button
        {
            Text = vi ? "Kéo tất cả ra" : "Drag All Out",
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(234, 126, 54), ForeColor = Color.White,
            Font = fBtn, Bounds = new Rectangle(12, 228, 124, 30)
        };
        bDragAll.FlatAppearance.BorderSize = 0;
        bDragAll.MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && heldFiles.Count > 0)
            {
                var valid = new List<string>();
                for (int i = 0; i < heldFiles.Count; i++)
                    if (File.Exists(heldFiles[i]) || Directory.Exists(heldFiles[i])) valid.Add(heldFiles[i]);
                if (valid.Count > 0) DoDragDrop(new DataObject(DataFormats.FileDrop, valid.ToArray()), DragDropEffects.Copy);
            }
        };

        var bClear = new Button
        {
            Text = vi ? "Dọn giỏ" : "Clear",
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(228, 222, 214), ForeColor = Color.FromArgb(34, 30, 28),
            Font = fBtn, Bounds = new Rectangle(144, 228, 112, 30)
        };
        bClear.FlatAppearance.BorderSize = 0;
        bClear.Click += delegate
        {
            heldFiles.Clear();
            CleanupTempFiles();
            RefreshList();
        };

        Controls.AddRange(new Control[] { btnClose, listBox, bDragAll, bClear });
        DragEnter += OnShelfDragEnter;
        DragDrop += OnShelfDragDrop;
        RefreshList();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW (hide from Alt+Tab)
            return cp;
        }
    }

    public void PositionOnActiveMonitor()
    {
        Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(wa.Right - Width - 18, wa.Top + (wa.Height - Height) / 2);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Singleton shelf: Alt+F4 hides cleanly instead of disposing!
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    public void UpdateCoat(int newCoat)
    {
        if (newCoat == coatId) return;
        coatId = newCoat;
        if (petBadge != null) petBadge.Dispose();
        petBadge = StudioWindow.RenderRoundPortrait(coatId, 48);
        Invalidate();
    }

    void OnShelfDragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.Bitmap))
            e.Effect = DragDropEffects.Copy;
        else
            e.Effect = DragDropEffects.None;
    }

    bool ContainsPathCaseInsensitive(string path)
    {
        for (int i = 0; i < heldFiles.Count; i++)
            if (string.Equals(heldFiles[i], path, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    void OnShelfDragDrop(object sender, DragEventArgs e)
    {
        try
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null)
                {
                    for (int i = 0; i < files.Length; i++)
                        if (!string.IsNullOrEmpty(files[i]) && !ContainsPathCaseInsensitive(files[i])) heldFiles.Add(files[i]);
                    RefreshList();
                }
            }
            else if (e.Data.GetDataPresent(DataFormats.Bitmap))
            {
                // Do NOT dispose bitmap returned by e.Data.GetData — in-process drag sources own it!
                var bmp = e.Data.GetData(DataFormats.Bitmap) as Bitmap;
                if (bmp != null)
                {
                    string tmp = Path.Combine(Path.GetTempPath(), "MyCursorPet_Shelf_" + Guid.NewGuid().ToString("N") + ".png");
                    bmp.Save(tmp, ImageFormat.Png);
                    tempFiles.Add(tmp);
                    heldFiles.Add(tmp);
                    RefreshList();
                }
            }
        }
        catch (Exception) { }
    }

    void CleanupTempFiles()
    {
        for (int i = 0; i < tempFiles.Count; i++)
            try { if (File.Exists(tempFiles[i])) File.Delete(tempFiles[i]); } catch (Exception) { }
        tempFiles.Clear();
    }

    void RefreshList()
    {
        listBox.BeginUpdate();
        listBox.Items.Clear();
        if (heldFiles.Count == 0)
            listBox.Items.Add(langId == 0 ? "Kéo thả file/ảnh vào giỏ…" : "Drop files/images here…");
        else
        {
            for (int i = 0; i < heldFiles.Count; i++)
            {
                string trimmed = heldFiles[i].TrimEnd('\\', '/');
                string label = Path.GetFileName(trimmed);
                if (string.IsNullOrEmpty(label)) label = heldFiles[i];
                listBox.Items.Add(string.Format("{0}. {1}", i + 1, label));
            }
        }
        listBox.EndUpdate();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && e.Y < 62) { draggingWindow = true; dragStart = e.Location; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (draggingWindow) Location = new Point(Left + e.X - dragStart.X, Top + e.Y - dragStart.Y);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { draggingWindow = false; base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { draggingWindow = false; base.OnMouseCaptureChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Color.FromArgb(234, 126, 54), 2f))
            g.DrawRectangle(pen, 1, 1, Width - 2, Height - 2);
        if (petBadge != null) g.DrawImage(petBadge, 12, 10, 46, 46);
        using (var tb = new SolidBrush(Color.FromArgb(34, 30, 28)))
        using (var sb = new SolidBrush(Color.FromArgb(118, 108, 100)))
        {
            g.DrawString(langId == 0 ? "Giỏ giữ file thú cưng" : "Pet Drop Shelf", fTitle, tb, 64, 14);
            string sub = langId == 0
                ? string.Format("Đang ôm {0} tệp · Kéo ra để thả", heldFiles.Count)
                : string.Format("Holding {0} item(s) · Drag out", heldFiles.Count);
            g.DrawString(sub, fSub, sb, 64, 34);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            if (petBadge != null) { petBadge.Dispose(); petBadge = null; }
            fTitle.Dispose(); fSub.Dispose(); fBtn.Dispose();
            CleanupTempFiles();
        }
    }
}

// ===================== ITEM 8: COLOR PICKER & FAST LOCKBITS AUTO-EDGE PIXEL RULER =====================
static class ColorHistoryStore
{
    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyCursorPet", "colors.txt");

    public static List<Color> Load()
    {
        var list = new List<Color>(10);
        try
        {
            if (!File.Exists(FilePath)) return list;
            string[] lines = File.ReadAllLines(FilePath);
            for (int i = 0; i < lines.Length && list.Count < 10; i++)
            {
                string s = lines[i].Trim().TrimStart('#');
                int rgb;
                if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                    list.Add(Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255));
            }
        }
        catch (Exception) { }
        return list;
    }

    public static void Push(Color c)
    {
        try
        {
            var list = Load();
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].R == c.R && list[i].G == c.G && list[i].B == c.B) list.RemoveAt(i);
            list.Insert(0, c);
            while (list.Count > 10) list.RemoveAt(list.Count - 1);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
                sb.AppendFormat(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3}", list[i].R, list[i].G, list[i].B, Environment.NewLine);
            File.WriteAllText(FilePath, sb.ToString());
        }
        catch (Exception) { }
    }

    public static string ToHslString(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double h = 0, s = 0, l = (max + min) * 0.5;
        if (max != min)
        {
            double d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60.0;
        }
        return string.Format(CultureInfo.InvariantCulture, "hsl({0:0}, {1:0}%, {2:0}%)", h, s * 100.0, l * 100.0);
    }
}

sealed class ColorPickerOverlay : Form
{
    readonly Bitmap screenBmp;
    readonly Rectangle vBounds;
    readonly List<Color> recent;
    readonly int langId;
    readonly Font fB, fS;
    readonly SolidBrush bgBrush, wbBrush, mbBrush, blkBrush;
    readonly Pen accentPen, rimPen, whitePen;
    Point mousePos;

    public ColorPickerOverlay(Bitmap frozen, Rectangle bounds, int lang)
    {
        if (frozen == null) throw new ArgumentNullException("frozen");
        screenBmp = frozen;
        vBounds = bounds;
        langId = lang;
        recent = ColorHistoryStore.Load();

        fB = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        fS = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Pixel);
        bgBrush = new SolidBrush(Color.FromArgb(242, 24, 26, 34));
        wbBrush = new SolidBrush(Color.White);
        mbBrush = new SolidBrush(Color.FromArgb(182, 188, 204));
        blkBrush = new SolidBrush(Color.Black);
        accentPen = new Pen(Color.FromArgb(234, 126, 54), 1.8f);
        rimPen = new Pen(Color.FromArgb(120, 255, 255, 255), 1f);
        whitePen = new Pen(Color.White, 1f);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Bounds = bounds;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        mousePos = new Point(Cursor.Position.X - bounds.X, Cursor.Position.Y - bounds.Y);
        Shown += delegate { Bounds = vBounds; Activate(); };
    }

    Color Sample()
    {
        if (mousePos.X < 0 || mousePos.Y < 0 || mousePos.X >= screenBmp.Width || mousePos.Y >= screenBmp.Height) return Color.Black;
        return screenBmp.GetPixel(mousePos.X, mousePos.Y);
    }

    protected override void OnMouseMove(MouseEventArgs e) { mousePos = e.Location; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) { Close(); return; }
        if (e.Button == MouseButtons.Left)
        {
            Color c = Sample();
            ColorHistoryStore.Push(c);
            try { Clipboard.SetText(string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B)); } catch (Exception) { }
            Close();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Close(); return; }
        Color c = Sample();
        if (e.KeyCode == Keys.R) { ColorHistoryStore.Push(c); try { Clipboard.SetText(string.Format("rgb({0}, {1}, {2})", c.R, c.G, c.B)); } catch (Exception) { } Close(); }
        else if (e.KeyCode == Keys.H) { ColorHistoryStore.Push(c); try { Clipboard.SetText(ColorHistoryStore.ToHslString(c)); } catch (Exception) { } Close(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.DrawImageUnscaled(screenBmp, 0, 0);

        Point scr = new Point(vBounds.X + mousePos.X, vBounds.Y + mousePos.Y);
        Rectangle mon = Screen.FromPoint(scr).Bounds;
        mon.Offset(-vBounds.X, -vBounds.Y);

        int lw = 196, lh = 204;
        int lx = mousePos.X + 22, ly = mousePos.Y + 22;
        if (lx + lw > mon.Right - 8) lx = mousePos.X - lw - 22;
        if (ly + lh > mon.Bottom - 8) ly = mousePos.Y - lh - 22;
        lx = Math.Max(mon.Left + 8, Math.Min(mon.Right - lw - 8, lx));
        ly = Math.Max(mon.Top + 8, Math.Min(mon.Bottom - lh - 8, ly));

        g.FillRectangle(bgBrush, lx, ly, lw, lh);
        g.DrawRectangle(accentPen, lx, ly, lw, lh);

        int sx0 = mousePos.X - 11, sy0 = mousePos.Y - 6;
        Rectangle box = new Rectangle(lx + 10, ly + 8, 176, 96);
        g.FillRectangle(blkBrush, box);
        Rectangle valid = Rectangle.Intersect(new Rectangle(sx0, sy0, 22, 12), new Rectangle(0, 0, screenBmp.Width, screenBmp.Height));
        if (valid.Width > 0 && valid.Height > 0)
        {
            var prevI = g.InterpolationMode;
            var prevP = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(screenBmp, new Rectangle(box.X + (valid.X - sx0) * 8, box.Y + (valid.Y - sy0) * 8, valid.Width * 8, valid.Height * 8), valid, GraphicsUnit.Pixel);
            g.InterpolationMode = prevI;
            g.PixelOffsetMode = prevP;
        }
        g.DrawRectangle(accentPen, box.X + 11 * 8, box.Y + 6 * 8, 8, 8);

        Color c = Sample();
        string hex = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        string rgb = string.Format("RGB({0}, {1}, {2})", c.R, c.G, c.B);
        string hsl = ColorHistoryStore.ToHslString(c);
        using (var sw = new SolidBrush(c)) g.FillRectangle(sw, lx + 10, ly + 112, 26, 26);
        g.DrawRectangle(whitePen, lx + 10, ly + 112, 26, 26);
        g.DrawString(hex, fB, wbBrush, lx + 42, ly + 110);
        g.DrawString(rgb, fS, mbBrush, lx + 42, ly + 126);
        g.DrawString(hsl, fS, mbBrush, lx + 10, ly + 144);
        g.DrawString(langId == 0 ? "Nhấp: HEX · R: RGB · H: HSL" : "Click: HEX · R: RGB · H: HSL", fS, mbBrush, lx + 10, ly + 160);

        for (int i = 0; i < recent.Count && i < 10; i++)
        {
            var sr = new Rectangle(lx + 10 + i * 17, ly + 180, 14, 14);
            using (var br = new SolidBrush(recent[i])) g.FillRectangle(br, sr);
            g.DrawRectangle(rimPen, sr);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            if (screenBmp != null) screenBmp.Dispose();
            fB.Dispose(); fS.Dispose();
            bgBrush.Dispose(); wbBrush.Dispose(); mbBrush.Dispose(); blkBrush.Dispose();
            accentPen.Dispose(); rimPen.Dispose(); whitePen.Dispose();
        }
    }
}

sealed class PixelRulerOverlay : Form
{
    readonly Bitmap screenBmp;
    readonly int[] argbPixels;
    readonly int bmpW, bmpH;
    readonly Rectangle vBounds;
    readonly int langId;
    readonly Font uiFont;
    readonly SolidBrush bgBrush, wbBrush;
    readonly Pen guidePen, dashPen;
    Point mousePos, dragStart, dragEnd;
    bool dragging, hasDragResult;

    public PixelRulerOverlay(Bitmap frozen, Rectangle bounds, int lang)
    {
        if (frozen == null) throw new ArgumentNullException("frozen");
        screenBmp = frozen;
        bmpW = frozen.Width;
        bmpH = frozen.Height;
        argbPixels = ExtractPixels(frozen);
        vBounds = bounds;
        langId = lang;

        uiFont = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        bgBrush = new SolidBrush(Color.FromArgb(225, 22, 26, 36));
        wbBrush = new SolidBrush(Color.White);
        guidePen = new Pen(Color.FromArgb(240, 234, 126, 54), 1.9f);
        dashPen = new Pen(Color.FromArgb(165, 72, 168, 250), 1.2f) { DashStyle = DashStyle.Dash };

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Bounds = bounds;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        mousePos = new Point(Cursor.Position.X - bounds.X, Cursor.Position.Y - bounds.Y);
        Shown += delegate { Bounds = vBounds; Activate(); };
    }

    static int[] ExtractPixels(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        int[] buf = new int[w * h];
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < h; y++)
                Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + y * bd.Stride), buf, y * w, w);
        }
        finally { bmp.UnlockBits(bd); }
        return buf;
    }

    // Ultra-fast O(1) array-backed RGB max-channel edge snap (handles same-luminance colored borders too!)
    public static Rectangle DetectAutoSpanFast(int[] px, int w, int h, Point pt, int threshold)
    {
        int x = Math.Max(0, Math.Min(w - 1, pt.X));
        int y = Math.Max(0, Math.Min(h - 1, pt.Y));
        int c0 = px[y * w + x];
        int r0 = (c0 >> 16) & 255, g0 = (c0 >> 8) & 255, b0 = c0 & 255;

        int lx = x, rx = x, ty = y, by = y;
        int rowOff = y * w;
        for (int i = x - 1; i >= Math.Max(0, x - 900); i--)
        {
            int c = px[rowOff + i];
            int d = Math.Max(Math.Abs(((c >> 16) & 255) - r0), Math.Max(Math.Abs(((c >> 8) & 255) - g0), Math.Abs((c & 255) - b0)));
            if (d >= threshold) break;
            lx = i;
        }
        for (int i = x + 1; i <= Math.Min(w - 1, x + 900); i++)
        {
            int c = px[rowOff + i];
            int d = Math.Max(Math.Abs(((c >> 16) & 255) - r0), Math.Max(Math.Abs(((c >> 8) & 255) - g0), Math.Abs((c & 255) - b0)));
            if (d >= threshold) break;
            rx = i;
        }
        for (int j = y - 1; j >= Math.Max(0, y - 900); j--)
        {
            int c = px[j * w + x];
            int d = Math.Max(Math.Abs(((c >> 16) & 255) - r0), Math.Max(Math.Abs(((c >> 8) & 255) - g0), Math.Abs((c & 255) - b0)));
            if (d >= threshold) break;
            ty = j;
        }
        for (int j = y + 1; j <= Math.Min(h - 1, y + 900); j++)
        {
            int c = px[j * w + x];
            int d = Math.Max(Math.Abs(((c >> 16) & 255) - r0), Math.Max(Math.Abs(((c >> 8) & 255) - g0), Math.Abs((c & 255) - b0)));
            if (d >= threshold) break;
            by = j;
        }
        return Rectangle.FromLTRB(lx, ty, rx + 1, by + 1);
    }

    public static Rectangle DetectAutoSpan(Bitmap bmp, Point pt, int threshold)
    {
        return DetectAutoSpanFast(ExtractPixels(bmp), bmp.Width, bmp.Height, pt, threshold);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            if (hasDragResult) { hasDragResult = false; Invalidate(); return; }
            Close();
            return;
        }
        if (e.Button == MouseButtons.Left)
        {
            dragging = true;
            hasDragResult = false;
            dragStart = e.Location;
            dragEnd = e.Location;
            mousePos = e.Location;
            Invalidate();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        mousePos = e.Location;
        if (dragging) dragEnd = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging)
        {
            dragging = false;
            dragEnd = e.Location;
            hasDragResult = (Math.Abs(dragEnd.X - dragStart.X) >= 3 || Math.Abs(dragEnd.Y - dragStart.Y) >= 3);
            Invalidate();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Close(); return; }
        if (e.KeyCode == Keys.C)
        {
            Rectangle r = (dragging || hasDragResult)
                ? Rectangle.FromLTRB(Math.Min(dragStart.X, dragEnd.X), Math.Min(dragStart.Y, dragEnd.Y), Math.Max(dragStart.X, dragEnd.X), Math.Max(dragStart.Y, dragEnd.Y))
                : DetectAutoSpanFast(argbPixels, bmpW, bmpH, mousePos, 28);
            try { Clipboard.SetText(string.Format("{0} x {1} px", r.Width, r.Height)); } catch (Exception) { }
            Close();
        }
    }

    void DrawLabelInMonitor(Graphics g, string txt, Point anchor)
    {
        Point scr = new Point(vBounds.X + anchor.X, vBounds.Y + anchor.Y);
        Rectangle mon = Screen.FromPoint(scr).Bounds;
        mon.Offset(-vBounds.X, -vBounds.Y);

        SizeF sz = g.MeasureString(txt, uiFont);
        int bw = (int)Math.Ceiling(sz.Width) + 14;
        int bh = 24;
        int lx = anchor.X + 16, ly = anchor.Y + 16;
        if (lx + bw > mon.Right - 8) lx = anchor.X - bw - 16;
        if (ly + bh > mon.Bottom - 8) ly = anchor.Y - bh - 16;
        lx = Math.Max(mon.Left + 8, Math.Min(mon.Right - bw - 8, lx));
        ly = Math.Max(mon.Top + 8, Math.Min(mon.Bottom - bh - 8, ly));
        g.FillRectangle(bgBrush, lx, ly, bw, bh);
        g.DrawString(txt, uiFont, wbBrush, lx + 7, ly + 4);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawImageUnscaled(screenBmp, 0, 0);

        if (dragging || hasDragResult)
        {
            int dx = Math.Abs(dragEnd.X - dragStart.X), dy = Math.Abs(dragEnd.Y - dragStart.Y);
            double dist = Math.Sqrt(dx * dx + dy * dy);
            g.DrawLine(guidePen, dragStart, dragEnd);
            g.DrawRectangle(dashPen, Math.Min(dragStart.X, dragEnd.X), Math.Min(dragStart.Y, dragEnd.Y), dx, dy);
            string txt = string.Format("W:{0}px  H:{1}px  D:{2:F1}px  (C: Copy)", dx, dy, dist);
            DrawLabelInMonitor(g, txt, dragEnd);
        }
        else
        {
            Rectangle span = DetectAutoSpanFast(argbPixels, bmpW, bmpH, mousePos, 28);
            g.DrawLine(guidePen, span.Left, mousePos.Y, span.Right - 1, mousePos.Y);
            g.DrawLine(guidePen, mousePos.X, span.Top, mousePos.X, span.Bottom - 1);
            g.DrawLine(guidePen, span.Left, mousePos.Y - 6, span.Left, mousePos.Y + 6);
            g.DrawLine(guidePen, span.Right - 1, mousePos.Y - 6, span.Right - 1, mousePos.Y + 6);
            g.DrawLine(guidePen, mousePos.X - 6, span.Top, mousePos.X + 6, span.Top);
            g.DrawLine(guidePen, mousePos.X - 6, span.Bottom - 1, mousePos.X + 6, span.Bottom - 1);
            string txt = string.Format("{0} × {1} px  ({2})", span.Width, span.Height, langId == 0 ? "Kéo đo tự do · C copy · Esc" : "Drag to measure · C copy · Esc");
            DrawLabelInMonitor(g, txt, mousePos);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            if (screenBmp != null) screenBmp.Dispose();
            uiFont.Dispose(); bgBrush.Dispose(); wbBrush.Dispose(); guidePen.Dispose(); dashPen.Dispose();
        }
    }

    public static void RunSelfTest()
    {
        using (var b = new Bitmap(200, 140, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(24, 26, 34));
                using (var wb = new SolidBrush(Color.White)) g.FillRectangle(wb, 40, 30, 110, 70);
            }
            Rectangle span = DetectAutoSpan(b, new Point(90, 65), 28);
            if (span.Width != 110 || span.Height != 70)
                throw new InvalidDataException("PixelRuler edge snap mismatch: " + span.Width + "x" + span.Height);
        }
    }
}

// ===================== ITEM 9: MINI CLIPBOARD HISTORY (PNG-COMPRESSED LOW RAM + STA SENDINPUT) =====================
sealed class ClipEntry
{
    public bool IsImage;
    public string Text;
    public byte[] PngBytes;  // Compressed PNG (~30-100x smaller than raw 4K Bitmap, 0 idle GDI handles!)
    public byte[] ThumbPng;  // Tiny aspect-preserving PNG thumb
    public bool Pinned;
    public DateTime CapturedAt;
}

sealed class ClipboardHistoryMonitor : NativeWindow, IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);

    const int WM_CLIPBOARDUPDATE = 0x031D;
    const int WM_DESTROY = 0x0002;
    const int MaxEntries = 40;
    const int MaxImageEntries = 12;
    const int MaxPinnedEntries = 20;

    static readonly uint ExcludeFmt = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    static readonly uint ViewerIgnoreFmt = RegisterClipboardFormat("Clipboard Viewer Ignore");

    readonly List<ClipEntry> entries = new List<ClipEntry>();
    bool listening;
    bool suppressNext;
    bool disposed;

    public IList<ClipEntry> Entries { get { return entries; } }

    public ClipboardHistoryMonitor()
    {
        // True message-only window (HWND_MESSAGE = -3)
        CreateHandle(new CreateParams { Caption = "MyCursorPetClipMon", Parent = new IntPtr(-3) });
        listening = AddClipboardFormatListener(Handle);
    }

    public void SetSuppressNext(bool val) { suppressNext = val; }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_CLIPBOARDUPDATE)
        {
            if (suppressNext) { suppressNext = false; return; }
            CaptureClipboardSafe();
            return;
        }
        if (m.Msg == WM_DESTROY)
        {
            if (listening && Handle != IntPtr.Zero) { RemoveClipboardFormatListener(Handle); listening = false; }
        }
        base.WndProc(ref m);
    }

    static bool IsExcludedByPasswordManager()
    {
        if (ExcludeFmt != 0 && IsClipboardFormatAvailable(ExcludeFmt)) return true;
        if (ViewerIgnoreFmt != 0 && IsClipboardFormatAvailable(ViewerIgnoreFmt)) return true;
        try
        {
            if (Clipboard.ContainsData("CanIncludeInClipboardHistory"))
            {
                var ms = Clipboard.GetData("CanIncludeInClipboardHistory") as MemoryStream;
                if (ms != null && ms.Length >= 4)
                {
                    byte[] b = ms.ToArray();
                    if (BitConverter.ToInt32(b, 0) == 0) return true;
                }
            }
        }
        catch (Exception) { }
        return false;
    }

    void CaptureClipboardSafe()
    {
        if (disposed) return;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (IsExcludedByPasswordManager()) return;
                if (Clipboard.ContainsImage())
                {
                    using (Image img = Clipboard.GetImage())
                    {
                        if (img != null && img.Width > 0 && img.Height > 0)
                        {
                            byte[] fullPng, thumbPng;
                            using (var ms = new MemoryStream()) { img.Save(ms, ImageFormat.Png); fullPng = ms.ToArray(); }
                            using (var tb = MakeAspectThumb(img, 44, 32))
                            using (var ms = new MemoryStream()) { tb.Save(ms, ImageFormat.Png); thumbPng = ms.ToArray(); }
                            AddEntry(new ClipEntry
                            {
                                IsImage = true, PngBytes = fullPng, ThumbPng = thumbPng,
                                Text = string.Format("[IMG {0}×{1}]", img.Width, img.Height), CapturedAt = DateTime.Now
                            });
                        }
                    }
                    return;
                }
                if (Clipboard.ContainsText())
                {
                    string txt = Clipboard.GetText();
                    if (!string.IsNullOrEmpty(txt))
                    {
                        if (txt.Length > 40000) txt = txt.Substring(0, 40000);
                        AddTextEntry(txt);
                    }
                    return;
                }
                return;
            }
            catch (ExternalException) { Thread.Sleep(20); }
            catch (Exception) { return; }
        }
    }

    static Bitmap MakeAspectThumb(Image img, int maxW, int maxH)
    {
        float s = Math.Min((float)maxW / img.Width, (float)maxH / img.Height);
        int dw = Math.Max(1, (int)Math.Round(img.Width * s));
        int dh = Math.Max(1, (int)Math.Round(img.Height * s));
        var bmp = new Bitmap(maxW, maxH, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(28, 30, 38));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, (maxW - dw) / 2, (maxH - dh) / 2, dw, dh);
        }
        return bmp;
    }

    public static Bitmap DecodePng(byte[] png)
    {
        if (png == null || png.Length == 0) return null;
        try
        {
            using (var ms = new MemoryStream(png))
            using (var img = Image.FromStream(ms))
                return new Bitmap(img);
        }
        catch (Exception) { return null; }
    }

    public void AddTextEntry(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        for (int i = 0; i < entries.Count; i++)
        {
            if (!entries[i].IsImage && entries[i].Text == text)
            {
                ClipEntry e = entries[i];
                e.CapturedAt = DateTime.Now;
                entries.RemoveAt(i);
                InsertSorted(e);
                return;
            }
        }
        AddEntry(new ClipEntry { IsImage = false, Text = text, CapturedAt = DateTime.Now });
    }

    void AddEntry(ClipEntry entry)
    {
        InsertSorted(entry);
        // Cap image count separately to keep RAM ultra-low
        if (entry.IsImage)
        {
            int imgCount = 0;
            for (int i = 0; i < entries.Count; i++) if (entries[i].IsImage) imgCount++;
            while (imgCount > MaxImageEntries)
            {
                int victim = -1;
                for (int i = entries.Count - 1; i >= 0; i--)
                    if (entries[i].IsImage && !entries[i].Pinned) { victim = i; break; }
                if (victim < 0) break;
                entries.RemoveAt(victim);
                imgCount--;
            }
        }
        while (entries.Count > MaxEntries)
        {
            int victim = -1;
            for (int i = entries.Count - 1; i >= 0; i--)
                if (!entries[i].Pinned) { victim = i; break; }
            if (victim < 0) entries.RemoveAt(entries.Count - 1);
            else entries.RemoveAt(victim);
        }
    }

    void InsertSorted(ClipEntry entry)
    {
        if (entry.Pinned) { entries.Insert(0, entry); return; }
        int idx = 0;
        while (idx < entries.Count && entries[idx].Pinned) idx++;
        entries.Insert(idx, entry);
    }

    public void TogglePin(ClipEntry e)
    {
        int idx = entries.IndexOf(e);
        if (idx < 0) return;
        if (!e.Pinned)
        {
            int pinCount = 0;
            for (int i = 0; i < entries.Count; i++) if (entries[i].Pinned) pinCount++;
            if (pinCount >= MaxPinnedEntries) return;
        }
        e.Pinned = !e.Pinned;
        entries.RemoveAt(idx);
        InsertSorted(e);
    }

    public static string NormalizePlainText(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        return raw.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", Environment.NewLine);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (listening && Handle != IntPtr.Zero) { RemoveClipboardFormatListener(Handle); listening = false; }
        if (Handle != IntPtr.Zero) DestroyHandle();
        entries.Clear();
    }

    public static void RunSelfTest()
    {
        using (var mon = new ClipboardHistoryMonitor())
        {
            mon.AddTextEntry("First snippet");
            mon.AddTextEntry("Second snippet");
            mon.TogglePin(mon.Entries[1]);
            for (int i = 0; i < 45; i++) mon.AddTextEntry("Item " + i);
            if (mon.Entries.Count != MaxEntries) throw new InvalidDataException("Clipboard cap failed: " + mon.Entries.Count);
            if (!mon.Entries[0].Pinned || mon.Entries[0].Text != "First snippet")
                throw new InvalidDataException("Pinned clipboard item was evicted!");
        }
    }
}

sealed class ClipboardPopupForm : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential, Size = 32)] // the Win32 union is as large as MOUSEINPUT (x64)
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

    readonly ClipboardHistoryMonitor monitor;
    readonly int langId;
    readonly TextBox txtSearch = new TextBox();
    readonly Panel listPanel = new Panel();
    readonly Font fTitle, fBody, fBtn;
    readonly List<Bitmap> ownedThumbs = new List<Bitmap>();

    public ClipboardPopupForm(ClipboardHistoryMonitor mon, int lang, Point anchor)
    {
        monitor = mon;
        langId = lang;
        bool vi = lang == 0;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(248, 245, 240);
        ForeColor = Color.FromArgb(34, 30, 28);
        ClientSize = new Size(344, 412);
        KeyPreview = true;

        Rectangle wa = Screen.FromPoint(anchor).WorkingArea;
        int x = Math.Max(wa.Left + 8, Math.Min(wa.Right - Width - 8, anchor.X));
        int y = Math.Max(wa.Top + 8, Math.Min(wa.Bottom - Height - 8, anchor.Y));
        Location = new Point(x, y);

        fTitle = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        fBody = new Font("Segoe UI", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        fBtn = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel);

        var lbl = new Label { Text = (vi ? "Lịch sử Clipboard" : "Clipboard History") + (Hotkeys.Key(Hotkeys.Clipboard) == 0 ? "" : " (" + Hotkeys.Text(Hotkeys.Clipboard) + ")"), Font = fTitle, Bounds = new Rectangle(12, 10, 260, 22) };
        var bClose = new Button { Text = "×", FlatStyle = FlatStyle.Flat, BackColor = Color.Transparent, ForeColor = Color.FromArgb(110, 102, 95), Font = fTitle, Bounds = new Rectangle(Width - 32, 6, 26, 26) };
        bClose.FlatAppearance.BorderSize = 0;
        bClose.Click += delegate { Close(); };

        txtSearch.Font = fBody;
        txtSearch.Bounds = new Rectangle(12, 38, Width - 24, 24);
        txtSearch.TextChanged += delegate { RebuildList(); };

        listPanel.Bounds = new Rectangle(12, 70, Width - 24, 330);
        listPanel.AutoScroll = true;
        listPanel.BackColor = Color.White;
        listPanel.BorderStyle = BorderStyle.FixedSingle;

        Controls.AddRange(new Control[] { lbl, bClose, txtSearch, listPanel });
        KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        Deactivate += delegate { if (!IsDisposed) Close(); };
        RebuildList();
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

    void ClearListControls()
    {
        listPanel.SuspendLayout();
        while (listPanel.Controls.Count > 0)
        {
            Control c = listPanel.Controls[0];
            listPanel.Controls.RemoveAt(0);
            c.Dispose();
        }
        listPanel.ResumeLayout();
        for (int i = 0; i < ownedThumbs.Count; i++) ownedThumbs[i].Dispose();
        ownedThumbs.Clear();
    }

    void RebuildList()
    {
        ClearListControls();
        string q = (txtSearch.Text ?? "").Trim();
        bool vi = langId == 0;
        var filtered = new List<ClipEntry>();

        for (int i = 0; i < monitor.Entries.Count; i++)
        {
            ClipEntry e = monitor.Entries[i];
            if (q.Length == 0 || (e.Text != null && e.Text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                filtered.Add(e);
        }

        if (filtered.Count == 0)
        {
            listPanel.Controls.Add(new Label
            {
                Text = vi ? "Chưa có mục nào khớp." : "No matching clipboard items.",
                Font = fBody, ForeColor = Color.Gray, Bounds = new Rectangle(10, 12, 290, 24)
            });
            return;
        }

        listPanel.SuspendLayout();
        int y = 4;
        for (int i = 0; i < filtered.Count; i++)
        {
            ClipEntry entry = filtered[i];
            var row = new Panel { Bounds = new Rectangle(4, y, listPanel.Width - 26, 46), BackColor = entry.Pinned ? Color.FromArgb(255, 249, 236) : Color.FromArgb(250, 250, 252) };
            row.Click += delegate { ApplyEntry(entry, false); };

            int textX = 6;
            if (entry.IsImage && entry.ThumbPng != null)
            {
                Bitmap tb = ClipboardHistoryMonitor.DecodePng(entry.ThumbPng);
                if (tb != null)
                {
                    ownedThumbs.Add(tb);
                    var pic = new PictureBox { Bounds = new Rectangle(4, 7, 44, 32), Image = tb, SizeMode = PictureBoxSizeMode.CenterImage };
                    pic.Click += delegate { ApplyEntry(entry, false); };
                    row.Controls.Add(pic);
                    textX = 52;
                }
            }
            string preview = (entry.Text ?? "").Replace("\r", " ").Replace("\n", " ");
            if (preview.Length > 48) preview = preview.Substring(0, 48) + "…";
            var lbl = new Label { Text = preview, Font = fBody, Bounds = new Rectangle(textX, 4, row.Width - textX - 102, 38), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
            lbl.Click += delegate { ApplyEntry(entry, false); };

            var bPin = new Button
            {
                Text = entry.Pinned ? "★" : "☆", FlatStyle = FlatStyle.Flat, BackColor = Color.Transparent,
                ForeColor = entry.Pinned ? Color.FromArgb(234, 152, 24) : Color.Gray, Font = fTitle,
                Bounds = new Rectangle(row.Width - 100, 10, 24, 26)
            };
            bPin.FlatAppearance.BorderSize = 0;
            bPin.Click += delegate
            {
                monitor.TogglePin(entry);
                if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(delegate { if (!IsDisposed) RebuildList(); }));
            };

            var bAct = new Button
            {
                Text = entry.IsImage ? (vi ? "Ghim" : "Pin") : (vi ? "Thuần" : "Plain"),
                FlatStyle = FlatStyle.Flat, BackColor = entry.IsImage ? Color.FromArgb(234, 126, 54) : Color.FromArgb(52, 134, 220),
                ForeColor = Color.White, Font = fBtn, Bounds = new Rectangle(row.Width - 72, 10, 66, 26)
            };
            bAct.FlatAppearance.BorderSize = 0;
            bAct.Click += delegate
            {
                if (entry.IsImage)
                {
                    byte[] png = entry.PngBytes;
                    Close();
                    using (Bitmap bmp = ClipboardHistoryMonitor.DecodePng(png))
                        if (bmp != null) PinManager.PinBitmap(bmp, null, langId);
                }
                else
                {
                    ApplyEntry(entry, true);
                }
            };

            row.Controls.AddRange(new Control[] { lbl, bPin, bAct });
            listPanel.Controls.Add(row);
            y += 50;
        }
        listPanel.ResumeLayout();
    }

    void ApplyEntry(ClipEntry entry, bool pastePlainNow)
    {
        bool wrote = false;
        try
        {
            if (entry.IsImage)
            {
                using (Bitmap bmp = ClipboardHistoryMonitor.DecodePng(entry.PngBytes))
                {
                    if (bmp != null)
                    {
                        monitor.SetSuppressNext(true);
                        Clipboard.SetImage(bmp);
                        wrote = true;
                    }
                }
            }
            else if (!string.IsNullOrEmpty(entry.Text))
            {
                string plain = ClipboardHistoryMonitor.NormalizePlainText(entry.Text);
                monitor.SetSuppressNext(true);
                Clipboard.SetText(plain, TextDataFormat.UnicodeText);
                wrote = true;
            }
        }
        catch (Exception) { monitor.SetSuppressNext(false); }
        Close();
        if (wrote && pastePlainNow && !entry.IsImage)
            ScheduleStaPasteCtrlV();
    }

    // STA UI one-shot Timer + native Win32 SendInput (zero MTA SendKeys zombie HWND!)
    static void ScheduleStaPasteCtrlV()
    {
        var t = new System.Windows.Forms.Timer { Interval = 95 };
        t.Tick += delegate
        {
            t.Stop();
            t.Dispose();
            try
            {
                var seq = new List<INPUT>(6);
                if ((GetAsyncKeyState(0x12) & 0x8000) != 0) seq.Add(MakeKey(0x12, true)); // Release Alt if still held
                seq.Add(MakeKey(0x11, false)); // Ctrl down
                seq.Add(MakeKey(0x56, false)); // V down
                seq.Add(MakeKey(0x56, true));  // V up
                seq.Add(MakeKey(0x11, true));  // Ctrl up
                INPUT[] arr = seq.ToArray();
                SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
            }
            catch (Exception) { }
        };
        t.Start();
    }

    static INPUT MakeKey(ushort vk, bool keyUp)
    {
        var inp = new INPUT { type = 1 };
        inp.ki.wVk = vk;
        inp.ki.dwFlags = keyUp ? 2u : 0u;
        return inp;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var pen = new Pen(Color.FromArgb(234, 126, 54), 1.8f))
            e.Graphics.DrawRectangle(pen, 1, 1, Width - 2, Height - 2);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ClearListControls();
        base.Dispose(disposing);
        if (disposing) { fTitle.Dispose(); fBody.Dispose(); fBtn.Dispose(); }
    }
}
