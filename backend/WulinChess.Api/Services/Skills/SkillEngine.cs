using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Skills;

public enum SkillAvailability { Available, NotRunning, NotHuman, NoSkill, Used, TooEarly, TooFewPieces, NoTarget }

/// <summary>絕技暗棋的通用規則（第 2 節）：能不能發動、發動、每手之後的效果結算，以及給前端的描述。</summary>
public static class SkillEngine
{
    /// <summary>雙方各自的前這麼多手不能發動，第 4 手起可用。</summary>
    public const int LockedMoves = 3;
    /// <summary>盤上棋子（含暗子）少於這個數量不能發動，生效中的效果也解除。</summary>
    public const int MinPieces = 5;

    /// <summary>絕技被對手識破時，橫幅的小字。</summary>
    public const string CounteredText = "絕技失效 被對手識破";

    public static int SeatOf(GameRoom room, string connectionId) =>
        room.Players.FindIndex(p => p.ConnectionId == connectionId);

    // ──────────────────────── 能不能發動 ────────────────────────

    public static SkillAvailability Check(GameRoom room, int seat)
    {
        if (room.Skill == null || room.Status != GameStatus.InProgress) return SkillAvailability.NotRunning;
        if (seat < 0 || seat >= room.Players.Count || !room.Players[seat].IsHuman) return SkillAvailability.NotHuman;
        var skill = SkillCatalog.For(room.Players[seat].CharacterId);
        if (skill == null) return SkillAvailability.NoSkill;
        var s = room.Skill.Seats[seat];
        if (s.Used) return SkillAvailability.Used;
        if (s.Moves < LockedMoves) return SkillAvailability.TooEarly;
        if (SkillBoard.Count(room.Board) < MinPieces) return SkillAvailability.TooFewPieces;
        return skill.HasTarget(room, seat) ? SkillAvailability.Available : SkillAvailability.NoTarget;
    }

    /// <summary>發動絕技（不佔手，發動後仍要翻牌或走子）。回傳錯誤原因，成功時為結果。</summary>
    public static (string? Error, SkillOutcome? Outcome, ISkill? Skill) Use(
        GameRoom room, string connectionId, IReadOnlyList<CellRef> targets)
    {
        int seat = SeatOf(room, connectionId);
        if (room.Variant != GameVariant.DarkSkill || room.Skill == null) return ("這個棋種沒有絕技", null, null);
        if (room.CurrentTurnConnectionId != connectionId) return ("尚未輪到您行動", null, null);

        var avail = Check(room, seat);
        if (avail != SkillAvailability.Available) return (Reason(avail, room, seat), null, null);

        var skill = SkillCatalog.For(room.Players[seat].CharacterId)!;
        var error = skill.Validate(room, seat, targets);
        if (error != null) return (error, null, null);

        room.Skill.Seats[seat].Used = true;
        bool success = room.Skill.SuccessRate >= 1 || room.Skill.Rng.NextDouble() < room.Skill.SuccessRate;
        var outcome = success
            ? skill.Execute(room, seat, targets)
            : new SkillOutcome($"{skill.Name}：{CounteredText}", new List<CellRef>(), Countered: true);   // 不執行，盤面不變
        return (null, outcome, skill);
    }

    public static string Reason(SkillAvailability a, GameRoom room, int seat) => a switch
    {
        SkillAvailability.NotRunning => "對局尚未進行",
        SkillAvailability.NotHuman => "只有真人玩家可以發動絕技",
        SkillAvailability.NoSkill => "這位俠士的絕技尚未修練成熟",
        SkillAvailability.Used => "本局的絕技已經用過了",
        SkillAvailability.TooEarly => $"前 {LockedMoves} 手不能發動，還要 {LockedMoves - room.Skill!.Seats[seat].Moves} 手",
        SkillAvailability.TooFewPieces => $"盤上棋子不足 {MinPieces} 枚，不能發動",
        SkillAvailability.NoTarget => "目前沒有合法的目標",
        _ => "",
    };

    // ──────────────────────── 每手之後 ────────────────────────

    /// <summary>某座位完成一手（翻牌或走子）後：累計手數、效果倒數、清掉失效的效果。</summary>
    public static List<CellRef> AfterTurn(GameRoom room, int seat)
    {
        var removed = new List<CellRef>();
        var skill = room.Skill;
        if (skill == null) return removed;
        if (seat >= 0) skill.Seats[seat].Moves++;
        if (skill.Pending?.Seat == seat) skill.Pending = null;   // 這一手的加強用掉了（用不到也作廢）
        skill.Step = null;

        // 止戈雙方每一手都算；其他效果只算對手（非施放者）的手
        foreach (var e in skill.Effects.Where(e => e.Kind == SkillEffectKind.Truce || e.CasterSeat != seat)) e.Remaining--;
        // 蛇毒倒數歸零：中毒的棋子自己消失
        foreach (var e in skill.Effects.Where(e => e.Kind == SkillEffectKind.Poison && e.Remaining <= 0 && e.Target != null))
            if (SkillBoard.Find(room.Board, e.Target!) is var (r, c)) { room.Board[r, c] = null; removed.Add(new CellRef(r, c)); }
        skill.Effects.RemoveAll(e => e.Remaining <= 0 || (e.Target != null && SkillBoard.Find(room.Board, e.Target) == null));
        if (SkillBoard.Count(room.Board) < MinPieces) { skill.Effects.Clear(); skill.Pending = null; }
        return removed;
    }

