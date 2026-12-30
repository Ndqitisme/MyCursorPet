using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Stage 1: Hardened ISO/IEC 18004 QR Code Encoder + Non-Admin LAN QR Share Server
// + Optional Confirmed Webhook Upload + Capture Store & History + Pin-to-Screen Windows.
static class QrCodeEncoder
{
    static readonly int[] TotalCodewords = { 0, 26, 44, 70, 100, 134, 172, 196, 242, 292, 346 };
    static readonly int[] EcPerBlock     = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
    static readonly int[] NumBlocks      = { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };
    static readonly int[] DataCapacity   = { 0, 14, 26, 42, 62, 84, 106, 122, 152, 180, 213 };

    static readonly int[][] AlignCoords =
    {
        new int[0],
        new int[0],
        new[] { 6, 18 },
        new[] { 6, 22 },
        new[] { 6, 26 },
        new[] { 6, 30 },
        new[] { 6, 34 },
        new[] { 6, 22, 38 },
        new[] { 6, 24, 42 },
        new[] { 6, 26, 46 },
        new[] { 6, 28, 50 }
    };

    static readonly byte[] GfExp = new byte[512];
    static readonly byte[] GfLog = new byte[256];

    static QrCodeEncoder()
    {
        int x = 1;
        for (int i = 0; i < 255; i++)
        {
            GfExp[i] = (byte)x;
            GfLog[x] = (byte)i;
            x <<= 1;
            if ((x & 0x100) != 0) x ^= 0x11D;
        }
        for (int i = 255; i < 512; i++) GfExp[i] = GfExp[i - 255];
    }

    static byte GfMul(byte a, byte b)
    {
        if (a == 0 || b == 0) return 0;
        return GfExp[GfLog[a] + GfLog[b]];
    }

    static byte[] RsCompute(byte[] data, int offset, int len, int ecLen)
    {
        byte[] gen = new byte[ecLen + 1];
        gen[0] = 1;
        for (int i = 0; i < ecLen; i++)
        {
            byte root = GfExp[i];
            for (int j = i + 1; j >= 1; j--)
                gen[j] = (byte)(gen[j] ^ GfMul(gen[j - 1], root));
        }
        byte[] rem = new byte[ecLen];
        for (int i = 0; i < len; i++)
        {
            byte factor = (byte)(data[offset + i] ^ rem[0]);
            Array.Copy(rem, 1, rem, 0, ecLen - 1);
            rem[ecLen - 1] = 0;
            if (factor != 0)
            {
                for (int j = 0; j < ecLen; j++)
                    rem[j] = (byte)(rem[j] ^ GfMul(gen[j + 1], factor));
            }
        }
        return rem;
    }

    // Safely truncate at UTF-8 character boundary so multibyte Vietnamese never splits!
    static byte[] SafeUtf8Bytes(string text, int maxBytes)
    {
        if (string.IsNullOrEmpty(text)) return new byte[0];
        byte[] full = Encoding.UTF8.GetBytes(text);
        if (full.Length <= maxBytes) return full;
        char[] chars = text.ToCharArray();
        int len = chars.Length;
        while (len > 0 && Encoding.UTF8.GetByteCount(chars, 0, len) > maxBytes) len--;
        return Encoding.UTF8.GetBytes(chars, 0, len);
    }

    public static bool[,] EncodeText(string text)
    {
        byte[] utf8 = SafeUtf8Bytes(text, DataCapacity[10]);
        int ver = 10;
        for (int v = 1; v <= 10; v++)
        {
            if (utf8.Length <= DataCapacity[v]) { ver = v; break; }
        }

        int totalCw = TotalCodewords[ver];
        int ecPer = EcPerBlock[ver];
        int blocks = NumBlocks[ver];
        int dataCw = totalCw - ecPer * blocks;

        var bits = new List<bool>(dataCw * 8);
        AppendBits(bits, 0x4, 4);
        AppendBits(bits, utf8.Length, ver >= 10 ? 16 : 8);
        for (int i = 0; i < utf8.Length; i++) AppendBits(bits, utf8[i], 8);
        int term = Math.Min(4, dataCw * 8 - bits.Count);
        AppendBits(bits, 0, term);
        while ((bits.Count & 7) != 0) bits.Add(false);

        byte[] data = new byte[dataCw];
        int di = 0;
        for (int i = 0; i < bits.Count; i += 8)
        {
            int b = 0;
            for (int k = 0; k < 8; k++) b = (b << 1) | (bits[i + k] ? 1 : 0);
            data[di++] = (byte)b;
        }
        byte[] padBytes = { 0xEC, 0x11 };
        int pi = 0;
        while (di < dataCw) { data[di++] = padBytes[pi]; pi ^= 1; }

        int shortBlocks = blocks - (totalCw % blocks);
        int shortDataLen = (totalCw / blocks) - ecPer;
        byte[][] dBlocks = new byte[blocks][];
        byte[][] eBlocks = new byte[blocks][];
        int pos = 0;
        for (int b = 0; b < blocks; b++)
        {
            int len = shortDataLen + (b < shortBlocks ? 0 : 1);
            dBlocks[b] = new byte[len];
            Array.Copy(data, pos, dBlocks[b], 0, len);
            eBlocks[b] = RsCompute(data, pos, len, ecPer);
            pos += len;
        }

        byte[] finalCw = new byte[totalCw];
        int fi = 0;
        int maxDataLen = shortDataLen + (shortBlocks < blocks ? 1 : 0);
        for (int i = 0; i < maxDataLen; i++)
            for (int b = 0; b < blocks; b++)
                if (i < dBlocks[b].Length) finalCw[fi++] = dBlocks[b][i];
        for (int i = 0; i < ecPer; i++)
            for (int b = 0; b < blocks; b++)
                finalCw[fi++] = eBlocks[b][i];

        int size = ver * 4 + 17;
        bool[,] baseMod = new bool[size, size];
        bool[,] isFunc = new bool[size, size];
        DrawFunctionPatterns(ver, size, baseMod, isFunc);
        DrawCodewords(size, baseMod, isFunc, finalCw);

        int bestPen = int.MaxValue;
        bool[,] bestGrid = null;
        for (int m = 0; m < 8; m++)
        {
            bool[,] grid = (bool[,])baseMod.Clone();
            ApplyMask(size, grid, isFunc, m);
            DrawFormatBits(size, grid, m);
            if (ver >= 7) DrawVersionBits(ver, size, grid);
            int pen = ScorePenalty(size, grid);
            if (pen < bestPen) { bestPen = pen; bestGrid = grid; }
        }
        return bestGrid;
    }

    static void AppendBits(List<bool> bits, int val, int len)
    {
        for (int i = len - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0);
    }

    static void SetFunc(bool[,] mod, bool[,] isFunc, int r, int c, bool dark)
    {
        mod[r, c] = dark;
        isFunc[r, c] = true;
    }

    static void DrawFinder(bool[,] mod, bool[,] isFunc, int size, int cr, int cc)
    {
        for (int dy = -4; dy <= 4; dy++)
            for (int dx = -4; dx <= 4; dx++)
            {
                int r = cr + dy, c = cc + dx;
                if (r < 0 || r >= size || c < 0 || c >= size) continue;
                int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                SetFunc(mod, isFunc, r, c, d != 2 && d != 4);
            }
    }

    static void DrawFunctionPatterns(int ver, int size, bool[,] mod, bool[,] isFunc)
    {
        for (int i = 0; i < size; i++)
        {
            SetFunc(mod, isFunc, 6, i, (i & 1) == 0);
            SetFunc(mod, isFunc, i, 6, (i & 1) == 0);
        }
        DrawFinder(mod, isFunc, size, 3, 3);
        DrawFinder(mod, isFunc, size, 3, size - 4);
        DrawFinder(mod, isFunc, size, size - 4, 3);

        int[] ac = AlignCoords[ver];
        for (int i = 0; i < ac.Length; i++)
            for (int j = 0; j < ac.Length; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == ac.Length - 1) || (i == ac.Length - 1 && j == 0)) continue;
                int cr = ac[i], cc = ac[j];
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        SetFunc(mod, isFunc, cr + dy, cc + dx, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }

        for (int i = 0; i <= 8; i++)
        {
            if (i != 6) { isFunc[8, i] = true; isFunc[i, 8] = true; }
        }
        for (int i = size - 8; i < size; i++) { isFunc[8, i] = true; isFunc[i, 8] = true; }
        SetFunc(mod, isFunc, size - 8, 8, true);

