using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using Xunit;

namespace WulinChess.Tests;

public class TurnClockTests
{
    private static GameRoom Room(bool redAi, bool blackAi, GameVariant variant = GameVariant.Dark)
    {
        var room = DarkTestRoom.Empty();
        room.Variant = variant;
        room.Players[0].IsAi = redAi;
        room.Players[1].IsAi = blackAi;
        room.LastActivityAt = DateTime.UtcNow;
        return room;
    }

    private static DateTime After(GameRoom room, int seconds) => room.LastActivityAt.AddSeconds(seconds);

    [Fact]
    public void HumanVsHuman_TimesOutAfterLimitPlusGrace()
    {
        var room = Room(false, false);
        Assert.False(TurnClockService.IsTimedOut(room, After(room, 32), out _));
        Assert.True(TurnClockService.IsTimedOut(room, After(room, 34), out var loser));
        Assert.Equal(DarkTestRoom.RedId, loser!.ConnectionId);
    }

    [Fact]
    public void Xiangqi_LimitIs60Seconds()
    {
        var room = Room(false, false, GameVariant.Xiangqi);
        Assert.False(TurnClockService.IsTimedOut(room, After(room, 62), out _));
        Assert.True(TurnClockService.IsTimedOut(room, After(room, 64), out _));
    }

    [Fact]
    public void HumanVsAi_OnlyHumanTurnIsTimed()
    {
        var room = Room(false, true);                       // 紅＝真人，黑＝AI
        Assert.True(TurnClockService.IsTimedOut(room, After(room, 40), out _));
        room.CurrentTurnConnectionId = DarkTestRoom.BlackId; // 輪到 AI：不計時
        Assert.False(TurnClockService.IsTimedOut(room, After(room, 400), out _));
    }

    [Fact]
    public void AiVsAi_NoLimit()
    {
        var room = Room(true, true);
        Assert.Null(TurnClockService.LimitSeconds(room));
        Assert.False(TurnClockService.IsTimedOut(room, After(room, 400), out _));
    }

    [Fact]
    public void FirstMove_ClockStartsAfterOpeningAnimation()
    {
        var room = Room(false, false);
        room.FirstMoveNotBefore = room.LastActivityAt.AddSeconds(3);
        Assert.False(TurnClockService.IsTimedOut(room, After(room, 35), out _));   // 3 + 30 + 3 = 36
        Assert.True(TurnClockService.IsTimedOut(room, After(room, 37), out _));
    }

    [Fact]
    public void DisconnectedHuman_LeftToDisconnectGrace()
    {
        var room = Room(false, false);
        room.Players[0].IsConnected = false;
        Assert.False(TurnClockService.IsTimedOut(room, After(room, 400), out _));
    }
}
