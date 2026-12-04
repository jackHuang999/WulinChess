using System.Collections.Concurrent;
using System.Net;

namespace WulinChess.Android;

/// <summary>
/// 統計「其他裝置」目前的 SignalR 連線數，供關閉前提醒與閒置判斷。
/// 本機 WebView 走 127.0.0.1，不列入。以中介層掛在伺服器上，不需要改 Hub。
/// </summary>
internal static class RemoteConnections
{
    // 以連線 id 計數：WebSocket／SSE 是一個長請求，長輪詢則是接連的請求
    private static readonly ConcurrentDictionary<string, int> Active = new();

    public static int Count => Active.Count;

    public static void Attach(WebApplication app) => app.Use(async (context, next) =>
    {
        var id = context.Request.Query["id"].ToString();
        var address = context.Connection.RemoteIpAddress;
        if (!context.Request.Path.StartsWithSegments("/gamehub") || !HttpMethods.IsGet(context.Request.Method)
            || id.Length == 0 || address == null || IPAddress.IsLoopback(address))
        {
            await next(context);
            return;
        }

        Active.AddOrUpdate(id, 1, (_, n) => n + 1);
        try { await next(context); }
        finally
        {
            if (Active.AddOrUpdate(id, 0, (_, n) => n - 1) <= 0)
                Active.TryRemove(new KeyValuePair<string, int>(id, 0));
        }
    });
}
