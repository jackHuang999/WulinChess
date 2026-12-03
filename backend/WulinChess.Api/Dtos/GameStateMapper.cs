using WulinChess.Api.Models;

namespace WulinChess.Api.Dtos;

public static class GameStateMapper
{
    /// <summary>盤面（暗子不揭露種類與顏色）。</summary>
    public static List<BoardCellDto> ToCells(GameRoom room)
    {
        var cells = new List<BoardCellDto>(32);
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 8; c++)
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

    public static GameStateDto ToGameState(GameRoom room) =>
        new(
            room.RoomId,
            room.Status.ToString(),
            room.CurrentTurnConnectionId,
            ToCells(room),
            room.Players.Select(p => new PlayerInfoDto(
                p.ConnectionId, p.Color?.ToString(), p.CharacterId, p.IsAi, p.IsAi ? p.AiDifficulty : null, p.IsMain)).ToList(),
            room.VenueId,
            room.TournamentId
        );
}