        if (ver >= 7)
        {
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 3; j++)
                {
                    isFunc[i, size - 11 + j] = true;
                    isFunc[size - 11 + j, i] = true;
                }
        }
    }

    static void DrawCodewords(int size, bool[,] mod, bool[,] isFunc, byte[] data)
    {
        int bitIdx = 0;
        int totalBits = data.Length * 8;
        bool upward = true;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int v = 0; v < size; v++)
            {
                int r = upward ? (size - 1 - v) : v;
                for (int j = 0; j < 2; j++)
                {
                    int c = right - j;
                    if (!isFunc[r, c])
                    {
                        bool dark = bitIdx < totalBits && ((data[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                        mod[r, c] = dark;
                        bitIdx++;
                    }
                }
            }
            upward = !upward;
        }
    }

    static void ApplyMask(int size, bool[,] mod, bool[,] isFunc, int mask)
    {
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
            {
                if (isFunc[r, c]) continue;
                bool inv = false;
                switch (mask)
                {
                    case 0: inv = ((r + c) & 1) == 0; break;
                    case 1: inv = (r & 1) == 0; break;
                    case 2: inv = (c % 3) == 0; break;
                    case 3: inv = ((r + c) % 3) == 0; break;
                    case 4: inv = (((r / 2) + (c / 3)) & 1) == 0; break;
                    case 5: inv = ((r * c) % 2) + ((r * c) % 3) == 0; break;
                    case 6: inv = ((((r * c) % 2) + ((r * c) % 3)) & 1) == 0; break;
                    case 7: inv = ((((r + c) % 2) + ((r * c) % 3)) & 1) == 0; break;
                }
                if (inv) mod[r, c] = !mod[r, c];
            }
    }

    static void DrawFormatBits(int size, bool[,] mod, int mask)
    {
        int data = (0 << 3) | (mask & 7);
        int rem = data;
        for (int i = 0; i < 10; i++) rem = (rem << 1) ^ (((rem >> 9) & 1) * 0x537);
        int bits = ((data << 10) | rem) ^ 0x5412;

        for (int i = 0; i <= 5; i++) mod[8, i] = ((bits >> (14 - i)) & 1) != 0;
        mod[8, 7] = ((bits >> 8) & 1) != 0;
        mod[8, 8] = ((bits >> 7) & 1) != 0;
        mod[7, 8] = ((bits >> 6) & 1) != 0;
        for (int i = 9; i < 15; i++) mod[14 - i, 8] = ((bits >> (14 - i)) & 1) != 0;

        for (int i = 0; i < 8; i++) mod[8, size - 1 - i] = ((bits >> i) & 1) != 0;
        for (int i = 8; i < 15; i++) mod[size - 15 + i, 8] = ((bits >> i) & 1) != 0;
    }

    static void DrawVersionBits(int ver, int size, bool[,] mod)
    {
        int rem = ver;
        for (int i = 0; i < 12; i++) rem = (rem << 1) ^ (((rem >> 11) & 1) * 0x1F25);
        int bits = (ver << 12) | rem;
        for (int i = 0; i < 18; i++)
        {
            bool dark = ((bits >> i) & 1) != 0;
            int a = size - 11 + (i % 3);
            int b = i / 3;
            mod[a, b] = dark;
            mod[b, a] = dark;
        }
    }

    static int ScorePenalty(int size, bool[,] mod)
    {
        int pen = 0;
        for (int r = 0; r < size; r++)
        {
            int runH = 1, runV = 1;
            for (int c = 1; c < size; c++)
            {
                if (mod[r, c] == mod[r, c - 1]) runH++;
                else { if (runH >= 5) pen += 3 + (runH - 5); runH = 1; }
                if (mod[c, r] == mod[c - 1, r]) runV++;
                else { if (runV >= 5) pen += 3 + (runV - 5); runV = 1; }
            }
            if (runH >= 5) pen += 3 + (runH - 5);
            if (runV >= 5) pen += 3 + (runV - 5);

            // ISO Penalty Rule 3: finder-like 1:1:3:1:1 patterns (10111010000 or 00001011101)
            for (int c = 0; c <= size - 11; c++)
            {
                if (MatchFinderLikeRow(mod, r, c)) pen += 40;
                if (MatchFinderLikeCol(mod, c, r)) pen += 40;
            }
        }
        int dark = 0;
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
            {
                if (mod[r, c]) dark++;
                if (r + 1 < size && c + 1 < size)
                {
                    bool v = mod[r, c];
                    if (v == mod[r, c + 1] && v == mod[r + 1, c] && v == mod[r + 1, c + 1]) pen += 3;
                }
            }
        int ratio = Math.Abs(dark * 20 - size * size * 10) / (size * size);
        pen += ratio * 10;
        return pen;
    }

    static bool MatchFinderLikeRow(bool[,] m, int r, int c)
    {
        bool p1 = m[r, c] && !m[r, c + 1] && m[r, c + 2] && m[r, c + 3] && m[r, c + 4] && !m[r, c + 5] && m[r, c + 6] && !m[r, c + 7] && !m[r, c + 8] && !m[r, c + 9] && !m[r, c + 10];
        bool p2 = !m[r, c] && !m[r, c + 1] && !m[r, c + 2] && !m[r, c + 3] && m[r, c + 4] && !m[r, c + 5] && m[r, c + 6] && m[r, c + 7] && m[r, c + 8] && !m[r, c + 9] && m[r, c + 10];
        return p1 || p2;
    }

    static bool MatchFinderLikeCol(bool[,] m, int r, int c)
    {
        bool p1 = m[r, c] && !m[r + 1, c] && m[r + 2, c] && m[r + 3, c] && m[r + 4, c] && !m[r + 5, c] && m[r + 6, c] && !m[r + 7, c] && !m[r + 8, c] && !m[r + 9, c] && !m[r + 10, c];
        bool p2 = !m[r, c] && !m[r + 1, c] && !m[r + 2, c] && !m[r + 3, c] && m[r + 4, c] && !m[r + 5, c] && m[r + 6, c] && m[r + 7, c] && m[r + 8, c] && !m[r + 9, c] && m[r + 10, c];
        return p1 || p2;
    }

    public static Bitmap RenderBitmap(bool[,] modules, int modulePx, int quiet)
    {
        int n = modules.GetLength(0);
        int side = (n + quiet * 2) * modulePx;
        var bmp = new Bitmap(side, side, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            using (var br = new SolidBrush(Color.FromArgb(20, 22, 28)))
            {
                for (int r = 0; r < n; r++)
                    for (int c = 0; c < n; c++)
                        if (modules[r, c])
                            g.FillRectangle(br, (c + quiet) * modulePx, (r + quiet) * modulePx, modulePx, modulePx);
            }
        }
        return bmp;
    }

    public static void RunSelfTest()
    {
        bool[,] qr = EncodeText("http://192.168.1.50:54321/s/0123456789abcdef0123456789abcdef");
        int n = qr.GetLength(0);
        if (n < 29 || n > 57) throw new InvalidDataException("Unexpected QR size: " + n);
        if (!qr[0, 0] || !qr[3, 3] || qr[1, 1] || !qr[0, n - 1] || !qr[n - 1, 0])
            throw new InvalidDataException("QR finder pattern invalid!");
        if (!qr[n - 8, 8] || !qr[6, 8] || qr[6, 9])
            throw new InvalidDataException("QR timing or dark module invalid!");
        using (var bmp = RenderBitmap(qr, 6, 4))
        {
            if (bmp.Width != (n + 8) * 6 || bmp.GetPixel(2, 2).R < 240)
                throw new InvalidDataException("QR quiet zone invalid!");
        }
    }
}

// Hardened Non-Admin Ephemeral LAN HTTP Share Server (strict GET/HEAD, 128-bit token, sanitized ASCII headers)
sealed class LanShareServer : IDisposable
{
    readonly byte[] payload;
    readonly string mimeType;
    readonly string fileName;
    readonly string token;
    readonly SemaphoreSlim connLimit = new SemaphoreSlim(8, 8);
    TcpListener listener;
    Thread worker;
    volatile bool stopped;
    int downloadCount;

    public string ShareUrl { get; private set; }
    public string LanIp { get; private set; }
    public bool IsLanReachable { get; private set; }
    public int DownloadCount { get { return Volatile.Read(ref downloadCount); } }
    public event Action DownloadCountChanged;

    public LanShareServer(byte[] bytes, string mime, string name)
    {
        payload = bytes ?? new byte[0];
        mimeType = SanitizeMime(mime);
        fileName = SanitizeAsciiFilename(name);
        byte[] rnd = new byte[16]; // 128-bit cryptographic token
        using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(rnd);
        token = BitConverter.ToString(rnd).Replace("-", "").ToLowerInvariant();
    }

    static string SanitizeMime(string mime)
    {
        if (string.IsNullOrEmpty(mime)) return "image/png";
        string s = mime.Replace("\r", "").Replace("\n", "").Trim();
        if (s == "image/png" || s == "image/jpeg" || s == "image/gif" || s == "application/octet-stream") return s;
        return "image/png";
    }

    static string SanitizeAsciiFilename(string raw)
    {
        string baseName = string.IsNullOrEmpty(raw) ? "capture.png" : Path.GetFileName(raw);
        var sb = new StringBuilder(baseName.Length);
        for (int i = 0; i < baseName.Length && sb.Length < 64; i++)
        {
            char c = baseName[i];
            if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-')
                sb.Append(c);
            else
                sb.Append('_');
        }
        string clean = sb.ToString().Trim('.');
        return clean.Length == 0 ? "capture.png" : clean;
    }

