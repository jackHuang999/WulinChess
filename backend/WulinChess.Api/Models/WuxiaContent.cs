namespace WulinChess.Api.Models;

/// <summary>Content/wuxia.json 的內容：可替換的人物、台詞與場地。</summary>
public sealed class WuxiaContent
{
    public List<WuxiaCharacter> Characters { get; set; } = new();
    public List<WuxiaVenue> Venues { get; set; } = new();
    /// <summary>對戰中可送出的罐頭訊息（所有人物共用）。</summary>
    public List<string> QuickChats { get; set; } = new();
    /// <summary>絕技被識破時的兩句對白（所有人物共用）。</summary>
    public SkillCounterLines SkillCounter { get; set; } = new();
}

public sealed class SkillCounterLines
{
    /// <summary>對手識破時說的話。</summary>
    public string Opponent { get; set; } = string.Empty;
    /// <summary>發動者的回應。</summary>
    public string Reply { get; set; } = string.Empty;
}

public sealed class WuxiaCharacter
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Sect { get; set; } = string.Empty;
    public string Color { get; set; } = "#8b5e1a";
    public string? Avatar { get; set; }

    /// <summary>事件名稱（opening、captureBig…）→ 台詞清單，觸發時隨機取一句。</summary>
    public Dictionary<string, List<string>> Lines { get; set; } = new();

    /// <summary>象棋專用台詞：有對應事件時取代 <see cref="Lines"/>，沒有則沿用通用台詞。</summary>
    public Dictionary<string, List<string>> XiangqiLines { get; set; } = new();
}

public sealed class WuxiaVenue
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    /// <summary>開局時浮現在棋盤上的氛圍詩句。</summary>
    public string OpeningLine { get; set; } = string.Empty;
    public VenueTheme Theme { get; set; } = new();
    public string? Background { get; set; }
    /// <summary>對局頁的背景音樂。</summary>
    public string? Music { get; set; }
}

public sealed class VenueTheme
{
    public string Primary { get; set; } = "#d4a017";
    public string Background { get; set; } = "#1a0a00";
    public string BoardFrame { get; set; } = "#2a1400";
}
