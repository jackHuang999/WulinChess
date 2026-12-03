namespace WulinChess.Api.Dtos;

public record TournamentEntrantDto(string CharacterId, bool IsMain, string? Difficulty);

/// <summary>A／B 為選手編號（尚未決定為 -1）；Difficulty 只在主玩家的那場且已輪到該輪時顯示。</summary>
public record TournamentMatchDto(
    int Round, int Index, string VenueId, int A, int B, int Winner,
    bool ByLottery, int Redos, bool IsMine, string? Difficulty,
    bool ByMaterial = false);

public record TournamentDto(
    string Id,
    string Mode,            // Human | Ai
    string Phase,           // Bracket | Playing | Finished
    int Round,
    string[] RoundNames,
    List<TournamentEntrantDto> Entrants,
    List<List<TournamentMatchDto>> Rounds,
    string? Result,         // Champion | Eliminated | Closed
    string? Notice,
    string? RoomId,
    bool WaitingStart,
    string Variant = "Dark");
