namespace WulinChess.Api.Dtos;

public record PlayerInfoDto(
    string ConnectionId,
    string? Color,    // null = 顏色尚未決定
    string CharacterId,
    bool IsAi,
    string? AiDifficulty,
    bool IsMain = false   // 爭霸賽的主玩家（觀戰時固定顯示在棋盤下方）
);
