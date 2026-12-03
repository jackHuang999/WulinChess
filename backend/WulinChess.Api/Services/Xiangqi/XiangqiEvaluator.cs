using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using static WulinChess.Api.Services.Xiangqi.XiangqiPosition;

namespace WulinChess.Api.Services.Xiangqi;

/// <summary>評估函數用到哪些知識（難度越高越多）。</summary>
public enum XiangqiKnowledge
{
    Material,     // 只看子力
    Positional,   // 加上位置分數表
    Full,         // 再加機動性與王安全
    Shapes,       // 再加常見棋形、牽制與兵型
}

/// <summary>靜態評估，單位以未過河的兵 = 100。分值是起始值，靠自對弈調整。</summary>
public static class XiangqiEvaluator
{
    // 依 PieceType 索引：0、將、士、象、車、馬、炮、兵（兵的過河加值另計）
    private static readonly int[] OpeningValue = { 0, 0, 200, 200, 900, 400, 460, 100 };
    private static readonly int[] EndgameValue = { 0, 0, 200, 200, 950, 450, 420, 120 };
    private const int CrossedOpeningBonus = 100, CrossedEndgameBonus = 140;

    /// <summary>用來判斷開中局或殘局的進攻子力權重；雙方子力齊全時合計為 <see cref="FullPhase"/>。</summary>
    private static readonly int[] PhaseWeight = { 0, 0, 0, 0, 4, 2, 2, 0 };
    private const int FullPhase = 32;

    private const int ChariotMobility = 4, HorseMobility = 6, CannonMobility = 2;

    // [PieceType][row * 9 + col]，以紅方視角（row 0 為敵方底線）；黑方上下翻轉查表
    private static readonly int[][] PositionTable = BuildTables();

    /// <summary>用於著法排序與工讀生貪吃的粗略子力價值。</summary>
    public static int PieceValue(PieceType type) => type == PieceType.General ? 10_000 : OpeningValue[(int)type];

