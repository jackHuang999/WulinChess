using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Xiangqi;

/// <summary>中文記譜（例：炮二平五、馬８進７）。直線各自從自己右手邊起算，紅方用中文數字、黑方用全形阿拉伯數字。</summary>
public static class XiangqiNotation
{
    private static readonly string[] RedDigits = { "", "一", "二", "三", "四", "五", "六", "七", "八", "九" };
    private static readonly string[] BlackDigits = { "", "１", "２", "３", "４", "５", "６", "７", "８", "９" };

    // 依 PieceType 索引（與前端 piece-labels.ts 一致）
    private static readonly string[] RedNames = { "", "帥", "仕", "相", "俥", "傌", "炮", "兵" };
    private static readonly string[] BlackNames = { "", "將", "士", "象", "車", "馬", "砲", "卒" };

    /// <summary>以走子前的盤面描述這步棋。</summary>
    public static string Describe(Piece?[,] board, int fromRow, int fromCol, int toRow, int toCol)
    {
        var piece = board[fromRow, fromCol] ?? throw new ArgumentException("起點沒有棋子", nameof(board));
        bool red = piece.Color == PieceColor.Red;
        var digits = red ? RedDigits : BlackDigits;
        string name = (red ? RedNames : BlackNames)[(int)piece.Type];
        int File(int col) => red ? 9 - col : col + 1;
        int forward = red ? fromRow - toRow : toRow - fromRow;

        string subject = Subject(board, piece, name, fromRow, fromCol, digits, File);

        if (forward == 0) return $"{subject}平{digits[File(toCol)]}";
        string action = forward > 0 ? "進" : "退";
        bool straight = fromCol == toCol;
        // 直走報步數；馬、象、士斜走報目標直線
        return $"{subject}{action}{digits[straight ? Math.Abs(forward) : File(toCol)]}";
    }

    /// <summary>
    /// 「棋子＋起始直線」；同一直線有多顆同種棋子時改用前、中、後（四顆以上用前二三…後）。
    /// 兩條直線都有成疊的兵時，以直線代替棋子名稱區分（例：前七進一）。
    /// </summary>
    private static string Subject(Piece?[,] board, Piece piece, string name, int row, int col,
        string[] digits, Func<int, int> file)
    {
        bool Same(int r, int c) => board[r, c] is { } p && p.Type == piece.Type && p.Color == piece.Color;
        // 由前（靠近對方）到後
        var rows = Enumerable.Range(0, XiangqiPosition.Rows).Where(r => Same(r, col)).ToList();
        if (piece.Color == PieceColor.Black) rows.Reverse();
        if (rows.Count < 2) return name + digits[file(col)];

        int index = rows.IndexOf(row);
        string order = index == 0 ? "前"
            : index == rows.Count - 1 ? "後"
            : rows.Count == 3 ? "中"
            : digits[index + 1];

        bool anotherStack = piece.Type == PieceType.Soldier && Enumerable.Range(0, XiangqiPosition.Cols)
            .Any(c => c != col && Enumerable.Range(0, XiangqiPosition.Rows).Count(r => Same(r, c)) >= 2);
        return order + (anotherStack ? digits[file(col)] : name);
    }
}