    // ──────────────────────── 描述（給前端） ────────────────────────

    private static string? PendingTag(PendingKind kind) => kind switch
    {
        PendingKind.Yangguo => "Rise",
        PendingKind.Linghu => "Slant",
        PendingKind.Fengqingyang => "Gap",
        PendingKind.Jinlun => "Flying",
        PendingKind.Duanyu => "Leap",
        _ => null,
    };

    public static List<SkillEffectDto> DescribeEffects(GameRoom room)
    {
        var list = new List<SkillEffectDto>();
        if (room.Skill == null) return list;
        foreach (var e in room.Skill.Effects)
        {
            if (e.Target == null) { list.Add(new SkillEffectDto(e.Kind.ToString(), -1, -1, e.Remaining, room.Players[e.CasterSeat].ConnectionId)); continue; }   // 全場效果
            if (SkillBoard.Find(room.Board, e.Target) is not var (r, c)) continue;
            list.Add(new SkillEffectDto(e.Kind.ToString(), r, c, e.Remaining, room.Players[e.CasterSeat].ConnectionId));
        }
        // 「這一手」加強走法：被選中的棋子標「升／斜／隔／飛／躍 1」，這一手用完（或作廢）就消失
        if (room.Skill.Pending is { Piece: { } chosen } py && PendingTag(py.Kind) is { } tag &&
            SkillBoard.Find(room.Board, chosen) is var (pr, pc))
            list.Add(new SkillEffectDto(tag, pr, pc, 1, room.Players[py.Seat].ConnectionId));
        return list;
    }

    public static SkillPublicDto? Describe(GameRoom room)
    {
        if (room.Skill == null) return null;
        var seats = new List<SkillSeatDto>();
        for (int i = 0; i < room.Players.Count; i++)
        {
            var p = room.Players[i];
            if (!p.IsHuman) continue;
            var skill = SkillCatalog.For(p.CharacterId);
            seats.Add(new SkillSeatDto(p.ConnectionId, p.CharacterId, skill?.Id, skill?.Name, skill?.Description,
                room.Skill.Seats[i].Used));
        }
        return new SkillPublicDto(seats, DescribeEffects(room));
    }

    /// <summary>發動者本人的絕技面板（含偷看到的暗子）。</summary>
    public static SkillViewDto View(GameRoom room, string connectionId)
    {
        int seat = SeatOf(room, connectionId);
        var avail = seat < 0 ? SkillAvailability.NotHuman : Check(room, seat);
        var skill = seat >= 0 && seat < room.Players.Count ? SkillCatalog.For(room.Players[seat].CharacterId) : null;

        var peeked = new List<PeekedPieceDto>();
        if (room.Skill != null && seat >= 0)
            foreach (var p in room.Skill.Seats[seat].Peeked)
                if (p.IsFaceDown && SkillBoard.Find(room.Board, p) is var (r, c))
                    peeked.Add(new PeekedPieceDto(r, c, p.Type.ToString(), p.Color.ToString()));

        bool ok = avail == SkillAvailability.Available;

        // 已發動、還沒用掉的加強，或同一手內的額外一步
        string? mode = null;
        List<BoardMoveDto>? extra = null;
        if (room.Skill != null && seat >= 0 && room.Status == GameStatus.InProgress && room.CurrentTurnConnectionId == connectionId)
        {
            if (room.Skill.Step is { } st && st.Seat == seat)
            {
                mode = st.Kind.ToString();
                extra = SkillMoves.ExtraMoves(room, seat);
            }
            else if (room.Skill.Pending?.Seat == seat)
            {
                mode = "Enhanced";
                extra = SkillMoves.ExtraMoves(room, seat);
            }
        }
        var next = ok ? skill!.NextMap(room, seat)?.Select(kv => new SkillNextDto(kv.Key, kv.Value.ToList())).ToList() : null;
        return new SkillViewDto(
            avail.ToString(), skill?.Id, skill?.Name, skill?.Description,
            ok ? skill!.TargetCount(room) : 0,
            ok ? skill!.Candidates(room, seat).ToList() : new List<CellRef>(),
            avail == SkillAvailability.TooEarly ? LockedMoves - room.Skill!.Seats[seat].Moves : 0,
            peeked, mode, extra, next);
    }
}
