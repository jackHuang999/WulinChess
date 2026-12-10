using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Skills;

/// <summary>「這一手」加強走法的規則（楊過、段譽、令狐沖、風清揚、金輪法王）與額外一步（東方不敗）。</summary>
public static class SkillMoves
{
    private static bool Adjacent(int dr, int dc) => Math.Abs(dr) + Math.Abs(dc) == 1;

    /// <summary>敵方明子、不是將／帥：加強走法吃得到的對象（絕技一律不能吃將帥）。</summary>
    private static bool IsCapturable(Piece attacker, Piece? target) =>
        target is { IsFaceDown: false } && target.Color != attacker.Color && target.Type != PieceType.General;

    /// <summary>
    /// 這個加強走法能不能走（只看加強規則本身，不含一般走法、不含效果限制）。
    /// 一律不適用於砲；起點必須是已翻開的己方棋子（由呼叫端確認）。
    /// </summary>
    public static bool IsExtra(GameRoom room, PendingKind kind, int fr, int fc, int tr, int tc)
    {
        var board = room.Board;
        var piece = board[fr, fc];
        if (piece == null || piece.IsFaceDown) return false;
        if (tr < 0 || tc < 0 || tr >= board.GetLength(0) || tc >= board.GetLength(1)) return false;
        var target = board[tr, tc];
        int dr = tr - fr, dc = tc - fc;
        if (dr == 0 && dc == 0) return false;

        switch (kind)
        {
            case PendingKind.Duanyu:   // 走兩步（可轉彎），只能走到空格；每一步都要走到空格
                if (target != null) return false;
                if ((Math.Abs(dr) == 2 && dc == 0))
                    return board[fr + dr / 2, fc] == null;
                if (dr == 0 && Math.Abs(dc) == 2)
                    return board[fr, fc + dc / 2] == null;
                if (Math.Abs(dr) == 1 && Math.Abs(dc) == 1)
                    return board[fr + dr, fc] == null || board[fr, fc + dc] == null;
                return false;

            case PendingKind.Yangguo:  // 吃大一級的棋子（相鄰）
                if (piece.Type == PieceType.Cannon || !Adjacent(dr, dc)) return false;
                return IsCapturable(piece, target) && GameLogicService.RankOf(target!.Type) == GameLogicService.RankOf(piece.Type) + 1;

            case PendingKind.Linghu:   // 斜走一格，或斜吃相鄰敵子（依等級）
                if (piece.Type == PieceType.Cannon || Math.Abs(dr) != 1 || Math.Abs(dc) != 1) return false;
                if (target == null) return true;
                return IsCapturable(piece, target) && GameLogicService.CanCaptureByRank(piece.Type, target.Type);

            case PendingKind.Fengqingyang:   // 吃前方隔一個空格的敵子（四個方向，依等級）
                if (piece.Type == PieceType.Cannon) return false;
                if (!((Math.Abs(dr) == 2 && dc == 0) || (dr == 0 && Math.Abs(dc) == 2))) return false;
                if (board[fr + dr / 2, fc + dc / 2] != null) return false;
                return IsCapturable(piece, target) && GameLogicService.CanCaptureByRank(piece.Type, target.Type);

            case PendingKind.Jinlun:   // 像砲一樣隔一子吃子（炮架不限敵我、不限明暗），依等級
                if (piece.Type == PieceType.Cannon || (dr != 0 && dc != 0)) return false;
                if (Math.Abs(dr) + Math.Abs(dc) < 2) return false;
                if (CountBetween(board, fr, fc, tr, tc) != 1) return false;
                return IsCapturable(piece, target) && GameLogicService.CanCaptureByRank(piece.Type, target.Type);

            default:
                return false;   // 東方不敗、周伯通沒有加強走法
        }
    }

    /// <summary>東方不敗吃子後的再走一步：同一枚棋子，上下左右一格，只能走到空格。</summary>
    public static bool IsBonusStep(GameRoom room, Piece piece, int fr, int fc, int tr, int tc) =>
        ReferenceEquals(room.Board[fr, fc], piece) && Adjacent(tr - fr, tc - fc)
        && tr >= 0 && tc >= 0 && tr < room.Board.GetLength(0) && tc < room.Board.GetLength(1)
        && room.Board[tr, tc] == null;

    private static int CountBetween(Piece?[,] board, int r1, int c1, int r2, int c2)
    {
        int count = 0;
        if (r1 == r2)
            for (int c = Math.Min(c1, c2) + 1; c < Math.Max(c1, c2); c++) { if (board[r1, c] != null) count++; }
        else
            for (int r = Math.Min(r1, r2) + 1; r < Math.Max(r1, r2); r++) { if (board[r, c1] != null) count++; }
        return count;
    }

    /// <summary>一般走法（非砲）合法：相鄰，空格或依等級吃得到的敵方明子。加強走法只算「新增」的走法，用它排除一般就能走的。</summary>
    public static bool BaseValidSimple(GameRoom room, int fr, int fc, int tr, int tc)
    {
        var piece = room.Board[fr, fc];
        if (piece == null || piece.IsFaceDown || piece.Type == PieceType.Cannon || !Adjacent(tr - fr, tc - fc)) return false;
        var target = room.Board[tr, tc];
        if (target == null) return true;
        return !target.IsFaceDown && target.Color != piece.Color && GameLogicService.CanCaptureByRank(piece.Type, target.Type);
    }

    /// <summary>目前加強或額外一步帶來的新走法（給前端標示）；seat 是行動方。</summary>
    public static List<BoardMoveDto> ExtraMoves(GameRoom room, int seat)
    {
        var list = new List<BoardMoveDto>();
        var skill = room.Skill;
        var color = room.Players[seat].Color;
        if (skill == null || color == null) return list;
        var board = room.Board;

        if (skill.Step is { Kind: StepKind.BonusMove } step && step.Seat == seat && step.Piece != null &&
            SkillBoard.Find(board, step.Piece) is var (br, bc))
        {
            int[] d = { -1, 1 };
            foreach (var x in d)
            {
                if (IsBonusStep(room, step.Piece, br, bc, br + x, bc)) list.Add(new BoardMoveDto(br, bc, br + x, bc));
                if (IsBonusStep(room, step.Piece, br, bc, br, bc + x)) list.Add(new BoardMoveDto(br, bc, br, bc + x));
            }
            return list;
        }

        if (skill.Pending is not { } p || p.Seat != seat || p.Kind is PendingKind.Dongfang or PendingKind.Zhoubotong) return list;
        foreach (var (r, c, piece) in SkillBoard.Pieces(board))
        {
            if (piece.IsFaceDown || piece.Color != color) continue;
            if (p.Piece != null && !ReferenceEquals(p.Piece, piece)) continue;
            for (int tr = 0; tr < board.GetLength(0); tr++)
                for (int tc = 0; tc < board.GetLength(1); tc++)
                    if (IsExtra(room, p.Kind, r, c, tr, tc) && !BaseValidSimple(room, r, c, tr, tc))
                        list.Add(new BoardMoveDto(r, c, tr, tc));
        }
        return list;
    }
}
