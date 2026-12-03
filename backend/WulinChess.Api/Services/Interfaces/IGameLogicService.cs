using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Interfaces;

/// <summary>單一棋種的規則：建立盤面、驗證與執行著法、判定結果。實作不保存對局狀態。</summary>
public interface IGameLogicService
{
    GameVariant Variant { get; }

    /// <summary>建立一局的起始盤面（尺寸依棋種）。</summary>
    Piece?[,] CreateBoard();

    /// <summary>開局或重新開局時呼叫（盤面與先手已決定）：設定該棋種的初始狀態，例如象棋的雙方顏色。</summary>
    void StartGame(GameRoom room);

    (bool IsValid, string? ErrorMsg) ValidateFlip(GameRoom room, string connectionId, int row, int col);
    FlipResultDto ExecuteFlip(GameRoom room, int row, int col);

    (bool IsValid, string? ErrorMsg) ValidateMove(GameRoom room, string connectionId, int fromRow, int fromCol, int toRow, int toCol);
    MoveResultDto ExecuteMove(GameRoom room, int fromRow, int fromCol, int toRow, int toCol);

    string? CheckWinner(GameRoom room);
}
