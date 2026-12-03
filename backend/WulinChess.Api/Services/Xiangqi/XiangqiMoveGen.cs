using WulinChess.Api.Models.Enums;
using static WulinChess.Api.Services.Xiangqi.XiangqiPosition;

namespace WulinChess.Api.Services.Xiangqi;

/// <summary>著法產生、合法性與將軍判定。伺服器規則與 AI 共用這一份。</summary>
public static class XiangqiMoveGen
{
    private const int Up = -16, Down = 16, Left = -1, Right = 1;
    private static readonly int[] Orthogonal = { Up, Down, Left, Right };
    private static readonly int[] Diagonal = { Up + Left, Up + Right, Down + Left, Down + Right };

    /// <summary>馬的八種跳法：Delta 為位移，Leg 為相對起點的馬腿。</summary>
    private static readonly (int Delta, int Leg)[] HorseJumps =
    {
        (2 * Up + Left, Up),       (2 * Up + Right, Up),
        (2 * Down + Left, Down),   (2 * Down + Right, Down),
        (2 * Left + Up, Left),     (2 * Left + Down, Left),
        (2 * Right + Up, Right),   (2 * Right + Down, Right),
    };

    private static int Forward(int color) => color == XiangqiPosition.Red ? Up : Down;

    private static bool InPalace(int square, int color)
    {
        int row = RowOf(square), col = ColOf(square);
        return col is >= 3 and <= 5 && (color == XiangqiPosition.Red ? row is >= 7 and <= 9 : row is >= 0 and <= 2);
    }

    /// <summary>該點是否在 color 方自己這一側（未過河）。</summary>
    private static bool OwnSide(int square, int color) =>
        color == XiangqiPosition.Red ? RowOf(square) >= 5 : RowOf(square) <= 4;

    // ──────────────────────── 著法產生 ────────────────────────

    /// <summary>輪走方的所有合法著法（走完後己方不被將軍、將帥不照面）。</summary>
    public static List<XiangqiMove> LegalMoves(XiangqiPosition position)
    {
        var moves = new List<XiangqiMove>(64);
        PseudoMoves(position, moves);
        moves.RemoveAll(m => LeavesKingAttacked(position, m));
        return moves;
    }

    public static bool HasLegalMove(XiangqiPosition position)
    {
        var moves = new List<XiangqiMove>(64);
        PseudoMoves(position, moves);
        foreach (var move in moves)
            if (!LeavesKingAttacked(position, move)) return true;
        return false;
    }

    /// <summary>走完這步後，走子方的將帥是否仍可被吃（含照面）。</summary>
    public static bool LeavesKingAttacked(XiangqiPosition position, XiangqiMove move)
    {
        int mover = position.SideToMove;
        int captured = position.Make(move);
        bool attacked = InCheck(position, mover);
        position.Unmake(move, captured);
        return attacked;
    }

    /// <summary>輪走方的偽合法著法：符合棋子走法，但尚未檢查是否送將。</summary>
    public static void PseudoMoves(XiangqiPosition position, List<XiangqiMove> moves)
    {
        var sink = new ListSink(moves);
        foreach (int from in position.PiecesOf(position.SideToMove))
            Generate(position, from, ref sink, capturesOnly: false);
    }

    /// <summary>同上，寫入緩衝區供搜尋使用；回傳著法數。</summary>
    public static int PseudoMoves(XiangqiPosition position, Span<XiangqiMove> buffer, bool capturesOnly)
    {
        var sink = new SpanSink(buffer);
        foreach (int from in position.PiecesOf(position.SideToMove))
            Generate(position, from, ref sink, capturesOnly);
        return sink.Count;
    }

    /// <summary>指定位置棋子的偽合法著法（不論是否輪到該方）。</summary>
    public static void PieceMoves(XiangqiPosition position, int from, List<XiangqiMove> moves)
    {
        var sink = new ListSink(moves);
        Generate(position, from, ref sink, capturesOnly: false);
    }

    /// <summary>指定位置棋子可走的點數（機動性評估用）。</summary>
    public static int CountMoves(XiangqiPosition position, int from)
    {
        var sink = new CountSink();
        Generate(position, from, ref sink, capturesOnly: false);
        return sink.Count;
    }

    private interface IMoveSink { void Add(int from, int to); }

    private readonly struct ListSink(List<XiangqiMove> moves) : IMoveSink
    {
        public void Add(int from, int to) => moves.Add(new XiangqiMove(from, to));
    }

    private ref struct SpanSink(Span<XiangqiMove> buffer) : IMoveSink
    {
        private readonly Span<XiangqiMove> _buffer = buffer;
        public int Count;
        public void Add(int from, int to) => _buffer[Count++] = new XiangqiMove(from, to);
    }

    private struct CountSink : IMoveSink
    {
        public int Count;
        public void Add(int from, int to) => Count++;
    }

