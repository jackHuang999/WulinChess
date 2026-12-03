using WulinChess.Api.Hubs;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Xiangqi;

var builder = WebApplication.CreateBuilder(args);

// SignalR
builder.Services.AddSignalR();

// 遊戲服務
builder.Services.AddSingleton<IGameRoomService, GameRoomService>();
// 每個棋種各註冊一份規則與 AI（皆無狀態），執行時依房間的 Variant 取用
builder.Services.AddSingleton<IGameLogicService, GameLogicService>();
builder.Services.AddSingleton<IGameLogicService, XiangqiLogicService>();
builder.Services.AddSingleton<IGameRulesProvider, GameRulesProvider>();
builder.Services.AddSingleton<IVariantAi, DarkChessAi>();
builder.Services.AddSingleton(_ => XiangqiOpeningBook.LoadDefault());
builder.Services.AddSingleton<IVariantAi, XiangqiAi>();
builder.Services.AddSingleton<IAiPlayerService, AiPlayerService>();
builder.Services.AddSingleton<WuxiaContentService>();
builder.Services.AddSingleton<GameEventService>();
builder.Services.AddSingleton<TournamentService>();
builder.Services.AddHostedService<CleanUpService>();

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

app.UseCors();

// 服務 Angular 靜態檔案（整合後的 wwwroot）
// index.html 一律不快取：它指向帶雜湊檔名的新版 JS/CSS，否則重新打包後手機等瀏覽器可能仍載入舊版
var spaFiles = new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        if (ctx.File.Name == "index.html")
            ctx.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
    },
};
app.UseDefaultFiles();    // 找 index.html
app.UseStaticFiles(spaFiles);     // 服務 wwwroot 內所有靜態資源

app.MapHub<GameHub>("/gamehub");
app.MapGet("/api/content", (WuxiaContentService content) => content.Public);
// 武林盟主爭霸賽的各人物內心小劇場（Content/tournament-stories.json）：每次請求才讀檔，改檔後不必重啟
app.MapGet("/api/tournament-stories", (HttpContext http) =>
{
    http.Response.Headers.CacheControl = "no-cache";
    var path = Path.Combine(AppContext.BaseDirectory, "Content", "tournament-stories.json");
    return File.Exists(path) ? Results.Text(File.ReadAllText(path), "application/json; charset=utf-8") : Results.Json(new { });
});
// 區域網路網址：從本機（localhost）開啟時，QR Code 改用這些網址讓手機等其他裝置連入
app.MapGet("/api/server-info", (HttpContext http) => new
{
    lanUrls = LanAddress.GetIPv4().Select(ip => $"http://{ip}:{http.Request.Host.Port ?? 5000}").ToList(),
});

// SPA fallback：所有未匹配路由都回傳 index.html（支援 Angular 路由）
app.MapFallbackToFile("index.html", spaFiles);

// 預設 5000；啟動時可用 --urls 指定其他位址（例如測試時與執行中的版本並存）
app.Run(app.Configuration["urls"] ?? "http://0.0.0.0:5000");
