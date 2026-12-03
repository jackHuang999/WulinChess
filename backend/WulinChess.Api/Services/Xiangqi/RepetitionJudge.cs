using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Xiangqi;

/// <summary>一步棋在重複局面判定中的性質，數值越大違例越重。</summary>
public enum XiangqiPlyKind { Idle = 0, Chase = 1, Check = 2 }

/// <summary>棋局紀錄的一筆：走完後的局面雜湊、走子方（開局那筆為 -1）、著法性質、是否吃子。</summary>
public record XiangqiPly(ulong Hash, int Mover, XiangqiPlyKind Kind, bool Capture);

/// <summary>重複局面的裁定；LoserSide 為 null 表示和局。</summary>
public record RepetitionVerdict(int? LoserSide, string Reason);

/// <summary>
/// 重複局面（長將、長捉）與自然限著。採簡化棋例（見 docs/全盤象棋開發計畫.md 2.6、2.7）。
/// </summary>
public static class RepetitionJudge
{
    /// <summary>連續這麼多步（雙方合計，60 回合）沒有吃子即和局。</summary>
    public const int NaturalLimitPlies = 120;
    /// <summary>自然限著中，每方的將軍步最多計入這麼多步。</summary>
    public const int CountedChecksPerSide = 10;

    // ──────────────────────── 著法性質 ────────────────────────

    /// <summary>判定輪走方走 move 的性質（move 須合法）；position 會還原。</summary>
    public static XiangqiPlyKind Classify(XiangqiPosition position, XiangqiMove move)
    {
        // 走子前已存在的威脅；被移動的棋子換算成新位置
        var before = Threats(position)
            .Select(t => t.Attacker == move.From ? (move.To, t.Target) : t)
            .ToHashSet();

        int captured = position.Make(move);
        var kind = XiangqiPlyKind.Idle;
        if (XiangqiMoveGen.InCheck(position, position.SideToMove))
            kind = XiangqiPlyKind.Check;
        else
        {
            position.PassTurn();   // 改回走子方，看它下一步能吃什麼
            if (Threats(position).Any(t => !before.Contains(t)))
                kind = XiangqiPlyKind.Chase;
            position.PassTurn();
        }
        position.Unmake(move, captured);
        return kind;
    }

    /// <summary>
    /// 輪走方目前構成「捉」的威脅。不算捉：由將帥或兵卒發起、目標是將帥（那是將軍）或未過河的兵卒、
    /// 目標有保護（以馬、炮威脅車除外）、同種棋子可互吃（兌子）。
    /// </summary>
    private static List<(int Attacker, int Target)> Threats(XiangqiPosition position)
    {
        var threats = new List<(int, int)>();
        foreach (var move in XiangqiMoveGen.LegalMoves(position))
        {
            int target = position.At(move.To);
            if (target == 0) continue;
            var attackerType = XiangqiPosition.TypeOf(position.At(move.From));
            var targetType = XiangqiPosition.TypeOf(target);
            if (attackerType is PieceType.General or PieceType.Soldier || targetType == PieceType.General) continue;
            if (targetType == PieceType.Soldier && !HasCrossed(move.To, XiangqiPosition.ColorOf(target))) continue;

            if (attackerType == targetType && CanCaptureBack(position, new XiangqiMove(move.To, move.From))) continue;

            bool valuableTarget = targetType == PieceType.Chariot && attackerType is PieceType.Horse or PieceType.Cannon;
            if (!valuableTarget && IsDefended(position, move)) continue;

            threats.Add((move.From, move.To));
        }
        return threats;
    }

    private static bool HasCrossed(int square, int color) =>
        color == XiangqiPosition.Red ? XiangqiPosition.RowOf(square) <= 4 : XiangqiPosition.RowOf(square) >= 5;

    /// <summary>吃掉目標後，對方能否合法地回吃。</summary>
    private static bool IsDefended(XiangqiPosition position, XiangqiMove capture)
    {
        int captured = position.Make(capture);
        bool defended = XiangqiMoveGen.LegalMoves(position).Any(m => m.To == capture.To);
        position.Unmake(capture, captured);
        return defended;
    }

    /// <summary>被威脅的一方能否合法地用該子反吃攻擊者。</summary>
    private static bool CanCaptureBack(XiangqiPosition position, XiangqiMove reply)
    {
        position.PassTurn();
        bool can = XiangqiMoveGen.LegalMoves(position).Contains(reply);
        position.PassTurn();
        return can;
    }

    // ──────────────────────── 裁定 ────────────────────────

    /// <summary>目前局面第 3 次出現時裁定結果；否則為 null。</summary>
    public static RepetitionVerdict? Judge(IReadOnlyList<XiangqiPly> history)
    {
        var occurrences = Occurrences(history);
        if (occurrences.Count < 3) return null;

        int first = occurrences[^3];
        var red = SideKind(history, first, XiangqiPosition.Red);
        var black = SideKind(history, first, XiangqiPosition.Black);
        if (red == black) return new RepetitionVerdict(null, "Repetition");

        var (loser, kind) = red > black ? (XiangqiPosition.Red, red) : (XiangqiPosition.Black, black);
        return new RepetitionVerdict(loser, kind == XiangqiPlyKind.Check ? "PerpetualCheck" : "PerpetualChase");
    }

    /// <summary>目前局面第 2 次出現、而剛走子的一方正在長將或長捉時，回傳其性質（再重複可能判負）。</summary>
    public static XiangqiPlyKind? Warning(IReadOnlyList<XiangqiPly> history)
    {
        var occurrences = Occurrences(history);
        if (occurrences.Count != 2) return null;
        var kind = SideKind(history, occurrences[0], history[^1].Mover);
        return kind == XiangqiPlyKind.Idle ? null : kind;
    }

    /// <summary>目前局面在紀錄中出現的位置（由舊到新，含目前這筆）。</summary>
    private static List<int> Occurrences(IReadOnlyList<XiangqiPly> history)
    {
        var result = new List<int>();
        if (history.Count == 0) return result;
        ulong hash = history[^1].Hash;
        for (int i = 0; i < history.Count; i++)
            if (history[i].Hash == hash) result.Add(i);
        return result;
    }

    /// <summary>該方在 first 之後的著法性質：步步將軍為長將；步步非將即捉為長捉；其餘為閒著。</summary>
    private static XiangqiPlyKind SideKind(IReadOnlyList<XiangqiPly> history, int first, int side)
    {
        var kinds = history.Skip(first + 1).Where(p => p.Mover == side).Select(p => p.Kind).ToList();
        if (kinds.Count == 0 || kinds.Contains(XiangqiPlyKind.Idle)) return XiangqiPlyKind.Idle;
        return kinds.All(k => k == XiangqiPlyKind.Check) ? XiangqiPlyKind.Check : XiangqiPlyKind.Chase;
    }

    /// <summary>自然限著：最後一次吃子之後的計數步數是否已達上限。超出額度的將軍步與其應將步不計。</summary>
    public static bool NaturalLimitReached(IReadOnlyList<XiangqiPly> history)
    {
        int start = 0;
        for (int i = 0; i < history.Count; i++)
            if (history[i].Capture) start = i;

        Span<int> checks = stackalloc int[2];
        int counted = 0;
        bool skipReply = false;
        for (int i = start + 1; i < history.Count; i++)
        {
            var ply = history[i];
            bool excessCheck = ply.Kind == XiangqiPlyKind.Check && ++checks[ply.Mover] > CountedChecksPerSide;
            if (!excessCheck && !skipReply) counted++;
            skipReply = excessCheck;
        }
        return counted >= NaturalLimitPlies;
    }
}
