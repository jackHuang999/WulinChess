namespace WulinChess.Api.Models;

public enum SkillEffectKind
{
    Protect,    // 郭靖：目標棋子不會被敵方（將／帥除外）吃掉
    NoCapture,  // 虛竹：目標棋子不能吃子
    Detonate,   // 鰲拜：敵方（將／帥除外）吃目標棋子時，吃它的棋子跟著移出棋盤
    Freeze,     // 張三丰：目標棋子不能移動（也就不能吃子）
    Truce,      // 掃地僧：全場不能吃子（無目標棋子）
    Poison,     // 歐陽鋒：倒數歸零時目標棋子自己消失
}

/// <summary>「這一手」加強走法的絕技：發動後、這個座位下一個動作有效，動作完成即用掉。</summary>
public enum PendingKind
{
    Yangguo,       // 楊過：可吃大一級的棋子
    Duanyu,        // 段譽：可走兩步到空格（可轉彎）
    Linghu,        // 令狐沖：可斜走一格或斜吃
    Fengqingyang,  // 風清揚：可吃前方隔一個空格的敵子
    Jinlun,        // 金輪法王：可像砲一樣隔一子吃子
    Dongfang,      // 東方不敗：吃子後同一枚可再走一步
    Zhoubotong,    // 周伯通：可連翻兩枚暗子
}

public sealed record SkillPending(PendingKind Kind, int Seat, Piece? Piece = null);

/// <summary>同一手內還沒結束的額外一步（不換手）：第二次翻牌，或東方不敗吃子後的那一步。</summary>
public enum StepKind { SecondFlip, BonusMove }

public sealed record SkillStep(StepKind Kind, int Seat, Piece? Piece);

/// <summary>生效中的持續型絕技效果。以棋子物件記錄目標，棋子被換位、挪動後效果仍跟著它。</summary>
public sealed class SkillEffect
{
    public required SkillEffectKind Kind { get; init; }
    /// <summary>施放者的座位（Players 的索引）。</summary>
    public required int CasterSeat { get; init; }
    /// <summary>目標棋子；全場效果（掃地僧止戈）為 null。</summary>
    public Piece? Target { get; init; }
    /// <summary>剩餘手數：每當對手（非施放者）完成一手就減一，歸零即結束；止戈（Truce）雙方每一手都算。</summary>
    public int Remaining { get; set; }
}

/// <summary>單一座位的絕技進度。</summary>
public sealed class SkillSeat
{
    public bool Used { get; set; }
    /// <summary>這個座位本局已下的手數（翻牌與走子都算一手，發動絕技不算）。</summary>
    public int Moves { get; set; }
    /// <summary>小龍女偷看過的暗子（只有本人知道）。以棋子物件記錄，被換位後仍對得上。</summary>
    public HashSet<Piece> Peeked { get; } = new(ReferenceEqualityComparer.Instance);
}

/// <summary>絕技暗棋一局的絕技狀態（<see cref="GameRoom.Skill"/>）。每次開局重建；以座位而非連線 ID 記錄，重連後不會遺失。</summary>
public sealed class SkillState
{
    /// <summary>一般對戰的絕技成功率（被識破率 25%）。</summary>
    public const double NormalSuccessRate = 0.75;

    /// <summary>本局的絕技成功率；開局時取自 <see cref="GameRoom.SkillSuccessRate"/>。直接建立的狀態（測試）必定成功。</summary>
    public double SuccessRate { get; set; } = 1;
    public SkillSeat[] Seats { get; } = { new(), new() };
    public List<SkillEffect> Effects { get; } = new();
    /// <summary>隨機結果（張無忌換子等）的亂數來源；測試可指定固定種子。</summary>
    public Random Rng { get; set; } = Random.Shared;
    /// <summary>已發動、尚未用掉的「這一手」加強（同一時間最多一個）。</summary>
    public SkillPending? Pending { get; set; }
    /// <summary>同一手內還沒結束的額外一步。</summary>
    public SkillStep? Step { get; set; }
    /// <summary>各座位被吃掉的兵／卒數量（陳近南讓它們復活）。</summary>
    public int[] CapturedSoldiers { get; } = new int[2];
}
