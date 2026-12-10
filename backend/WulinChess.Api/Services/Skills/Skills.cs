using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Skills;

/// <summary>張無忌・乾坤大挪移：隨機交換盤上兩枚棋子。</summary>
public sealed class QiankunSkill : ISkill
{
    public string Id => "qiankun";
    public string CharacterId => "zhangwuji";
    public string Name => "乾坤大挪移";
    public string Description => "隨機交換盤上兩枚棋子的位置。其中至少一枚是明子，明著的將／帥不會被抽中。";

    public int TargetCount(GameRoom room) => 0;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) => Array.Empty<CellRef>();
    public bool HasTarget(GameRoom room, int seat) => Pairs(room).Count > 0;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        targets.Count == 0 ? null : "這招不需要選目標";

    /// <summary>可被抽中的棋子：除了明著的將／帥以外的所有棋子（含暗子）。</summary>
    private static List<(int Row, int Col, Piece Piece)> Pool(GameRoom room) =>
        SkillBoard.Pieces(room.Board).Where(t => t.Piece.IsFaceDown || t.Piece.Type != PieceType.General).ToList();

    private static List<(CellRef A, CellRef B)> Pairs(GameRoom room)
    {
        var pool = Pool(room);
        var pairs = new List<(CellRef, CellRef)>();
        for (int i = 0; i < pool.Count; i++)
            for (int j = i + 1; j < pool.Count; j++)
                if (!pool[i].Piece.IsFaceDown || !pool[j].Piece.IsFaceDown)   // 至少一枚是明子
                    pairs.Add((new CellRef(pool[i].Row, pool[i].Col), new CellRef(pool[j].Row, pool[j].Col)));
        return pairs;
    }

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        var pairs = Pairs(room);
        var (a, b) = pairs[room.Skill!.Rng.Next(pairs.Count)];
        SkillBoard.Swap(room.Board, a, b);
        return new SkillOutcome($"{Name}：交換了兩枚棋子", new List<CellRef> { a, b }, Swapped: true);
    }
}

/// <summary>郭靖・死守襄陽：選一枚己方明子，對手 3 手內吃不到它。</summary>
public sealed class XiangyangSkill : ISkill
{
    public const int Duration = 3;
    public string Id => "xiangyang";
    public string CharacterId => "guojing";
    public string Name => "死守襄陽";
    public string Description => "選一枚你的明子，對手 3 手內吃不到它。對手的將／帥可以吃它。";

    public int TargetCount(GameRoom room) => 1;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) =>
        SkillBoard.Targetable(room, seat, own: true).Select(t => new CellRef(t.Row, t.Col)).ToList();
    public bool HasTarget(GameRoom room, int seat) => Candidates(room, seat).Count > 0;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        room.Skill!.Effects.Add(new SkillEffect
        {
            Kind = SkillEffectKind.Protect, CasterSeat = seat, Target = SkillBoard.At(room, targets[0])!, Remaining = Duration,
        });
        return new SkillOutcome($"{Name}：一枚棋子 {Duration} 手內吃不到", targets.ToList());
    }
}

/// <summary>虛竹・生死符：選一枚敵方明子，對手 3 手內它不能吃子。</summary>
public sealed class ShengsifuSkill : ISkill
{
    public const int Duration = 3;
    public string Id => "shengsifu";
    public string CharacterId => "xuzhu";
    public string Name => "生死符";
    public string Description => "選一枚敵方明子，對手 3 手內它不能吃子。它仍可以移動。";

    public int TargetCount(GameRoom room) => 1;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) =>
        SkillBoard.Targetable(room, seat, own: false).Select(t => new CellRef(t.Row, t.Col)).ToList();
    public bool HasTarget(GameRoom room, int seat) => Candidates(room, seat).Count > 0;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        room.Skill!.Effects.Add(new SkillEffect
        {
            Kind = SkillEffectKind.NoCapture, CasterSeat = seat, Target = SkillBoard.At(room, targets[0])!, Remaining = Duration,
        });
        return new SkillOutcome($"{Name}：一枚敵子 {Duration} 手內不能吃子", targets.ToList());
    }
}

