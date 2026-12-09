using System.Collections.Concurrent;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services;

/// <summary>
/// 暗棋殘局表：盤面全部翻開且棋子不超過 <see cref="MaxPieces"/> 顆時，以逆向分析算出每個局面的勝、敗、和。
/// 表在第一次用到時現場計算（4 子約 0.1 秒、1 MB），電腦版與 Android 版相同。
/// 「距離」是到下一次吃子或困死對方的手數，超過 <see cref="GameEventService.AiIdleDrawLimit"/> 視為和局。
/// 棋子代碼與 <see cref="HardAiSearch"/> 相同：PieceType + (黑方 ? 8 : 0)。
/// </summary>
public static class DarkEndgame
{
    public const int MaxPieces = 4;

    /// <summary>以輪走方視角。</summary>
    public enum Outcome : byte { Draw = 0, Win = 1, Loss = 2 }

    private const int Limit = GameEventService.AiIdleDrawLimit;
    private const int Cannon = (int)PieceType.Cannon;
    private const byte NeverLoses = byte.MaxValue;
    /// <summary>快取的表數上限（最大的表約 1 MB），超過就整批丟掉重算。</summary>
    private const int CacheLimit = 64;

    private sealed record Table(byte[] Outcomes, byte[] Distances);

    private static readonly ConcurrentDictionary<string, Table> Cache = new();

    private static readonly (int Dr, int Dc)[] Directions = { (-1, 0), (1, 0), (0, -1), (0, 1) };

    private static readonly int[][] Neighbours = Enumerable.Range(0, 32)
        .Select(i => Directions
            .Select(d => (Row: i / 8 + d.Dr, Col: i % 8 + d.Dc))
            .Where(p => p.Row is >= 0 and < 4 && p.Col is >= 0 and < 8)
            .Select(p => p.Row * 8 + p.Col)
            .ToArray())
        .ToArray();

    // ──────────────────────── 對外入口 ────────────────────────

    /// <summary>
    /// 替 color 方查表。有必勝走法時回傳最快取得進展的那一步；注定落敗時回傳撐最久的一步；
    /// 否則回傳不會輸的著法集合（from | to &lt;&lt; 5），交給一般搜尋挑選。不適用殘局表時兩者皆 null。
    /// </summary>
    public static (AiAction? Move, HashSet<int>? Allowed) Consult(GameRoom room, PieceColor color)
    {
        if (Pieces(room.Board) is not { } pieces) return (null, null);

        int side = color == PieceColor.Red ? 0 : 1;
        // 賽事的真人對局沒有自動和局，不受已走步數限制
        bool autoDraw = room.TournamentId == null || !room.Players.Any(p => p.IsHuman);
        int remaining = autoDraw ? Limit - room.IdleMoveCount : Limit;

        var board = Occupancy(pieces);
        var moves = new List<(int From, int To)>();
        int win = -1, winDistance = int.MaxValue, loss = -1, lossDistance = -1;
        var safe = new HashSet<int>();

        for (int i = 0; i < pieces.Length; i++)
        {
            if (SideOf(pieces[i].Code) != side) continue;
            int from = pieces[i].Square;
            moves.Clear();
            AddMoves(board, pieces.Select(p => p.Code).ToArray(), i, from, moves);

            foreach (var (_, to) in moves)
            {
                bool capture = board[to] >= 0;
                var next = pieces.Where(p => p.Square != to && p.Square != from)
                    .Append((Square: to, pieces[i].Code))
                    .ToArray();

                Outcome mine;
                int distance = 1;
                if (next.All(p => SideOf(p.Code) == side)) mine = Outcome.Win;
                else
                {
                    var (theirs, theirDistance) = Lookup(next, 1 - side);
                    mine = theirs switch { Outcome.Win => Outcome.Loss, Outcome.Loss => Outcome.Win, _ => Outcome.Draw };
                    if (!capture)
                    {
                        distance = theirDistance + 1;
                        if (mine != Outcome.Draw && distance > remaining) mine = Outcome.Draw;
                    }
                }

                int move = from | (to << 5);
                if (mine == Outcome.Draw) safe.Add(move);
                else if (mine == Outcome.Win && distance < winDistance) (win, winDistance) = (move, distance);
                else if (mine == Outcome.Loss && distance > lossDistance) (loss, lossDistance) = (move, distance);
            }
        }

        if (win >= 0) return (ToAction(win), null);
        if (safe.Count > 0) return (null, safe);
        return (loss >= 0 ? ToAction(loss) : null, null);

        AiAction ToAction(int move)
        {
            int from = move & 31, to = move >> 5;
            return new AiAction(AiActionType.Move, from / 8, from % 8, to / 8, to % 8, IsCapture: board[to] >= 0);
        }
    }

