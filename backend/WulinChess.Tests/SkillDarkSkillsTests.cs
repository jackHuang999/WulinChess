using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Skills;
using static WulinChess.Api.Models.Enums.PieceColor;
using static WulinChess.Api.Models.Enums.PieceType;
using static WulinChess.Tests.DarkTestRoom;

namespace WulinChess.Tests;

/// <summary>絕技暗棋 M1：通用限制與郭靖、虛竹、小龍女、黃藥師、張無忌、鰲拜六招。紅方（座位 0）是發動者。</summary>
public class SkillDarkSkillsTests
{
    private readonly SkillDarkLogicService _logic = new(new GameLogicService());

    /// <summary>空盤、紅方是真人且已下滿 3 手，指定人物；周圍放幾枚不礙事的棋子讓盤上滿 5 枚。</summary>
    private static GameRoom Room(string characterId, int redMoves = 3)
    {
        var room = Empty();
        room.Variant = GameVariant.DarkSkill;
        room.Players[0].CharacterId = characterId;
        room.Skill = new SkillState { Rng = new Random(7) };
        room.Skill.Seats[0].Moves = redMoves;
        return room;
    }

    private static List<CellRef> Cells(params (int r, int c)[] cs) => cs.Select(x => new CellRef(x.r, x.c)).ToList();
    private static string? Use(GameRoom room, params (int r, int c)[] targets) =>
        SkillEngine.Use(room, RedId, Cells(targets)).Error;

    // ──────────── 通用限制 ────────────

    [Fact]
    public void Locked_BeforeThirdMoveDone()
    {
        var room = Room("guojing", redMoves: 2).Put(1, 1, Chariot, Red).Put(0, 0, Soldier, Black).Put(0, 7, Soldier, Black)
            .Put(3, 0, Soldier, Red).Put(3, 7, Soldier, Black);
        Assert.Equal(SkillAvailability.TooEarly, SkillEngine.Check(room, 0));
        Assert.NotNull(Use(room, (1, 1)));
        room.Skill!.Seats[0].Moves = 3;
        Assert.Equal(SkillAvailability.Available, SkillEngine.Check(room, 0));
    }

    [Fact]
    public void Locked_WhenFewerThanFivePieces()
    {
        var room = Room("guojing").Put(1, 1, Chariot, Red).Put(0, 0, Soldier, Black).Put(0, 7, Soldier, Black).Put(3, 7, Soldier, Black);
        Assert.Equal(SkillAvailability.TooFewPieces, SkillEngine.Check(room, 0));
        room.Put(3, 0, Soldier, Red);   // 5 枚
        Assert.Equal(SkillAvailability.Available, SkillEngine.Check(room, 0));
    }

    [Fact]
    public void OncePerGame_AndOnlyOnOwnTurn()
    {
        var room = Room("guojing").Put(1, 1, Chariot, Red).Put(1, 2, Horse, Red).Put(0, 0, Soldier, Black)
            .Put(0, 7, Soldier, Black).Put(3, 7, Soldier, Black);
        room.CurrentTurnConnectionId = BlackId;
        Assert.NotNull(Use(room, (1, 1)));          // 還沒輪到
        room.CurrentTurnConnectionId = RedId;
        Assert.Null(Use(room, (1, 1)));
        Assert.Equal(SkillAvailability.Used, SkillEngine.Check(room, 0));
        Assert.NotNull(Use(room, (1, 2)));          // 每局只能一次
    }

    [Fact]
    public void AiSeat_CannotUseSkill()
    {
        var room = Room("guojing").Put(1, 1, Chariot, Red).Put(0, 0, Soldier, Black).Put(0, 7, Soldier, Black)
            .Put(3, 0, Soldier, Red).Put(3, 7, Soldier, Black);
        room.Players[0].IsAi = true;
        room.Players[0].ConnectionId = "AI_A";
        Assert.Equal(SkillAvailability.NotHuman, SkillEngine.Check(room, 0));
    }

    [Fact]
    public void Skill_DoesNotConsumeTheTurn()
    {
        var room = Room("guojing").Put(1, 1, Chariot, Red).Put(0, 0, Soldier, Black).Put(0, 7, Soldier, Black)
            .Put(3, 0, Soldier, Red).Put(3, 7, Soldier, Black);
        Assert.Null(Use(room, (1, 1)));
        Assert.Equal(RedId, room.CurrentTurnConnectionId);
        Assert.Equal(3, room.Skill!.Seats[0].Moves);
    }

