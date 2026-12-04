using System.Net;
using System.Net.Sockets;
using Android.Content;
using WulinChess.Api;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Android;

/// <summary>在 App 程序內啟動遊戲伺服器。整個程序只啟動一次，Activity 重建時沿用。</summary>
internal static class GameServer
{
    public const int PreferredPort = 5000;
    private static readonly object Gate = new();
    private static Task<int>? _started;
    private static WebApplication? _app;

    /// <returns>實際監聽的連接埠。</returns>
    public static Task<int> StartAsync(Context context)
    {
        lock (Gate)
        {
            // 啟動失敗時允許下次重試
            if (_started == null || _started.IsFaulted)
            {
                var app = context.ApplicationContext!;
                _started = Task.Run(() => RunAsync(app));
            }
            return _started;
        }
    }

    private static async Task<int> RunAsync(Context context)
    {
        var root = PayloadExtractor.Extract(context);
        var port = FindFreePort();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            // Android 上沒有 entry assembly，不指定的話啟動時會嘗試載入空白名稱的組件而記錄例外
            ApplicationName = typeof(GameServer).Assembly.GetName().Name,
            ContentRootPath = root,
            WebRootPath = Path.Combine(root, "wwwroot"),
        });
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services.AddSingleton<ILanAddressProvider, AndroidLanAddress>();
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(3));

        var app = WulinHost.Build(builder, new ContentPaths(Path.Combine(root, "Content")), RemoteConnections.Attach);
        app.Urls.Add($"http://0.0.0.0:{port}");
        await app.StartAsync();
        _app = app;
        global::Android.Util.Log.Info(MainActivity.LogTag, $"伺服器已啟動：{port}");
        return port;
    }

    public static async Task StopAsync()
    {
        var app = Interlocked.Exchange(ref _app, null);
        if (app == null) return;
        await app.StopAsync();
        await app.DisposeAsync();
        global::Android.Util.Log.Info(MainActivity.LogTag, "伺服器已停止");
    }

    /// <summary>固定用 5000（換埠會讓網頁的本機設定看似遺失）；被占用時才往後找。</summary>
    private static int FindFreePort()
    {
        for (var port = PreferredPort; port < PreferredPort + 10; port++)
        {
            try
            {
                var probe = new TcpListener(IPAddress.Any, port);
                probe.Start();
                probe.Stop();
                return port;
            }
            catch (SocketException) { }
        }
        throw new InvalidOperationException($"連接埠 {PreferredPort}～{PreferredPort + 9} 都被占用");
    }
}