    public bool Start()
    {
        try
        {
            string ip = DetectLanIpv4();
            IsLanReachable = ip != "127.0.0.1";
            LanIp = ip;
            var l = new TcpListener(IPAddress.Parse(ip), 0); // only the address in the link, not every network
            l.Start(8);
            listener = l;
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            ShareUrl = string.Format(CultureInfo.InvariantCulture, "http://{0}:{1}/s/{2}", ip, port, token);
            stopped = false;
            worker = new Thread(delegate() { AcceptLoop(l); }) { IsBackground = true, Name = "MyCursorPet.LanShare" };
            worker.Start();
            return true;
        }
        catch (Exception)
        {
            Stop();
            return false;
        }
    }

    static bool IsRfc1918Private(IPAddress ip)
    {
        byte[] b = ip.GetAddressBytes();
        if (b.Length != 4) return false;
        if (b[0] == 10) return true;
        if (b[0] == 192 && b[1] == 168) return true;
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
        return false;
    }

    static string DetectLanIpv4()
    {
        // Primary: query Windows routing table outbound LAN IP via non-sending UDP connect
        try
        {
            using (var sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                sock.Connect("8.8.8.8", 65530);
                var ep = sock.LocalEndPoint as IPEndPoint;
                if (ep != null && IsRfc1918Private(ep.Address))
                    return ep.Address.ToString();
            }
        }
        catch (Exception) { }

        string fallback = "127.0.0.1";
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                string desc = ((ni.Description ?? "") + " " + (ni.Name ?? "")).ToLowerInvariant();
                if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("vbox") ||
                    desc.Contains("hyper-v") || desc.Contains("vethernet") || desc.Contains("wsl") ||
                    desc.Contains("tailscale") || desc.Contains("zerotier") || desc.Contains("tap-") ||
                    desc.Contains("bluetooth") || desc.Contains("npcap")) continue;
                var props = ni.GetIPProperties();
                bool hasGw = props.GatewayAddresses != null && props.GatewayAddresses.Count > 0;
                foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    if (IsRfc1918Private(ua.Address))
                    {
                        if (hasGw) return ua.Address.ToString();
                        fallback = ua.Address.ToString();
                    }
                }
            }
        }
        catch (Exception) { }
        return fallback;
    }

    void AcceptLoop(TcpListener activeListener)
    {
        while (!stopped)
        {
            try
            {
                TcpClient client = activeListener.AcceptTcpClient();
                if (stopped || !connLimit.Wait(0))
                {
                    try { client.Close(); } catch (Exception) { }
                    continue;
                }
                ThreadPool.QueueUserWorkItem(HandleClient, client);
            }
            catch (SocketException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception) { if (stopped) break; }
        }
    }

    static bool FixedTimeEquals(string a, string b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++) diff |= (a[i] ^ b[i]);
        return diff == 0;
    }

    void HandleClient(object state)
    {
        try
        {
            using (var client = (TcpClient)state)
            {
                if (stopped) return;
                client.ReceiveTimeout = 3000;
                client.SendTimeout = 8000;
                using (NetworkStream ns = client.GetStream())
                {
                    byte[] reqBuf = new byte[4096];
                    int total = 0;
                    int lineEnd = -1;
                    while (total < reqBuf.Length && lineEnd < 0)
                    {
                        int n = ns.Read(reqBuf, total, reqBuf.Length - total);
                        if (n <= 0) break;
                        total += n;
                        for (int i = 0; i + 1 < total; i++)
                            if (reqBuf[i] == '\r' && reqBuf[i + 1] == '\n') { lineEnd = i; break; }
                    }
                    if (stopped || lineEnd <= 0) return;

                    string reqLine = Encoding.ASCII.GetString(reqBuf, 0, lineEnd);
                    string[] parts = reqLine.Split(' ');
                    if (parts.Length < 2) return;
                    string method = parts[0];
                    bool isHead = method == "HEAD";
                    if (method != "GET" && !isHead)
                    {
                        WriteHttp(ns, "405 Method Not Allowed", "text/plain", null, Encoding.ASCII.GetBytes("Method Not Allowed"), isHead);
                        return;
                    }

                    string rawTarget = parts[1];
                    int qIdx = rawTarget.IndexOf('?');
                    string pathOnly = qIdx >= 0 ? rawTarget.Substring(0, qIdx) : rawTarget;
                    string query = qIdx >= 0 ? rawTarget.Substring(qIdx + 1) : "";

                    if (FixedTimeEquals(pathOnly, "/s/" + token))
                    {
                        string html = "<!doctype html><html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>" +
                            "<title>MyCursorPet Share</title><style>body{font-family:system-ui,sans-serif;background:#181922;color:#f5f3ef;margin:0;padding:20px;text-align:center}" +
                            "img{max-width:100%;max-height:70vh;border-radius:12px;box-shadow:0 10px 30px rgba(0,0,0,.45)}" +
                            "a.btn{display:inline-block;margin-top:18px;padding:12px 24px;background:#ea7e36;color:#fff;text-decoration:none;border-radius:10px;font-weight:700}</style></head><body>" +
                            "<h3>MyCursorPet 3D</h3><div><img src='/d/" + token + "'/></div>" +
                            "<a class='btn' href='/d/" + token + "?dl=1' download='" + fileName + "'>Tải ảnh xuống / Download</a></body></html>";
                        WriteHttp(ns, "200 OK", "text/html; charset=utf-8", null, Encoding.UTF8.GetBytes(html), isHead);
                    }
                    else if (FixedTimeEquals(pathOnly, "/d/" + token))
                    {
                        bool isDl = query.IndexOf("dl=1", StringComparison.OrdinalIgnoreCase) >= 0;
                        string disp = isDl ? ("attachment; filename=\"" + fileName + "\"") : null;
                        WriteHttp(ns, "200 OK", mimeType, disp, payload, isHead);
                        if (isDl && !isHead)
                        {
                            Interlocked.Increment(ref downloadCount);
                            Action cb = DownloadCountChanged;
                            if (cb != null) cb();
                        }
                    }
                    else
                    {
                        WriteHttp(ns, "404 Not Found", "text/plain", null, Encoding.ASCII.GetBytes("Not found"), isHead);
                    }
                }
            }
        }
        catch (Exception) { }
        finally
        {
            try { connLimit.Release(); } catch (Exception) { }
        }
    }

    static void WriteHttp(NetworkStream ns, string status, string contentType, string disposition, byte[] body, bool headOnly)
    {
        var sb = new StringBuilder();
        sb.Append("HTTP/1.1 ").Append(status).Append("\r\n");
        sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
        sb.Append("Content-Length: ").Append(body.Length).Append("\r\n");
        if (!string.IsNullOrEmpty(disposition)) sb.Append("Content-Disposition: ").Append(disposition).Append("\r\n");
        sb.Append("Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
        byte[] hdr = Encoding.ASCII.GetBytes(sb.ToString());
        ns.Write(hdr, 0, hdr.Length);
        if (!headOnly && body.Length > 0) ns.Write(body, 0, body.Length);
        ns.Flush();
    }

    public void Stop()
    {
        stopped = true;
        TcpListener l = Interlocked.Exchange(ref listener, null);
        if (l != null)
        {
            try { l.Stop(); } catch (Exception) { }
        }
    }

    public void Dispose()
    {
        Stop();
        try { connLimit.Dispose(); } catch (Exception) { }
    }
}

// Local Capture History & Auto-Save Store
static class CaptureStore
{
    public static readonly string CaptureDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyCursorPet", "Captures");

    public static string NextFilePath(string ext)
    {
        try { Directory.CreateDirectory(CaptureDir); } catch (Exception) { } // the save itself reports the failure
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        string baseName = "MyCursorPet_" + stamp;
        string p = Path.Combine(CaptureDir, baseName + "." + ext);
        for (int n = 1; File.Exists(p) && n < 99; n++)
            p = Path.Combine(CaptureDir, string.Format(CultureInfo.InvariantCulture, "{0}_{1:D2}.{2}", baseName, n, ext));
        return p;
    }

    public static void ShowSaveError(IWin32Window owner, int langId)
    {
        MessageBox.Show(owner, SnipUiStrings.ForLang(langId).SaveErrorMsg, "MyCursorPet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    public static string SaveBitmap(Bitmap bmp, string ext)
    {
        string path = NextFilePath(ext);
        ImageFormat fmt = string.Equals(ext, "jpg", StringComparison.OrdinalIgnoreCase) ? ImageFormat.Jpeg : ImageFormat.Png;
        bmp.Save(path, fmt);
        DailyStats.RecordCapture();
        return path;
    }

    public static List<string> ListRecent(int maxCount)
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(CaptureDir)) return list;
            string[] all = Directory.GetFiles(CaptureDir);
            Array.Sort(all, delegate(string a, string b)
            {
                return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
            });
            for (int i = 0; i < all.Length && list.Count < maxCount; i++)
            {
                string ext = Path.GetExtension(all[i]).ToLowerInvariant();
                if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif")
                    list.Add(all[i]);
            }
        }
        catch (Exception) { }
        return list;
    }
}

