using System.Net;
using System.Net.WebSockets;
using System.Text;

namespace LocalWebGamePlayer.Core.Tests;

public sealed class GameServerTests : IDisposable
{
    private static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(400);

    private readonly TempFolder _folder = new();
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false });

    public void Dispose()
    {
        _http.Dispose();
        _folder.Dispose();
    }

    private Task<GameServer> StartAsync(string entry = "index.html") =>
        GameServer.StartAsync(new GameLocation(_folder.Root, entry), Grace);

    private static async Task<ClientWebSocket> ConnectAsync(GameServer server)
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Origin", server.Url.GetLeftPart(UriPartial.Authority));
        await socket.ConnectAsync(new Uri($"ws://localhost:{server.Url.Port}/__lwgp/session"), default);
        return socket;
    }

    private static TaskCompletionSource WatchPlayerLeft(GameServer server)
    {
        var left = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        server.PlayerLeft += (_, _) => left.TrySetResult();
        return left;
    }

    [Fact]
    public async Task Html_gets_the_monitor_script_and_keeps_utf8_text()
    {
        _folder.Write("index.html", "<!doctype html><html><!-- <head> --><head><title>한글 게임</title></head></html>");
        await using var server = await StartAsync();

        var html = await _http.GetStringAsync(server.Url);

        Assert.Contains("<head><script src=\"/__lwgp/monitor.js\"></script><title>한글 게임</title>", html);
        Assert.Contains("WebSocket", await _http.GetStringAsync(new Uri(server.Url, "/__lwgp/monitor.js")));
    }

    [Fact]
    public async Task Entry_with_spaces_and_korean_name_is_reachable()
    {
        _folder.Write("내 게임 #1.html");
        await using var server = await StartAsync("내 게임 #1.html");

        using var response = await _http.GetAsync(server.Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("Build/g.wasm.br", "application/wasm", "br")]
    [InlineData("Build/g.framework.js.gz", "text/javascript", "gzip")]
    [InlineData("Build/g.data.br", "application/octet-stream", "br")]
    [InlineData("Build/g.wasm", "application/wasm", null)]
    [InlineData("save.json.gz", "application/x-gzip", null)]
    [InlineData("level.custom", "application/octet-stream", null)]
    public async Task Assets_get_the_headers_browsers_need(string path, string contentType, string? encoding)
    {
        _folder.Write("index.html");
        _folder.Write(path, "payload");
        await using var server = await StartAsync();

        using var response = await _http.GetAsync(new Uri(server.Url, path));

        Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(encoding, response.Content.Headers.ContentEncoding.SingleOrDefault());
        Assert.Equal("payload", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Folder_url_redirects_and_serves_its_index()
    {
        _folder.Write("index.html");
        _folder.Write("sub/index.html", "<head></head>sub");
        await using var server = await StartAsync();

        using var redirect = await _http.GetAsync(new Uri(server.Url, "sub"));
        var page = await _http.GetStringAsync(new Uri(server.Url, "sub/"));

        Assert.Equal("/sub/", redirect.Headers.Location?.OriginalString);
        Assert.EndsWith("sub", page);
    }

    [Fact]
    public async Task Files_outside_the_game_folder_and_foreign_hosts_are_refused()
    {
        _folder.Write("game/index.html");
        _folder.Write("secret.txt", "secret");
        await using var server = await GameServer.StartAsync(
            new GameLocation(Path.Combine(_folder.Root, "game"), "index.html"), Grace);

        using var traversal = await _http.GetAsync(new Uri(server.Url, "/..%5Csecret.txt"));
        using var request = new HttpRequestMessage(HttpMethod.Get, server.Url);
        request.Headers.Host = "evil.example";
        using var rebinding = await _http.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, traversal.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, rebinding.StatusCode);
    }

    [Fact]
    public async Task Same_game_keeps_the_same_port()
    {
        _folder.Write("index.html");
        int first;
        await using (var server = await StartAsync())
        {
            first = server.Url.Port;
        }

        await using var again = await StartAsync();

        Assert.Equal(first, again.Url.Port);
    }

    [Fact]
    public async Task Busy_port_falls_back_to_another_one()
    {
        _folder.Write("index.html");
        await using var first = await StartAsync();
        await using var second = await StartAsync();

        Assert.NotEqual(first.Url.Port, second.Url.Port);
        using var response = await _http.GetAsync(second.Url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Closing_the_last_tab_ends_the_session()
    {
        _folder.Write("index.html");
        await using var server = await StartAsync();
        var left = WatchPlayerLeft(server);
        using var firstTab = await ConnectAsync(server);
        using var secondTab = await ConnectAsync(server);

        await firstTab.CloseAsync(WebSocketCloseStatus.NormalClosure, null, default);
        await Task.Delay(Grace * 2);
        Assert.False(left.Task.IsCompleted);

        secondTab.Abort();
        await left.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Reload_within_the_grace_period_does_not_end_the_session()
    {
        _folder.Write("index.html");
        await using var server = await StartAsync();
        var left = WatchPlayerLeft(server);
        using var before = await ConnectAsync(server);

        await before.CloseAsync(WebSocketCloseStatus.NormalClosure, null, default);
        using var after = await ConnectAsync(server);
        await Task.Delay(Grace * 2);

        Assert.False(left.Task.IsCompleted);
    }

    [Fact]
    public async Task Stopping_notifies_open_tabs_and_releases_the_server()
    {
        _folder.Write("index.html");
        var server = await StartAsync();
        using var tab = await ConnectAsync(server);
        var buffer = new byte[16];
        var receive = tab.ReceiveAsync(buffer, default);

        var stop = server.DisposeAsync().AsTask();
        var message = await receive.WaitAsync(TimeSpan.FromSeconds(5));
        await stop.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("stop", Encoding.UTF8.GetString(buffer, 0, message.Count));
        await Assert.ThrowsAsync<HttpRequestException>(() => _http.GetAsync(server.Url));
    }
}