    /// <summary>某一方盤上的子力總值（不含將帥，過河兵加倍）：爭霸賽和局判定用。</summary>
    public static int Material(Piece?[,] board, PieceColor color)
    {
        int total = 0;
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                if (board[r, c] is not { } piece || piece.Color != color || piece.Type == PieceType.General) continue;
                total += OpeningValue[(int)piece.Type];
                bool crossed = color == PieceColor.Red ? r <= 4 : r >= 5;
                if (piece.Type == PieceType.Soldier && crossed) total += CrossedOpeningBonus;
            }
        return total;
    }

    /// <summary>以輪走方視角評分。</summary>
    public static int Evaluate(XiangqiPosition position, XiangqiKnowledge knowledge)
    {
        Span<int> opening = stackalloc int[2];
        Span<int> endgame = stackalloc int[2];
        Span<int> other = stackalloc int[2];      // 不分開中局的分數
        Span<int> advisors = stackalloc int[2];
        Span<int> elephants = stackalloc int[2];
        Span<int> chariots = stackalloc int[2];
        Span<int> cannons = stackalloc int[2];
        Span<int> intruders = stackalloc int[2];  // 逼近對方九宮的進攻子力
        int phase = 0;

        for (int side0 = 0; side0 < 2; side0++)
            foreach (int square in position.PiecesOf(side0))
            {
                int code = position.At(square), color = side0, type = code & 7;
                int r = RowOf(square), c = ColOf(square);
                int rank = color == XiangqiPosition.Red ? r : Rows - 1 - r;   // 紅方視角的橫線

                opening[color] += OpeningValue[type];
                endgame[color] += EndgameValue[type];
                phase += PhaseWeight[type];
                if (type == (int)PieceType.Soldier && rank <= 4)
                {
                    opening[color] += CrossedOpeningBonus;
                    endgame[color] += CrossedEndgameBonus;
                }
                if (knowledge == XiangqiKnowledge.Material) continue;

                other[color] += PositionTable[type][rank * Cols + c];
                if (knowledge < XiangqiKnowledge.Full) continue;

                switch ((PieceType)type)
                {
                    case PieceType.Advisor: advisors[color]++; break;
                    case PieceType.Elephant: elephants[color]++; break;
                    case PieceType.Chariot: chariots[color]++; break;
                    case PieceType.Cannon: cannons[color]++; break;
                }
                int mobility = type switch
                {
                    (int)PieceType.Chariot => ChariotMobility,
                    (int)PieceType.Horse => HorseMobility,
                    (int)PieceType.Cannon => CannonMobility,
                    _ => 0,
                };
                if (mobility != 0) other[color] += XiangqiMoveGen.CountMoves(position, square) * mobility;
                if (knowledge >= XiangqiKnowledge.Shapes) other[color] += Shape(position, square, (PieceType)type, color, rank);
                if (type >= (int)PieceType.Chariot && rank <= 3 && c is >= 1 and <= 7) intruders[color]++;
            }

        if (knowledge >= XiangqiKnowledge.Full)
            for (int color = 0; color < 2; color++)
            {
                int enemy = color ^ 1;
                // 缺士怕雙車、缺象怕炮
                if (chariots[enemy] == 2) other[color] -= (2 - advisors[color]) * 40;
                if (cannons[enemy] > 0) other[color] -= (2 - elephants[color]) * 20 * cannons[enemy];
                // 多個進攻子力同時逼近時威脅遞增
                other[enemy] += intruders[enemy] * intruders[enemy] * 8;
            }

        phase = Math.Min(phase, FullPhase);
        Span<int> total = stackalloc int[2];
        for (int color = 0; color < 2; color++)
            total[color] = (opening[color] * phase + endgame[color] * (FullPhase - phase)) / FullPhase + other[color];

        int side = position.SideToMove;
        return total[side] - total[side ^ 1];
    }

    // ──────────────────────── 常見棋形、牽制與兵型 ────────────────────────

    private const int HollowCannon = 60, CentreCannon = 20, CannonBehindHorse = 45, ChariotAtGate = 25,
        PinnedChariot = 30, LinkedSoldiers = 25, ChariotPair = 10;

    private static int Shape(XiangqiPosition position, int square, PieceType type, int color, int rank)
    {
        int enemyKing = position.KingSquare(color ^ 1), col = ColOf(square), score = 0;
        switch (type)
        {
            case PieceType.Cannon when enemyKing != 0 && ColOf(enemyKing) == col:
            {
                int between = Between(position, square, enemyKing, out int only);
                if (between == 0) score += HollowCannon;                          // 空頭炮
                else if (between == 2 && col == 4) score += CentreCannon;         // 當頭炮牽制中路
                else if (between == 1 && only == Code(PieceType.Horse, color)) score += CannonBehindHorse;   // 馬後炮
                break;
            }
            case PieceType.Chariot:
            {
                // 車佔住對方將帥旁的直線且直通九宮：將門被控
                if (enemyKing != 0 && Math.Abs(ColOf(enemyKing) - col) == 1 && rank <= 4
                    && Between(position, square, Square(RowOf(enemyKing), col), out _) == 0)
                    score += ChariotAtGate;
                if (IsPinned(position, square, color)) score -= PinnedChariot;
                if (rank <= 4)
                    foreach (int other in position.PiecesOf(color))
                        if (other != square && position.At(other) == position.At(square)
                            && (color == XiangqiPosition.Red ? RowOf(other) <= 4 : RowOf(other) >= 5))
                            score += ChariotPair;                                  // 雙車過河
                break;
            }
            case PieceType.Soldier when rank <= 4 && col < Cols - 1:
                if (position.At(square + 1) == position.At(square)) score += LinkedSoldiers;
                break;
        }
        return score;
    }

    /// <summary>同一直線上兩點之間的棋子數；only 為其中唯一那顆（多於一顆時無意義）。</summary>
    private static int Between(XiangqiPosition position, int from, int to, out int only)
    {
        only = 0;
        int step = Math.Sign(RowOf(to) - RowOf(from)) * 16, count = 0;
        if (step == 0) return 0;
        for (int sq = from + step; sq != to; sq += step)
            if (position.At(sq) != 0) { count++; only = position.At(sq); }
        return count;
    }

    /// <summary>該子是否擋在己方將帥與對方車（直接）或炮（再隔一子）之間。</summary>
    private static bool IsPinned(XiangqiPosition position, int square, int color)
    {
        int king = position.KingSquare(color);
        if (king == 0) return false;
        int dr = RowOf(square) - RowOf(king), dc = ColOf(square) - ColOf(king);
        if (dr != 0 && dc != 0) return false;
        int step = Math.Sign(dr) * 16 + Math.Sign(dc);
        for (int sq = king + step; sq != square; sq += step)
            if (position.At(sq) != 0) return false;

        int blockers = 0;
        for (int sq = square + step; XiangqiPosition.OnBoard[sq]; sq += step)
        {
            int code = position.At(sq);
            if (code == 0) continue;
            if (ColorOf(code) != color
                && ((blockers == 0 && TypeOf(code) == PieceType.Chariot) || (blockers == 1 && TypeOf(code) == PieceType.Cannon)))
                return true;
            if (++blockers > 1) return false;
        }
        return false;
    }

    private static int[][] BuildTables()
    {
        var tables = new int[8][];
        for (int type = 0; type < 8; type++)
        {
            tables[type] = new int[Rows * Cols];
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    tables[type][r * Cols + c] = PositionScore((PieceType)type, r, c);
        }
        return tables;
    }

    private static int PositionScore(PieceType type, int rank, int col)
    {
        int centre = 4 - Math.Abs(col - 4);   // 0（邊線）～4（中線）
        bool crossed = rank <= 4;
        switch (type)
        {
            case PieceType.General:
                return (rank - 9) * 20 - (col == 4 ? 0 : 5);
            case PieceType.Advisor:
                return rank == 8 && col == 4 ? 5 : 0;
            case PieceType.Elephant:
                return rank == 7 && col == 4 ? 5 : col is 0 or 8 ? -5 : 0;
            case PieceType.Horse:
            {
                int score = centre * 4;
                if (col is 0 or 8) score -= 10;
                if (rank == 9) score -= 15;
                if (crossed) score += 20;
                if ((rank == 1 && col is 2 or 6) || (rank == 2 && col is 3 or 5)) score += 30;   // 臥槽、掛角
                return score;
            }
            case PieceType.Chariot:
            {
                int score = crossed ? 15 : 0;
                if (col is 3 or 5) score += 10;        // 肋道
                if (rank == 9 && col is 0 or 8) score -= 15;   // 尚未出動
                return score;
            }
            case PieceType.Cannon:
            {
                int score = col == 4 && rank is >= 4 and <= 7 ? 20 : 0;   // 中路
                if (rank == 0 && centre <= 2) score += 15;                // 沉底
                return score;
            }
            case PieceType.Soldier:
            {
                if (rank == 0) return -60;                 // 沉底兵用處有限
                if (!crossed) return (rank == 5 ? 5 : 0) + (col is 4 ? 5 : 0);
                return (4 - rank) * 12 + centre * 6;       // 越逼近九宮越有價值
            }
            default:
                return 0;
        }
    }
}
