using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Skills;

namespace WulinChess.Tests;

/// <summary>絕技暗棋 M6：絕技台詞。</summary>
public class SkillDarkDialogueTests
{
    private readonly WuxiaContentService _content = new();

    [Fact]
    public void EveryCharacterHasASkillLine()
    {
        foreach (var c in _content.Public.Characters)
            Assert.NotNull(_content.PickLine(c.Id, DialogueEvent.Skill, null, GameVariant.DarkSkill));
    }

    [Theory]
    [InlineData("yangguo")]
    [InlineData("xiaofeng")]
    [InlineData("zhangwuji")]
    [InlineData("weixiaobao")]
    [InlineData("zhoubotong")]
    public void CaptureGeneralLine_DoesNotShoutTheSkillName_InSkillVariant(string characterId)
    {
        var name = SkillCatalog.For(characterId)!.Name;
        bool standardCanSayIt = false;
        for (int i = 0; i < 100; i++)
        {
            Assert.DoesNotContain(name, _content.PickLine(characterId, DialogueEvent.CaptureGeneral, null, GameVariant.DarkSkill)!);
            standardCanSayIt |= _content.PickLine(characterId, DialogueEvent.CaptureGeneral, null)!.Contains(name);
        }
        Assert.True(standardCanSayIt);   // 標準暗棋照舊
    }
}