    private static void TryAdd<TSink>(XiangqiPosition position, int from, int to, int color, ref TSink sink, bool capturesOnly)
        where TSink : IMoveSink, allows ref struct
    {
        if (!OnBoard[to]) return;
        int target = position.At(to);
        if (target == 0 ? !capturesOnly : ColorOf(target) != color) sink.Add(from, to);
    }

    private static void Generate<TSink>(XiangqiPosition position, int from, ref TSink sink, bool capturesOnly)
        where TSink : IMoveSink, allows ref struct
    {
        int piece = position.At(from);
        if (piece == 0) return;
        int color = ColorOf(piece);

        switch (TypeOf(piece))
        {
            case PieceType.General:
                foreach (int d in Orthogonal)
                    if (InPalace(from + d, color)) TryAdd(position, from, from + d, color, ref sink, capturesOnly);
                break;

            case PieceType.Advisor:
                foreach (int d in Diagonal)
                    if (InPalace(from + d, color)) TryAdd(position, from, from + d, color, ref sink, capturesOnly);
                break;

            case PieceType.Elephant:
                foreach (int d in Diagonal)
                {
                    int eye = from + d, to = from + 2 * d;
                    if (OnBoard[to] && OwnSide(to, color) && position.At(eye) == 0)
                        TryAdd(position, from, to, color, ref sink, capturesOnly);
                }
                break;

            case PieceType.Horse:
                foreach (var (delta, leg) in HorseJumps)
                    if (OnBoard[from + leg] && position.At(from + leg) == 0)
                        TryAdd(position, from, from + delta, color, ref sink, capturesOnly);
                break;

            case PieceType.Chariot:
                foreach (int d in Orthogonal)
                    for (int to = from + d; OnBoard[to]; to += d)
                    {
                        TryAdd(position, from, to, color, ref sink, capturesOnly);
                        if (position.At(to) != 0) break;
                    }
                break;

            case PieceType.Cannon:
                foreach (int d in Orthogonal)
                {
                    int to = from + d;
                    for (; OnBoard[to] && position.At(to) == 0; to += d)   // 不吃子：路徑全空
                        if (!capturesOnly) sink.Add(from, to);
                    if (!OnBoard[to]) continue;
                    for (to += d; OnBoard[to] && position.At(to) == 0; to += d) { } // 越過炮架找目標
                    if (OnBoard[to] && ColorOf(position.At(to)) != color) sink.Add(from, to);
                }
                break;

            case PieceType.Soldier:
                TryAdd(position, from, from + Forward(color), color, ref sink, capturesOnly);
                if (!OwnSide(from, color))
                {
                    TryAdd(position, from, from + Left, color, ref sink, capturesOnly);
                    TryAdd(position, from, from + Right, color, ref sink, capturesOnly);
                }
                break;
        }
    }

    // ──────────────────────── 將軍判定 ────────────────────────

    /// <summary>color 方的將帥是否正被攻擊（含將帥照面）。由將帥位置反向偵測。</summary>
    public static bool InCheck(XiangqiPosition position, int color)
    {
        int king = position.KingSquare(color);
        if (king == 0) return false;
        int enemy = color ^ 1;
        int chariot = Code(PieceType.Chariot, enemy), cannon = Code(PieceType.Cannon, enemy),
            horse = Code(PieceType.Horse, enemy), soldier = Code(PieceType.Soldier, enemy),
            general = Code(PieceType.General, enemy);

        // 直線：第一顆是車（直向另含照面的將帥），第二顆是炮
        foreach (int d in Orthogonal)
        {
            int sq = king + d;
            while (OnBoard[sq] && position.At(sq) == 0) sq += d;
            if (!OnBoard[sq]) continue;
            int first = position.At(sq);
            if (first == chariot || (first == general && d is Up or Down)) return true;

            sq += d;
            while (OnBoard[sq] && position.At(sq) == 0) sq += d;
            if (OnBoard[sq] && position.At(sq) == cannon) return true;
        }

        // 馬：從將帥位置反推馬的起點，馬腿是相對於「馬」的位置
        foreach (var (delta, leg) in HorseJumps)
        {
            int from = king - delta;
            if (OnBoard[from] && position.At(from) == horse && position.At(from + leg) == 0) return true;
        }

        // 兵卒：正前方一步，或過河後的左右一步
        int behind = king - Forward(enemy);
        if (OnBoard[behind] && position.At(behind) == soldier) return true;
        foreach (int d in new[] { Left, Right })
        {
            int sq = king + d;
            if (OnBoard[sq] && position.At(sq) == soldier && !OwnSide(sq, enemy)) return true;
        }
        return false;
    }

    // ──────────────────────── 驗證用 ────────────────────────

    /// <summary>葉節點數（perft），用來驗證著法產生器。</summary>
    public static long Perft(XiangqiPosition position, int depth)
    {
        if (depth == 0) return 1;
        var moves = LegalMoves(position);
        if (depth == 1) return moves.Count;
        long nodes = 0;
        foreach (var move in moves)
        {
            int captured = position.Make(move);
            nodes += Perft(position, depth - 1);
            position.Unmake(move, captured);
        }
        return nodes;
    }
}
