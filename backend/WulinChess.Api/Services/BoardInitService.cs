using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services;

public class BoardInitService : IBoardInitService
{
    // 32 顆棋子定義（紅方 16 顆 + 黑方 16 顆）
    private static readonly List<(PieceType Type, PieceColor Color)> AllPieces = new()
    {
        // 紅方
        (PieceType.General,  PieceColor.Red),
        (PieceType.Advisor,  PieceColor.Red),
        (PieceType.Advisor,  PieceColor.Red),
        (PieceType.Elephant, PieceColor.Red),
        (PieceType.Elephant, PieceColor.Red),
        (PieceType.Chariot,  PieceColor.Red),
        (PieceType.Chariot,  PieceColor.Red),
        (PieceType.Horse,    PieceColor.Red),
        (PieceType.Horse,    PieceColor.Red),
        (PieceType.Cannon,   PieceColor.Red),
        (PieceType.Cannon,   PieceColor.Red),
        (PieceType.Soldier,  PieceColor.Red),
        (PieceType.Soldier,  PieceColor.Red),
        (PieceType.Soldier,  PieceColor.Red),
        (PieceType.Soldier,  PieceColor.Red),
        (PieceType.Soldier,  PieceColor.Red),
        // 黑方
        (PieceType.General,  PieceColor.Black),
        (PieceType.Advisor,  PieceColor.Black),
        (PieceType.Advisor,  PieceColor.Black),
        (PieceType.Elephant, PieceColor.Black),
        (PieceType.Elephant, PieceColor.Black),
        (PieceType.Chariot,  PieceColor.Black),
        (PieceType.Chariot,  PieceColor.Black),
        (PieceType.Horse,    PieceColor.Black),
        (PieceType.Horse,    PieceColor.Black),
        (PieceType.Cannon,   PieceColor.Black),
        (PieceType.Cannon,   PieceColor.Black),
        (PieceType.Soldier,  PieceColor.Black),
        (PieceType.Soldier,  PieceColor.Black),
        (PieceType.Soldier,  PieceColor.Black),
        (PieceType.Soldier,  PieceColor.Black),
        (PieceType.Soldier,  PieceColor.Black),
    };

    public Piece[,] CreateShuffledBoard()
    {
        var pieces = AllPieces
            .Select(p => new Piece { Type = p.Type, Color = p.Color, IsFaceDown = true })
            .ToList();

        // Fisher-Yates Shuffle
        var rng = new Random();
        for (int i = pieces.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (pieces[i], pieces[j]) = (pieces[j], pieces[i]);
        }

        var board = new Piece[4, 8];
        int idx = 0;
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 8; c++)
                board[r, c] = pieces[idx++];

        return board;
    }
}
