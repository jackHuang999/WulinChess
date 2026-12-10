namespace WulinChess.Api.Dtos;

/// <summary>棋盤上的一格（絕技的目標、結果）。</summary>
public record CellRef(int Row, int Col);

/// <summary>公開的絕技效果（所有人看得到）；位置依棋子目前所在的格子。</summary>
public record SkillEffectDto(string Kind, int Row, int Col, int Remaining, string OwnerConnectionId);

/// <summary>每個真人座位的絕技資訊（公開）。</summary>
public record SkillSeatDto(string ConnectionId, string CharacterId, string? SkillId, string? Name, string? Description, bool Used);

/// <summary>隨 <see cref="GameStateDto"/> 下發的絕技公開狀態。</summary>
public record SkillPublicDto(List<SkillSeatDto> Seats, List<SkillEffectDto> Effects);

/// <summary>偷看到的暗子（只送給發動者本人）。</summary>
public record PeekedPieceDto(int Row, int Col, string PieceType, string PieceColor);

/// <summary>發動絕技的廣播（公開部分）；Board 是發動後的盤面，Effects 是發動後生效中的效果。</summary>
public record SkillUsedDto(
    string RoomId,
    string ConnectionId,
    string CharacterId,
    string SkillId,
    string Name,
    string Text,
    List<CellRef> Cells,
    List<BoardCellDto> Board,
    List<SkillEffectDto> Effects,
    bool Swapped = false,    // 棋子互換了位置：前端等流星打到才換盤面並播換位動畫
    bool Countered = false); // 被對手識破：沒有任何效果

/// <summary>發動者本人看到的絕技面板：能不能用、要選幾個目標、哪些格子可選，以及已偷看到的暗子。</summary>
public record SkillViewDto(
    string Status,              // Available｜NoSkill｜Used｜TooEarly｜TooFewPieces｜NoTarget｜NotHuman｜NotRunning
    string? SkillId,
    string? Name,
    string? Description,
    int TargetCount,
    List<CellRef> Candidates,
    int MovesUntilAvailable,    // Status＝TooEarly 時還要幾手
    List<PeekedPieceDto> Peeked,
    string? Mode = null,                       // Enhanced＝這一手有加強走法｜SecondFlip＝可再翻一枚（或略過）｜BonusMove＝可再走一步（或略過）
    List<BoardMoveDto>? ExtraMoves = null,     // Mode 有值時，這一手新增的可走位置
    List<SkillNextDto>? Next = null);          // 兩階段選目標：選了第一個目標後，第二個目標可選的格子

public record SkillNextDto(CellRef From, List<CellRef> To);

/// <summary>略過額外一步（周伯通第二翻、東方不敗再走一步）後換手。</summary>
public record SkillStepSkippedDto(string RoomId, string NextTurnConnectionId, string? WinnerId, List<CellRef>? Removed);
