using WulinChess.Api.Models;

namespace WulinChess.Api.Dtos;

/// <summary>人物的個人絕技（絕技暗棋）；尚未開放的人物為 null。</summary>
public record CharacterSkillDto(string Id, string Name, string Description);

public record CharacterDto(string Id, string Name, string Title, string Sect, string Color, string? Avatar, CharacterSkillDto? Skill = null);

/// <summary>提供給前端的內容（不含台詞，台詞由伺服器挑選後廣播）。</summary>
public record PublicContentDto(List<CharacterDto> Characters, List<WuxiaVenue> Venues, List<string> QuickChats);

/// <summary>建立對局時的座位設定。Type：Human | Ai；Difficulty：Easy | Normal | Advanced | Hard | Master（AI 才需要）。
/// 第二個真人座位由線上加入者自選角色，CharacterId 可留空。</summary>
public record MatchSeatDto(string Type, string? CharacterId, string? Difficulty);

/// <summary>座位概況。IsPending = 等待線上玩家加入的真人空位。</summary>
public record SeatInfoDto(string CharacterId, bool IsAi, string? Difficulty, bool IsPending);

/// <summary>State：Empty | Waiting | Playing。Seats 依序為玩家 A、B。</summary>
public record VenueStatusDto(string VenueId, string State, List<SeatInfoDto> Seats, string Variant = "Dark");

public record DialogueDto(string RoomId, string ConnectionId, string CharacterId, string Event, string Text);

// 後台總覽：刻意不含連線 ID（Reconnect 以舊連線 ID 認人，外洩會讓座位被接手）
public record OverviewPlayerDto(
    string CharacterId, string? Color, bool IsTurn, bool IsConnected, bool IsWinner,
    bool IsAi, string? Difficulty, bool IsPending);

/// <summary>State：Empty | Waiting | Playing | Finished。</summary>
public record VenueOverviewDto(
    string VenueId,
    string State,
    List<BoardCellDto>? Board,
    List<OverviewPlayerDto> Players,
    bool IsDraw,
    int Spectators,
    string Variant = "Dark");
