using WulinChess.Api.Dtos;
using WulinChess.Api.Models;

namespace WulinChess.Api.Services.Interfaces;

public interface IGameLogicService
{
    (bool IsValid, string? ErrorMsg) ValidateFlip(GameRoom room, string connectionId, int row, int col);
    FlipResultDto ExecuteFlip(GameRoom room, int row, int col);

    (bool IsValid, string? ErrorMsg) ValidateMove(GameRoom room, string connectionId, int fromRow, int fromCol, int toRow, int toCol);
    MoveResultDto ExecuteMove(GameRoom room, int fromRow, int fromCol, int toRow, int toCol);

    string? CheckWinner(GameRoom room);
}
