using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Models;

public class Piece
{
    public PieceType Type { get; set; }
    public PieceColor Color { get; set; }
    public bool IsFaceDown { get; set; } = true;
}
