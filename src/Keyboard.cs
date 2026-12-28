using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// The small keyboard the pet types on. Rows and columns are those of a real board as the pet sees it: the space bar is
// next to the pet and each paw keeps to its own half, so the key under the paw is the key that was pressed.
internal sealed class Keyboard
{
    public struct Key { public int Scan; public double Col, Row, Width; }
    public struct Cap { public string Text; public double Age, Col, Row, Slot; public int Side, Order; }

    public const double Columns = 15, Rows = 5, CapLife = 1.3;
    public const int Stack = 3; // caps kept on each side of the pet
    const double KeyWidth = 4.5;
    public static readonly Key[] Keys = Layout();

    public readonly Cap[] Caps = new Cap[10];
    public readonly double[] Glow = new double[Keys.Length];
    public double Show; // 0 put away behind the pet, 1 in front of it
    double reach;
    readonly double[] col = { 4.8, 10.2 }, row = { 2.4, 2.4 }, toCol = { 4.8, 10.2 }, toRow = { 2.4, 2.4 }, strike = { 1, 1 }, calm = { 9, 9 };
    int nextCap, lastKey = -1, lastPaw, spacePaw;
    bool holding;

    public double Reach { get { return Ease.Smooth(reach); } }

    static Key[] Layout()
    {
        // Scan code and width in key units; 0x100 marks an extended key.
        double[][] rows =
        {
            new double[] { 0x29,1, 2,1, 3,1, 4,1, 5,1, 6,1, 7,1, 8,1, 9,1, 10,1, 11,1, 12,1, 13,1, 14,2 },
            new double[] { 15,1.5, 16,1, 17,1, 18,1, 19,1, 20,1, 21,1, 22,1, 23,1, 24,1, 25,1, 26,1, 27,1, 0x2B,1.5 },
            new double[] { 0x3A,1.75, 30,1, 31,1, 32,1, 33,1, 34,1, 35,1, 36,1, 37,1, 38,1, 39,1, 40,1, 28,2.25 },
            new double[] { 0x2A,2.25, 44,1, 45,1, 46,1, 47,1, 48,1, 49,1, 50,1, 51,1, 52,1, 53,1, 0x36,2.75 },
            new double[] { 29,1.25, 0x15B,1.25, 56,1.25, 57,6.25, 0x138,1.25, 0x15C,1.25, 0x15D,1.25, 0x11D,1.25 }
        };
        var keys = new Key[61];
        int n = 0;
        for (int r = 0; r < rows.Length; r++)
        {
            double at = 0;
            for (int i = 0; i < rows[r].Length; i += 2)
            {
                double w = rows[r][i + 1];
                keys[n++] = new Key { Scan = (int)rows[r][i], Col = at + w / 2, Row = r + .5, Width = w };
                at += w;
            }
        }
        return keys;
    }

    static int Find(int scan)
    {
        // The number pad and its Enter share the main keys.
        const string pad = "\x47\x08\x48\x09\x49\x0A\x4B\x05\x4C\x06\x4D\x07\x4F\x02\x50\x03\x51\x04\x52\x0B\x53\x34\x4A\x0C";
        if (scan == 0x11C) scan = 28;
        else if (scan == 0x135) scan = 0x35;
        for (int i = 0; i < pad.Length; i += 2) if (pad[i] == scan) { scan = pad[i + 1]; break; }
        for (int i = 0; i < Keys.Length; i++) if (Keys[i].Scan == scan) return i;
        return -1;
    }

    // scan 0 is a key that must not be told apart: a paw taps, nothing lights up.
    public int Press(int scan, string text)
    {
        int k = scan == 0 ? -1 : Find(scan);
        double c, r;
        int paw;
        if (k >= 0 && Keys[k].Width < 6) { c = Keys[k].Col; r = Keys[k].Row; paw = c < Columns / 2 ? 0 : 1; }
        else
        {
            paw = spacePaw = 1 - spacePaw;
            c = paw == 0 ? 5.7 : 9.3;
            r = k >= 0 ? Keys[k].Row : 2.5;
        }
        toCol[paw] = c; toRow[paw] = r; strike[paw] = 0; calm[paw] = 0;
        lastPaw = paw; lastKey = k;
        if (k >= 0) Glow[k] = 1;
        if (!string.IsNullOrEmpty(text))
        {
            int side = paw == 0 ? 1 : -1;
            for (int i = 0; i < Caps.Length; i++) if (Caps[i].Text != null && Caps[i].Side == side) Caps[i].Order++;
            Caps[nextCap] = new Cap { Text = text, Col = c, Row = r, Side = side };
            nextCap = (nextCap + 1) % Caps.Length;
        }
        return paw == 0 ? 1 : -1;
    }

