namespace WulinChess.Api.Services.Skills;

/// <summary>人物 id → 絕技。20 位人物各一招（M3 補齊）。</summary>
public static class SkillCatalog
{
    private static readonly ISkill[] All =
    {
        new QiankunSkill(), new XiangyangSkill(), new ShengsifuSkill(),
        new YufengSkill(), new QimenSkill(), new YushiSkill(),
        new JingzhiSkill(), new ZhigeSkill(), new MantianSkill(), new AnranSkill(), new QinlongSkill(),
        new LingboSkill(), new ZuijianSkill(), new DuguSkill(), new ShenxingSkill(), new ZuoyouSkill(),
        new TiandihuiSkill(), new KuihuaSkill(), new SheduSkill(), new JinlunSkill(),
    };

    public static IReadOnlyList<ISkill> Skills => All;

    private static readonly Dictionary<string, ISkill> ByCharacter = All.ToDictionary(s => s.CharacterId);

    public static ISkill? For(string characterId) => ByCharacter.GetValueOrDefault(characterId);
}