/// <summary>小龍女・玉蜂探路：偷看 2 枚暗子，只有發動者看得到。</summary>
public sealed class YufengSkill : ISkill
{
    public string Id => "yufeng";
    public string CharacterId => "xiaolongnu";
    public string Name => "玉蜂探路";
    public string Description => "偷看 2 枚暗子，只有你看得到。暗子不足 2 枚時偷看剩下的。";

    private static int FaceDownCount(GameRoom room) => SkillBoard.Pieces(room.Board).Count(t => t.Piece.IsFaceDown);

    public int TargetCount(GameRoom room) => Math.Min(2, FaceDownCount(room));
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) =>
        SkillBoard.Pieces(room.Board).Where(t => t.Piece.IsFaceDown).Select(t => new CellRef(t.Row, t.Col)).ToList();
    public bool HasTarget(GameRoom room, int seat) => FaceDownCount(room) > 0;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        var peeked = new List<PeekedPieceDto>();
        foreach (var t in targets)
        {
            var piece = SkillBoard.At(room, t)!;
            room.Skill!.Seats[seat].Peeked.Add(piece);
            peeked.Add(new PeekedPieceDto(t.Row, t.Col, piece.Type.ToString(), piece.Color.ToString()));
        }
        return new SkillOutcome($"{Name}：偷看了 {targets.Count} 枚暗子", targets.ToList(), peeked);
    }
}

/// <summary>黃藥師・奇門遁甲：選兩枚己方明子，互換位置。</summary>
public sealed class QimenSkill : ISkill
{
    public string Id => "qimen";
    public string CharacterId => "huangyaoshi";
    public string Name => "奇門遁甲";
    public string Description => "選兩枚你的明子，互換位置。";

    public int TargetCount(GameRoom room) => 2;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) =>
        SkillBoard.Targetable(room, seat, own: true).Select(t => new CellRef(t.Row, t.Col)).ToList();
    public bool HasTarget(GameRoom room, int seat) => Candidates(room, seat).Count >= 2;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        SkillBoard.Swap(room.Board, targets[0], targets[1]);
        return new SkillOutcome($"{Name}：兩枚棋子互換了位置", targets.ToList(), Swapped: true);
    }
}

/// <summary>鰲拜・玉石俱焚：選一枚己方明子，誰吃它誰自爆（持續對手 5 手）。</summary>
public sealed class YushiSkill : ISkill
{
    public const int Duration = 5;
    public string Id => "yushi";
    public string CharacterId => "aobai";
    public string Name => "玉石俱焚";
    public string Description => "選一枚你的明子，誰吃它誰就自爆，吃它的棋子一起移出棋盤。持續對手 5 手；對手的將／帥吃它不會自爆。";

    public int TargetCount(GameRoom room) => 1;
    public IReadOnlyList<CellRef> Candidates(GameRoom room, int seat) =>
        SkillBoard.Targetable(room, seat, own: true).Select(t => new CellRef(t.Row, t.Col)).ToList();
    public bool HasTarget(GameRoom room, int seat) => Candidates(room, seat).Count > 0;
    public string? Validate(GameRoom room, int seat, IReadOnlyList<CellRef> targets) =>
        SkillBoard.ValidateTargets(this, room, seat, targets);

    public SkillOutcome Execute(GameRoom room, int seat, IReadOnlyList<CellRef> targets)
    {
        room.Skill!.Effects.Add(new SkillEffect
        {
            Kind = SkillEffectKind.Detonate, CasterSeat = seat, Target = SkillBoard.At(room, targets[0])!, Remaining = Duration,
        });
        return new SkillOutcome($"{Name}：一枚棋子誰吃誰自爆（{Duration} 手）", targets.ToList());
    }
}
