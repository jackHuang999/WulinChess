namespace WulinChess.Api.Dtos;

public record GameStateDto(
    string RoomId,
    string Status,
    string? CurrentTurnConnectionId,
    List<BoardCellDto> Board,
    List<PlayerInfoDto> Players,
    string VenueId,
    string? TournamentId = null,
    string Variant = "Dark",                     // Dark | Xiangqi
    bool InCheck = false,                        // 以下三項只有象棋使用
    List<BoardMoveDto>? LegalMoves = null,
    BoardMoveDto? LastMove = null,
    List<string>? MoveList = null,
    int? TurnLimitSeconds = null                 // 每步限時秒數；null＝不限時（AI 對 AI）
);
