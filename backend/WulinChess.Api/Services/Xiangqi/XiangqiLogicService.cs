using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services.Xiangqi;

/// <summary>
/// 象棋規則：走子驗證、將死／困斃、重複局面（長將、長捉）、自然限著、子力不足和局與總步數上限。
/// </summary>
public class XiangqiLogicService : IGameLogicService
{
    /// <summary>總步數上限（300 回合），避免對局永不結束。</summary>
    public const int PlyLimit = 600;

    public GameVariant Variant => GameVariant.Xiangqi;

    public Piece?[,] CreateBoard() => XiangqiPosition.FromFen(XiangqiPosition.StartFen).ToBoard();

    /// <summary>先手方執紅（先手由呼叫端隨機決定）。</summary>
    public void StartGame(GameRoom room)
    {
        foreach (var player in room.Players)
            player.Color = player.ConnectionId == room.CurrentTurnConnectionId ? PieceColor.Red : PieceColor.Black;
        room.EndReason = null;
        room.PositionHistory.Clear();
        room.MoveList.Clear();
        room.CheckLineAt.Clear();
        room.PositionHistory.Add(Initial(PositionOf(room)));
    }

    public (bool IsValid, string? ErrorMsg) ValidateFlip(GameRoom room, string connectionId, int row, int col) =>
        (false, "象棋沒有翻牌");

    public FlipResultDto ExecuteFlip(GameRoom room, int row, int col) =>
        throw new NotSupportedException("象棋沒有翻牌");

    public (bool IsValid, string? ErrorMsg) ValidateMove(
        GameRoom room, string connectionId, int fromRow, int fromCol, int toRow, int toCol)
    {
        if (room.CurrentTurnConnectionId != connectionId)
            return (false, "尚未輪到您行動");
        if (!InBounds(fromRow, fromCol) || !InBounds(toRow, toCol))
            return (false, "超出棋盤範圍");

        var piece = room.Board[fromRow, fromCol];
        if (piece == null)
            return (false, "來源棋子無效");
        var player = room.Players.First(p => p.ConnectionId == connectionId);
        if (piece.Color != player.Color)
            return (false, "無法移動對方棋子");

        var position = PositionOf(room);
        var move = XiangqiMove.Of(fromRow, fromCol, toRow, toCol);
        var candidates = new List<XiangqiMove>();
        XiangqiMoveGen.PieceMoves(position, move.From, candidates);
        if (!candidates.Contains(move))
            return (false, "移動路徑不合法");
        if (XiangqiMoveGen.LeavesKingAttacked(position, move))
            return (false, XiangqiMoveGen.InCheck(position, position.SideToMove) ? "您正被將軍，必須先應將" : "不能這樣走：將帥會被將軍");

        return (true, null);
    }

    /// <summary>執行已通過 <see cref="ValidateMove"/> 的著法。</summary>
    public MoveResultDto ExecuteMove(GameRoom room, int fromRow, int fromCol, int toRow, int toCol)
    {
        var moverId = room.CurrentTurnConnectionId!;
        // 記譜與著法性質都要看走子前的局面
        var before = PositionOf(room);
        if (room.PositionHistory.Count == 0) room.PositionHistory.Add(Initial(before));
        var notation = XiangqiNotation.Describe(room.Board, fromRow, fromCol, toRow, toCol);
        var kind = RepetitionJudge.Classify(before, XiangqiMove.Of(fromRow, fromCol, toRow, toCol));
        int side = before.SideToMove;

        var captured = room.Board[toRow, toCol];
        room.Board[toRow, toCol] = room.Board[fromRow, fromCol];
        room.Board[fromRow, fromCol] = null;

        // 象棋保留完整棋步（暗棋只留最後 10 步）
        room.MoveHistory.Add(new MoveRecord(moverId, fromRow, fromCol, toRow, toCol));
        room.IdleMoveCount = captured != null ? 0 : room.IdleMoveCount + 1;

        room.CurrentTurnConnectionId = room.GetOpponent(moverId)?.ConnectionId ?? moverId;
        room.MoveList.Add(notation);
        room.PositionHistory.Add(new XiangqiPly(PositionOf(room).Hash, side, kind, captured != null));
        var winner = CheckWinner(room);
        if (winner != null) room.WinnerId = winner;
        room.LastActivityAt = DateTime.UtcNow;

        var (inCheck, legalMoves) = Describe(room);
        return new MoveResultDto(fromRow, fromCol, toRow, toCol, captured != null, captured?.Type.ToString(),
            room.CurrentTurnConnectionId, winner, false, false, inCheck, winner == null ? legalMoves : null,
            notation, winner == null ? RepetitionJudge.Warning(room.PositionHistory)?.ToString() : null);
    }

