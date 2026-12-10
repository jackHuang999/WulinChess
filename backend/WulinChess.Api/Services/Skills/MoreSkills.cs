using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Skills;

/// <summary>單一目標＋持續效果招式的共同寫法。</summary>
public abstract class TargetEffectSkill : ISkill
{
    public abstract string Id { get; }
    public abstract string CharacterId { get; }
    public abstract string Name { get; }
    public abstract string Description { get; }
    protected abstract SkillEffectKind Kind { get; }
    protected abstract int Duration { get; }
    protected abstract string Result { get; }
    /// <summary>目標是敵方（true）或己方（false）的明子。</summary>
    protected abstract bool EnemyTarget { get; }

    public int TargetCount(GameRoom room) => 1;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) =>
        SkillBoard.Targetable(room, seat, own: !EnemyTarget).Select(t => new CellRef(t.Row, t.Col)).ToList();
    public bool HasTarget(GameRoom room, int seat) => Candidates(room, seat).Count > 0;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        room.Skill!.Effects.Add(new SkillEffect
        { Kind = Kind, CasterSeat = seat, Target = SkillBoard.At(room, targets[0])!, Remaining = Duration });
        return new SkillOutcome($"{Name}：{Result}", targets.ToList());
    }
}

/// <summary>張三丰・以靜制動：選一枚敵方明子，對手 2 手內它不能移動（也就不能吃子）。</summary>
public sealed class JingzhiSkill : TargetEffectSkill
{
    public override string Id => "jingzhi";
    public override string CharacterId => "zhangsanfeng";
    public override string Name => "以靜制動";
    public override string Description => "選一枚敵方明子，對手 2 手內它不能移動，也就不能吃子（包含砲的隔子吃）。";
    protected override SkillEffectKind Kind => SkillEffectKind.Freeze;
    protected override int Duration => 2;
    protected override string Result => "一枚敵子 2 手內不能移動";
    protected override bool EnemyTarget => true;
}

/// <summary>歐陽鋒・蛇毒：選一枚敵方明子下毒，對手 4 手後它自己消失。</summary>
public sealed class SheduSkill : TargetEffectSkill
{
    public override string Id => "shedu";
    public override string CharacterId => "ouyangfeng";
    public override string Name => "蛇毒";
    public override string Description => "選一枚敵方明子下毒，對手 4 手後它自己消失。期間它照常可以動、可以吃。";
    protected override SkillEffectKind Kind => SkillEffectKind.Poison;
    protected override int Duration => 4;
    protected override string Result => "一枚敵子中毒，4 手後消失";
    protected override bool EnemyTarget => true;
}

/// <summary>掃地僧・佛門止戈：你這一手與對手下一手，都不能吃子（全場有效，將／帥也一樣）。</summary>
public sealed class ZhigeSkill : ISkill
{
    public string Id => "zhige";
    public string CharacterId => "saodiseng";
    public string Name => "佛門止戈";
    public string Description => "你這一手與對手下一手，都不能吃子。全場有效，將／帥也一樣。";

    public int TargetCount(GameRoom room) => 0;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) => Array.Empty<CellRef>();
    public bool HasTarget(GameRoom room, int seat) => true;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        targets.Count == 0 ? null : "這招不需要選目標";

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        room.Skill!.Effects.Add(new SkillEffect { Kind = SkillEffectKind.Truce, CasterSeat = seat, Remaining = 2 });
        return new SkillOutcome($"{Name}：這一手與對手下一手都不能吃子", new List<CellRef>());
    }
}

/// <summary>黃蓉・瞞天過海：任選 3 枚明子（不分敵我），蓋回暗子（原位不動）。</summary>
public sealed class MantianSkill : ISkill
{
    public string Id => "mantian";
    public string CharacterId => "huangrong";
    public string Name => "瞞天過海";
    public string Description => "任選 3 枚明子（不分敵我；不足 3 枚就全選），蓋回暗子，原位不動。蓋回後任一方都可以用一手再翻開它。";

