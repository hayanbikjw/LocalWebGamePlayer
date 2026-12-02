using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace LocalWebGamePlayer.Core;

/// <summary>게임 폴더 하나를 localhost에서 제공하는 웹서버.</summary>
public sealed class GameServer : IAsyncDisposable
{
    private const string InternalPrefix = "/__lwgp";
    private const int FirstPort = 41000;
    private const int PortCount = 8000;
    private const int PortAttempts = 30;

    private static readonly TimeSpan DefaultGracePeriod = TimeSpan.FromSeconds(4);

    private readonly PhysicalFileProvider _files;
    private readonly SessionTracker _tracker;
    private readonly ConcurrentDictionary<WebSocket, byte> _sockets = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly bool _isolateOrigin;
    private WebApplication? _app;
    private int _disposed;

    private GameServer(GameLocation location, TimeSpan gracePeriod)
    {
        _files = new PhysicalFileProvider(location.RootDirectory);
        _tracker = new SessionTracker(gracePeriod, () => PlayerLeft?.Invoke(this, EventArgs.Empty));
        _isolateOrigin = UsesThreads(location.RootDirectory);
    }

    /// <summary>게임 탭이 모두 닫혔을 때 발생한다. 스레드 풀에서 호출된다.</summary>
    public event EventHandler? PlayerLeft;

    public Uri Url { get; private set; } = null!;

    public static async Task<GameServer> StartAsync(GameLocation location, TimeSpan? gracePeriod = null)
    {
        var server = new GameServer(location, gracePeriod ?? DefaultGracePeriod);
        try
        {
            var port = await server.ListenAsync(GetPreferredPort(location.RootDirectory));
            server.Url = BuildUrl(port, location.EntryFile);
            return server;
        }
        catch
        {
            await server.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// 같은 게임은 항상 같은 포트를 쓰도록 폴더 경로에서 포트를 정한다.
    /// 브라우저의 저장 데이터(localStorage, IndexedDB)는 포트별로 분리되기 때문이다.
    /// </summary>
    public static int GetPreferredPort(string rootDirectory)
    {
        var key = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory)).ToUpperInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return FirstPort + (int)(BitConverter.ToUInt32(hash) % PortCount);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _tracker.Dispose();

        if (_app is not null)
        {
            // 열려 있는 게임 탭에 중지를 알린 뒤 서버를 내린다.
            await Task.WhenAll(_sockets.Keys.Select(NotifyStopAsync));
            await _stopping.CancelAsync();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await _app.StopAsync(timeout.Token);
            await _app.DisposeAsync();
        }

        _files.Dispose();
        _stopping.Dispose();
    }

    private static Uri BuildUrl(int port, string entryFile)
    {
        var path = entryFile.Equals("index.html", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : Uri.EscapeDataString(entryFile);
        return new Uri($"http://localhost:{port}/{path}");
    }

    private async Task<int> ListenAsync(int preferredPort)
    {
        for (var attempt = 0; ; attempt++)
        {
            var port = FirstPort + (preferredPort - FirstPort + attempt) % PortCount;
            var app = BuildApp(port);
            try
            {
                await app.StartAsync();
                _app = app;
                return port;
            }
            catch (Exception ex) when (ex is IOException or SocketException && attempt < PortAttempts)
            {
                await app.DisposeAsync();
            }
        }
    }

    private WebApplication BuildApp(int port)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options => options.ListenLocalhost(port));