    [Fact]
    public void Generals_CannotBeTargeted()
    {
        var room = Room("guojing").Put(1, 1, General, Red).Put(1, 2, Chariot, Red).Put(0, 0, Soldier, Black)
            .Put(0, 7, Soldier, Black).Put(3, 7, Soldier, Black);
        Assert.NotNull(Use(room, (1, 1)));
        Assert.Null(Use(room, (1, 2)));
    }

    // ──────────── 郭靖・死守襄陽 ────────────

    private GameRoom Xiangyang()
    {
        var room = Room("guojing").Put(1, 1, Soldier, Red).Put(1, 2, Chariot, Black).Put(3, 7, General, Black)
            .Put(3, 6, Soldier, Red).Put(0, 7, Soldier, Red);
        Assert.Null(Use(room, (1, 1)));
        return room;
    }

    [Fact]
    public void Guojing_ProtectedPieceCannotBeCaptured_ButGeneralCan()
    {
        var room = Xiangyang();
        room.CurrentTurnConnectionId = BlackId;
        var blocked = _logic.ValidateMove(room, BlackId, 1, 2, 1, 1);
        Assert.False(blocked.IsValid);
        Assert.Contains("死守襄陽", blocked.ErrorMsg);

        // 將／帥識破：把敵方將放在受保護棋子旁
        room.Board[1, 2] = null;
        room.Skill!.Effects.Clear();
        room.Put(1, 1, Advisor, Red).Put(2, 1, General, Black);
        room.Skill.Effects.Add(new SkillEffect
        { Kind = SkillEffectKind.Protect, CasterSeat = 0, Target = room.Board[1, 1]!, Remaining = 3 });
        room.Put(1, 2, Chariot, Black);
        // 將（7）吃得到士（6），不受保護影響
        Assert.True(_logic.ValidateMove(room, BlackId, 2, 1, 1, 1).IsValid);
    }

    [Fact]
    public void Guojing_ExpiresAfterThreeOpponentMoves()
    {
        var room = Xiangyang();
        for (int i = 0; i < 3; i++)
        {
            Assert.Single(room.Skill!.Effects);
            room.CurrentTurnConnectionId = BlackId;
            _logic.ExecuteMove(room, i % 2 == 0 ? 3 : 2, 7, i % 2 == 0 ? 2 : 3, 7);   // 黑將來回走，不吃子
            room.CurrentTurnConnectionId = RedId;
        }
        Assert.Empty(room.Skill!.Effects);
    }

    [Fact]
    public void Guojing_EffectEndsWhenTargetLeavesBoard()
    {
        var room = Xiangyang();
        room.Board[1, 1] = null;   // 目標不在盤上
        _logic.ExecuteMove(room, 3, 6, 3, 5);
        Assert.Empty(room.Skill!.Effects);
    }

    // ──────────── 虛竹・生死符 ────────────

    [Fact]
    public void Xuzhu_MarkedPieceCannotCapture_ButCanMove()
    {
        var room = Room("xuzhu").Put(1, 1, Soldier, Red).Put(1, 2, Chariot, Black).Put(3, 7, General, Black)
            .Put(3, 6, Soldier, Red).Put(0, 7, Soldier, Red);
        Assert.Null(Use(room, (1, 2)));
        room.CurrentTurnConnectionId = BlackId;
        Assert.False(_logic.ValidateMove(room, BlackId, 1, 2, 1, 1).IsValid);   // 不能吃
        Assert.True(_logic.ValidateMove(room, BlackId, 1, 2, 2, 2).IsValid);    // 能走空格
        Assert.False(_logic.ValidateMove(room, BlackId, 1, 2, 1, 1).IsValid);
    }

    [Fact]
    public void Xuzhu_CanOnlyTargetEnemyFaceUpNonGeneral()
    {
        var room = Room("xuzhu").Put(1, 1, Soldier, Red).Put(1, 2, Chariot, Black).Put(0, 0, General, Black)
            .Put(3, 6, Soldier, Red).Put(0, 7, Soldier, Black, faceDown: true);
        Assert.NotNull(Use(room, (1, 1)));   // 自己的
        Assert.NotNull(Use(room, (0, 0)));   // 將
        Assert.NotNull(Use(room, (0, 7)));   // 暗子
        Assert.Null(Use(room, (1, 2)));
    }