    public const int Count = 3;
    public int TargetCount(GameRoom room) => Math.Min(Count, Candidates(room, 0).Count);
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) =>
        SkillBoard.Pieces(room.Board).Where(t => SkillBoard.IsTargetable(t.Piece)).Select(t => new CellRef(t.Row, t.Col)).ToList();
    public bool HasTarget(GameRoom room, int seat) => Candidates(room, seat).Count > 0;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        foreach (var t in targets) SkillBoard.At(room, t)!.IsFaceDown = true;
        return new SkillOutcome($"{Name}：{targets.Count} 枚棋子被蓋回暗子", targets.ToList(), Swapped: true);
    }
}

/// <summary>蕭峰・擒龍功：選一枚敵方明子，把它挪到旁邊一格你指定的空格（只能一格）。</summary>
public sealed class QinlongSkill : ISkill
{
    public string Id => "qinlong";
    public string CharacterId => "xiaofeng";
    public string Name => "擒龍功";
    public string Description => "選一枚敵方明子，把它挪到旁邊一格你指定的空格。只能挪一格，不能挪出棋盤。";

    public int TargetCount(GameRoom room) => 2;

    private static List<CellRef> EmptyNeighbours(GameRoom room, int r, int c)
    {
        var list = new List<CellRef>();
        foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
        {
            int nr = r + dr, nc = c + dc;
            if (nr >= 0 && nc >= 0 && nr < room.Board.GetLength(0) && nc < room.Board.GetLength(1) && room.Board[nr, nc] == null)
                list.Add(new CellRef(nr, nc));
        }
        return list;
    }

    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) =>
        SkillBoard.Targetable(room, seat, own: false).Where(t => EmptyNeighbours(room, t.Row, t.Col).Count > 0)
            .Select(t => new CellRef(t.Row, t.Col)).ToList();

    public IReadOnlyDictionary<CellRef, IReadOnlyList<CellRef>>? NextMap(GameRoom room, int seat) =>
        Candidates(room, seat).ToDictionary(c => c, c => (IReadOnlyList<CellRef>)EmptyNeighbours(room, c.Row, c.Col));

    public bool HasTarget(GameRoom room, int seat) => Candidates(room, seat).Count > 0;

    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        if (targets.Count != 2) return "需要選 2 個目標：先選敵子，再選要挪到的空格";
        var map = NextMap(room, seat)!;
        if (!map.TryGetValue(targets[0], out var dests)) return "第一個目標必須是旁邊有空格的敵方明子";
        return dests.Contains(targets[1]) ? null : "只能挪到旁邊一格的空格";
    }

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        SkillBoard.Swap(room.Board, targets[0], targets[1]);   // 目的格是空的，等於把棋子挪過去
        return new SkillOutcome($"{Name}：一枚敵子被挪了一格", targets.ToList(), Swapped: true);
    }
}

/// <summary>韋小寶・神行百變：選一枚己方明子，隨機瞬移到某個空格。</summary>
public sealed class ShenxingSkill : ISkill
{
    public string Id => "shenxing";
    public string CharacterId => "weixiaobao";
    public string Name => "神行百變";
    public string Description => "選一枚你的明子，隨機瞬移到盤上某個空格。沒有空格時不能用。";

    private static List<CellRef> EmptyCells(GameRoom room)
    {
        var list = new List<CellRef>();
        for (int r = 0; r < room.Board.GetLength(0); r++)
            for (int c = 0; c < room.Board.GetLength(1); c++)
                if (room.Board[r, c] == null) list.Add(new CellRef(r, c));
        return list;
    }

    public int TargetCount(GameRoom room) => 1;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) =>
        SkillBoard.Targetable(room, seat, own: true).Select(t => new CellRef(t.Row, t.Col)).ToList();
    public bool HasTarget(GameRoom room, int seat) => Candidates(room, seat).Count > 0 && EmptyCells(room).Count > 0;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        var empties = EmptyCells(room);
        var dest = empties[room.Skill!.Rng.Next(empties.Count)];
        SkillBoard.Swap(room.Board, targets[0], dest);
        return new SkillOutcome($"{Name}：一枚棋子瞬移到別處", new List<CellRef> { targets[0], dest }, Swapped: true);
    }
}