    /// <summary>目前局面由 sideToMove 走時的結果（假設剛吃過子，步數從零起算）；不適用殘局表時為 null。</summary>
    public static (Outcome Outcome, int Distance)? Probe(Piece?[,] board, PieceColor sideToMove)
    {
        if (Pieces(board) is not { } pieces) return null;
        int side = sideToMove == PieceColor.Red ? 0 : 1;
        if (pieces.All(p => SideOf(p.Code) != side)) return (Outcome.Loss, 0);
        if (pieces.All(p => SideOf(p.Code) == side)) return (Outcome.Win, 0);
        return Lookup(pieces, side);
    }

    /// <summary>盤上棋子；有暗子或超過 <see cref="MaxPieces"/> 顆時為 null。</summary>
    private static (int Square, int Code)[]? Pieces(Piece?[,] board)
    {
        var pieces = new List<(int Square, int Code)>(MaxPieces + 1);
        for (int i = 0; i < 32; i++)
        {
            if (board[i / 8, i % 8] is not { } piece) continue;
            if (piece.IsFaceDown || pieces.Count == MaxPieces) return null;
            pieces.Add((i, (int)piece.Type + (piece.Color == PieceColor.Black ? 8 : 0)));
        }
        return pieces.ToArray();
    }

    // ──────────────────────── 查表與索引 ────────────────────────

    /// <summary>雙方都至少有一子時查表。</summary>
    private static (Outcome, int) Lookup((int Square, int Code)[] pieces, int side)
    {
        var sorted = pieces.OrderBy(p => p.Code).ToArray();
        var table = GetTable(sorted.Select(p => p.Code).ToArray());
        int index = IndexOf(sorted.Select(p => p.Square).ToArray(), side);
        return ((Outcome)table.Outcomes[index], table.Distances[index]);
    }

    private static Table GetTable(int[] material)
    {
        string key = string.Join(',', material);
        if (Cache.TryGetValue(key, out var cached)) return cached;
        var table = Build(material);
        if (Cache.Count >= CacheLimit) Cache.Clear();
        Cache[key] = table;
        return table;
    }

    /// <summary>以左右、上下鏡射把第一顆子固定在左上象限，表的大小縮為四分之一。</summary>
    private static int IndexOf(ReadOnlySpan<int> squares, int side)
    {
        bool flipRow = squares[0] / 8 >= 2, flipCol = squares[0] % 8 >= 4;
        int index = 0;
        for (int i = 0; i < squares.Length; i++)
        {
            int row = flipRow ? 3 - squares[i] / 8 : squares[i] / 8;
            int col = flipCol ? 7 - squares[i] % 8 : squares[i] % 8;
            index = i == 0 ? row * 4 + col : index * 32 + row * 8 + col;
        }
        return index * 2 + side;
    }

    /// <summary>索引還原成各子位置與佔位表；兩子重疊的索引回傳 false。</summary>
    private static bool Decode(int index, Span<int> squares, int[] board, out int side)
    {
        side = index & 1;
        index >>= 1;
        for (int i = squares.Length - 1; i > 0; i--)
        {
            squares[i] = index & 31;
            index >>= 5;
        }
        squares[0] = index / 4 * 8 + index % 4;

        Array.Fill(board, -1);
        for (int i = 0; i < squares.Length; i++)
        {
            if (board[squares[i]] >= 0) return false;
            board[squares[i]] = i;
        }
        return true;
    }

    private static int[] Occupancy((int Square, int Code)[] pieces)
    {
        var board = new int[32];
        Array.Fill(board, -1);
        for (int i = 0; i < pieces.Length; i++) board[pieces[i].Square] = i;
        return board;
    }

    // ──────────────────────── 走法（與 GameLogicService 規則一致） ────────────────────────

    private static int SideOf(int code) => code >= 8 ? 1 : 0;

    private static bool CanCapture(int attacker, int defender)
    {
        int a = attacker & 7, d = defender & 7;
        if (a == (int)PieceType.Soldier && d == (int)PieceType.General) return true;
        if (a == (int)PieceType.General && d == (int)PieceType.Soldier) return false;
        return a <= d;
    }

    /// <summary>board[格] 為棋子序號或 -1；列出序號 piece 的所有著法。</summary>
    private static void AddMoves(int[] board, int[] codes, int piece, int from, List<(int From, int To)> moves)
    {
        int code = codes[piece], side = SideOf(code);
        bool cannon = (code & 7) == Cannon;

        foreach (int to in Neighbours[from])
        {
            int other = board[to];
            if (other < 0) moves.Add((from, to));
            else if (!cannon && SideOf(codes[other]) != side && CanCapture(code, codes[other])) moves.Add((from, to));
        }
        if (!cannon) return;

        foreach (var (dr, dc) in Directions)
        {
            int seen = 0;
            for (int r = from / 8 + dr, c = from % 8 + dc; r is >= 0 and < 4 && c is >= 0 and < 8; r += dr, c += dc)
            {
                int other = board[r * 8 + c];
                if (other < 0 || ++seen < 2) continue;
                if (SideOf(codes[other]) != side) moves.Add((from, r * 8 + c));
                break;
            }
        }
    }

