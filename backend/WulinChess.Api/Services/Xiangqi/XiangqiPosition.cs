using System.Text;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Xiangqi;

/// <summary>
/// 象棋局面：棋子配置、輪走方與 Zobrist 雜湊，可走子與還原。座標 row 0～9（0 為黑方底線）、col 0～8。
/// 內部是 16×16 的一維陣列（四周留白，出界查表即可）；棋子代碼 = PieceType + (黑方 ? 8 : 0)，0 為空點。
/// </summary>
public sealed class XiangqiPosition
{
    public const int Rows = 10, Cols = 9;
    public const int Red = 0, Black = 1;
    public const string StartFen = "rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - 0 1";

    // FEN 字母，索引即 PieceType（1～7）
    private const string FenLetters = " kabrncp";

    private static readonly ulong[][] ZobristPiece;
    private static readonly ulong ZobristBlackToMove;
    internal static readonly bool[] OnBoard = new bool[256];

    static XiangqiPosition()
    {
        var rng = new Random(20261203);   // 固定種子：同一局面在每次執行都得到相同雜湊（開局庫需要）
        ulong Next()
        {
            Span<byte> bytes = stackalloc byte[8];
            rng.NextBytes(bytes);
            return BitConverter.ToUInt64(bytes);
        }

        ZobristPiece = new ulong[16][];
        for (int code = 0; code < 16; code++)
        {
            ZobristPiece[code] = new ulong[256];
            for (int sq = 0; sq < 256; sq++) ZobristPiece[code][sq] = Next();
        }
        ZobristBlackToMove = Next();

        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                OnBoard[Square(r, c)] = true;
    }

    private readonly byte[] _cells = new byte[256];
    private readonly int[] _kings = new int[2];   // 0 表示該方沒有將帥（只會出現在不完整的測試局面）

    // 棋子清單：每方佔用的位置（順序不固定）與各位置在清單中的索引，走子時增量維護
    private const int ListCapacity = 90;
    private readonly int[] _squares = new int[2 * ListCapacity];
    private readonly int[] _counts = new int[2];
    private readonly int[] _slots = new int[256];

    public int SideToMove { get; private set; }
    public ulong Hash { get; private set; }

    private XiangqiPosition() { }

    public static int Square(int row, int col) => ((row + 3) << 4) | (col + 3);
    public static int RowOf(int square) => (square >> 4) - 3;
    public static int ColOf(int square) => (square & 15) - 3;

    public static int Code(PieceType type, int color) => (int)type | (color << 3);
    public static PieceType TypeOf(int code) => (PieceType)(code & 7);
    public static int ColorOf(int code) => code >> 3;

    public static int SideOf(PieceColor color) => color == PieceColor.Red ? Red : Black;

    /// <summary>該內部座標上的棋子代碼（0 為空點或界外）。</summary>
    public int At(int square) => _cells[square];
    public int KingSquare(int color) => _kings[color];
    /// <summary>該方所有棋子所在位置；走子後內容與順序可能改變。</summary>
    public ReadOnlySpan<int> PiecesOf(int color) => new(_squares, color * ListCapacity, _counts[color]);

    private void Place(int square, int code)
    {
        _cells[square] = (byte)code;
        Hash ^= ZobristPiece[code][square];
        int color = ColorOf(code);
        _slots[square] = _counts[color];
        _squares[color * ListCapacity + _counts[color]++] = square;
        if (TypeOf(code) == PieceType.General) _kings[ColorOf(code)] = square;
    }

    private void Remove(int square)
    {
        int code = _cells[square];
        _cells[square] = 0;
        Hash ^= ZobristPiece[code][square];
        int color = ColorOf(code), last = _squares[color * ListCapacity + --_counts[color]];
        _squares[color * ListCapacity + _slots[square]] = last;
        _slots[last] = _slots[square];
        if (TypeOf(code) == PieceType.General) _kings[ColorOf(code)] = 0;
    }