    public void Reset()
    {
        Show = reach = 0;
        lastKey = -1; holding = false;
        Array.Clear(Caps, 0, Caps.Length);
        Array.Clear(Glow, 0, Glow.Length);
    }

    public void Step(double dt, bool wanted, bool held)
    {
        Show = Ease.Limit(Show + (wanted ? dt / .26 : -dt / .30));
        reach = Ease.Limit(reach + (wanted ? (Show > .55 ? dt / .12 : 0) : -dt / .12));
        if (Show <= 0) { if (lastKey >= 0 || Caps[0].Text != null) Reset(); return; }
        holding = held && wanted;
        for (int i = 0; i < Glow.Length; i++)
            if (!(holding && i == lastKey)) Glow[i] = Math.Max(0, Glow[i] - dt / .42);
        for (int i = 0; i < 2; i++)
        {
            strike[i] = holding && i == lastPaw ? Math.Min(.38, strike[i] + dt / .17) : Math.Min(1, strike[i] + dt / .17);
            calm[i] += dt;
            if (calm[i] > .7) { toCol[i] = i == 0 ? 4.8 : 10.2; toRow[i] = 2.4; }
            double pull = Ease.Follow(calm[i] > .7 ? 9 : 42, dt);
            col[i] += (toCol[i] - col[i]) * pull;
            row[i] += (toRow[i] - row[i]) * pull;
        }
        for (int i = 0; i < Caps.Length; i++)
        {
            if (Caps[i].Text == null) continue;
            // Caps pushed out of the stack fade at once.
            Caps[i].Age = Math.Max(Caps[i].Age, Caps[i].Order >= Stack ? CapLife - .16 : 0) + dt;
            Caps[i].Slot += (Caps[i].Order - Caps[i].Slot) * Ease.Follow(24, dt);
            if (Caps[i].Age >= CapLife) Caps[i].Text = null;
        }
    }

    // Model space, before the pet's own turn: +x is the pet's left, +z runs away from it.
    public V At(double c, double r, double lift)
    {
        double k = Ease.Smooth(Show), size = .30 + .70 * k;
        double away = (Rows / 2 - r) * size;
        return new V((Columns / 2 - c) * KeyWidth * size,
            5.4 * k + 1.2 - 2.3 * away + .85 * lift,
            45 * k + 2 + 3.3 * away + .52 * lift);
    }

    // Paws land on the pet's side of the key, leaving the lit key in view.
    public V Paw(int i)
    {
        double up = strike[i] < .38 ? 1 - Ease.Smooth(strike[i] / .38) : Ease.Smooth((strike[i] - .38) / .62);
        return At(col[i], row[i] + 2.1, 3.2 + 6.5 * up);
    }
}

internal sealed partial class Cat
{
    readonly PointF[] boardQuad = new PointF[4];
    GraphicsPath boardKeys;
    Font capFont;
    StringFormat capFormat;

    void DisposeKeyboard()
    {
        if (boardKeys != null) { boardKeys.Dispose(); boardKeys = null; }
        if (capFont != null) { capFont.Dispose(); capFont = null; }
        if (capFormat != null) { capFormat.Dispose(); capFormat = null; }
    }

    bool KeyboardOut { get { return p.desk != null && p.desk.Show > 0; } }

    void ReachKeyboard()
    {
        double w = KeyboardOut ? p.desk.Reach : 0;
        if (w <= 0) return;
        for (int i = 0; i < 2; i++)
        {
            V move = (Place(p.desk.Paw(i)) - paws[i]) * w;
            paws[i] += move;
            knees[i] += move * .5;
        }
    }

    void Quad(double c0, double r0, double c1, double r1, double lift)
    {
        V a = Place(p.desk.At(c0, r0, lift)), b = Place(p.desk.At(c1, r0, lift)), c = Place(p.desk.At(c1, r1, lift)), d = Place(p.desk.At(c0, r1, lift));
        boardQuad[0] = new PointF((float)a.x, (float)a.y);
        boardQuad[1] = new PointF((float)b.x, (float)b.y);
        boardQuad[2] = new PointF((float)c.x, (float)c.y);
        boardQuad[3] = new PointF((float)d.x, (float)d.y);
    }

