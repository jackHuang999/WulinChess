using WulinChess.Api;

var app = WulinHost.Build(WebApplication.CreateBuilder(args));

// 預設 5000；啟動時可用 --urls 指定其他位址（例如測試時與執行中的版本並存）
app.Run(app.Configuration["urls"] ?? "http://0.0.0.0:5000");
