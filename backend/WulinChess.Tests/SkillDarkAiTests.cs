using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Skills;
using static WulinChess.Api.Models.Enums.PieceColor;
using static WulinChess.Api.Models.Enums.PieceType;
using static WulinChess.Tests.DarkTestRoom;

namespace WulinChess.Tests;

/// <summary>絕技暗棋 M4：AI 遵守絕技效果。紅方（座位 0）是真人，黑方（座位 1）是 AI。</summary>
public class SkillDarkAiTests
{
    private readonly SkillDarkLogicService _logic = new(new GameLogicService());
    private readonly DarkChessAi _search = new();   // 不經過 SkillDarkAi 的補救，直接驗證搜尋本身

    private static GameRoom Room()
    {
        var room = Empty();
        room.Variant = GameVariant.DarkSkill;
        room.Skill = new SkillState();
        room.Players[1].IsAi = true;
        room.CurrentTurnConnectionId = BlackId;
        return room;
    }

    private static GameRoom Effect(GameRoom room, SkillEffectKind kind, int remaining, (int r, int c)? target = null)
    {
        room.Skill!.Effects.Add(new SkillEffect
        {
            Kind = kind, CasterSeat = 0, Remaining = remaining,
            Target = target is var (r, c) ? room.Board[r, c] : null,
        });
        return room;
    }

    private async Task<AiAction> Choose(GameRoom room, string difficulty)
    {
        var action = await _search.ChooseActionAsync(room, BlackId, difficulty);
        Assert.NotNull(action);
        Assert.True(_logic.ValidateMove(room, BlackId, action!.FromRow, action.FromCol, action.ToRow, action.ToCol).IsValid,
            $"{difficulty} 走出不合法的棋：({action.FromRow},{action.FromCol})→({action.ToRow},{action.ToCol})");
        return action;
    }

    /// <summary>黑車旁有一枚本來可以吃的紅馬；另有退路。</summary>
    private static GameRoom ChariotNextToHorse() =>
        Room().Put(1, 1, Chariot, Black).Put(1, 2, Horse, Red).Put(3, 7, Soldier, Red).Put(0, 7, Soldier, Black).Put(3, 0, Soldier, Black);

    [Theory]
    [InlineData("Advanced")]
    [InlineData("Hard")]
    [InlineData("Master")]
    public async Task Search_DoesNotCaptureProtectedPiece(string difficulty)
    {
        var action = await Choose(Effect(ChariotNextToHorse(), SkillEffectKind.Protect, 3, (1, 2)), difficulty);
        Assert.False(action is { ToRow: 1, ToCol: 2 });
    }

    [Theory]
    [InlineData("Advanced")]
    [InlineData("Hard")]
    [InlineData("Master")]
    public async Task Search_GeneralStillCapturesProtectedPiece(string difficulty)
    {
        var room = Room().Put(1, 1, General, Black).Put(1, 2, Horse, Red).Put(3, 7, Elephant, Red).Put(0, 7, Soldier, Black).Put(3, 0, Soldier, Black);
        var action = await Choose(Effect(room, SkillEffectKind.Protect, 3, (1, 2)), difficulty);
        Assert.True(action is { FromRow: 1, FromCol: 1, ToRow: 1, ToCol: 2 });
    }

    [Theory]
    [InlineData("Advanced", SkillEffectKind.Freeze)]
    [InlineData("Master", SkillEffectKind.Freeze)]
    [InlineData("Advanced", SkillEffectKind.NoCapture)]
    [InlineData("Master", SkillEffectKind.NoCapture)]
    public async Task Search_RespectsRestrictionOnItsOwnPiece(string difficulty, SkillEffectKind kind)
    {
        var action = await Choose(Effect(ChariotNextToHorse(), kind, 2, (1, 1)), difficulty);
        Assert.False(action is { FromRow: 1, FromCol: 1, ToRow: 1, ToCol: 2 });
        if (kind == SkillEffectKind.Freeze) Assert.False(action is { FromRow: 1, FromCol: 1 });
    }

    [Theory]
    [InlineData("Advanced")]
    [InlineData("Master")]
    public async Task Search_NoCapturesDuringTruce(string difficulty)
    {
        var action = await Choose(Effect(ChariotNextToHorse(), SkillEffectKind.Truce, 1), difficulty);
        Assert.False(action.IsCapture);
    }

    [Theory]
    [InlineData("Advanced")]
    [InlineData("Hard")]
    [InlineData("Master")]
    public async Task Search_DoesNotTradeBigPieceForTrappedSmallOne(string difficulty)
    {
        // 沒有陷阱時黑車會吃紅馬；馬上有「玉石俱焚」時吃它等於車換馬
        var plain = await Choose(ChariotNextToHorse(), difficulty);
        Assert.True(plain is { FromRow: 1, FromCol: 1, ToRow: 1, ToCol: 2 });
        var action = await Choose(Effect(ChariotNextToHorse(), SkillEffectKind.Detonate, 5, (1, 2)), difficulty);
        Assert.False(action is { FromRow: 1, FromCol: 1, ToRow: 1, ToCol: 2 });
    }