    // Under the pet, so its paws rest on the keys and the board slides behind it when put away.
    void DrawKeyboard(Graphics g)
    {
        Keyboard desk = p.desk;
        double w = Keyboard.Columns, h = Keyboard.Rows;
        int a = (int)Math.Round(255 * Ease.Ramp(desk.Show, 0, .35));
        Color accent = KeyboardAccent();
        using (var halo = new Pen(Color.FromArgb(a, 255, 255, 255), 5.2f) { LineJoin = LineJoin.Round })
        using (var rim = new Pen(Color.FromArgb(a, 58, 44, 46), 2.4f) { LineJoin = LineJoin.Round })
        using (var side = new SolidBrush(Color.FromArgb(a, accent)))
        using (var top = new SolidBrush(Color.FromArgb(a, 74, 60, 64)))
        using (var key = new SolidBrush(Color.FromArgb(a, 255, 251, 244)))
        {
            Quad(-.35, -.3, w + .35, h + .3, -2.6);
            g.DrawPolygon(halo, boardQuad);
            g.DrawPolygon(rim, boardQuad);
            g.FillPolygon(side, boardQuad);
            Quad(-.35, -.3, w + .35, h + .3, 0);
            g.DrawPolygon(rim, boardQuad);
            g.FillPolygon(top, boardQuad);

            if (boardKeys == null) boardKeys = new GraphicsPath(); else boardKeys.Reset();
            for (int i = 0; i < Keyboard.Keys.Length; i++)
            {
                KeyQuad(i, .7, 0);
                boardKeys.StartFigure();
                for (int n = 0; n < 4; n++)
                {
                    PointF u = boardQuad[n], v = boardQuad[(n + 1) & 3];
                    boardKeys.AddLine(u.X, u.Y, v.X, v.Y);
                }
                boardKeys.CloseFigure();
            }
            g.FillPath(key, boardKeys);
            for (int i = 0; i < Keyboard.Keys.Length; i++)
            {
                double glow = desk.Glow[i];
                if (glow <= .02) continue;
                KeyQuad(i, .7, .22);
                using (var lit = new SolidBrush(Color.FromArgb((int)(a * Ease.Smooth(glow)), accent))) g.FillPolygon(lit, boardQuad);
            }
        }
    }

    Color KeyboardAccent()
    {
        return accentTheme == 1 ? Color.FromArgb(214, 62, 92) : accentTheme == 2 ? Color.FromArgb(232, 176, 36) : Color.FromArgb(240, 122, 44);
    }

    void KeyQuad(int i, double lift, double grow)
    {
        Keyboard.Key k = Keyboard.Keys[i];
        double half = k.Width / 2 - .09 + grow, tall = .40 + grow;
        Quad(k.Col - half, k.Row - tall, k.Col + half, k.Row + tall, lift);
    }

    void DrawKeyCaps(Graphics g)
    {
        Keyboard desk = p.desk;
        double pop = accentUnit > .05f && accentUnit < 1f ? Math.Min(1.7, 1 / accentUnit) : 1;
        for (int i = 0; i < desk.Caps.Length; i++)
        {
            Keyboard.Cap cap = desk.Caps[i];
            if (cap.Text == null) continue;
            if (capFont == null) capFont = new Font("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel);
            if (capFormat == null) capFormat = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            double out1 = 1 - Math.Pow(1 - Ease.Limit(cap.Age / .34), 3);
            V from = Place(desk.At(cap.Col, cap.Row, 4));
            float bw = cap.Text.Length == 1 ? 21f : 13f + 7.6f * cap.Text.Length, bh = 21f;
            double edge = 112 - bw * .5 * pop;
            double x = Ease.Mix(from.x, cap.Side * (40 + bw * .5 * pop), out1), y = Ease.Mix(from.y, -14, out1) - 27 * pop * cap.Slot;
            double size = pop * (.55 + .45 * Ease.Smooth(Ease.Limit(cap.Age / .12))) * Ease.Smooth(Ease.Limit((Keyboard.CapLife - cap.Age) / .16)) * Ease.Smooth(desk.Show);
            if (size < .15) continue;
            var state = g.Save();
            g.TranslateTransform((float)Ease.Bound(x, -edge, edge), (float)y);
            g.ScaleTransform((float)size, (float)size);
            using (var path = new GraphicsPath())
            using (var skirt = new SolidBrush(KeyboardAccent()))
            using (var face = new SolidBrush(Color.FromArgb(255, 253, 250)))
            using (var ink = new SolidBrush(Color.FromArgb(34, 26, 30)))
            using (var rim = new Pen(Color.FromArgb(34, 26, 30), 1.7f))
            {
                CapShape(path, -bw / 2, -bh / 2, bw, bh + 3.4f);
                g.FillPath(skirt, path);
                g.DrawPath(rim, path);
                path.Reset();
                CapShape(path, -bw / 2, -bh / 2, bw, bh);
                g.FillPath(face, path);
                g.DrawPath(rim, path);
                g.DrawString(cap.Text, capFont, ink, new RectangleF(-bw / 2 - 6, -bh / 2, bw + 12, bh + .6f), capFormat);
            }
            g.Restore(state);
        }
    }

    static void CapShape(GraphicsPath path, float x, float y, float w, float h)
    {
        const float d = 9f;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
    }
}
