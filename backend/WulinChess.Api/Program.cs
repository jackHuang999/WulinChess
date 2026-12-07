using WulinChess.Api;

var builder = WebApplication.CreateBuilder(args);
// Kestrel 預設會印出「Now listening on: http://0.0.0.0:5000」，0.0.0.0 容易讓人誤以為要連這個位址；
// 這裡關掉它那幾行，改在啟動後印出可直接點開的網址
builder.Logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Warning);
var app = WulinHost.Build(builder);

// 預設 5000；啟動時可用 --urls 指定其他位址（例如測試時與執行中的版本並存）
var urls = app.Configuration["urls"] ?? "http://0.0.0.0:5000";
app.Lifetime.ApplicationStarted.Register(() =>
{
    foreach (var url in urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        // 沒有指定 IP（監聽所有網卡）時，本機請用 localhost 開啟
        var shown = url.Replace("://0.0.0.0", "://localhost").Replace("://[::]", "://localhost")
                       .Replace("://+", "://localhost").Replace("://*", "://localhost");
        Console.WriteLine($"棋盤論劍闖江湖已啟動，請用瀏覽器開啟：{shown}");
    }
    Console.WriteLine("按 Ctrl+C 結束。");
});
app.Run(urls);