    [Fact]
    public void Xuzhu_FrozenOnlyPiece_ReleasedInsteadOfLosing()
    {
        // 黑方只剩一匹馬，被兩個紅卒夾住且被封住吃子：不能判黑方困斃，效果解除
        var room = Room("xuzhu").Put(0, 0, Horse, Black).Put(0, 1, Soldier, Red).Put(1, 0, Soldier, Red)
            .Put(3, 7, General, Red).Put(3, 6, Advisor, Red);
        Assert.Null(Use(room, (0, 0)));
        var result = _logic.ExecuteMove(room, 3, 7, 2, 7);
        Assert.Null(result.WinnerId);
        Assert.Empty(room.Skill!.Effects);
        Assert.True(_logic.HasEffectiveMove(room, BlackId));
    }

    // ──────────── 小龍女・玉蜂探路 ────────────

    [Fact]
    public void Xiaolongnu_PeeksTwoFaceDownPieces_PrivatelyRemembered()
    {
        var room = Room("xiaolongnu").Put(0, 0, Chariot, Red, faceDown: true).Put(0, 1, General, Black, faceDown: true)
            .Put(0, 2, Soldier, Red, faceDown: true).Put(2, 2, Horse, Red).Put(3, 3, Horse, Black);
        var view = SkillEngine.View(room, RedId);
        Assert.Equal(2, view.TargetCount);
        Assert.Equal(3, view.Candidates.Count);

        var (err, outcome, _) = SkillEngine.Use(room, RedId, Cells((0, 0), (0, 1)));
        Assert.Null(err);
        Assert.Equal(2, outcome!.Peeked!.Count);
        Assert.Contains(outcome.Peeked, p => p is { Row: 0, Col: 1, PieceType: "General", PieceColor: "Black" });

        // 重新整理後只有本人補得到，對手看不到；盤面公開資料仍然蓋著
        Assert.Equal(2, SkillEngine.View(room, RedId).Peeked.Count);
        Assert.Empty(SkillEngine.View(room, BlackId).Peeked);
        Assert.All(GameStateMapper.ToCells(room).Where(c => c is { Row: 0, Col: <= 2 }), c => Assert.Null(c.PieceType));
    }

    [Fact]
    public void Xiaolongnu_PeekFollowsPieceAfterSwap_AndNeedsAFaceDownPiece()
    {
        var room = Room("xiaolongnu").Put(0, 0, Chariot, Red, faceDown: true).Put(2, 2, Horse, Red).Put(3, 3, Horse, Black)
            .Put(2, 3, Soldier, Red).Put(3, 4, Soldier, Black);
        Assert.Equal(1, SkillEngine.View(room, RedId).TargetCount);   // 暗子只剩 1 枚：偷看剩下的
        Assert.Null(Use(room, (0, 0)));
        SkillBoard.Swap(room.Board, new CellRef(0, 0), new CellRef(2, 2));
        var peeked = SkillEngine.View(room, RedId).Peeked;
        Assert.Single(peeked);
        Assert.Equal((2, 2), (peeked[0].Row, peeked[0].Col));

        var none = Room("xiaolongnu").Put(2, 2, Horse, Red).Put(3, 3, Horse, Black).Put(2, 3, Soldier, Red)
            .Put(3, 4, Soldier, Black).Put(0, 0, Soldier, Red);
        Assert.Equal(SkillAvailability.NoTarget, SkillEngine.Check(none, 0));
    }

    // ──────────── 黃藥師・奇門遁甲 ────────────

    [Fact]
    public void Huangyaoshi_SwapsTwoOwnFaceUpPieces()
    {
        var room = Room("huangyaoshi").Put(0, 0, Chariot, Red).Put(2, 3, Horse, Red).Put(1, 1, General, Red)
            .Put(3, 3, Horse, Black).Put(3, 4, Soldier, Black);
        Assert.NotNull(Use(room, (0, 0), (1, 1)));    // 含將
        Assert.NotNull(Use(room, (0, 0), (3, 3)));    // 含敵子
        Assert.NotNull(Use(room, (0, 0)));            // 只選一個
        Assert.NotNull(Use(room, (0, 0), (0, 0)));    // 重複
        Assert.Null(Use(room, (0, 0), (2, 3)));
        Assert.Equal(Horse, room.Board[0, 0]!.Type);
        Assert.Equal(Chariot, room.Board[2, 3]!.Type);
    }

