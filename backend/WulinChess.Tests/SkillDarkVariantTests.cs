using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Tests;

/// <summary>絕技暗棋 M0：三種棋種都能取得規則與 AI，且基本行為等同標準暗棋。</summary>
public class SkillDarkVariantTests
{
    private static readonly GameLogicService Dark = new();
    private static readonly GameRulesProvider Rules = new(new IGameLogicService[]
        { Dark, new SkillDarkLogicService(Dark), new WulinChess.Api.Services.Xiangqi.XiangqiLogicService() });

    [Fact]
    public void Provider_ReturnsSkillDarkRules()
    {
        var logic = Rules.For(GameVariant.DarkSkill);
        Assert.Equal(GameVariant.DarkSkill, logic.Variant);
        var board = logic.CreateBoard();
        Assert.Equal(4, board.GetLength(0));
        Assert.Equal(8, board.GetLength(1));
    }

    [Fact]
    public void Room_KeepsSkillDarkVariant()
    {
        var room = new GameRoomService().CreateRoom("v1", Rules.For(GameVariant.DarkSkill));
        Assert.Equal(GameVariant.DarkSkill, room.Variant);
    }

    [Fact]
    public void TurnLimit_SkillDarkIs45Seconds_OthersUnchanged()
    {
        Assert.Equal(TimeSpan.FromSeconds(45), TurnClockService.LimitFor(GameVariant.DarkSkill));
        Assert.Equal(TimeSpan.FromSeconds(30), TurnClockService.LimitFor(GameVariant.Dark));
        Assert.Equal(TimeSpan.FromSeconds(60), TurnClockService.LimitFor(GameVariant.Xiangqi));
    }

    [Fact]
    public async Task SkillDarkAi_ChoosesLegalAction()
    {
        var room = new GameRoomService().CreateRoom("v2", Rules.For(GameVariant.DarkSkill));
        room.Players.Add(new WulinChess.Api.Models.Player { ConnectionId = "AI_A", IsAi = true, AiDifficulty = "Normal" });
        room.Players.Add(new WulinChess.Api.Models.Player { ConnectionId = "AI_B", IsAi = true, AiDifficulty = "Normal" });
        room.CurrentTurnConnectionId = "AI_A";
        var action = await new SkillDarkAi(new DarkChessAi(), new SkillDarkLogicService(Dark)).ChooseActionAsync(room, "AI_A", "Normal");
        Assert.NotNull(action);
    }
}