        var app = builder.Build();
        app.Use(GuardAsync);
        app.UseWebSockets();
        app.Use(HandleInternalAsync);
        app.Use(HandleHtmlAsync);
        app.UseStaticFiles(CreateStaticFileOptions());
        return app;
    }

    private Task GuardAsync(HttpContext context, RequestDelegate next)
    {
        // DNS 리바인딩 방지: 루프백 이름으로 온 요청만 받는다.
        if (context.Request.Host.Host is not ("localhost" or "127.0.0.1" or "[::1]"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        if (_isolateOrigin)
        {
            context.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
            context.Response.Headers["Cross-Origin-Embedder-Policy"] = "credentialless";
        }

        return next(context);
    }

    private Task HandleInternalAsync(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments(InternalPrefix, out var rest))
        {
            return next(context);
        }

        switch (rest.Value)
        {
            case "/monitor.js":
                return SendMonitorScriptAsync(context);
            case "/session" when context.WebSockets.IsWebSocketRequest && IsSameOrigin(context.Request):
                return HandleSessionAsync(context);
            default:
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
        }
    }

    private static bool IsSameOrigin(HttpRequest request) =>
        string.Equals(request.Headers.Origin, $"http://{request.Host}", StringComparison.OrdinalIgnoreCase);

    private static async Task SendMonitorScriptAsync(HttpContext context)
    {
        context.Response.ContentType = "text/javascript; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        await using var script = typeof(GameServer).Assembly.GetManifestResourceStream("monitor.js")!;
        await script.CopyToAsync(context.Response.Body, context.RequestAborted);
    }

    private async Task HandleSessionAsync(HttpContext context)
    {
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, _stopping.Token);
        _sockets.TryAdd(socket, 0);
        _tracker.Connected();
        try
        {
            var buffer = new byte[128];
            while (socket.State is WebSocketState.Open or WebSocketState.CloseSent)
            {
                var message = await socket.ReceiveAsync(buffer, cancellation.Token);
                if (message.MessageType == WebSocketMessageType.Close)
                {
                    if (socket.State == WebSocketState.CloseReceived)
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cancellation.Token);
                    }

                    break;
                }
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException)
        {
            // 탭이 닫히거나 서버가 중지되면 정상적으로 도달한다.
        }
        finally
        {
            _sockets.TryRemove(socket, out _);
            _tracker.Disconnected();
        }
    }

    private static async Task NotifyStopAsync(WebSocket socket)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            await socket.SendAsync("stop"u8.ToArray(), WebSocketMessageType.Text, true, timeout.Token);
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
            // 이미 닫힌 탭은 알릴 필요가 없다.
        }
    }

    /// <summary>HTML 응답에는 감시 스크립트를 삽입해서 보낸다.</summary>
    private async Task HandleHtmlAsync(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            await next(context);
            return;
        }

        var path = request.Path.Value ?? "/";
        IFileInfo? file = null;

        if (path.EndsWith('/'))
        {
            file = new[] { "index.html", "index.htm" }
                .Select(name => _files.GetFileInfo(path + name))
                .FirstOrDefault(info => info.Exists);
        }
        else if (_files.GetDirectoryContents(path).Exists)
        {
            // 상대 경로가 올바르게 풀리도록 폴더 주소는 '/'로 끝나게 한다.
            var target = new PathString("/" + path.TrimStart('/') + "/");
            context.Response.Redirect(target.ToUriComponent() + request.QueryString);
            return;
        }
        else if (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase))
        {
            file = _files.GetFileInfo(path);
        }

        if (file is not { Exists: true, IsDirectory: false })
        {
            await next(context);
            return;
        }

        using var content = new MemoryStream();
        await using (var stream = file.CreateReadStream())
        {
            await stream.CopyToAsync(content, context.RequestAborted);
        }

        var body = HtmlInjector.Inject(content.ToArray());
        context.Response.ContentType = "text/html";
        context.Response.ContentLength = body.Length;
        context.Response.Headers.CacheControl = "no-store";
        if (HttpMethods.IsGet(request.Method))
        {
            await context.Response.Body.WriteAsync(body, context.RequestAborted);
        }
    }

    private StaticFileOptions CreateStaticFileOptions()
    {
        var contentTypes = new FileExtensionContentTypeProvider();
        contentTypes.Mappings[".js"] = "text/javascript";
        contentTypes.Mappings[".mjs"] = "text/javascript";
        contentTypes.Mappings[".wasm"] = "application/wasm";
        contentTypes.Mappings[".data"] = "application/octet-stream";
        contentTypes.Mappings[".unityweb"] = "application/octet-stream";
        contentTypes.Mappings[".glb"] = "model/gltf-binary";
        contentTypes.Mappings[".gltf"] = "model/gltf+json";
        contentTypes.Mappings[".webmanifest"] = "application/manifest+json";

        return new StaticFileOptions
        {
            FileProvider = _files,
            ContentTypeProvider = contentTypes,
            ServeUnknownFileTypes = true,
            DefaultContentType = "application/octet-stream",
            OnPrepareResponse = context =>
            {
                var response = context.Context.Response;
                response.Headers.CacheControl = "no-cache";
                ApplyPrecompression(response, context.File.Name, contentTypes);
            },
        };
    }

    /// <summary>
    /// Unity WebGL의 압축 빌드(*.js.br, *.wasm.gz 등)는 Content-Encoding과
    /// 압축 전 파일의 Content-Type을 알려줘야 브라우저가 실행한다.
    /// </summary>
    private static void ApplyPrecompression(HttpResponse response, string fileName, IContentTypeProvider contentTypes)
    {
        var encoding = Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".br" => "br",
            ".gz" => "gzip",
            _ => null,
        };
        if (encoding is null)
        {
            return;
        }

        var inner = Path.GetFileNameWithoutExtension(fileName);
        var isUnityAsset = Path.GetExtension(inner).ToLowerInvariant() is ".js" or ".wasm" or ".data"
            || inner.EndsWith(".symbols.json", StringComparison.OrdinalIgnoreCase);

        // 그 밖의 압축 파일은 게임이 직접 압축을 풀 수 있으므로 그대로 둔다.
        if (isUnityAsset && contentTypes.TryGetContentType(inner, out var contentType))
        {
            response.ContentType = contentType;
            response.Headers.ContentEncoding = encoding;
        }
    }

    /// <summary>멀티스레드 빌드는 SharedArrayBuffer를 쓰므로 교차 출처 격리가 필요하다.</summary>
    private static bool UsesThreads(string rootDirectory)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        return new[] { rootDirectory, Path.Combine(rootDirectory, "Build") }
            .Where(Directory.Exists)
            .Any(directory => Directory.EnumerateFiles(directory, "*.worker.js*", options).Any());
    }
}
