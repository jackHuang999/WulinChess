namespace WulinChess.Api.Models.Enums;

/// <summary>觸發人物台詞的事件；在 wuxia.json 中以 camelCase 名稱（opening、captureBig…）對應台詞清單。</summary>
public enum DialogueEvent
{
    Opening,
    CaptureBig,   // 吃掉對方的士／仕
    CaptureGeneral, // 吃掉對方的將／帥：放出人物的大絕招
    LostBig,      // 自己的將／士被吃
    HitByCannon,  // 自己的棋子被砲吃
    Win,
    Lose,
    FlipGeneral,  // 翻出自己的將／帥（由將帥所屬的一方發言）
    NearDefeat    // 快輸了：自己剩 3 子以下且比對手少 2 子以上（每局每人一次）
}