/// <summary>陳近南・天地會援軍：讓一枚被吃掉的己方兵／卒回到盤上任一空格（不能放在敵子旁邊）。</summary>
public sealed class TiandihuiSkill : ISkill
{
    public string Id => "tiandihui";
    public string CharacterId => "chenjinnan";
    public string Name => "天地會援軍";
    public string Description => "讓一枚被吃掉的你的兵／卒回到盤上任一空格。不能放在敵子旁邊；沒有被吃的兵／卒時不能用。";

    public int TargetCount(GameRoom room) => 1;

    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat)
    {
        var list = new List<CellRef>();
        var mine = SkillBoard.ColorOf(room, seat);
        if (mine == null) return list;
        var b = room.Board;
        for (int r = 0; r < b.GetLength(0); r++)
            for (int c = 0; c < b.GetLength(1); c++)
            {
                if (b[r, c] != null) continue;
                bool nearEnemy = false;
                foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                {
                    int nr = r + dr, nc = c + dc;
                    if (nr >= 0 && nc >= 0 && nr < b.GetLength(0) && nc < b.GetLength(1) &&
                        b[nr, nc] is { IsFaceDown: false } n && n.Color != mine) nearEnemy = true;
                }
                if (!nearEnemy) list.Add(new CellRef(r, c));
            }
        return list;
    }

    public bool HasTarget(GameRoom room, int seat) => room.Skill!.CapturedSoldiers[seat] > 0 && Candidates(room, seat).Count > 0;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        room.Board[targets[0].Row, targets[0].Col] = new Piece
        { Type = PieceType.Soldier, Color = SkillBoard.ColorOf(room, seat)!.Value, IsFaceDown = false };
        room.Skill!.CapturedSoldiers[seat]--;
        return new SkillOutcome($"{Name}：一枚兵／卒回到了盤上", targets.ToList(), Swapped: true);
    }
}

/// <summary>周伯通・左右互搏：這一手可以連翻兩枚暗子。</summary>
public sealed class ZuoyouSkill : ISkill
{
    public string Id => "zuoyou";
    public string CharacterId => "zhoubotong";
    public string Name => "左右互搏";
    public string Description => "這一手可以連翻兩枚暗子。暗子少於 2 枚時不能用；翻完第一枚後也可以選擇略過。";

    public int TargetCount(GameRoom room) => 0;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) => Array.Empty<CellRef>();
    public bool HasTarget(GameRoom room, int seat) => SkillBoard.Pieces(room.Board).Count(t => t.Piece.IsFaceDown) >= 2;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        targets.Count == 0 ? null : "這招不需要選目標";

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        room.Skill!.Pending = new SkillPending(PendingKind.Zhoubotong, seat);
        return new SkillOutcome($"{Name}：這一手可連翻兩枚暗子", new List<CellRef>());
    }
}

/// <summary>「這一手」加強走法的招式共同寫法：不選目標，發動後這一手多出新的走法。</summary>
public abstract class PendingMoveSkill : ISkill
{
    public abstract string Id { get; }
    public abstract string CharacterId { get; }
    public abstract string Name { get; }
    public abstract string Description { get; }
    protected abstract PendingKind Kind { get; }
    protected abstract string Result { get; }

    // 先選要施技的那枚己方棋子，加強走法只作用在它身上
    public int TargetCount(GameRoom room) => 1;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    /// <summary>這招能不能用在這枚棋子上（不要求此刻就有目標，先選好、再看棋怎麼走）。</summary>
    protected virtual bool Applicable(Piece piece) => piece.Type is not (PieceType.Cannon or PieceType.General);

