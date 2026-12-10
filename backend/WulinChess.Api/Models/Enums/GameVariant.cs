namespace WulinChess.Api.Models.Enums;

/// <summary>棋種。盤面尺寸、規則與 AI 都依棋種決定。</summary>
public enum GameVariant
{
    Dark,      // 標準暗棋（4×8 半盤）
    Xiangqi,   // 標準象棋（9×10）
    DarkSkill  // 絕技暗棋（4×8 半盤，真人可發動人物絕技；規則見 docs/絕技暗棋開發計畫.md）
}
