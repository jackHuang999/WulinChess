using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services.Xiangqi;

/// <summary>象棋 AI：五級強度、開局庫、重複局面迴避。</summary>
public sealed class XiangqiAi : IVariantAi
{
    // 入門弟子 2 層／只算吃子／0.5 秒／最佳分 −150 內隨機；大師兄 4 層／含應將／1 秒／−50 內隨機
    public static readonly XiangqiSearch.Profile NormalProfile =
        new(2, 4, TimeSpan.FromMilliseconds(500), XiangqiKnowledge.Positional, CheckEvasions: false, Margin: 150);
    public static readonly XiangqiSearch.Profile AdvancedProfile =
        new(4, 8, TimeSpan.FromMilliseconds(1000), XiangqiKnowledge.Full, CheckEvasions: true, Margin: 50);
    // 掌門人 6 層／2.5 秒／−15 內隨機；一代宗師以時間為限（4 秒）／取最佳。兩者啟用棋形知識、置換表與進階剪枝
    public static readonly XiangqiSearch.Profile HardProfile =
        new(6, 10, TimeSpan.FromMilliseconds(2500), XiangqiKnowledge.Shapes, CheckEvasions: true, Margin: 15, Advanced: true);
    public static readonly XiangqiSearch.Profile MasterProfile =
        new(32, 10, TimeSpan.FromMilliseconds(4000), XiangqiKnowledge.Shapes, CheckEvasions: true, Margin: 0, Advanced: true);

    /// <summary>各級在開局幾步（雙方合計）內查開局庫：大師兄 4 回合、掌門人 8 回合、一代宗師不限。</summary>
    public static int BookPlies(string difficulty) => difficulty switch
    {
        "Advanced" => 8,
        "Hard" => 16,
        "Master" => int.MaxValue,
        _ => 0,
    };

    /// <summary>全伺服器同時進行的搜尋數上限，保留一個核心處理連線；排隊時間不計入思考時間。</summary>
    private readonly SemaphoreSlim _slots = new(Math.Max(1, Environment.ProcessorCount - 1));

    /// <summary>置換表：每個房間的每個 AI 座位一份（不同強度不共用），房間被回收時一併釋放。</summary>
    private readonly ConditionalWeakTable<GameRoom, ConcurrentDictionary<string, TranspositionTable>> _tables = new();

    private readonly XiangqiOpeningBook _book;

    public XiangqiAi(XiangqiOpeningBook? book = null) => _book = book ?? XiangqiOpeningBook.Empty;

    public GameVariant Variant => GameVariant.Xiangqi;

    public async Task<AiAction?> ChooseActionAsync(GameRoom room, string aiConnectionId, string difficulty)
    {
        bool Cancelled() => room.Status != GameStatus.InProgress || room.CurrentTurnConnectionId != aiConnectionId;

        var color = room.Players.FirstOrDefault(p => p.ConnectionId == aiConnectionId)?.Color;
        if (color == null || Cancelled()) return null;

        await _slots.WaitAsync();
        try
        {
            if (Cancelled()) return null;
            // 搜尋用複本，不直接讀寫房間盤面
            var position = XiangqiPosition.FromBoard(room.Board, XiangqiPosition.SideOf(color.Value));
            var history = room.PositionHistory.ToArray();
            var forbidden = LosingByRepetition(position, history);
            XiangqiMove? Search(XiangqiSearch.Profile profile)
            {
                var table = profile.Advanced
                    ? _tables.GetOrCreateValue(room).GetOrAdd(aiConnectionId, _ => new TranspositionTable())
                    : null;
                return new XiangqiSearch(position, profile, cancelled: Cancelled, table: table, gameHistory: history)
                    .Choose(Seen(history), forbidden);
            }

            // 紀錄首筆是開局局面，其餘一步一筆
            var fromBook = history.Length - 1 < BookPlies(difficulty) ? _book.Pick(position, Random.Shared, forbidden) : null;
            var move = fromBook ?? difficulty switch
            {
                "Easy" => ChooseCasually(position, Random.Shared, forbidden),
                "Normal" => Search(NormalProfile),
                "Hard" => Search(HardProfile),
                "Master" => Search(MasterProfile),
                _ => Search(AdvancedProfile),
            };
            return move is { } m ? ToAction(position, m) : null;
        }
        finally { _slots.Release(); }
    }

    /// <summary>工讀生：一半時候隨便走，其餘有子就吃最大的。</summary>
    public static XiangqiMove? ChooseCasually(XiangqiPosition position, Random random,
        IReadOnlySet<XiangqiMove>? forbidden = null)
    {
        var moves = XiangqiMoveGen.LegalMoves(position);
        if (moves.Count == 0) return null;
        if (forbidden != null && moves.Any(m => !forbidden.Contains(m))) moves.RemoveAll(forbidden.Contains);
        if (random.Next(2) == 0)
        {
            var captures = moves.Where(m => position.At(m.To) != 0)
                .OrderByDescending(m => XiangqiEvaluator.PieceValue(XiangqiPosition.TypeOf(position.At(m.To))))
                .ToList();
            if (captures.Count > 0) return captures[0];
        }
        return moves[random.Next(moves.Count)];
    }

    private static Dictionary<ulong, int> Seen(XiangqiPly[] history) =>
        history.GroupBy(p => p.Hash).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>
    /// 會讓自己依長將、長捉判負的著法：走完立即判負，或對手有一步應手能使局面第 3 次出現而判自己負。
    /// </summary>
    private static HashSet<XiangqiMove> LosingByRepetition(XiangqiPosition position, XiangqiPly[] history)
    {
        var losing = new HashSet<XiangqiMove>();
        // 只有走回出現過兩次的局面才可能觸發裁定
        var twice = Seen(history).Where(x => x.Value >= 2).Select(x => x.Key).ToHashSet();
        if (twice.Count == 0) return losing;

        int side = position.SideToMove;
        var line = history.ToList();
        foreach (var move in XiangqiMoveGen.LegalMoves(position))
        {
            ulong hash = HashAfter(position, move);
            // 性質要在走子前判定
            var kind = RepetitionJudge.Classify(position, move);
            line.Add(new XiangqiPly(hash, side, kind, position.At(move.To) != 0));
            int captured = position.Make(move);

            bool loses = twice.Contains(hash) && RepetitionJudge.Judge(line)?.LoserSide == side;
            if (!loses)
                foreach (var reply in XiangqiMoveGen.LegalMoves(position))
                {
                    ulong next = HashAfter(position, reply);
                    if (!twice.Contains(next)) continue;
                    line.Add(new XiangqiPly(next, side ^ 1, RepetitionJudge.Classify(position, reply), position.At(reply.To) != 0));
                    loses = RepetitionJudge.Judge(line)?.LoserSide == side;
                    line.RemoveAt(line.Count - 1);
                    if (loses) break;
                }

            position.Unmake(move, captured);
            line.RemoveAt(line.Count - 1);
            if (loses) losing.Add(move);
        }
        return losing;
    }

    private static ulong HashAfter(XiangqiPosition position, XiangqiMove move)
    {
        int captured = position.Make(move);
        ulong hash = position.Hash;
        position.Unmake(move, captured);
        return hash;
    }

    private static AiAction ToAction(XiangqiPosition position, XiangqiMove move)
    {
        int victim = position.At(move.To);
        return new AiAction(AiActionType.Move, move.FromRow, move.FromCol, move.ToRow, move.ToCol,
            IsCapture: victim != 0,
            CaptureValue: victim != 0 ? XiangqiEvaluator.PieceValue(XiangqiPosition.TypeOf(victim)) : 0);
    }
}
