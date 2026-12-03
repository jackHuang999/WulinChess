using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Tests;

/// <summary>組暗棋測試局面：預設空盤、紅方（"red"）先走、顏色已分配。</summary>
internal static class DarkTestRoom
{
    public const string RedId = "red", BlackId = "black";

    public static GameRoom Empty()
    {
        var room = new GameRoom
        {
            RoomId = "test",
            VenueId = "test",
            Status = GameStatus.InProgress,
            CurrentTurnConnectionId = RedId,
        };
        room.Players.Add(new Player { ConnectionId = RedId, Color = PieceColor.Red });
        room.Players.Add(new Player { ConnectionId = BlackId, Color = PieceColor.Black });
        return room;
    }

    public static GameRoom Put(this GameRoom room, int row, int col, PieceType type, PieceColor color, bool faceDown = false)
    {
        room.Board[row, col] = new Piece { Type = type, Color = color, IsFaceDown = faceDown };
        return room;
    }
}
