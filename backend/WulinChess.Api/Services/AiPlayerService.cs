using System.Diagnostics;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services;

// AI 動作類型
public enum AiActionType { Flip, Move }

// AI 動作描述
public record AiAction(
    AiActionType Type,
    int FromRow, int FromCol,
    int ToRow, int ToCol,
    bool IsCapture = false,
    int CaptureValue = 0);

public class AiPlayerService : IAiPlayerService
{
    /// <summary>AI 座位的連線 ID（同一局內唯一即可）。</summary>
    public static string AiConnectionId(int seatIndex) => seatIndex == 0 ? "AI_A" : "AI_B";

    private static readonly TimeSpan MinMoveDelay  = TimeSpan.FromMilliseconds(800);

    /// <summary>難度代碼（由弱到強）：工讀生、入門弟子、大師兄、掌門人、一代宗師。</summary>
    public static readonly string[] Difficulties = { "Easy", "Normal", "Advanced", "Hard", "Master" };

    private readonly GameEventService _events;
    private readonly IGameRulesProvider _rules;
    private readonly Dictionary<GameVariant, IVariantAi> _brains;
    private readonly ILogger<AiPlayerService> _logger;

    public AiPlayerService(GameEventService events, IGameRulesProvider rules, IEnumerable<IVariantAi> brains,
        ILogger<AiPlayerService> logger)
    {
        _events = events;
        _rules = rules;
        _brains = brains.ToDictionary(b => b.Variant);
        _logger = logger;
    }

    // ──────────────────────── 觸發 AI 落子 ────────────────────────

    /// <summary>若目前輪到 AI 座位，就在背景替它落子；落子後若仍輪到 AI（AI 對 AI），會接著下。</summary>
    public Task TriggerAiMoveAsync(GameRoom room)
    {
        var ai = room.CurrentPlayer;
        if (room.Status != GameStatus.InProgress || ai is not { IsAi: true }) return Task.CompletedTask;
        var aiId = ai.ConnectionId;

        _ = Task.Run(async () =>
        {
            try
            {
                // 開局的先後攻抽籤動畫還在播：等它播完才下第一手
                var wait = room.FirstMoveNotBefore - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait);

                var started = Stopwatch.StartNew();
                var action = await _brains[room.Variant].ChooseActionAsync(room, aiId, ai.AiDifficulty);

                // 思考時間計入落子間隔，讓各難度的節奏一致
                var remaining = MinMoveDelay - started.Elapsed;
                if (remaining > TimeSpan.Zero) await Task.Delay(remaining);

                // 等待期間遊戲可能已結束（認輸、觀戰者離開），或輪次已改變
                if (room.Status != GameStatus.InProgress || room.CurrentTurnConnectionId != aiId || action == null)
                    return;

                var logic = _rules.For(room.Variant);

                if (action.Type == AiActionType.Flip)
                {
                    var result = logic.ExecuteFlip(room, action.ToRow, action.ToCol);
                    await _events.BroadcastFlipAsync(room, result);
                }
                else
                {
                    var moverType = room.Board[action.FromRow, action.FromCol]!.Type;   // 走完（含自爆）後棋子可能已不在目標格
                    var result = logic.ExecuteMove(room, action.FromRow, action.FromCol, action.ToRow, action.ToCol);
                    await _events.BroadcastMoveAsync(room, aiId, moverType, result);
                }

                await TriggerAiMoveAsync(room);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AI 落子失敗：{RoomId}", room.RoomId);
            }
        });
        return Task.CompletedTask;
    }
}