    /// <summary>雙方都不可能吃到子（<see cref="GameLogicService"/> 會直接判和）。</summary>
    private static bool IsDead(int[] material)
    {
        foreach (int attacker in material)
            foreach (int defender in material)
            {
                if (SideOf(attacker) == SideOf(defender)) continue;
                if ((attacker & 7) == Cannon ? material.Length >= 3 : CanCapture(attacker, defender)) return false;
            }
        return true;
    }

    // ──────────────────────── 建表：逆向分析 ────────────────────────

    /// <param name="material">由小到大排序的棋子代碼，雙方至少各一子。</param>
    private static Table Build(int[] material)
    {
        int count = material.Length;

        // 吃掉任一子後的子表；null 代表吃掉後對方沒有棋子
        var children = new Table?[count];
        for (int i = 0; i < count; i++)
        {
            var rest = material.Where((_, j) => j != i).ToArray();
            if (rest.Any(c => SideOf(c) == 0) && rest.Any(c => SideOf(c) == 1)) children[i] = GetTable(rest);
        }

        int size = 8 * (1 << (5 * (count - 1))) * 2;
        var outcomes = new byte[size];
        var distances = new byte[size];
        var pending = new byte[size];   // 還沒確認對方必勝的安靜著法數
        var layers = Enumerable.Range(0, Limit + 1).Select(_ => new List<int>()).ToArray();
        bool dead = IsDead(material);

        var board = new int[32];
        var squares = new int[count];
        var moved = new int[count];
        var rest2 = new int[count - 1];
        var moves = new List<(int From, int To)>();

        void Resolve(int index, Outcome outcome, int distance)
        {
            outcomes[index] = (byte)outcome;
            distances[index] = (byte)distance;
            layers[distance].Add(index);
        }

        // 第一輪：困死，以及靠吃子就能決定的局面
        for (int index = 0; index < size; index++)
        {
            if (!Decode(index, squares, board, out int side)) continue;

            int quiet = 0, captures = 0;
            bool winningCapture = false, drawingCapture = false;
            for (int i = 0; i < count; i++)
            {
                if (SideOf(material[i]) != side) continue;
                moves.Clear();
                AddMoves(board, material, i, squares[i], moves);
                foreach (var (_, to) in moves)
                {
                    int victim = board[to];
                    if (victim < 0) { quiet++; continue; }

                    captures++;
                    if (children[victim] is not { } child) { winningCapture = true; continue; }
                    squares.CopyTo(moved, 0);
                    moved[i] = to;
                    for (int a = 0, b = 0; a < count; a++)
                        if (a != victim) rest2[b++] = moved[a];
                    var reply = (Outcome)child.Outcomes[IndexOf(rest2, 1 - side)];
                    if (reply == Outcome.Loss) winningCapture = true;
                    else if (reply == Outcome.Draw) drawingCapture = true;
                }
            }

            if (quiet + captures == 0) Resolve(index, Outcome.Loss, 0);
            else if (dead) pending[index] = NeverLoses;
            else if (winningCapture) Resolve(index, Outcome.Win, 1);
            else if (drawingCapture) pending[index] = NeverLoses;
            else if (quiet == 0) Resolve(index, Outcome.Loss, 1);
            else pending[index] = (byte)quiet;
        }

        if (!dead)
        {
            // 由已確定的局面往回推：安靜著法可逆（走一格到空位），距離逐層加一
            for (int distance = 0; distance < Limit; distance++)
                foreach (int index in layers[distance])
                {
                    Decode(index, squares, board, out int side);
                    int mover = 1 - side;
                    bool lost = outcomes[index] == (byte)Outcome.Loss;
                    for (int i = 0; i < count; i++)
                    {
                        if (SideOf(material[i]) != mover) continue;
                        foreach (int from in Neighbours[squares[i]])
                        {
                            if (board[from] >= 0) continue;
                            squares.CopyTo(moved, 0);
                            moved[i] = from;
                            int previous = IndexOf(moved, mover);
                            if (outcomes[previous] != (byte)Outcome.Draw) continue;
                            if (lost) Resolve(previous, Outcome.Win, distance + 1);
                            else if (pending[previous] != NeverLoses && --pending[previous] == 0)
                                Resolve(previous, Outcome.Loss, distance + 1);
                        }
                    }
                }
        }

        return new Table(outcomes, distances);
    }
}
