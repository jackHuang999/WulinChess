using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Skills;

namespace WulinChess.Api.Services;

/// <summary>
/// 絕技暗棋規則。基本棋步沿用標準暗棋（委派給 <see cref="GameLogicService"/>，標準暗棋的行為不受影響），
/// 在其上疊加：持續型絕技對吃子的限制（郭靖、虛竹）、鰲拜的自爆、每手後的效果結算與困斃處理。
/// 絕技的發動本身由 <see cref="SkillEngine.Use"/> 處理（不佔手）。
/// </summary>
public sealed class SkillDarkLogicService : IGameLogicService
{
    private readonly GameLogicService _dark;

    public SkillDarkLogicService(GameLogicService dark) => _dark = dark;

    public GameVariant Variant => GameVariant.DarkSkill;

    public Piece?[,] CreateBoard() => _dark.CreateBoard();

    /// <summary>每次開局（含再戰、賽事重打）都重建絕技狀態。</summary>
    public void StartGame(GameRoom room)
    {
        _dark.StartGame(room);
        room.Skill = new SkillState { SuccessRate = room.SkillSuccessRate };
    }

    public (bool IsValid, string? ErrorMsg) ValidateFlip(GameRoom room, string connectionId, int row, int col)
    {
        var basic = _dark.ValidateFlip(room, connectionId, row, col);
        if (basic.IsValid && room.Skill?.Step is { Kind: StepKind.BonusMove })
            return (false, "請讓剛吃子的棋子再走一步，或按「略過」");
        return basic;
    }

    public FlipResultDto ExecuteFlip(GameRoom room, int row, int col)
    {
        int seat = SkillEngine.SeatOf(room, room.CurrentTurnConnectionId!);
        var skill = room.Skill!;

        // 周伯通「左右互搏」：第一枚翻完不換手，接著可再翻一枚（或略過）
        bool first = skill.Pending is { Kind: PendingKind.Zhoubotong } p && p.Seat == seat && skill.Step == null
            && SkillBoard.Pieces(room.Board).Count(t => t.Piece.IsFaceDown) >= 2;
        var result = _dark.ExecuteFlip(room, row, col, keepTurn: first);
        if (first)
        {
            skill.Pending = null;
            skill.Step = new SkillStep(StepKind.SecondFlip, seat, null);
            return result;
        }

        var (removed, winner) = Settle(room, seat, result.WinnerId);
        return result with { Removed = removed, WinnerId = winner };
    }

    public (bool IsValid, string? ErrorMsg) ValidateMove(GameRoom room, string connectionId, int fromRow, int fromCol, int toRow, int toCol)
    {
        var basic = _dark.ValidateMove(room, connectionId, fromRow, fromCol, toRow, toCol);
        var skill = room.Skill;
        if (skill == null) return basic;
        var board = room.Board;
        if (fromRow < 0 || toRow < 0 || fromCol < 0 || toCol < 0 ||
            fromRow >= board.GetLength(0) || toRow >= board.GetLength(0) || fromCol >= board.GetLength(1) || toCol >= board.GetLength(1))
            return basic;

        int seat = SkillEngine.SeatOf(room, connectionId);
        bool valid = basic.IsValid;
        string? error = basic.ErrorMsg;

        if (skill.Step is { } step && step.Seat == seat)
        {
            if (step.Kind == StepKind.SecondFlip) return (false, "請再翻一枚暗子，或按「略過」");
            // 東方不敗：只能讓剛吃子的那枚棋子再走一步到空格
            if (step.Piece == null || !SkillMoves.IsBonusStep(room, step.Piece, fromRow, fromCol, toRow, toCol))
                return (false, "只能讓剛吃子的棋子再走一步到空格，或按「略過」");
            valid = true;
            error = null;
        }
        else if (!valid && room.CurrentTurnConnectionId == connectionId && skill.Pending is { } pending && pending.Seat == seat)
        {
            var piece = board[fromRow, fromCol];
            if (piece is { IsFaceDown: false } && piece.Color == room.Players[seat].Color &&
                (pending.Piece == null || ReferenceEquals(pending.Piece, piece)) &&
                SkillMoves.IsExtra(room, pending.Kind, fromRow, fromCol, toRow, toCol))
                valid = true;
        }
        if (!valid) return (false, error);
        if (skill.Effects.Count == 0) return (true, null);

        var from = board[fromRow, fromCol]!;
        var to = board[toRow, toCol];
        if (skill.Effects.Any(e => e.Kind == SkillEffectKind.Freeze && ReferenceEquals(e.Target, from)))
            return (false, "被「以靜制動」定住，這枚棋子暫時不能移動");
        if (to == null) return (true, null);

        if (skill.Effects.Any(e => e.Kind == SkillEffectKind.Truce))
            return (false, "「佛門止戈」期間，雙方都不能吃子");
        if (skill.Effects.Any(e => e.Kind == SkillEffectKind.NoCapture && ReferenceEquals(e.Target, from)))
            return (false, "受「生死符」所制，這枚棋子暫時不能吃子");
        // 將／帥識破「死守襄陽」
        if (from.Type != PieceType.General &&
            skill.Effects.Any(e => e.Kind == SkillEffectKind.Protect && ReferenceEquals(e.Target, to)))
            return (false, "受「死守襄陽」保護，暫時吃不到這枚棋子");
        return (true, null);
    }

