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
    bool IdleMoveWarning,        // 連續 30 步無翻牌/吃子警告
    bool InCheck = false,                        // 象棋：下一手方正被將軍
    List<BoardMoveDto>? LegalMoves = null,       // 象棋：下一手方的合法著法（前端據此標示可走的點）
    string? Notation = null,                     // 象棋：這步的中文記譜
    string? RepetitionWarning = null,            // 象棋：走子方正在長將（Check）或長捉（Chase），再重複將判負
    bool Detonated = false,                      // 絕技暗棋：走子方吃了鰲拜保護的棋子而自爆，走到目標格的棋子已一併移出棋盤
    List<CellRef>? Removed = null                // 絕技暗棋：這手之後因絕技消失的棋子（歐陽鋒蛇毒倒數歸零）
);
