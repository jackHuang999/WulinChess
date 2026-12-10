using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Skills;

/// <summary>絕技共用的盤面查詢。</summary>
public static class SkillBoard
{
    public static IEnumerable<(int Row, int Col, Piece Piece)> Pieces(Piece?[,] board)
    {
        for (int r = 0; r < board.GetLength(0); r++)
            for (int c = 0; c < board.GetLength(1); c++)
                if (board[r, c] is { } p) yield return (r, c, p);
    }

    public static int Count(Piece?[,] board) => Pieces(board).Count();

    public static (int Row, int Col)? Find(Piece?[,] board, Piece piece)
    {
        foreach (var (r, c, p) in Pieces(board))
            if (ReferenceEquals(p, piece)) return (r, c);
        return null;
    }

    /// <summary>座位的棋子顏色；尚未翻過牌（顏色未定）時為 null。</summary>
    public static PieceColor? ColorOf(GameRoom room, int seat) => room.Players[seat].Color;

    /// <summary>已翻開、不是將／帥的棋子（絕技可指定的對象）。</summary>
    public static bool IsTargetable(Piece p) => !p.IsFaceDown && p.Type != PieceType.General;

    public static IEnumerable<(int Row, int Col, Piece Piece)> Targetable(GameRoom room, int seat, bool own)
    {
        var mine = ColorOf(room, seat);
        if (mine == null) yield break;
        foreach (var t in Pieces(room.Board))
            if (IsTargetable(t.Piece) && (t.Piece.Color == mine) == own) yield return t;
    }

    public static Piece? At(GameRoom room, CellRef cell) =>
        cell.Row >= 0 && cell.Row < room.Board.GetLength(0) && cell.Col >= 0 && cell.Col < room.Board.GetLength(1)
            ? room.Board[cell.Row, cell.Col] : null;

    /// <summary>單一目標的通用驗證：格數正確、不重複、都在候選格內。</summary>
    public static string? ValidateTargets(ISkill skill, GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        if (targets.Count != skill.TargetCount(room)) return $"需要選 {skill.TargetCount(room)} 個目標";
        if (targets.Distinct().Count() != targets.Count) return "目標不能重複";
        var ok = skill.Candidates(room, seat);
        return targets.All(ok.Contains) ? null : "這不是可選的目標";
    }

    public static void Swap(Piece?[,] board, CellRef a, CellRef b) =>
        (board[a.Row, a.Col], board[b.Row, b.Col]) = (board[b.Row, b.Col], board[a.Row, a.Col]);
}