    /// <summary>走子（不檢查合法性）；回傳被吃的棋子代碼，供 <see cref="Unmake"/> 還原。</summary>
    public int Make(XiangqiMove move)
    {
        int piece = _cells[move.From], captured = _cells[move.To];
        if (captured != 0) Remove(move.To);
        Remove(move.From);
        Place(move.To, piece);
        PassTurn();
        return captured;
    }

    public void Unmake(XiangqiMove move, int captured)
    {
        PassTurn();
        int piece = _cells[move.To];
        Remove(move.To);
        Place(move.From, piece);
        if (captured != 0) Place(move.To, captured);
    }

    /// <summary>只交換輪走方（判定威脅用）；呼叫兩次即還原。</summary>
    internal void PassTurn()
    {
        SideToMove ^= 1;
        Hash ^= ZobristBlackToMove;
    }

    // ──────────────────────── 與盤面、FEN 互轉 ────────────────────────

    /// <summary>由房間盤面建立局面（複製一份，不會回寫）。</summary>
    public static XiangqiPosition FromBoard(Piece?[,] board, int sideToMove)
    {
        if (board.GetLength(0) != Rows || board.GetLength(1) != Cols)
            throw new ArgumentException("不是象棋盤面", nameof(board));

        var position = new XiangqiPosition();
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                if (board[r, c] is { } p)
                    position.Place(Square(r, c), Code(p.Type, SideOf(p.Color)));
        if (sideToMove == Black) position.PassTurn();
        return position;
    }

    public Piece?[,] ToBoard()
    {
        var board = new Piece?[Rows, Cols];
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                int code = _cells[Square(r, c)];
                if (code != 0)
                    board[r, c] = new Piece
                    {
                        Type = TypeOf(code),
                        Color = ColorOf(code) == Red ? PieceColor.Red : PieceColor.Black,
                        IsFaceDown = false,
                    };
            }
        return board;
    }

    /// <summary>讀取 FEN（只用到棋子配置與輪走方；大寫為紅方，象可寫 b 或 e，馬可寫 n 或 h）。</summary>
    public static XiangqiPosition FromFen(string fen)
    {
        var fields = fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var ranks = fields.Length > 0 ? fields[0].Split('/') : Array.Empty<string>();
        if (ranks.Length != Rows) throw new FormatException($"FEN 必須有 {Rows} 條橫線：{fen}");

        var position = new XiangqiPosition();
        for (int r = 0; r < Rows; r++)
        {
            int c = 0;
            foreach (char ch in ranks[r])
            {
                if (char.IsAsciiDigit(ch)) { c += ch - '0'; continue; }
                char letter = char.ToLowerInvariant(ch) switch { 'e' => 'b', 'h' => 'n', var other => other };
                int type = FenLetters.IndexOf(letter);
                if (type <= 0 || c >= Cols) throw new FormatException($"FEN 無法解析：{fen}");
                position.Place(Square(r, c++), Code((PieceType)type, char.IsUpper(ch) ? Red : Black));
            }
            if (c != Cols) throw new FormatException($"FEN 第 {r + 1} 條橫線長度不是 {Cols}：{fen}");
        }
        if (fields.Length > 1 && fields[1] == "b") position.PassTurn();
        return position;
    }

    public string ToFen()
    {
        var sb = new StringBuilder();
        for (int r = 0; r < Rows; r++)
        {
            int empty = 0;
            for (int c = 0; c < Cols; c++)
            {
                int code = _cells[Square(r, c)];
                if (code == 0) { empty++; continue; }
                if (empty > 0) { sb.Append(empty); empty = 0; }
                char letter = FenLetters[code & 7];
                sb.Append(ColorOf(code) == Red ? char.ToUpperInvariant(letter) : letter);
            }
            if (empty > 0) sb.Append(empty);
            if (r < Rows - 1) sb.Append('/');
        }
        return sb.Append(SideToMove == Red ? " w - - 0 1" : " b - - 0 1").ToString();
    }
}
