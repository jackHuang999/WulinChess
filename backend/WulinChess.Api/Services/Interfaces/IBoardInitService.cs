using WulinChess.Api.Models;

namespace WulinChess.Api.Services.Interfaces;

public interface IBoardInitService
{
    Piece[,] CreateShuffledBoard();
}
