using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Api.Dtos;

public static class GameStateMapper
{
    /// <summary>盤面（暗子不揭露種類與顏色）。</summary>
    public static List<BoardCellDto> ToCells(GameRoom room)
    {
        var cells = new List<BoardCellDto>(room.Board.Length);
        for (int r = 0; r < room.Board.GetLength(0); r++)
            for (int c = 0; c < room.Board.GetLength(1); c++)
            {
                var piece = room.Board[r, c];
                cells.Add(new BoardCellDto(
                    r, c,
                    piece == null,
                    piece?.IsFaceDown ?? false,
                    piece is { IsFaceDown: false } ? piece.Type.ToString() : null,
                    piece is { IsFaceDown: false } ? piece.Color.ToString() : null
                ));
            }
        return cells;
    }

    public static GameStateDto ToGameState(GameRoom room)
    {
        var (inCheck, legalMoves) = room is { Variant: GameVariant.Xiangqi, Status: GameStatus.InProgress }
            ? XiangqiLogicService.Describe(room)
            : (false, null);
        var last = room.Variant == GameVariant.Xiangqi ? room.MoveHistory.LastOrDefault() : null;

        return new(
            room.RoomId,
            room.Status.ToString(),
            room.CurrentTurnConnectionId,
            ToCells(room),
            room.Players.Select(p => new PlayerInfoDto(
                p.ConnectionId, p.Color?.ToString(), p.CharacterId, p.IsAi, p.IsAi ? p.AiDifficulty : null, p.IsMain)).ToList(),
            room.VenueId,
            room.TournamentId,
            room.Variant.ToString(),
            inCheck,
            legalMoves,
            last == null ? null : new BoardMoveDto(last.FromRow, last.FromCol, last.ToRow, last.ToCol),
            room.Variant == GameVariant.Xiangqi ? room.MoveList.ToList() : null,
            Services.TurnClockService.LimitSeconds(room),
            Services.Skills.SkillEngine.Describe(room)
        );
    }
}