    [Fact]
    public void Huangyaoshi_NeedsTwoOwnFaceUpPieces()
    {
        var room = Room("huangyaoshi").Put(0, 0, Chariot, Red).Put(1, 1, General, Red).Put(3, 3, Horse, Black)
            .Put(3, 4, Soldier, Black).Put(2, 2, Soldier, Red, faceDown: true);
        Assert.Equal(SkillAvailability.NoTarget, SkillEngine.Check(room, 0));
    }

    // ──────────── 張無忌・乾坤大挪移 ────────────

    [Fact]
    public void Zhangwuji_SwapsTwoPieces_NeverFaceUpGeneral_AtLeastOneFaceUp()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            var room = Room("zhangwuji").Put(0, 0, General, Red).Put(0, 1, General, Black)
                .Put(1, 0, Chariot, Red).Put(1, 1, Horse, Black).Put(2, 0, Soldier, Red, faceDown: true)
                .Put(2, 1, Soldier, Black, faceDown: true).Put(3, 0, Cannon, Red, faceDown: true);
            room.Skill!.Rng = new Random(seed);
            var generalRed = room.Board[0, 0]; var generalBlack = room.Board[0, 1];
            var before = SkillBoard.Pieces(room.Board).ToDictionary(t => (t.Row, t.Col), t => t.Piece);

