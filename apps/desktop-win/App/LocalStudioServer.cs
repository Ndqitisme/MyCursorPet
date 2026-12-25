using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MyCursorPet.App;

/// <summary>
/// Ultra-lightweight loopback-only (`127.0.0.1`) static HTTP server for MyCursorPet Studio (`apps/studio/dist/`).
/// Created lazily only when the user opens Studio, ensuring 0 MB overhead during normal tray overlay use.
/// </summary>
public sealed class LocalStudioServer : IDisposable
{
    private static readonly Dictionary<string, string> MimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".htm"] = "text/html; charset=utf-8",
        [".js"] = "application/javascript; charset=utf-8",
        [".mjs"] = "application/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".svg"] = "image/svg+xml",
        [".ico"] = "image/x-icon",
        [".wav"] = "audio/wav",
        [".ogg"] = "audio/ogg",
        [".mp3"] = "audio/mpeg",
        [".woff2"] = "font/woff2",
        [".woff"] = "font/woff",
        [".ttf"] = "font/ttf",
        [".txt"] = "text/plain; charset=utf-8",
        [".petpack"] = "application/zip",
        [".zip"] = "application/zip"
    };

    private readonly string _rootFullPath;
    private readonly string _rootWithSep;
    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _serveThread;
    private bool _disposed;

    public int Port { get; }
    public string BaseUrl => $"http://127.0.0.1:{Port}/";

    private LocalStudioServer(string rootDir, int port, HttpListener listener)
    {
        _rootFullPath = Path.GetFullPath(rootDir);
        _rootWithSep = _rootFullPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootFullPath
            : _rootFullPath + Path.DirectorySeparatorChar;
        Port = port;
        _listener = listener;
        _serveThread = new Thread(ServeLoop)
        {
            Name = "MyCursorPet.LocalStudioServer",
            IsBackground = true
        };
        _serveThread.Start();
    }

    public static LocalStudioServer Start(string studioDistDirectory)
    {
        if (!Directory.Exists(studioDistDirectory))
            throw new DirectoryNotFoundException($"Studio dist directory not found: {studioDistDirectory}");

        Exception? lastErr = null;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            int port = FindFreeLoopbackPort();
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            try
            {
                listener.Start();
                return new LocalStudioServer(studioDistDirectory, port, listener);
            }
            catch (Exception ex)
            {
                lastErr = ex;
                try { listener.Close(); } catch { }
            }
        }

        throw new InvalidOperationException($"Failed to start local Studio HTTP server: {lastErr?.Message}", lastErr);
    }

    private static int FindFreeLoopbackPort()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        tcp.Stop();
        return port;
    }

    private void ServeLoop()
    {
        while (!_cts.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = _listener.GetContext();
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch
            {
                continue;
            }

            ThreadPool.QueueUserWorkItem(_ => HandleRequest(ctx));
        }
    }

    private void HandleRequest(HttpListenerContext ctx)
    {
        try
        {
            var req = ctx.Request;
            var resp = ctx.Response;
            resp.Headers["X-Content-Type-Options"] = "nosniff";

            string method = req.HttpMethod;
            bool isHead = string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase);
            if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase) && !isHead)
            {
                WriteStatus(resp, 405, "Method Not Allowed", isHead: false);
                return;
            }

            // Inspect raw target BEFORE URL normalization to block encoded/unencoded path traversal
            string rawTarget = req.RawUrl ?? "/";
            int queryIdx = rawTarget.IndexOf('?');
            string rawPath = queryIdx >= 0 ? rawTarget[..queryIdx] : rawTarget;
            string decodedPath;
            try
            {
                decodedPath = Uri.UnescapeDataString(rawPath);
            }
            catch
            {
                WriteStatus(resp, 400, "Bad Request", isHead);
                return;
            }

            if (decodedPath.Contains('\0') || decodedPath.Contains('\\') || decodedPath.Contains(':'))
            {
                WriteStatus(resp, 403, "Forbidden", isHead);
                return;
            }

            foreach (string seg in decodedPath.Split('/'))
            {
                if (seg == "..")
                {
                    WriteStatus(resp, 403, "Forbidden", isHead);
                    return;
                }
            }

            string rel = decodedPath.TrimStart('/');
            if (string.IsNullOrEmpty(rel))
                rel = "index.html";

            string fullPath = Path.GetFullPath(Path.Combine(_rootFullPath, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!fullPath.StartsWith(_rootWithSep, StringComparison.OrdinalIgnoreCase))
            {
                WriteStatus(resp, 403, "Forbidden", isHead);
                return;
            }

            if (Directory.Exists(fullPath))
                fullPath = Path.Combine(fullPath, "index.html");

            if (!File.Exists(fullPath))
            {
                WriteStatus(resp, 404, "Not Found", isHead);
                return;
            }

            string ext = Path.GetExtension(fullPath);
            resp.ContentType = MimeTypes.TryGetValue(ext, out var mime) ? mime : "application/octet-stream";
            if (string.Equals(ext, ".html", StringComparison.OrdinalIgnoreCase))
                resp.Headers["Cache-Control"] = "no-cache";

            using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            resp.StatusCode = 200;
            resp.ContentLength64 = fs.Length;

            if (isHead)
            {
                resp.Close();
            }
            else
            {
                fs.CopyTo(resp.OutputStream);
                resp.OutputStream.Close();
            }
        }
        catch
        {
            try { ctx.Response.Abort(); } catch { }
        }
    }

    private static void WriteStatus(HttpListenerResponse resp, int statusCode, string body, bool isHead)
    {
        resp.StatusCode = statusCode;
        resp.ContentType = "text/plain; charset=utf-8";
        if (isHead)
        {
            // Never write response body bytes on HEAD requests (prevents HttpListener ProtocolViolationException)
            resp.ContentLength64 = 0;
            resp.Close();
            return;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(body);
        resp.ContentLength64 = bytes.Length;
        resp.OutputStream.Write(bytes, 0, bytes.Length);
        resp.OutputStream.Close();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        try { _listener.Close(); } catch { }
        if (_serveThread.IsAlive)
            _serveThread.Join(TimeSpan.FromMilliseconds(500));
        _cts.Dispose();
    }

    public static string? FindStudioDistDirectory()
    {
        string[] roots = [AppContext.BaseDirectory, Directory.GetCurrentDirectory()];
        foreach (string start in roots)
        {
            var dir = new DirectoryInfo(start);
            for (int depth = 0; depth < 7 && dir is not null; depth++)
            {
                string distDir = Path.Combine(dir.FullName, "apps", "studio", "dist");
                if (File.Exists(Path.Combine(distDir, "index.html")))
                    return distDir;
                dir = dir.Parent;
            }
        }
        return null;
    }

    /// <summary>
    /// Self-test invoked by `--test-studio-server` to verify HTTP 200 on `/`, skin manifest JSON,
    /// and HTTP 403 path traversal rejection.
    /// </summary>
    public static int RunSelfTest()
    {
        string? distDir = FindStudioDistDirectory();
        if (distDir is null)
        {
            Console.Error.WriteLine("[MyCursorPet --test-studio-server] ERROR: Could not locate apps/studio/dist/index.html.");
            return 1;
        }

        try
        {
            using var server = Start(distDir);
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

            // 1. Verify GET / returns 200 + HTML
            var rIndex = http.GetAsync(server.BaseUrl).GetAwaiter().GetResult();
            string html = rIndex.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            bool indexOk = rIndex.StatusCode == HttpStatusCode.OK &&
                           html.Contains("<html", StringComparison.OrdinalIgnoreCase) &&
                           html.Contains("id=\"app\"", StringComparison.OrdinalIgnoreCase);

            // 2. Verify skin manifest JSON served with application/json
            var rSkin = http.GetAsync(server.BaseUrl + "skins/snowball/manifest.json").GetAwaiter().GetResult();
            string manifestJson = rSkin.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            bool skinOk = rSkin.StatusCode == HttpStatusCode.OK &&
                          manifestJson.Contains("\"snowball\"", StringComparison.Ordinal);

            // 3. Verify HEAD / (HTTP 200) and HEAD /nonexistent (HTTP 404 cleanly without ProtocolViolationException)
            using var headRootReq = new HttpRequestMessage(HttpMethod.Head, server.BaseUrl);
            var rHeadRoot = http.SendAsync(headRootReq).GetAwaiter().GetResult();
            using var head404Req = new HttpRequestMessage(HttpMethod.Head, server.BaseUrl + "nonexistent");
            var rHead404 = http.SendAsync(head404Req).GetAwaiter().GetResult();
            bool headOk = rHeadRoot.StatusCode == HttpStatusCode.OK && rHead404.StatusCode == HttpStatusCode.NotFound;

            // 4. Verify path traversal blocked via raw TCP request (bypasses HttpClient URI normalization!)
            int traversalStatus = SendRawHttpGetStatus(server.Port, "/../../package.json");
            int encodedTraversalStatus = SendRawHttpGetStatus(server.Port, "/%2e%2e/%2e%2e/package.json");
            bool traversalBlocked = traversalStatus is 400 or 403 or 404 &&
                                    encodedTraversalStatus is 400 or 403 or 404;

            Console.WriteLine($"[MyCursorPet --test-studio-server] URL={server.BaseUrl}");
            Console.WriteLine($"  GET /:                        HTTP {(int)rIndex.StatusCode} ({html.Length} chars, validHTML={indexOk})");
            Console.WriteLine($"  GET /skins/snowball/manifest: HTTP {(int)rSkin.StatusCode} ({manifestJson.Length} chars, ok={skinOk})");
            Console.WriteLine($"  HEAD / & HEAD /nonexistent:   HTTP {(int)rHeadRoot.StatusCode} & HTTP {(int)rHead404.StatusCode} (ok={headOk})");
            Console.WriteLine($"  Path traversal probes:        raw=HTTP {traversalStatus}, encoded=HTTP {encodedTraversalStatus} (blocked={traversalBlocked})");

            bool pass = indexOk && skinOk && headOk && traversalBlocked;
            Console.WriteLine(pass ? "[MyCursorPet --test-studio-server] PASS" : "[MyCursorPet --test-studio-server] FAIL");
            return pass ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[MyCursorPet --test-studio-server] ERROR: {ex.Message}");
            return 1;
        }
    }

    private static int SendRawHttpGetStatus(int port, string rawPath)
    {
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var stream = client.GetStream();
        stream.ReadTimeout = 3000;
        byte[] req = Encoding.ASCII.GetBytes($"GET {rawPath} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nConnection: close\r\n\r\n");
        stream.Write(req, 0, req.Length);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        string? statusLine = reader.ReadLine();
        if (statusLine is null) return 0;
        string[] parts = statusLine.Split(' ');
        return parts.Length >= 2 && int.TryParse(parts[1], out int code) ? code : 0;
    }
}
