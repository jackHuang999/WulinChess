using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services;

/// <summary>
/// 每步限時：輪到真人下棋時開始計時，超時判該真人負（原因 Timeout）。
/// 真人對真人、真人對 AI、AI 對真人都限時（只計真人的回合）；AI 對 AI 不限時。
/// 前端自己倒數顯示；伺服器多給 <see cref="Grace"/> 的緩衝，抵銷網路與演出造成的誤差。
/// </summary>
public class TurnClockService : BackgroundService
{
    /// <summary>每步限時：暗棋步法簡單 30 秒，象棋要算將軍與長捉 60 秒。</summary>
    public static TimeSpan LimitFor(GameVariant variant) =>
        variant switch
        {
            GameVariant.Xiangqi => TimeSpan.FromSeconds(60),
            GameVariant.DarkSkill => TimeSpan.FromSeconds(45),   // 絕技要想，比標準暗棋多 15 秒
            _ => TimeSpan.FromSeconds(30),
        };

    /// <summary>伺服器判超時前的緩衝（前端倒數歸零後多等一下）。</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(3);

    /// <summary>這個房間的每步限時秒數；沒有真人（AI 對 AI）時為 null＝不限時。</summary>
    public static int? LimitSeconds(GameRoom room) =>
        room.Players.Any(p => p.IsHuman) ? (int)LimitFor(room.Variant).TotalSeconds : null;

    /// <summary>目前這一步的起算時間：最近一次棋步；開局時要等先攻／後攻動畫播完。</summary>
    public static DateTime TurnStart(GameRoom room) =>
        room.LastActivityAt > room.FirstMoveNotBefore ? room.LastActivityAt : room.FirstMoveNotBefore;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TurnClockService> _logger;

    public TurnClockService(IServiceScopeFactory scopeFactory, ILogger<TurnClockService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                await CheckAsync();
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _logger.LogError(ex, "每步限時檢查失敗"); }
        }
    }

    private async Task CheckAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var roomService = scope.ServiceProvider.GetRequiredService<IGameRoomService>();
        var events = scope.ServiceProvider.GetRequiredService<GameEventService>();

        // 最短的限時是 30 秒：閒置不到這麼久的房間不必檢查
        foreach (var room in roomService.GetExpiredRooms(TimeSpan.FromSeconds(30)))
        {
            if (!IsTimedOut(room, DateTime.UtcNow, out var loser)) continue;
            var winner = room.GetOpponent(loser!.ConnectionId)?.ConnectionId ?? "draw";
            _logger.LogInformation("每步超時：{RoomId}", room.RoomId);
            await events.FinishAsync(room, winner, "Timeout");
        }
    }

    /// <summary>輪到已連線的真人，且這一步已超過限時（含緩衝）。</summary>
    public static bool IsTimedOut(GameRoom room, DateTime now, out Player? loser)
    {
        loser = null;
        if (room.Status != GameStatus.InProgress) return false;
        var current = room.CurrentPlayer;
        // 斷線的真人由斷線保留機制處理；AI 的回合不計時
        if (current is not { IsHuman: true, IsConnected: true }) return false;
        if (LimitSeconds(room) is not int limit) return false;
        if (now - TurnStart(room) <= TimeSpan.FromSeconds(limit) + Grace) return false;
        loser = current;
        return true;
    }
}