    /// <summary>
    /// 以目前輪走方判定結果：無合法著法即負（將死或困斃）；其次是子力不足和局、重複局面裁定、自然限著與總步數上限。
    /// 分出結果時把原因記在 <see cref="GameRoom.EndReason"/>。
    /// </summary>
    public string? CheckWinner(GameRoom room)
    {
        var position = PositionOf(room);
        string? winner = null, reason = null;

        if (!XiangqiMoveGen.HasLegalMove(position))
        {
            winner = room.GetOpponent(room.CurrentTurnConnectionId!)?.ConnectionId;
            reason = XiangqiMoveGen.InCheck(position, position.SideToMove) ? "Checkmate" : "Stalemate";
        }
        else if (!HasAttackingPiece(room.Board))
            (winner, reason) = ("draw", "Insufficient");
        else if (RepetitionJudge.Judge(room.PositionHistory) is { } verdict)
        {
            reason = verdict.Reason;
            winner = verdict.LoserSide is { } loser
                ? room.Players.First(p => p.Color != null && XiangqiPosition.SideOf(p.Color.Value) != loser).ConnectionId
                : "draw";
        }
        else if (RepetitionJudge.NaturalLimitReached(room.PositionHistory))
            (winner, reason) = ("draw", "NaturalLimit");
        else if (room.MoveHistory.Count >= PlyLimit)
            (winner, reason) = ("draw", "MoveLimit");

        room.EndReason = reason;
        return winner;
    }

    /// <summary>輪走方是否被將軍，以及它的合法著法（下發給前端）。</summary>
    public static (bool InCheck, List<BoardMoveDto> LegalMoves) Describe(GameRoom room)
    {
        var position = PositionOf(room);
        var moves = XiangqiMoveGen.LegalMoves(position)
            .Select(m => new BoardMoveDto(m.FromRow, m.FromCol, m.ToRow, m.ToCol))
            .ToList();
        return (XiangqiMoveGen.InCheck(position, position.SideToMove), moves);
    }

    private static XiangqiPly Initial(XiangqiPosition position) => new(position.Hash, -1, XiangqiPlyKind.Idle, false);

    private static XiangqiPosition PositionOf(GameRoom room)
    {
        var color = room.CurrentPlayer?.Color
            ?? throw new InvalidOperationException($"房間 {room.RoomId} 尚未開局：輪走方沒有顏色");
        return XiangqiPosition.FromBoard(room.Board, XiangqiPosition.SideOf(color));
    }

    /// <summary>盤上是否還有能過河進攻的棋子（車、馬、炮、兵卒）。</summary>
    private static bool HasAttackingPiece(Piece?[,] board)
    {
        foreach (var piece in board)
            if (piece is { Type: PieceType.Chariot or PieceType.Horse or PieceType.Cannon or PieceType.Soldier })
                return true;
        return false;
    }

    private static bool InBounds(int row, int col) =>
        row >= 0 && row < XiangqiPosition.Rows && col >= 0 && col < XiangqiPosition.Cols;
}
