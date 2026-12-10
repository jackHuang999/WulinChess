namespace WulinChess.Api.Dtos;

public record FlipResultDto(
    int Row,
    int Col,
    string PieceType,
    string PieceColor,
    string NextTurnConnectionId,
    string? WinnerId,           // 非 null 表示遊戲結束
    bool IdleMoveWarning,       // 連續 20 步無翻牌/吃子警告（翻牌本身歸零，恆為 false）
    List<CellRef>? Removed = null   // 絕技暗棋：這手之後因絕技消失的棋子（蛇毒）
);
