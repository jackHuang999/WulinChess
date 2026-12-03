namespace WulinChess.Api.Dtos;

public record GameStateDto(
    string RoomId,
    string Status,
    string? CurrentTurnConnectionId,
    List<BoardCellDto> Board,
    List<PlayerInfoDto> Players,
    string VenueId,
    string? TournamentId = null
);
