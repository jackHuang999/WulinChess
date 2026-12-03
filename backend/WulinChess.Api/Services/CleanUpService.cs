using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services;

public class CleanUpService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CleanUpService> _logger;
    /// <summary>超過此時間沒有任何棋步的房間會被清除（斷線玩家也只能在此期間重連）。</summary>
    public static readonly TimeSpan RoomTimeout = TimeSpan.FromMinutes(5);
    /// <summary>象棋爭霸賽沒有棋鐘、閒置即淘汰，思考時間放寬。</summary>
    public static readonly TimeSpan XiangqiTournamentTimeout = TimeSpan.FromMinutes(10);

    public static TimeSpan TimeoutFor(GameRoom room) =>
        room is { Variant: GameVariant.Xiangqi, TournamentId: not null } ? XiangqiTournamentTimeout : RoomTimeout;

    private readonly TimeSpan _checkInterval = TimeSpan.FromMinutes(1);

    public CleanUpService(IServiceScopeFactory scopeFactory, ILogger<CleanUpService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("CleanUpService 已啟動");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_checkInterval, stoppingToken);
                await CleanExpiredRoomsAsync();
            }
            catch (OperationCanceledException)
            {
                break;  // 正常關閉，離開迴圈
            }
        }
    }

    private async Task CleanExpiredRoomsAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var roomService = scope.ServiceProvider.GetRequiredService<IGameRoomService>();
        var events = scope.ServiceProvider.GetRequiredService<GameEventService>();
        scope.ServiceProvider.GetRequiredService<TournamentService>().CleanUp();   // 只清已結束的賽事；停在對戰表的賽事沒有對局房間，不受 5 分鐘閒置規則影響
        var now = DateTime.UtcNow;
        var expired = roomService.GetExpiredRooms(RoomTimeout).Where(r => now - r.LastActivityAt > TimeoutFor(r)).ToList();
        foreach (var room in expired)
        {
            if (room.Status == GameStatus.InProgress)
            {
                // 先結算再移除，讓還在場上的人收到結果：斷線的一方判負；都在線則輪到下棋卻閒置的一方超時判負
                var loser = room.Players.FirstOrDefault(p => p.IsHuman && !p.IsConnected) ?? room.CurrentPlayer;
                var winner = loser == null ? "draw" : room.GetOpponent(loser.ConnectionId)?.ConnectionId ?? "draw";
                await events.FinishAsync(room, winner, "Timeout");
            }
            room.Status = GameStatus.Finished;   // 讓背景中的 AI 落子流程停止
            roomService.RemoveRoom(room.RoomId);
            _logger.LogInformation("已清除過期房間：{RoomId}", room.RoomId);
        }

        // 場地被釋出時通知大廳與後台總覽
        if (expired.Count > 0) await events.BroadcastVenuesAsync();
    }
}