// QR LAN Share + Optional Confirmed Webhook Upload Dialog (Zero GDI Leaks)
sealed class QrShareDialog : Form
{
    readonly LanShareServer server;
    readonly byte[] imageBytes;
    readonly string fileName;
    readonly System.Windows.Forms.Timer ttlTimer = new System.Windows.Forms.Timer();
    readonly Label lblStatus = new Label();
    readonly Label lblCount = new Label();
    readonly TextBox txtWebhook = new TextBox();
    readonly Button btnUpload = new Button();
    readonly Font fTitle, fBody, fBold;
    Bitmap qrBmp;
    int remainSec = 300;

    public QrShareDialog(byte[] bytes, string mime, string name, int lang, string savedWebhookUrl, Action<string> onWebhookSaved)
    {
        imageBytes = bytes;
        fileName = name;
        server = new LanShareServer(bytes, mime, name);
        bool ok = server.Start();

        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.None;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        BackColor = Color.FromArgb(248, 245, 240);
        ForeColor = Color.FromArgb(34, 30, 28);
        ClientSize = new Size(390, 488);
        Text = lang == 0 ? "Chia sẻ nhanh qua QR nội mạng (LAN)" : "LAN QR Quick Share";

        fTitle = new Font("Segoe UI", 14f, FontStyle.Bold, GraphicsUnit.Pixel);
        fBody = new Font("Segoe UI", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        fBold = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);

        var lblTitle = new Label
        {
            Text = lang == 0 ? "Quét mã QR bằng điện thoại cùng Wi-Fi" : "Scan QR from phone on same Wi-Fi",
            Font = fTitle, TextAlign = ContentAlignment.MiddleCenter,
            Bounds = new Rectangle(16, 12, 358, 26)
        };

        var pic = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Bounds = new Rectangle(75, 46, 240, 240)
        };
        if (ok)
        {
            bool[,] mod = QrCodeEncoder.EncodeText(server.ShareUrl);
            qrBmp = QrCodeEncoder.RenderBitmap(mod, 6, 4);
            pic.Image = qrBmp;
        }

        var txtUrl = new TextBox
        {
            ReadOnly = true,
            Text = ok ? server.ShareUrl : (lang == 0 ? "Không thể mở cổng mạng nội bộ" : "Could not bind local port"),
            Font = fBody,
            Bounds = new Rectangle(20, 298, 266, 24)
        };
        var btnCopy = new Button
        {
            Text = lang == 0 ? "Copy link" : "Copy URL",
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(234, 126, 54), ForeColor = Color.White,
            Font = fBold, Bounds = new Rectangle(292, 296, 78, 28)
        };
        btnCopy.FlatAppearance.BorderSize = 0;
        btnCopy.Click += delegate
        {
            if (ok) ClipboardText.TryCopy(this, server.ShareUrl, lang);
        };

        lblStatus.Font = fBody;
        lblStatus.ForeColor = Color.FromArgb(110, 100, 92);
        lblStatus.Bounds = new Rectangle(20, 330, 226, 22);
        UpdateStatusLabel(ok, lang);

        lblCount.Font = fBold;
        lblCount.ForeColor = Color.FromArgb(42, 146, 92);
        lblCount.TextAlign = ContentAlignment.MiddleRight;
        lblCount.Bounds = new Rectangle(248, 330, 122, 22);
        lblCount.Text = lang == 0 ? "Đã tải: 0" : "Downloads: 0";

        var sep = new Label { BorderStyle = BorderStyle.Fixed3D, Bounds = new Rectangle(20, 362, 350, 2) };
        var lblHook = new Label
        {
            Text = lang == 0 ? "Tùy chọn: Gửi ảnh lên Webhook / URL riêng (tắt mặc định):" : "Optional: Upload to custom Webhook URL:",
            Font = fBold, ForeColor = Color.FromArgb(80, 72, 66), Bounds = new Rectangle(20, 372, 350, 20)
        };
        txtWebhook.Text = savedWebhookUrl ?? "";
        txtWebhook.Font = fBody;
        txtWebhook.Bounds = new Rectangle(20, 396, 256, 24);
        btnUpload.Text = lang == 0 ? "Tải lên…" : "Upload…";
        btnUpload.FlatStyle = FlatStyle.Flat;
        btnUpload.BackColor = Color.FromArgb(62, 66, 80);
        btnUpload.ForeColor = Color.White;
        btnUpload.Font = fBold;
        btnUpload.Bounds = new Rectangle(282, 394, 88, 28);
        btnUpload.FlatAppearance.BorderSize = 0;
        btnUpload.Click += delegate
        {
            string url = txtWebhook.Text.Trim();
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(lang == 0 ? "Vui lòng nhập URL http:// hoặc https:// hợp lệ." : "Enter a valid http(s):// URL.", Text);
                return;
            }
            string confirm = lang == 0
                ? "Xác nhận gửi ảnh này ra ngoài tới địa chỉ:\n" + url + "\n\nChỉ tiếp tục nếu bạn tin cậy máy chủ đích."
                : "Confirm uploading this image externally to:\n" + url;
            if (MessageBox.Show(confirm, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (onWebhookSaved != null) onWebhookSaved(url);
            btnUpload.Enabled = false;
            btnUpload.Text = "…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                try
                {
                    using (var hc = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                    using (var content = new MultipartFormDataContent())
                    {
                        content.Add(new ByteArrayContent(imageBytes), "file", fileName);
                        using (var resp = hc.PostAsync(url, content).Result)
                        {
                            string body = resp.Content.ReadAsStringAsync().Result;
                            msg = resp.IsSuccessStatusCode
                                ? ((lang == 0 ? "Đã gửi thành công! Phản hồi:\n" : "Uploaded OK! Response:\n") + (body.Length > 260 ? body.Substring(0, 260) : body))
                                : ("HTTP " + (int)resp.StatusCode + ": " + resp.ReasonPhrase);
                        }
                    }
                }
                catch (Exception ex) { msg = ex.Message; }
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (IsDisposed) return;
                            btnUpload.Enabled = true;
                            btnUpload.Text = lang == 0 ? "Tải lên…" : "Upload…";
                            MessageBox.Show(this, msg, Text);
                        }));
                    }
                }
                catch (Exception) { }
            });
        };

        var btnClose = new Button
        {
            Text = lang == 0 ? "Đóng & Ngắt chia sẻ" : "Close & Stop Sharing",
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(228, 222, 214), ForeColor = Color.FromArgb(34, 30, 28),
            Font = fBold, Bounds = new Rectangle(110, 438, 170, 34)
        };
        btnClose.FlatAppearance.BorderSize = 0;
        btnClose.Click += delegate { Close(); };

        Controls.AddRange(new Control[] { lblTitle, pic, txtUrl, btnCopy, lblStatus, lblCount, sep, lblHook, txtWebhook, btnUpload, btnClose });

        server.DownloadCountChanged += delegate
        {
            try
            {
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke(new Action(delegate { if (!IsDisposed) lblCount.Text = (lang == 0 ? "Đã tải: " : "Downloads: ") + server.DownloadCount; }));
            }
            catch (Exception) { }
        };

        ttlTimer.Interval = 1000;
        ttlTimer.Tick += delegate
        {
            if (--remainSec <= 0) { Close(); return; }
            UpdateStatusLabel(ok, lang);
        };
        if (ok) ttlTimer.Start();
    }

    void UpdateStatusLabel(bool ok, int lang)
    {
        if (!ok) { lblStatus.Text = ""; return; }
        string where = server.IsLanReachable ? ("LAN " + server.LanIp) : "Local 127.0.0.1";
        lblStatus.Text = string.Format(lang == 0 ? "Tự tắt sau {0:00}:{1:00} · {2}" : "Expires {0:00}:{1:00} · {2}", remainSec / 60, remainSec % 60, where);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ttlTimer.Stop(); ttlTimer.Dispose();
            server.Dispose();
            if (qrBmp != null) { qrBmp.Dispose(); qrBmp = null; }
            fTitle.Dispose(); fBody.Dispose(); fBold.Dispose();
        }
        base.Dispose(disposing);
    }
}

// Pin Image to Screen Manager & Floating Always-On-Top Window
static class PinManager
{
    static readonly object gate = new object();
    static readonly List<PinImageForm> active = new List<PinImageForm>();
    static volatile Rectangle[] perchSnapshot = new Rectangle[0];

    public static Action<Bitmap> OnReAnnotateRequested { get; set; }
    public static Action<Bitmap, string> OnQrShareRequested { get; set; }
    public static Action<Bitmap> OnOcrRequested { get; set; }
    public static Action<Bitmap> OnTranslateRequested { get; set; }

