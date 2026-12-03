namespace WulinChess.Api.Dtos;

public record MoveResultDto(
    int FromRow,
    int FromCol,
    int ToRow,
    int ToCol,
    bool IsCapture,
    string? CapturedPieceType,
    string NextTurnConnectionId,
    string? WinnerId,            // 非 null 表示遊戲結束（含 "draw"）
    bool PerpetualChaseWarning,  // 同一棋子來回追逐同一格 ≥ 3 次警告
    bool IdleMoveWarning         // 連續 30 步無翻牌/吃子警告
);
