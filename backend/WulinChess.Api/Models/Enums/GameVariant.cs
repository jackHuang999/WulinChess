namespace WulinChess.Api.Models.Enums;

/// <summary>棋種。盤面尺寸、規則與 AI 都依棋種決定。</summary>
public enum GameVariant
{
    Dark,     // 暗棋（4×8 半盤）
    Xiangqi   // 全盤象棋（9×10）
}
