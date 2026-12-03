using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services;

/// <summary>暗棋起始盤面：32 顆暗子洗牌後排入 4×8。</summary>
public static class DarkBoardFactory
{
    // 32 顆棋子定義（紅方 16 顆 + 黑方 16 顆）
    private const int Rows = 4, Cols = 8;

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

    public static Piece?[,] CreateShuffledBoard()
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

        var board = new Piece?[Rows, Cols];
        int idx = 0;
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                board[r, c] = pieces[idx++];

        return board;
    }
}
