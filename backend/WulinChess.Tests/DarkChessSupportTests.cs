using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using static WulinChess.Api.Models.Enums.PieceColor;
using static WulinChess.Api.Models.Enums.PieceType;
using static WulinChess.Tests.DarkTestRoom;

namespace WulinChess.Tests;

public class DarkChessSupportTests
{
    private static readonly HardAiSearch.SearchProfile Quick = new(2, 2, TimeSpan.FromSeconds(1));

    [Fact]
    public void NewBoard_Has32FaceDownPieces()
    {
        var board = DarkBoardFactory.CreateShuffledBoard();
        var pieces = board.Cast<Piece>().ToList();

        Assert.Equal(4, board.GetLength(0));
        Assert.Equal(8, board.GetLength(1));
        Assert.All(pieces, p => Assert.True(p.IsFaceDown));
        foreach (var color in new[] { PieceColor.Red, PieceColor.Black })
        {
            Assert.Equal(16, pieces.Count(p => p.Color == color));
            Assert.Equal(5, pieces.Count(p => p.Color == color && p.Type == Soldier));
            Assert.Equal(1, pieces.Count(p => p.Color == color && p.Type == General));
        }
    }

    [Fact]
    public void Mapper_HidesFaceDownPieces()
    {
        var room = Empty().Put(0, 0, General, PieceColor.Red, faceDown: true).Put(3, 7, Horse, PieceColor.Black);
        var cells = GameStateMapper.ToCells(room);

        Assert.Equal(32, cells.Count);
        Assert.Equal(new BoardCellDto(0, 0, false, true, null, null), cells[0]);
        Assert.Equal(new BoardCellDto(0, 1, true, false, null, null), cells[1]);
        Assert.Equal(new BoardCellDto(3, 7, false, false, "Horse", "Black"), cells[31]);
    }

    [Fact]
    public void SearchAi_TakesAFreeCapture()
    {
        var room = Empty().Put(1, 1, Chariot, PieceColor.Red).Put(1, 2, Horse, PieceColor.Black)
            .Put(3, 7, Soldier, PieceColor.Black);
        var action = HardAiSearch.ChooseAction(room, RedId, Quick);

        Assert.NotNull(action);
        Assert.Equal((AiActionType.Move, 1, 1, 1, 2), (action!.Type, action.FromRow, action.FromCol, action.ToRow, action.ToCol));
    }

    [Fact]
    public void SearchAi_FlipsBeforeColorsAreAssigned()
    {
        var room = Empty().Put(2, 3, Horse, PieceColor.Black, faceDown: true);
        foreach (var p in room.Players) p.Color = null;
        var action = HardAiSearch.ChooseAction(room, RedId, Quick);

        Assert.Equal((AiActionType.Flip, 2, 3), (action!.Type, action.ToRow, action.ToCol));
    }

    [Fact]
    public void SearchAi_PrefersFlipOverIdleMove_WhenAsked()
    {
        var room = Empty().Put(0, 0, Chariot, PieceColor.Red).Put(3, 7, Horse, PieceColor.Black, faceDown: true);
        var action = HardAiSearch.ChooseAction(room, RedId, Quick, preferFlip: true);

        Assert.Equal(AiActionType.Flip, action!.Type);
    }

    [Fact]
    public void Reconnect_MovesSeatAndTurnToNewConnection()
    {
        var rooms = new GameRoomService();
        var room = rooms.CreateRoom("v1", new GameLogicService());
        room.Players.Add(new Player { ConnectionId = "old", IsConnected = false });
        room.CurrentTurnConnectionId = "old";

        Assert.True(rooms.TryReconnect("v1", "new", "old"));
        Assert.Equal("new", room.Players[0].ConnectionId);
        Assert.True(room.Players[0].IsConnected);
        Assert.Equal("new", room.CurrentTurnConnectionId);
        Assert.Same(room, rooms.GetRoomByConnectionId("new"));
    }
}
