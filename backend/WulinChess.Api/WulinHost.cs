using Microsoft.Extensions.DependencyInjection.Extensions;
using WulinChess.Api.Hubs;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Api;

/// <summary>
/// 伺服器的服務註冊與路由，所有啟動外殼共用。外殼只負責建立 <see cref="WebApplicationBuilder"/>
/// （內容根目錄、wwwroot 路徑）、決定監聽網址與啟停。
/// </summary>
public static class WulinHost
{
    /// <param name="builder">外殼建立的 builder；要替換的服務（例如 <see cref="ILanAddressProvider"/>）先在上面註冊。</param>
    /// <param name="content">內容檔位置，省略時為執行檔旁的 Content。</param>
    /// <param name="configureShell">掛接點：讓外殼在所有中介層與路由之前插入自己的中介層。</param>
    public static WebApplication Build(WebApplicationBuilder builder, ContentPaths? content = null,
        Action<WebApplication>? configureShell = null)
    {
        content ??= ContentPaths.Default;

        // SignalR
        builder.Services.AddSignalR();

        // 遊戲服務
        builder.Services.AddSingleton(content);
        builder.Services.TryAddSingleton<ILanAddressProvider, LanAddress>();
        builder.Services.AddSingleton<IGameRoomService, GameRoomService>();
        // 每個棋種各註冊一份規則與 AI（皆無狀態），執行時依房間的 Variant 取用
        builder.Services.AddSingleton<GameLogicService>();
        builder.Services.AddSingleton<IGameLogicService>(sp => sp.GetRequiredService<GameLogicService>());
        builder.Services.AddSingleton<SkillDarkLogicService>();
        builder.Services.AddSingleton<IGameLogicService>(sp => sp.GetRequiredService<SkillDarkLogicService>());
        builder.Services.AddSingleton<IGameLogicService, XiangqiLogicService>();
        builder.Services.AddSingleton<IGameRulesProvider, GameRulesProvider>();
        builder.Services.AddSingleton<DarkChessAi>();
        builder.Services.AddSingleton<IVariantAi>(sp => sp.GetRequiredService<DarkChessAi>());
        builder.Services.AddSingleton<IVariantAi, SkillDarkAi>();
        builder.Services.AddSingleton(_ => XiangqiOpeningBook.LoadDefault(content));
        builder.Services.AddSingleton<IVariantAi, XiangqiAi>();
        builder.Services.AddSingleton<IAiPlayerService, AiPlayerService>();
        builder.Services.AddSingleton<WuxiaContentService>();
        builder.Services.AddSingleton<GameEventService>();
        builder.Services.AddSingleton<TournamentService>();
        builder.Services.AddHostedService<CleanUpService>();
        builder.Services.AddHostedService<TurnClockService>();

        // CORS（開發期間允許 Angular dev server）
        builder.Services.AddCors(options =>
            options.AddDefaultPolicy(policy =>
                policy.WithOrigins("http://localhost:4200")
                      .AllowAnyHeader()
                      .AllowAnyMethod()
                      .AllowCredentials()));

        var app = builder.Build();

        // 啟動時就載入 Content/wuxia.json，格式錯誤會立即顯示而不是等到有人連線
        app.Services.GetRequiredService<WuxiaContentService>();
        app.Services.GetRequiredService<XiangqiOpeningBook>();
        // 建立時會向 GameEventService 註冊賽事的對局結束回呼，需在啟動時就建立
        app.Services.GetRequiredService<TournamentService>();

        configureShell?.Invoke(app);

        app.UseCors();

        // 服務 Angular 靜態檔案（整合後的 wwwroot）
        // index.html 一律不快取：它指向帶雜湊檔名的新版 JS/CSS，否則重新打包後手機等瀏覽器可能仍載入舊版
        // 音樂檔較大（每首約 2 MB），快取 30 天；換曲時要改檔名，否則瀏覽器在期限內仍播舊的
        var spaFiles = new StaticFileOptions
        {
            OnPrepareResponse = ctx =>
            {
                if (ctx.File.Name == "index.html")
                    ctx.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
                else if (ctx.Context.Request.Path.StartsWithSegments("/assets/wuxia/music"))
                    ctx.Context.Response.Headers.CacheControl = "public, max-age=2592000";
            },
        };
        app.UseDefaultFiles();    // 找 index.html
        app.UseStaticFiles(spaFiles);     // 服務 wwwroot 內所有靜態資源

        app.MapHub<GameHub>("/gamehub");
        app.MapGet("/api/content", (WuxiaContentService wuxia) => wuxia.Public);
        // 武林盟主爭霸賽的各人物內心小劇場（Content/tournament-stories.json）：每次請求才讀檔，改檔後不必重啟
        app.MapGet("/api/tournament-stories", (HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-cache";
            var path = content.File("tournament-stories.json");
            return File.Exists(path) ? Results.Text(File.ReadAllText(path), "application/json; charset=utf-8") : Results.Json(new { });
        });
        // 區域網路網址：從本機（localhost）開啟時，QR Code 改用這些網址讓手機等其他裝置連入
        app.MapGet("/api/server-info", (HttpContext http, ILanAddressProvider lan) => new
        {
            lanUrls = lan.GetIPv4().Select(ip => $"http://{ip}:{http.Request.Host.Port ?? 5000}").ToList(),
        });

        // SPA fallback：所有未匹配路由都回傳 index.html（支援 Angular 路由）
        app.MapFallbackToFile("index.html", spaFiles);

        return app;
    }
}