            var (err, outcome, _) = SkillEngine.Use(room, RedId, new List<CellRef>());
            Assert.Null(err);
            Assert.Equal(2, outcome!.Cells.Count);
            Assert.Same(generalRed, room.Board[0, 0]);
            Assert.Same(generalBlack, room.Board[0, 1]);
            var (a, b) = (outcome.Cells[0], outcome.Cells[1]);
            Assert.True(!before[(a.Row, a.Col)].IsFaceDown || !before[(b.Row, b.Col)].IsFaceDown);
            Assert.Same(before[(a.Row, a.Col)], room.Board[b.Row, b.Col]);
            Assert.Same(before[(b.Row, b.Col)], room.Board[a.Row, a.Col]);
        }
    }

    [Fact]
    public void Zhangwuji_NoTarget_WhenNothingFaceUpToSwap()
    {
        var room = Room("zhangwuji").Put(0, 0, General, Red).Put(0, 1, General, Black)
            .Put(1, 0, Soldier, Red, faceDown: true).Put(1, 1, Soldier, Black, faceDown: true)
            .Put(2, 0, Cannon, Red, faceDown: true);
        Assert.Equal(SkillAvailability.NoTarget, SkillEngine.Check(room, 0));
    }

    // ──────────── 鰲拜・玉石俱焚 ────────────

    private GameRoom Yushi()
    {
        var room = Room("aobai").Put(1, 1, Soldier, Red).Put(1, 2, Chariot, Black).Put(3, 7, Cannon, Black)
            .Put(3, 6, Soldier, Red).Put(0, 7, Soldier, Red);
        Assert.Null(Use(room, (1, 1)));
        room.CurrentTurnConnectionId = BlackId;
        return room;
    }

    [Fact]
    public void Aobai_CapturerIsRemovedWithTarget()
    {
        var room = Yushi();
        var result = _logic.ExecuteMove(room, 1, 2, 1, 1);
        Assert.True(result.IsCapture);
        Assert.True(result.Detonated);
        Assert.Null(room.Board[1, 1]);
        Assert.Null(room.Board[1, 2]);
        Assert.Empty(room.Skill!.Effects);
    }

    [Fact]
    public void Aobai_CannonCapturingOverScreenAlsoExplodes()
    {
        var room = Room("aobai").Put(0, 0, Soldier, Red).Put(0, 1, Soldier, Red).Put(0, 3, Cannon, Black)
            .Put(3, 6, Soldier, Red).Put(3, 7, Soldier, Black);
        Assert.Null(Use(room, (0, 0)));
        room.CurrentTurnConnectionId = BlackId;
        // 砲在 (0,3)，隔著 (0,1) 的卒吃不到 (0,0)：改成砲在 (0,2)，炮架 (0,1)，目標 (0,0)
        room.Board[0, 3] = null;
        room.Put(0, 2, Cannon, Black);
        var result = _logic.ExecuteMove(room, 0, 2, 0, 0);
        Assert.True(result.Detonated);
        Assert.Null(room.Board[0, 0]);
        Assert.Null(room.Board[0, 2]);
    }

    [Fact]
    public void Aobai_GeneralCapturingDoesNotExplode()
    {
        var room = Room("aobai").Put(1, 1, Soldier, Red).Put(1, 2, General, Black).Put(3, 7, Cannon, Black)
            .Put(3, 6, Soldier, Red).Put(0, 7, Soldier, Red);
        // 將不能吃卒（標準規則），改用士：把守護目標換成士
        room.Board[1, 1] = null;
        room.Put(1, 1, Advisor, Red);
        Assert.Null(Use(room, (1, 1)));
        room.CurrentTurnConnectionId = BlackId;
        var result = _logic.ExecuteMove(room, 1, 2, 1, 1);
        Assert.True(result.IsCapture);
        Assert.False(result.Detonated);
        Assert.Equal(General, room.Board[1, 1]!.Type);
    }

    [Fact]
    public void Aobai_ExpiresAfterFiveOpponentMoves()
    {
        var room = Yushi();
        for (int i = 0; i < 5; i++)
        {
            Assert.Single(room.Skill!.Effects);
            room.CurrentTurnConnectionId = BlackId;
            _logic.ExecuteMove(room, i % 2 == 0 ? 3 : 2, 7, i % 2 == 0 ? 2 : 3, 7);   // 黑砲來回走，不吃子
        }
        Assert.Empty(room.Skill!.Effects);
    }

    [Fact]
    public void Aobai_EffectClearedWhenFewerThanFivePieces()
    {
        var room = Room("aobai").Put(1, 1, Soldier, Red).Put(1, 2, Chariot, Black).Put(3, 7, Soldier, Black)
            .Put(3, 6, Soldier, Red).Put(0, 7, Soldier, Red);
        Assert.Null(Use(room, (1, 1)));
        room.CurrentTurnConnectionId = RedId;
        _logic.ExecuteMove(room, 0, 7, 0, 6);          // 紅走一手，不吃子，仍 5 枚
        Assert.Single(room.Skill!.Effects);
        room.CurrentTurnConnectionId = RedId;
        room.Board[3, 7] = null;                       // 盤上剩 4 枚
        _logic.ExecuteMove(room, 0, 6, 0, 5);
        Assert.Empty(room.Skill.Effects);
    }

    [Fact]
    public void Aobai_BothSidesWipedOutIsDraw()
    {
        var room = Room("aobai").Put(1, 1, Soldier, Red).Put(1, 2, Chariot, Black);
        room.Players[0].CharacterId = "aobai";
        // 5 枚限制只管發動；這裡直接放進效果模擬已發動的局面
        room.Skill!.Effects.Add(new SkillEffect
        { Kind = SkillEffectKind.Detonate, CasterSeat = 0, Target = room.Board[1, 1]!, Remaining = 5 });
        room.CurrentTurnConnectionId = BlackId;
        var result = _logic.ExecuteMove(room, 1, 2, 1, 1);
        Assert.Equal("draw", result.WinnerId);
    }

    // ──────────── 開局重置與 AI 守規矩 ────────────

    [Fact]
    public void StartGame_RebuildsSkillState()
    {
        var room = Room("guojing");
        room.Skill!.Seats[0].Used = true;
        _logic.StartGame(room);
        Assert.False(room.Skill.Seats[0].Used);
        Assert.Empty(room.Skill.Effects);
    }

    [Fact]
    public async Task Ai_RespectsProtectionEffect()
    {
        var room = Room("guojing").Put(1, 1, Soldier, Red).Put(1, 2, Chariot, Black).Put(3, 7, Soldier, Black)
            .Put(3, 6, Soldier, Red).Put(0, 7, Soldier, Red);
        Assert.Null(Use(room, (1, 1)));
        room.Players[1].IsAi = true;
        room.Players[1].ConnectionId = "AI_B";
        room.CurrentTurnConnectionId = "AI_B";
        var ai = new SkillDarkAi(new DarkChessAi(), _logic);
        for (int i = 0; i < 30; i++)
        {
            var action = await ai.ChooseActionAsync(room, "AI_B", "Easy");
            Assert.NotNull(action);
            if (action!.Type == AiActionType.Move)
                Assert.True(_logic.ValidateMove(room, "AI_B", action.FromRow, action.FromCol, action.ToRow, action.ToCol).IsValid);
        }
    }
}