    public MoveResultDto ExecuteMove(GameRoom room, int fromRow, int fromCol, int toRow, int toCol)
    {
        int seat = SkillEngine.SeatOf(room, room.CurrentTurnConnectionId!);
        var skill = room.Skill!;
        var mover = room.Board[fromRow, fromCol]!;
        var target = room.Board[toRow, toCol];

        // 鰲拜「玉石俱焚」：非將／帥的棋子吃了被標記的棋子，自己也跟著移出棋盤
        bool detonate = target != null && mover.Type != PieceType.General &&
            skill.Effects.Any(e => e.Kind == SkillEffectKind.Detonate && e.CasterSeat != seat && ReferenceEquals(e.Target, target));

        // 東方不敗「葵花神速」：這一手吃了子，同一枚棋子可再走一步（先不換手）
        bool bonusStart = target != null && !detonate && skill.Step == null &&
            skill.Pending is { Kind: PendingKind.Dongfang } p && p.Seat == seat;

        // 陳近南「天地會援軍」要用：記下被吃掉的兵／卒
        if (target is { Type: PieceType.Soldier })
        {
            int owner = room.Players.FindIndex(pl => pl.Color == target.Color);
            if (owner >= 0) skill.CapturedSoldiers[owner]++;
        }

        var result = _dark.ExecuteMove(room, fromRow, fromCol, toRow, toCol,
            detonate ? r => r.Board[toRow, toCol] = null : null, keepTurn: bonusStart);
        if (detonate) result = result with { Detonated = true };

        // 雙方同時全滅判和
        if (detonate && SkillBoard.Count(room.Board) == 0)
        {
            room.WinnerId = "draw";
            result = result with { WinnerId = "draw" };
        }

        if (bonusStart && result.WinnerId == null)
        {
            skill.Pending = null;
            if (HasEmptyNeighbour(room, toRow, toCol))
            {
                skill.Step = new SkillStep(StepKind.BonusMove, seat, mover);
                return result;   // 沒換手：同一玩家接著再走一步（或略過）
            }
            var passed = _dark.PassTurn(room);   // 沒有空格可走，這手到此為止
            result = result with { NextTurnConnectionId = room.CurrentTurnConnectionId!, WinnerId = passed };
        }

        var (removed, winner) = Settle(room, seat, result.WinnerId);
        return result with { Removed = removed, WinnerId = winner };
    }

    /// <summary>略過額外一步（周伯通第二翻、東方不敗再走一步）：這手到此結束，換手。</summary>
    public (string? Error, string? WinnerId, List<CellRef>? Removed) SkipStep(GameRoom room, string connectionId)
    {
        var skill = room.Skill;
        int seat = SkillEngine.SeatOf(room, connectionId);
        if (skill?.Step == null || skill.Step.Seat != seat || room.CurrentTurnConnectionId != connectionId)
            return ("現在沒有可以略過的步驟", null, null);
        var passed = _dark.PassTurn(room);
        var (removed, winner) = Settle(room, seat, passed);
        return (null, winner, removed);
    }

    private static bool HasEmptyNeighbour(GameRoom room, int r, int c) =>
        new[] { (-1, 0), (1, 0), (0, -1), (0, 1) }.Any(d =>
            r + d.Item1 >= 0 && c + d.Item2 >= 0 && r + d.Item1 < room.Board.GetLength(0) && c + d.Item2 < room.Board.GetLength(1)
            && room.Board[r + d.Item1, c + d.Item2] == null);

    public string? CheckWinner(GameRoom room) => _dark.CheckWinner(room);

    // ──────────────────────── 每手之後 ────────────────────────

    /// <summary>
    /// 一手結束：累計手數、效果倒數（蛇毒歸零的棋子消失，可能因此分出勝負）；
    /// 若下一手方因對手的絕技效果無子可動，解除效果而不判負。回傳因絕技消失的格子與（可能更新的）勝負。
    /// </summary>
    private (List<CellRef>? Removed, string? Winner) Settle(GameRoom room, int seat, string? winnerId)
    {
        var removed = SkillEngine.AfterTurn(room, seat);
        var winner = winnerId;
        if (winner == null && removed.Count > 0 && _dark.CheckWinner(room) is { } w)
        {
            room.WinnerId = w;
            winner = w;
        }
        if (winner == null && room.Skill is { Effects.Count: > 0 } skill &&
            room.CurrentTurnConnectionId is { } next && !HasEffectiveMove(room, next))
            skill.Effects.Clear();
        return (removed.Count > 0 ? removed : null, winner);
    }

    /// <summary>考慮絕技效果後，該玩家是否至少有一個合法動作（有暗子可翻、或某棋子能合法走動）。</summary>
    public bool HasEffectiveMove(GameRoom room, string connectionId)
    {
        if (SkillBoard.Pieces(room.Board).Any(t => t.Piece.IsFaceDown)) return true;
        var color = room.Players.FirstOrDefault(p => p.ConnectionId == connectionId)?.Color;
        if (color == null) return true;
        foreach (var (r, c, p) in SkillBoard.Pieces(room.Board))
        {
            if (p.Color != color) continue;
            for (int tr = 0; tr < room.Board.GetLength(0); tr++)
                for (int tc = 0; tc < room.Board.GetLength(1); tc++)
                    if (ValidateMove(room, connectionId, r, c, tr, tc).IsValid) return true;
        }
        return false;
    }
}