    public static void PinBitmap(Bitmap source, Point? screenPos, int langId)
    {
        if (source == null) return;
        Bitmap clone = new Bitmap(source);
        var win = new PinImageForm(clone, screenPos, langId);
        lock (gate) { active.Add(win); }
        win.FormClosed += delegate
        {
            lock (gate) { active.Remove(win); }
            RefreshPerchSnapshot();
        };
        win.Move += delegate { RefreshPerchSnapshot(); };
        win.Resize += delegate { RefreshPerchSnapshot(); };
        win.Show();
        RefreshPerchSnapshot();
    }

    public static bool PinFromClipboard(int langId)
    {
        try
        {
            if (Clipboard.ContainsImage())
            {
                using (Image img = Clipboard.GetImage())
                {
                    if (img != null)
                    {
                        using (var bmp = new Bitmap(img))
                            PinBitmap(bmp, null, langId);
                        return true;
                    }
                }
            }
            if (Clipboard.ContainsText())
            {
                string txt = Clipboard.GetText();
                if (!string.IsNullOrEmpty(txt))
                {
                    if (txt.Length > 800) txt = txt.Substring(0, 800) + "…";
                    using (var bmp = RenderTextPinCard(txt))
                        PinBitmap(bmp, null, langId);
                    return true;
                }
            }
        }
        catch (Exception) { }
        return false;
    }

    static Bitmap RenderTextPinCard(string text)
    {
        int maxW = 420;
        using (var tmp = new Bitmap(1, 1))
        using (var gt = Graphics.FromImage(tmp))
        using (var f = new Font("Segoe UI", 13.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            SizeF sz = gt.MeasureString(text, f, maxW - 28);
            int w = Math.Max(140, Math.Min(maxW, (int)Math.Ceiling(sz.Width) + 28));
            int h = Math.Max(56, Math.Min(480, (int)Math.Ceiling(sz.Height) + 24));
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(255, 250, 232));
                using (var br = new SolidBrush(Color.FromArgb(34, 30, 26)))
                    g.DrawString(text, f, br, new RectangleF(14, 12, w - 28, h - 24));
                using (var pen = new Pen(Color.FromArgb(228, 198, 120), 2f))
                    g.DrawRectangle(pen, 1, 1, w - 2, h - 2);
            }
            return bmp;
        }
    }

    public static void RefreshPerchSnapshot()
    {
        lock (gate)
        {
            var list = new List<Rectangle>(active.Count);
            for (int i = 0; i < active.Count; i++)
            {
                PinImageForm w = active[i];
                if (!w.IsDisposed && w.Visible && !w.IsCollapsed)
                    list.Add(w.Bounds);
            }
            perchSnapshot = list.ToArray();
        }
    }

    public static Rectangle[] GetPerchRects() { return perchSnapshot; }

    public static void CloseAll()
    {
        PinImageForm[] copy;
        lock (gate)
        {
            copy = active.ToArray();
            perchSnapshot = new Rectangle[0];
        }
        for (int i = 0; i < copy.Length; i++)
        {
            try { if (!copy[i].IsDisposed) copy[i].Close(); } catch (Exception) { }
        }
        RefreshPerchSnapshot();
    }
}

sealed class PinImageForm : Form
{
    Bitmap img;
    readonly int langId;
    readonly SnipUiStrings ui;
    float dpi = 1f;
    float zoom = 1f;
    bool collapsed, dragging, hovered;
    Point dragStart;
    Size savedExpandedSize;
    string hudText = "";
    DateTime hudUntil = DateTime.MinValue;
    readonly System.Windows.Forms.Timer hudTimer = new System.Windows.Forms.Timer();
    readonly List<string> tempDragFiles = new List<string>();

    public bool IsCollapsed { get { return collapsed; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW for subtle floating pin elevation
            return cp;
        }
    }

    int D(float px) { return Math.Max(1, (int)Math.Round(px * dpi)); }

    public PinImageForm(Bitmap source, Point? pos, int lang)
    {
        img = source;
        langId = lang;
        ui = SnipUiStrings.ForLang(lang);
        Point anchor = pos.HasValue ? pos.Value : Cursor.Position;
        dpi = SnipOverlayFormV2.GetMonitorDpi(anchor);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(24, 26, 34);
        Padding = new Padding(2);
        KeyPreview = true;

        Rectangle work = Screen.FromPoint(anchor).WorkingArea;
        int initW = Math.Max(48, Math.Min(work.Width - 60, img.Width + 4));
        int initH = Math.Max(48, Math.Min(work.Height - 60, img.Height + 4));
        if (initW < img.Width + 4 || initH < img.Height + 4)
            zoom = Math.Min((float)(initW - 4) / img.Width, (float)(initH - 4) / img.Height);
        Size = new Size((int)Math.Round(img.Width * zoom) + 4, (int)Math.Round(img.Height * zoom) + 4);
        int x = pos.HasValue ? pos.Value.X : (work.Left + (work.Width - Width) / 2);
        int y = pos.HasValue ? pos.Value.Y : (work.Top + (work.Height - Height) / 2);
        Location = new Point(Math.Max(work.Left, Math.Min(work.Right - Width, x)), Math.Max(work.Top, Math.Min(work.Bottom - Height, y)));

        hudTimer.Interval = 250;
        hudTimer.Tick += delegate
        {
            if (DateTime.UtcNow > hudUntil) { hudText = ""; hudTimer.Stop(); Invalidate(); }
        };

        BuildContextMenu();
    }

    void BuildContextMenu()
    {
        var cm = new ContextMenuStrip();
        cm.Items.Add(ui.PinMenuCopy, null, delegate { CopyToClipboard(); });
        cm.Items.Add(ui.PinMenuSaveAs, null, delegate { SaveAs(); });
        cm.Items.Add(ui.PinMenuDragPng, null, delegate { BeginFileDragOut(); });
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add(ui.PinMenuOcr, null, delegate
        {
            if (PinManager.OnOcrRequested != null) PinManager.OnOcrRequested(new Bitmap(img));
        });
        cm.Items.Add(ui.PinMenuTranslate, null, delegate
        {
            if (PinManager.OnTranslateRequested != null) PinManager.OnTranslateRequested(new Bitmap(img));
            else if (PinManager.OnOcrRequested != null) PinManager.OnOcrRequested(new Bitmap(img));
        });
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add(ui.PinMenuRotate, null, delegate { RotateFlip(RotateFlipType.Rotate90FlipNone); });
        cm.Items.Add(ui.PinMenuFlip, null, delegate { RotateFlip(RotateFlipType.RotateNoneFlipX); });
        cm.Items.Add(ui.PinMenuReAnnotate, null, delegate
        {
            if (PinManager.OnReAnnotateRequested != null) PinManager.OnReAnnotateRequested(new Bitmap(img));
        });
        cm.Items.Add(ui.PinMenuQrShare, null, delegate
        {
            if (PinManager.OnQrShareRequested != null) PinManager.OnQrShareRequested(new Bitmap(img), "pin.png");
        });
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add(string.Format(CultureInfo.InvariantCulture, ui.PinMenuOpacityFormat, 100), null, delegate { SetAlpha(1.0); });
        cm.Items.Add(string.Format(CultureInfo.InvariantCulture, ui.PinMenuOpacityFormat, 75), null, delegate { SetAlpha(0.75); });
        cm.Items.Add(string.Format(CultureInfo.InvariantCulture, ui.PinMenuOpacityFormat, 50), null, delegate { SetAlpha(0.50); });
        cm.Items.Add(ui.PinMenuCollapse, null, delegate { ToggleCollapse(); });
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add(ui.PinMenuClose, null, delegate { Close(); });
        ContextMenuStrip = cm;
    }

    void ShowHud(string text)
    {
        hudText = text;
        hudUntil = DateTime.UtcNow.AddMilliseconds(900);
        hudTimer.Start();
        Invalidate();
    }

    void SetAlpha(double a)
    {
        Opacity = Math.Max(0.20, Math.Min(1.0, a));
        ShowHud(string.Format("{0}%", (int)Math.Round(Opacity * 100)));
    }

    void CopyToClipboard()
    {
        try { Clipboard.SetImage(img); ShowHud(ui.CopiedToast); }
        catch (Exception) { ShowHud(ClipboardText.Busy(langId)); }
    }