    /// <summary>己方已翻開、能套用這招的棋子。</summary>
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat)
    {
        var color = SkillBoard.ColorOf(room, seat);
        if (color == null) return new List<CellRef>();
        return SkillBoard.Pieces(room.Board)
            .Where(t => !t.Piece.IsFaceDown && t.Piece.Color == color && Applicable(t.Piece))
            .Select(t => new CellRef(t.Row, t.Col)).ToList();
    }

    public virtual bool HasTarget(GameRoom room, int seat) => Candidates(room, seat).Count > 0;

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        room.Skill!.Pending = new SkillPending(Kind, seat, SkillBoard.At(room, targets[0]));
        return new SkillOutcome($"{Name}：{Result}", targets.ToList());
    }
}

public sealed class AnranSkill : PendingMoveSkill
{
    public override string Id => "anran";
    public override string CharacterId => "yangguo";
    public override string Name => "黯然銷魂";
    public override string Description => "這一手，選一枚你的棋子，它可以吃比它大一級的棋子。不能吃將／帥；不能選將／帥與砲。";
    protected override PendingKind Kind => PendingKind.Yangguo;
    protected override string Result => "這枚棋子這一手可吃大一級的棋子";
}

public sealed class LingboSkill : PendingMoveSkill
{
    public override string Id => "lingbo";
    public override string CharacterId => "duanyu";
    public override string Name => "凌波微步";
    public override string Description => "這一手，選一枚你的棋子，它可以走兩步（可轉彎）。只能走到空格，不能吃子；不能選將／帥。";
    protected override PendingKind Kind => PendingKind.Duanyu;
    protected override bool Applicable(Piece piece) => piece.Type != PieceType.General;
    protected override string Result => "這一手可走兩步";
}

public sealed class ZuijianSkill : PendingMoveSkill
{
    public override string Id => "zuijian";
    public override string CharacterId => "linghuchong";
    public override string Name => "醉劍斜斬";
    public override string Description => "這一手，選一枚你的棋子，它可以斜著走一格，或斜著吃相鄰的敵子。仍依等級；不能吃將／帥；不能選將／帥與砲。";
    protected override PendingKind Kind => PendingKind.Linghu;
    protected override string Result => "這一手可斜走或斜吃";
}

public sealed class DuguSkill : PendingMoveSkill
{
    public override string Id => "dugu";
    public override string CharacterId => "fengqingyang";
    public override string Name => "獨孤劍意";
    public override string Description => "這一手，選一枚你的棋子，它可以吃前方隔一個空格的敵子。仍依等級；不能吃將／帥；不能選將／帥與砲。";
    protected override PendingKind Kind => PendingKind.Fengqingyang;
    protected override string Result => "這一手可隔空吃子";
}

public sealed class JinlunSkill : PendingMoveSkill
{
    public override string Id => "jinlun";
    public override string CharacterId => "jinlunfawang";
    public override string Name => "金輪飛擊";
    public override string Description => "這一手，選一枚你的棋子，它可以像砲一樣隔一子吃子。仍依等級；不能吃將／帥；不能選將／帥與砲。";
    protected override PendingKind Kind => PendingKind.Jinlun;
    protected override string Result => "這一手可像砲一樣隔子吃";
}

/// <summary>東方不敗・葵花神速：這一手如果吃了子，同一枚棋子可以再走一步（只能走到空格）。</summary>
public sealed class KuihuaSkill : ISkill
{
    public string Id => "kuihua";
    public string CharacterId => "dongfangbubai";
    public string Name => "葵花神速";
    public string Description => "這一手如果吃了子，同一枚棋子可以再走一步，只能走到空格；也可以選擇略過。";

    public int TargetCount(GameRoom room) => 0;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) => Array.Empty<CellRef>();
    public bool HasTarget(GameRoom room, int seat) =>
        SkillBoard.Pieces(room.Board).Any(t => !t.Piece.IsFaceDown && t.Piece.Color == SkillBoard.ColorOf(room, seat));
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        targets.Count == 0 ? null : "這招不需要選目標";

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        room.Skill!.Pending = new SkillPending(PendingKind.Dongfang, seat);
        return new SkillOutcome($"{Name}：這一手若吃子可再走一步", new List<CellRef>());
    }
}