    // ──────────── 20 招各打完整局 ────────────

    public static IEnumerable<object[]> EverySkillAndLevel() =>
        from skill in SkillCatalog.Skills
        from level in new[] { "Easy", "Normal", "Advanced" }   // 掌門人、一代宗師與大師兄共用搜尋，每步較久，不打整局
        select new object[] { skill.CharacterId, level };

    [Theory]
    [MemberData(nameof(EverySkillAndLevel))]
    public async Task FullGame_HumanUsesSkill_AiOnlyPlaysLegalActions(string characterId, string level)
    {
        var ai = new SkillDarkAi(new DarkChessAi(), _logic);
        var rng = new Random(characterId.Length * 31 + level.Length);
        var room = new GameRoom { RoomId = "sim", VenueId = "sim", Variant = GameVariant.DarkSkill, Status = GameStatus.InProgress };
        room.Players.Add(new Player { ConnectionId = RedId, CharacterId = characterId });
        room.Players.Add(new Player { ConnectionId = BlackId, IsAi = true, AiDifficulty = level });
        room.Board = _logic.CreateBoard();
        room.CurrentTurnConnectionId = RedId;
        _logic.StartGame(room);
        room.Skill!.Rng = new Random(5);
        room.Skill.SuccessRate = 1;   // 這裡要測 AI 遵守效果，絕技一律成功

        for (int turn = 0; turn < 200; turn++)
        {
            string? winner;
            if (room.CurrentTurnConnectionId == BlackId)
            {
                var action = await ai.ChooseActionAsync(room, BlackId, level);
                Assert.NotNull(action);
                if (action!.Type == AiActionType.Flip)
                {
                    Assert.True(_logic.ValidateFlip(room, BlackId, action.ToRow, action.ToCol).IsValid);
                    winner = _logic.ExecuteFlip(room, action.ToRow, action.ToCol).WinnerId;
                }
                else
                {
                    var check = _logic.ValidateMove(room, BlackId, action.FromRow, action.FromCol, action.ToRow, action.ToCol);
                    Assert.True(check.IsValid, $"第 {turn} 手 AI 走出不合法的棋：{check.ErrorMsg}");
                    winner = _logic.ExecuteMove(room, action.FromRow, action.FromCol, action.ToRow, action.ToCol).WinnerId;
                }
            }
            else winner = HumanTurn(room, rng);

            if (winner != null) return;
        }
        // 走滿 200 手仍未分出勝負也算走完（和局由事件服務判定）
    }

    /// <summary>模擬真人：能發動絕技就發動，再隨機走一個合法動作（有吃子時偏好吃子，讓對局推進）。</summary>
    private string? HumanTurn(GameRoom room, Random rng)
    {
        if (SkillEngine.Check(room, 0) == SkillAvailability.Available)
        {
            var skill = SkillCatalog.For(room.Players[0].CharacterId)!;
            List<CellRef> targets;
            if (skill.NextMap(room, 0) is { } next)
            {
                var first = next.Keys.ElementAt(rng.Next(next.Count));
                var seconds = next[first].ToList();
                targets = new() { first, seconds[rng.Next(seconds.Count)] };
            }
            else targets = skill.Candidates(room, 0).OrderBy(_ => rng.Next()).Take(skill.TargetCount(room)).ToList();
            Assert.Null(SkillEngine.Use(room, RedId, targets).Error);
        }

        var flips = new List<(int R, int C)>();
        var moves = new List<(int Fr, int Fc, int Tr, int Tc)>();
        foreach (var (r, c, p) in SkillBoard.Pieces(room.Board))
        {
            if (p.IsFaceDown && _logic.ValidateFlip(room, RedId, r, c).IsValid) flips.Add((r, c));
            for (int tr = 0; tr < 4; tr++)
                for (int tc = 0; tc < 8; tc++)
                    if (_logic.ValidateMove(room, RedId, r, c, tr, tc).IsValid) moves.Add((r, c, tr, tc));
        }
        var captures = moves.Where(m => room.Board[m.Tr, m.Tc] != null).ToList();
        if (captures.Count > 0) moves = captures;
        else if (flips.Count > 0)
        {
            var f = flips[rng.Next(flips.Count)];
            return _logic.ExecuteFlip(room, f.R, f.C).WinnerId;
        }
        if (moves.Count == 0)
        {
            var (error, winner, _) = _logic.SkipStep(room, RedId);
            Assert.Null(error);
            return winner;
        }
        var m = moves[rng.Next(moves.Count)];
        return _logic.ExecuteMove(room, m.Fr, m.Fc, m.Tr, m.Tc).WinnerId;
    }
}