    void SaveAs()
    {
        using (var sfd = new SaveFileDialog { Filter = "PNG Image|*.png|JPEG Image|*.jpg", DefaultExt = "png", FileName = Path.GetFileName(CaptureStore.NextFilePath("png")) })
        {
            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                ImageFormat fmt = sfd.FileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ? ImageFormat.Jpeg : ImageFormat.Png;
                try
                {
                    img.Save(sfd.FileName, fmt);
                    ShowHud(ui.SavedToast);
                }
                catch (Exception) { CaptureStore.ShowSaveError(this, langId); }
            }
        }
    }

    void RotateFlip(RotateFlipType rf)
    {
        img.RotateFlip(rf);
        if (!collapsed)
            Size = new Size(Math.Max(48, (int)Math.Round(img.Width * zoom) + 4), Math.Max(48, (int)Math.Round(img.Height * zoom) + 4));
        Invalidate();
    }

    void ToggleCollapse()
    {
        if (!collapsed)
        {
            savedExpandedSize = Size;
            collapsed = true;
            Size = new Size(D(184), D(38));
        }
        else
        {
            collapsed = false;
            Size = savedExpandedSize.Width >= 48 ? savedExpandedSize : new Size(img.Width + 4, img.Height + 4);
        }
        PinManager.RefreshPerchSnapshot();
        Invalidate();
    }

    void BeginFileDragOut()
    {
        try
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "MyCursorPet_Drag");
            Directory.CreateDirectory(tmpDir);
            string f = Path.Combine(tmpDir, "Pin_" + DateTime.Now.ToString("HHmmss_fff", CultureInfo.InvariantCulture) + ".png");
            img.Save(f, ImageFormat.Png);
            tempDragFiles.Add(f);
            var data = new DataObject(DataFormats.FileDrop, new[] { f });
            DoDragDrop(data, DragDropEffects.Copy);
        }
        catch (Exception) { }
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

    Rectangle GetHoverCloseRect() { return new Rectangle(Width - D(28), D(5), D(24), D(24)); }
    Rectangle GetHoverDragRect() { return new Rectangle(Width - D(56), D(5), D(24), D(24)); }
    Rectangle GetHoverOcrRect() { return new Rectangle(Width - D(98), D(5), D(38), D(24)); }

    bool IsOverHoverChip(Point p)
    {
        if (!hovered || collapsed) return false;
        if (GetHoverCloseRect().Contains(p) || GetHoverDragRect().Contains(p)) return true;
        if (Width >= D(128) && GetHoverOcrRect().Contains(p)) return true;
        return false;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (hovered && !collapsed)
            {
                if (GetHoverCloseRect().Contains(e.Location)) { Close(); return; }
                if (GetHoverDragRect().Contains(e.Location)) { BeginFileDragOut(); return; }
                if (Width >= D(128) && GetHoverOcrRect().Contains(e.Location))
                {
                    if (PinManager.OnOcrRequested != null) PinManager.OnOcrRequested(new Bitmap(img));
                    return;
                }
            }
            if ((ModifierKeys & Keys.Shift) != 0)
            {
                BeginFileDragOut();
                return;
            }
            dragging = true;
            dragStart = e.Location;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging)
            Location = new Point(Left + e.X - dragStart.X, Top + e.Y - dragStart.Y);
        else
            Cursor = IsOverHoverChip(e.Location) ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) ToggleCollapse(); base.OnMouseDoubleClick(e); }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) != 0)
        {
            SetAlpha(Opacity + (e.Delta > 0 ? 0.08 : -0.08));
        }
        else if (!collapsed)
        {
            float next = Math.Max(0.25f, Math.Min(4.0f, zoom * (e.Delta > 0 ? 1.10f : 0.91f)));
            int nw = Math.Max(48, (int)Math.Round(img.Width * next) + 4);
            int nh = Math.Max(48, (int)Math.Round(img.Height * next) + 4);
            int dx = (nw - Width) / 2, dy = (nh - Height) / 2;
            zoom = next;
            Bounds = new Rectangle(Left - dx, Top - dy, nw, nh);
            ShowHud(string.Format("{0}%", (int)Math.Round(zoom * 100)));
        }
        base.OnMouseWheel(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        else if (e.Control && e.KeyCode == Keys.C) CopyToClipboard();
        else if (e.Control && e.KeyCode == Keys.S) SaveAs();
        else if (e.KeyCode == Keys.O && !e.Control && !e.Alt)
        {
            if (PinManager.OnOcrRequested != null) PinManager.OnOcrRequested(new Bitmap(img));
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (collapsed)
        {
            g.Clear(Color.FromArgb(34, 36, 46));
            int pad = D(5);
            int th = Math.Max(16, Height - pad * 2);
            g.DrawImage(img, new Rectangle(pad, pad, th, th));
            using (var f = new Font(ui.FontFamily, 11f * dpi, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var br = new SolidBrush(Color.White))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(string.Format("{0}×{1} · {2}", img.Width, img.Height, ui.PinCollapsedLabel), f, br, new RectangleF(pad * 2 + th, 0, Width - (pad * 2 + th + 4), Height), sf);
        }
        else
        {
            g.DrawImage(img, new Rectangle(2, 2, Width - 4, Height - 4));
            if (hovered)
            {
                float rad = 6f * dpi;
                using (var bg = new SolidBrush(Color.FromArgb(208, 26, 28, 36)))
                using (var rim = new Pen(Color.FromArgb(90, 255, 255, 255), 1f))
                using (var f = new Font(ui.FontFamily, 10.5f * dpi, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var wb = new SolidBrush(Color.White))
                using (var fc = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    if (Width >= D(128))
                    {
                        Rectangle ocrR = GetHoverOcrRect();
                        using (var gp = SnipIcons.CreateRoundedRectPath(ocrR, rad)) { g.FillPath(bg, gp); g.DrawPath(rim, gp); }
                        g.DrawString("OCR", f, wb, ocrR, fc);
                    }
                    Rectangle dragR = GetHoverDragRect();
                    Rectangle closeR = GetHoverCloseRect();
                    using (var gp = SnipIcons.CreateRoundedRectPath(dragR, rad)) { g.FillPath(bg, gp); g.DrawPath(rim, gp); }
                    using (var gp = SnipIcons.CreateRoundedRectPath(closeR, rad)) { g.FillPath(bg, gp); g.DrawPath(rim, gp); }
                    g.DrawString("↗", f, wb, dragR, fc);
                    g.DrawString("×", f, wb, closeR, fc);
                }
            }
        }
        using (var pen = new Pen(hovered ? Color.FromArgb(234, 126, 54) : Color.FromArgb(150, 90, 96, 112), 2f))
            g.DrawRectangle(pen, 1, 1, Width - 2, Height - 2);

        if (!string.IsNullOrEmpty(hudText))
        {
            using (var bg = new SolidBrush(Color.FromArgb(215, 22, 24, 30)))
            using (var f = new Font(ui.FontFamily, 12f * dpi, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var wb = new SolidBrush(Color.White))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                SizeF sz = g.MeasureString(hudText, f);
                float padX = 16f * dpi;
                float h = 24f * dpi;
                var r = new RectangleF((Width - sz.Width - padX) / 2f, Height - h - 8f * dpi, sz.Width + padX, h);
                g.FillRectangle(bg, r);
                g.DrawString(hudText, f, wb, r, sf);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            hudTimer.Stop(); hudTimer.Dispose();
            if (ContextMenuStrip != null) { ContextMenuStrip.Dispose(); ContextMenuStrip = null; }
            if (img != null) { img.Dispose(); img = null; }
            for (int i = 0; i < tempDragFiles.Count; i++)
                try { if (File.Exists(tempDragFiles[i])) File.Delete(tempDragFiles[i]); } catch (Exception) { }
            tempDragFiles.Clear();
        }
        base.Dispose(disposing);
    }
}

// Visual Capture History Gallery (Zero HWND/Font leaks, 6-language, HiDPI, Light/Dark theme, delete confirmation)
sealed class CaptureHistoryForm : Form
{
    readonly int langId;
    readonly SnipUiStrings ui;
    readonly float dpi;
    SnipThemePalette palette;
    bool isDarkTheme;
    int studioTheme;
    readonly Panel topBar;
    readonly Button btnFolder;
    readonly Button btnRefresh;
    readonly FlowLayoutPanel flow = new FlowLayoutPanel();
    readonly List<Bitmap> thumbs = new List<Bitmap>();
    readonly Action<Bitmap> onAnnotate;
    readonly Action<string> onQrShare;
    readonly Action<Bitmap> onOcr;
    readonly Font fBarBtn, fEmpty, fFile, fMiniBtn;

    int S(float px) { return Math.Max(1, (int)Math.Round(px * dpi)); }

    public CaptureHistoryForm(int lang, Action<Bitmap> annotateCb, Action<string> qrCb, Action<Bitmap> ocrCb = null, int theme = 0)
        : this(lang, annotateCb, qrCb, ocrCb, theme, 0f)
    {
    }

    public CaptureHistoryForm(int lang, Action<Bitmap> annotateCb, Action<string> qrCb, Action<Bitmap> ocrCb, int theme, float dpiOverride)
    {
        langId = lang;
        ui = SnipUiStrings.ForLang(lang);
        onAnnotate = annotateCb;
        onQrShare = qrCb;
        onOcr = ocrCb;
        studioTheme = (theme >= 0 && theme <= 2) ? theme : 0;
        isDarkTheme = SnipThemePalette.DetectSystemDarkTheme();
        palette = SnipThemePalette.Create(isDarkTheme, studioTheme);
        dpi = dpiOverride > 0.5f ? Math.Max(1f, Math.Min(2.5f, dpiOverride)) : SnipOverlayFormV2.GetMonitorDpi(Cursor.Position);

        Text = ui.HistoryTitle;
        AutoScaleMode = AutoScaleMode.None;
        Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
        int winW = Math.Min(work.Width - S(40), S(912));
        int winH = Math.Min(work.Height - S(40), S(520));
        ClientSize = new Size(Math.Max(S(560), winW), Math.Max(S(360), winH));
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = palette.PanelBg;
        ForeColor = palette.TextPrimary;
        TopMost = true;

        fBarBtn = new Font(ui.FontFamily, 12f * dpi, FontStyle.Bold, GraphicsUnit.Pixel);
        fEmpty = new Font(ui.FontFamily, 13.5f * dpi, FontStyle.Regular, GraphicsUnit.Pixel);
        fFile = new Font(ui.FontFamily, 11f * dpi, FontStyle.Regular, GraphicsUnit.Pixel);
        fMiniBtn = new Font(ui.FontFamily, 10.5f * dpi, FontStyle.Bold, GraphicsUnit.Pixel);

        topBar = new Panel { Dock = DockStyle.Top, Height = S(48), BackColor = palette.PanelSubtleBg };
        int folderW = Math.Max(S(136), TextRenderer.MeasureText(ui.HistoryOpenFolderBtn, fBarBtn).Width + S(24));
        int refreshW = Math.Max(S(88), TextRenderer.MeasureText(ui.HistoryRefreshBtn, fBarBtn).Width + S(24));
        btnFolder = new Button
        {
            Text = ui.HistoryOpenFolderBtn,
            UseMnemonic = false,
            FlatStyle = FlatStyle.Flat,
            BackColor = palette.IsDark ? palette.Accent : palette.ActiveIcon,
            ForeColor = palette.IsDark ? Color.FromArgb(30, 21, 13) : Color.White,
            Font = fBarBtn,
            Cursor = Cursors.Hand,
            Bounds = new Rectangle(S(12), S(9), folderW, S(30))
        };
        btnFolder.FlatAppearance.BorderSize = 0;
        btnFolder.Click += delegate
        {
            try
            {
                Directory.CreateDirectory(CaptureStore.CaptureDir);
                Process.Start("explorer.exe", CaptureStore.CaptureDir);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "MyCursorPet", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        btnRefresh = new Button
        {
            Text = ui.HistoryRefreshBtn,
            UseMnemonic = false,
            FlatStyle = FlatStyle.Flat,
            BackColor = palette.PanelBg,
            ForeColor = palette.TextPrimary,
            Font = fBarBtn,
            Cursor = Cursors.Hand,
            Bounds = new Rectangle(btnFolder.Right + S(8), S(9), refreshW, S(30))
        };
        btnRefresh.FlatAppearance.BorderColor = palette.PanelBorder;
        btnRefresh.FlatAppearance.BorderSize = 1;
        btnRefresh.Click += delegate { Reload(); };
        topBar.Controls.Add(btnFolder);
        topBar.Controls.Add(btnRefresh);

        flow.Dock = DockStyle.Fill;
        flow.AutoScroll = true;
        flow.BackColor = palette.PanelBg;
        flow.Padding = new Padding(S(12));
        Controls.Add(flow);
        Controls.Add(topBar);
        Reload();
    }

    public void ApplyTheme(bool dark, int theme)
    {
        // Windows announces every preference change; reloading re-reads up to 48 pictures and loses the scroll position.
        if (dark == isDarkTheme && theme == studioTheme) return;
        isDarkTheme = dark;
        studioTheme = (theme >= 0 && theme <= 2) ? theme : 0;
        palette = SnipThemePalette.Create(isDarkTheme, studioTheme);
        BackColor = palette.PanelBg;
        ForeColor = palette.TextPrimary;
        topBar.BackColor = palette.PanelSubtleBg;
        flow.BackColor = palette.PanelBg;
        btnFolder.BackColor = palette.IsDark ? palette.Accent : palette.ActiveIcon;
        btnFolder.ForeColor = palette.IsDark ? Color.FromArgb(30, 21, 13) : Color.White;
        btnRefresh.BackColor = palette.PanelBg;
        btnRefresh.ForeColor = palette.TextPrimary;
        btnRefresh.FlatAppearance.BorderColor = palette.PanelBorder;
        ApplyDwmTitleBarTheme();
        Reload();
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
            if (Native.DwmSetWindowAttribute(Handle, 20, ref dark, 4) != 0)
                Native.DwmSetWindowAttribute(Handle, 19, ref dark, 4);
        }
        catch (Exception) { }
    }

    void ClearThumbs()
    {
        flow.SuspendLayout();
        while (flow.Controls.Count > 0)
        {
            Control c = flow.Controls[0];
            flow.Controls.RemoveAt(0);
            c.Dispose();
        }
        flow.ResumeLayout();
        for (int i = 0; i < thumbs.Count; i++) thumbs[i].Dispose();
        thumbs.Clear();
    }

    void Reload()
    {
        ClearThumbs();
        List<string> files = CaptureStore.ListRecent(48);
        if (files.Count == 0)
        {
            flow.Controls.Add(new Label
            {
                Text = string.Format(CultureInfo.InvariantCulture, ui.HistoryEmptyFormat, Hotkeys.Text(Hotkeys.Snip)),
                UseMnemonic = false,
                AutoSize = true,
                Font = fEmpty,
                ForeColor = palette.TextMuted,
                BackColor = Color.Transparent,
                Margin = new Padding(S(12))
            });
            return;
        }
        int cardW = S(276);
        int cardH = S(186);
        int pad = S(8);
        int thumbW = cardW - pad * 2 - 2;
        int thumbH = S(112);
        int btnY = S(146);
        int btnH = S(28);
        int gap = S(4);
        Color cardBg = palette.IsDark ? palette.PanelSubtleBg : Color.White;
        Color secBg = palette.IsDark ? Color.FromArgb(255, 58, 62, 78) : Color.FromArgb(255, 240, 236, 230);
        Color secHover = palette.IsDark ? Color.FromArgb(255, 72, 77, 96) : Color.FromArgb(255, 229, 224, 217);
        Color secBorder = palette.IsDark ? Color.FromArgb(255, 76, 80, 98) : Color.FromArgb(255, 218, 212, 204);
        Color secFg = palette.TextPrimary;
        Color priBg = palette.IsDark ? palette.Accent : palette.ActiveIcon;
        Color priHover = palette.IsDark ? Color.FromArgb(255, 246, 160, 86) : Color.FromArgb(255, 198, 92, 24);
        Color priFg = palette.IsDark ? Color.FromArgb(30, 21, 13) : Color.White;
        Color delHover = palette.IsDark ? Color.FromArgb(255, 78, 36, 44) : Color.FromArgb(255, 250, 216, 220);

        int delW = S(26);
        string[] btnLabels = { ui.HistoryPinBtn, ui.HistoryCopyBtn, "OCR", "QR", ui.HistoryEditBtn };
        int[] minW = new int[5];
        int totalMin = 0;
        for (int k = 0; k < 5; k++)
        {
            Size m = TextRenderer.MeasureText(btnLabels[k], fMiniBtn, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            minW[k] = m.Width + S(10);
            totalMin += minW[k];
        }
        int availW = Math.Max(S(120), thumbW - delW - gap * 5);
        int[] btnW = new int[5];
        if (availW >= totalMin)
        {
            int extra = availW - totalMin;
            int perBtn = extra / 5;
            int rem = extra - perBtn * 5;
            for (int k = 0; k < 5; k++)
                btnW[k] = minW[k] + perBtn + (k < rem ? 1 : 0);
        }
        else
        {
            int acc = 0;
            for (int k = 0; k < 5; k++)
            {
                btnW[k] = (k == 4) ? Math.Max(S(20), availW - acc) : Math.Max(S(20), (int)Math.Round((double)minW[k] * availW / totalMin));
                acc += btnW[k];
            }
        }
        int wPin = btnW[0], wCopy = btnW[1], ocrW = btnW[2], qrW = btnW[3], wEdit = btnW[4];

        flow.SuspendLayout();
        for (int i = 0; i < files.Count; i++)
        {
            string path = files[i];
            var card = new Panel
            {
                Size = new Size(cardW, cardH),
                BackColor = cardBg,
                Margin = new Padding(S(6)),
                BorderStyle = BorderStyle.FixedSingle
            };
            Bitmap tb = null;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var raw = Image.FromStream(fs))
                {
                    tb = new Bitmap(thumbW, thumbH, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(tb))
                    {
                        g.Clear(Color.FromArgb(28, 30, 38));
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        float s = Math.Min((float)thumbW / raw.Width, (float)thumbH / raw.Height);
                        int dw = Math.Max(1, (int)(raw.Width * s)), dh = Math.Max(1, (int)(raw.Height * s));
                        g.DrawImage(raw, (thumbW - dw) / 2, (thumbH - dh) / 2, dw, dh);
                    }
                    thumbs.Add(tb);
                }
            }
            catch (Exception) { }

            var pic = new PictureBox { Bounds = new Rectangle(pad, S(6), thumbW, thumbH), Image = tb, SizeMode = PictureBoxSizeMode.CenterImage };
            var lbl = new Label
            {
                Text = Path.GetFileName(path),
                UseMnemonic = false,
                Font = fFile,
                ForeColor = palette.TextPrimary,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(pad, S(122), thumbW, S(20)),
                AutoEllipsis = true
            };

            int bx = pad;

            var bPin = MakeMiniBtn(ui.HistoryPinBtn, bx, btnY, wPin, btnH, fMiniBtn, priBg, priHover, Color.Empty, priFg, dpi);
            bPin.Click += delegate { LoadAndRun(path, delegate(Bitmap b) { PinManager.PinBitmap(b, null, langId); }); };
            bx += wPin + gap;

            var bCopy = MakeMiniBtn(ui.HistoryCopyBtn, bx, btnY, wCopy, btnH, fMiniBtn, secBg, secHover, secBorder, secFg, dpi);
            bCopy.Click += delegate { LoadAndRun(path, delegate(Bitmap b) { try { Clipboard.SetImage(b); } catch (Exception) { ClipboardText.ShowBusy(this, langId); } }); };
            bx += wCopy + gap;

            var bOcr = MakeMiniBtn("OCR", bx, btnY, ocrW, btnH, fMiniBtn, secBg, secHover, secBorder, secFg, dpi);
            bOcr.Click += delegate
            {
                LoadAndRun(path, delegate(Bitmap b)
                {
                    Action<Bitmap> cb = onOcr ?? PinManager.OnOcrRequested;
                    if (cb != null) cb(new Bitmap(b));
                });
            };
            bx += ocrW + gap;

            var bQr = MakeMiniBtn("QR", bx, btnY, qrW, btnH, fMiniBtn, secBg, secHover, secBorder, secFg, dpi);
            bQr.Click += delegate { if (onQrShare != null) onQrShare(path); };
            bx += qrW + gap;

            var bEdit = MakeMiniBtn(ui.HistoryEditBtn, bx, btnY, wEdit, btnH, fMiniBtn, secBg, secHover, secBorder, secFg, dpi);
            bEdit.Click += delegate { LoadAndRun(path, delegate(Bitmap b) { if (onAnnotate != null) onAnnotate(new Bitmap(b)); }); };
            bx += wEdit + gap;

            var bDel = MakeMiniBtn("×", bx, btnY, delW, btnH, fMiniBtn, palette.CancelHoverBg, delHover, Color.Empty, palette.CancelIcon, dpi);
            bDel.Click += delegate
            {
                string q = string.Format(CultureInfo.InvariantCulture, ui.HistoryDeleteConfirm, Path.GetFileName(path));
                if (MessageBox.Show(this, q, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                try { File.Delete(path); Reload(); } catch (Exception) { }
            };

            card.Controls.AddRange(new Control[] { pic, lbl, bPin, bCopy, bOcr, bQr, bEdit, bDel });
            flow.Controls.Add(card);
        }
        flow.ResumeLayout();
    }

    sealed class HistoryMiniButton : Control
    {
        readonly Color fillNormal, fillHover, borderCol, fgCol;
        readonly float radiusPx;
        bool hovered;
        bool pressed;

        public HistoryMiniButton(string txt, Rectangle bounds, Font f, Color bg, Color hoverBg, Color border, Color fg, float dpi)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            Text = txt;
            Bounds = bounds;
            Font = f;
            fillNormal = bg;
            fillHover = hoverBg;
            borderCol = border;
            fgCol = fg;
            radiusPx = Math.Max(3f, 6f * dpi);
            Cursor = Cursors.Hand;
        }

        protected override void OnClick(EventArgs e)
        {
            var m = e as MouseEventArgs;
            if (m == null || m.Button == MouseButtons.Left) base.OnClick(e);
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color hostBg = Parent != null ? Parent.BackColor : BackColor;
            using (var brHost = new SolidBrush(hostBg))
                g.FillRectangle(brHost, ClientRectangle);

            Color fill = pressed ? fillHover : (hovered ? fillHover : fillNormal);
            RectangleF pill = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
            float r = Math.Min(radiusPx, Math.Min(pill.Width, pill.Height) * 0.48f);
            using (var gp = CreatePillPath(pill, r))
            using (var br = new SolidBrush(fill))
            {
                g.FillPath(br, gp);
                if (!borderCol.IsEmpty && borderCol.A > 0)
                {
                    using (var pen = new Pen(borderCol, 1f))
                        g.DrawPath(pen, gp);
                }
            }

            TextRenderer.DrawText(
                g,
                Text,
                Font,
                ClientRectangle,
                fgCol,
                Color.FromArgb(255, fill),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        static GraphicsPath CreatePillPath(RectangleF r, float radius)
        {
            var gp = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0.5f) { gp.AddRectangle(r); return gp; }
            gp.AddArc(r.X, r.Y, d, d, 180f, 90f);
            gp.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            gp.CloseFigure();
            return gp;
        }
    }

    static HistoryMiniButton MakeMiniBtn(string txt, int x, int y, int w, int h, Font f, Color bg, Color hoverBg, Color border, Color fg, float dpi)
    {
        return new HistoryMiniButton(txt, new Rectangle(x, y, w, h), f, bg, hoverBg, border, fg, dpi);
    }

    static void LoadAndRun(string path, Action<Bitmap> act)
    {
        try
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var raw = Image.FromStream(fs))
            using (var bmp = new Bitmap(raw))
                act(bmp);
        }
        catch (Exception) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ClearThumbs();
            fBarBtn.Dispose(); fEmpty.Dispose(); fFile.Dispose(); fMiniBtn.Dispose();
        }
        base.Dispose(disposing);
    }
}

// One message for every place where another program holds the clipboard and a copy fails.
static class ClipboardText
{
    static readonly string[] BusyTable =
    {
        "Không thể sao chép. Đóng ứng dụng đang dùng Clipboard, sau đó sao chép lại.",
        "Copy failed. Close the program that is using the clipboard, then copy again.",
        "无法复制。请关闭正在使用剪贴板的程序，然后重新复制。",
        "無法複製。請關閉正在使用剪貼簿的程式，然後重新複製。",
        "コピーできません。クリップボードを使用中のアプリを閉じてから、もう一度コピーしてください。",
        "복사할 수 없습니다. 클립보드를 사용 중인 프로그램을 닫은 후 다시 복사하세요.",
        "No se pudo copiar. Cierre el programa que usa el portapapeles y vuelva a copiar.",
        "Copie impossible. Fermez le programme qui utilise le presse-papiers, puis copiez à nouveau.",
        "Kopieren fehlgeschlagen. Schließen Sie das Programm, das die Zwischenablage verwendet, und kopieren Sie erneut.",
        "Não foi possível copiar. Feche o programa que está usando a área de transferência e copie novamente.",
        "Не удалось скопировать. Закройте программу, использующую буфер обмена, и повторите копирование.",
        "Gagal menyalin. Tutup program yang memakai clipboard, lalu salin kembali.",
        "คัดลอกไม่สำเร็จ ปิดโปรแกรมที่กำลังใช้คลิปบอร์ด แล้วคัดลอกอีกครั้ง",
        "Copia non riuscita. Chiudi il programma che usa gli appunti, quindi copia di nuovo.",
        "Kopyalanamadı. Panoyu kullanan programı kapatın, ardından yeniden kopyalayın.",
        "Nie udało się skopiować. Zamknij program używający schowka, a następnie skopiuj ponownie.",
        "Kopiëren mislukt. Sluit het programma dat het klembord gebruikt en kopieer opnieuw.",
        "Не вдалося скопіювати. Закрийте програму, що використовує буфер обміну, і скопіюйте ще раз.",
        "Gagal menyalin. Tutup program yang menggunakan papan klip, kemudian salin semula.",
        "कॉपी नहीं हो सका। क्लिपबोर्ड का उपयोग कर रहे प्रोग्राम को बंद करें, फिर दोबारा कॉपी करें।"
    };

    public static string Busy(int lang)
    {
        return BusyTable[lang >= 0 && lang < BusyTable.Length ? lang : 1];
    }

    // Says so when another program holds the clipboard. False: nothing was copied.
    public static bool TryCopy(IWin32Window owner, string text, int lang)
    {
        try { Clipboard.SetText(text); return true; }
        catch (ExternalException) { ShowBusy(owner, lang); return false; }
    }

    public static void ShowBusy(IWin32Window owner, int lang)
    {
        MessageBox.Show(owner, Busy(lang), "MyCursorPet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
