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

    // 搜尋型難度的強度設定（迭代加深上限／吃子延伸上限／每步思考時間）
    // 大師兄 2 層／2 層／0.8 秒、掌門人 3 層／4 層／1.8 秒、一代宗師 6 層／8 層／3.2 秒。
    // 第 1 層不受時限，第 2 層起超時即採用上一個完整層的結果。
    private static readonly HardAiSearch.SearchProfile AdvancedProfile = new(2, 2, TimeSpan.FromMilliseconds(800));
    private static readonly HardAiSearch.SearchProfile HardProfile     = new(3, 4, TimeSpan.FromMilliseconds(1800));
    private static readonly HardAiSearch.SearchProfile MasterProfile   = new(6, 8, TimeSpan.FromMilliseconds(3200));

    // 棋子價值（與 GameLogicService.Rank 相同）
    private static readonly Dictionary<PieceType, int> PieceValue = new()
    {
        [PieceType.General]  = 7,
        [PieceType.Advisor]  = 6,
        [PieceType.Elephant] = 5,
        [PieceType.Chariot]  = 4,
        [PieceType.Horse]    = 3,
        [PieceType.Cannon]   = 2,
        [PieceType.Soldier]  = 1,
    };

    private readonly GameEventService _events;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AiPlayerService> _logger;
    private readonly Random _rng = new();

    public AiPlayerService(GameEventService events, IServiceScopeFactory scopeFactory, ILogger<AiPlayerService> logger)
    {
        _events = events;
        _scopeFactory = scopeFactory;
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
                var started = Stopwatch.StartNew();
                // 久無進展時優先翻子（沒有暗子可翻時不受影響）
                bool preferFlip = room.IdleMoveCount >= GameEventService.AiPreferFlipIdle;
                var action = ai.AiDifficulty switch
                {
                    "Master"   => HardAiSearch.ChooseAction(room, aiId, MasterProfile, preferFlip),
                    "Hard"     => HardAiSearch.ChooseAction(room, aiId, HardProfile, preferFlip),
                    "Advanced" => HardAiSearch.ChooseAction(room, aiId, AdvancedProfile, preferFlip),
                    "Normal"   => GetNormalMove(room, aiId),   // 本來就是沒得吃就翻子
                    _          => GetEasyMove(room, aiId, preferFlip),
                };

                // 思考時間計入落子間隔，讓各難度的節奏一致
                var remaining = MinMoveDelay - started.Elapsed;
                if (remaining > TimeSpan.Zero) await Task.Delay(remaining);

                // 等待期間遊戲可能已結束（認輸、觀戰者離開），或輪次已改變
                if (room.Status != GameStatus.InProgress || room.CurrentTurnConnectionId != aiId || action == null)
                    return;

                using var scope = _scopeFactory.CreateScope();
                var logic = scope.ServiceProvider.GetRequiredService<IGameLogicService>();

                if (action.Type == AiActionType.Flip)
                {
                    var result = logic.ExecuteFlip(room, action.ToRow, action.ToCol);
                    await _events.BroadcastFlipAsync(room, result);
                }
                else
                {
                    var result = logic.ExecuteMove(room, action.FromRow, action.FromCol, action.ToRow, action.ToCol);
                    var moverType = room.Board[action.ToRow, action.ToCol]!.Type;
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

    // ──────────────────────── Easy 工讀生（隨機） ────────────────────────

    private AiAction? GetEasyMove(GameRoom room, string aiId, bool preferFlip)
    {
        var all = GetAllFlips(room);
        bool skipIdleMoves = preferFlip && all.Count > 0;
        all.AddRange(GetAllMoves(room, aiId).Where(m => !skipIdleMoves || m.IsCapture));
        return all.Count == 0 ? null : all[_rng.Next(all.Count)];
    }

    // ──────────────────────── Normal 入門弟子（貪心） ─────────────────────

    private AiAction? GetNormalMove(GameRoom room, string aiId)
    {
        // 1. 吃最高價值的對手棋子
        var captures = GetAllMoves(room, aiId).Where(m => m.IsCapture).ToList();
        if (captures.Count > 0)
            return captures.OrderByDescending(m => m.CaptureValue).First();

        // 2. 翻牌（隨機）
        var flips = GetAllFlips(room);
        if (flips.Count > 0)
            return flips[_rng.Next(flips.Count)];

        // 3. 隨機移動
        var moves = GetAllMoves(room, aiId);
        return moves.Count > 0 ? moves[_rng.Next(moves.Count)] : null;
    }

    // ──────────────────────── 枚舉合法動作 ───────────────────────

    private static List<AiAction> GetAllFlips(GameRoom room)
    {
        var flips = new List<AiAction>();
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 8; c++)
                if (room.Board[r, c]?.IsFaceDown == true)
                    flips.Add(new AiAction(AiActionType.Flip, 0, 0, r, c));
        return flips;
    }

    private List<AiAction> GetAllMoves(GameRoom room, string aiId)
    {
        var aiPlayer = room.Players.FirstOrDefault(p => p.ConnectionId == aiId);
        if (aiPlayer?.Color == null) return new();

        var myColor = aiPlayer.Color.Value;
        var moves = new List<AiAction>();

        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 8; c++)
            {
                var piece = room.Board[r, c];
                if (piece == null || piece.IsFaceDown || piece.Color != myColor) continue;

                if (piece.Type == PieceType.Cannon)
                    moves.AddRange(GetCannonMoves(room, r, c, myColor));
                else
                    moves.AddRange(GetRegularMoves(room, r, c, piece.Type, myColor));
            }
        }
        return moves;
    }

    private static List<AiAction> GetRegularMoves(
        GameRoom room, int r, int c, PieceType type, PieceColor myColor)
    {
        var result = new List<AiAction>();
        int[] dr = { -1, 1, 0, 0 };
        int[] dc = { 0, 0, -1, 1 };

        for (int i = 0; i < 4; i++)
        {
            int nr = r + dr[i], nc = c + dc[i];
            if (nr < 0 || nr > 3 || nc < 0 || nc > 7) continue;

            var target = room.Board[nr, nc];
            if (target == null)
            {
                result.Add(new AiAction(AiActionType.Move, r, c, nr, nc));
            }
            else if (!target.IsFaceDown && target.Color != myColor && CanCapture(type, target.Type))
            {
                result.Add(new AiAction(AiActionType.Move, r, c, nr, nc,
                    IsCapture: true, CaptureValue: PieceValue.GetValueOrDefault(target.Type)));
            }
        }
        return result;
    }

    private static List<AiAction> GetCannonMoves(GameRoom room, int r, int c, PieceColor myColor)
    {
        var result = new List<AiAction>();
        int[][] dirs = { new[] { 0, -1 }, new[] { 0, 1 }, new[] { -1, 0 }, new[] { 1, 0 } };

        foreach (var dir in dirs)
        {
            int nr = r + dir[0], nc = c + dir[1];
            int between = 0;
            bool adjacent = true;

            for (; nr >= 0 && nr <= 3 && nc >= 0 && nc <= 7; adjacent = false)
            {
                var t = room.Board[nr, nc];
                if (t == null)
                {
                    // 移動只能走一格；遠處空格只是掃描路徑
                    if (adjacent)
                        result.Add(new AiAction(AiActionType.Move, r, c, nr, nc));
                }
                else
                {
                    between++;
                    if (between == 1)
                    {
                        // 第一顆是炮架，繼續掃描尋找目標
                    }
                    else // between == 2：炮架後的第一顆才是目標
                    {
                        if (!t.IsFaceDown && t.Color != myColor)
                            result.Add(new AiAction(AiActionType.Move, r, c, nr, nc,
                                IsCapture: true, CaptureValue: PieceValue.GetValueOrDefault(t.Type)));
                        break; // 無論能否吃，此方向結束
                    }
                }
                nr += dir[0];
                nc += dir[1];
            }
        }
        return result;
    }

    // ──────────────────────── 吃子判定（與 GameLogicService 相同） ─────────────

    private static bool CanCapture(PieceType attacker, PieceType defender)
    {
        if (attacker == PieceType.Soldier && defender == PieceType.General) return true;
        if (attacker == PieceType.General && defender == PieceType.Soldier) return false;
        return PieceValue.GetValueOrDefault(attacker) >= PieceValue.GetValueOrDefault(defender);
    }
}
