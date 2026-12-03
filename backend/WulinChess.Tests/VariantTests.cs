using WulinChess.Api.Dtos;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Tests;

public class VariantTests
{
    private readonly GameRulesProvider _rules = new(new IGameLogicService[] { new GameLogicService(), new XiangqiLogicService() });

    [Fact]
    public void NewRoom_TakesVariantAndBoardFromRules()
    {
        var room = new GameRoomService().CreateRoom("v1", _rules.For(GameVariant.Dark));

        Assert.Equal(GameVariant.Dark, room.Variant);
        Assert.Equal((4, 8), (room.Board.GetLength(0), room.Board.GetLength(1)));
        Assert.All(room.Board.Cast<Api.Models.Piece>(), p => Assert.True(p.IsFaceDown));
    }

    [Fact]
    public void XiangqiRoom_HasTenByNineBoard()
    {
        var room = new GameRoomService().CreateRoom("v2", _rules.For(GameVariant.Xiangqi));

        Assert.Equal(GameVariant.Xiangqi, room.Variant);
        Assert.Equal(90, GameStateMapper.ToCells(room).Count);
    }

    [Fact]
    public void UnregisteredVariant_IsRejected() =>
        Assert.Throws<NotSupportedException>(() => _rules.For((GameVariant)99));
}
