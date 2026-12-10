using WulinChess.Api.Dtos;
using WulinChess.Api.Models;

namespace WulinChess.Api.Services.Skills;

/// <summary>發動後的結果：公開說明、涉及的格子，以及（只給發動者）偷看到的暗子。</summary>
/// <param name="Swapped">盤面因絕技改變（換位、挪動、蓋回、復活）：前端要等流星打到才更新盤面，並播彈跳動畫。</param>
public sealed record SkillOutcome(string Text, List<CellRef> Cells, List<PeekedPieceDto>? Peeked = null, bool Swapped = false, bool Countered = false);

/// <summary>單一人物的絕技。實作不保存狀態，狀態都在 <see cref="GameRoom.Skill"/>。</summary>
public interface ISkill
{
    string Id { get; }
    string CharacterId { get; }
    string Name { get; }
    /// <summary>一句話效果，最多再加一條限制。</summary>
    string Description { get; }

    /// <summary>需要選幾個目標（0＝不用選，例如張無忌）。</summary>
    int TargetCount(GameRoom room);

    /// <summary>可以選的格子（由伺服器標出）；不用選目標的招式回傳空。</summary>
    IReadOnlyList<CellRef> Candidates(GameRoom room, int seat);

    /// <summary>
    /// 兩階段選目標的招式（蕭峰：先選敵子、再選挪到哪一格）：選了第一個目標後，第二個目標可選的格子。
    /// 單階段招式回傳 null。
    /// </summary>
    IReadOnlyDictionary<CellRef, IReadOnlyList<CellRef>>? NextMap(GameRoom room, int seat) => null;

    /// <summary>目前有沒有合法的發動方式（不看使用次數、手數等通用限制）。</summary>
    bool HasTarget(GameRoom room, int seat);

    /// <summary>驗證目標；通過回傳 null，否則回傳原因。</summary>
    string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets);

    SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets);
}
