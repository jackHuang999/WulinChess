using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Skills;
using static WulinChess.Api.Models.Enums.PieceColor;
using static WulinChess.Api.Models.Enums.PieceType;
using static WulinChess.Tests.DarkTestRoom;

namespace WulinChess.Tests;

/// <summary>絕技暗棋 M3：其餘 14 招。紅方（座位 0）是發動者，黑方（座位 1）是對手。</summary>
public class SkillDarkMoreSkillsTests
{
    private readonly SkillDarkLogicService _logic = new(new GameLogicService());

    private static GameRoom Room(string characterId, int redMoves = 3)
    {
        var room = Empty();
        room.Variant = GameVariant.DarkSkill;
        room.Players[0].CharacterId = characterId;
        room.Skill = new SkillState { Rng = new Random(11) };
        room.Skill.Seats[0].Moves = redMoves;
        return room;
    }

    /// <summary>補幾枚不礙事的棋子讓盤上滿 5 枚以上（放在遠角，不與測試的棋子相鄰）。</summary>
    private static GameRoom Fill(GameRoom room)
    {
        if (room.Board[3, 7] == null) room.Put(3, 7, Soldier, Black);
        if (room.Board[0, 7] == null) room.Put(0, 7, Soldier, Red);
        if (room.Board[3, 0] == null) room.Put(3, 0, Soldier, Red);
        return room;
    }

    private static List<CellRef> Cells(params (int r, int c)[] cs) => cs.Select(x => new CellRef(x.r, x.c)).ToList();
    private static string? Use(GameRoom room, params (int r, int c)[] targets) =>
        SkillEngine.Use(room, RedId, Cells(targets)).Error;
    private bool Valid(GameRoom room, string who, int fr, int fc, int tr, int tc) =>
        _logic.ValidateMove(room, who, fr, fc, tr, tc).IsValid;
    private void BlackMoves(GameRoom room, int fr, int fc, int tr, int tc)
    {
        room.CurrentTurnConnectionId = BlackId;
        _logic.ExecuteMove(room, fr, fc, tr, tc);
    }

    // ──────────── 張三丰・以靜制動 ────────────

    [Fact]
    public void Jingzhi_FrozenPieceCannotMoveOrCapture_ForTwoOpponentMoves()
    {
        var room = Fill(Room("zhangsanfeng")).Put(1, 1, Soldier, Red).Put(1, 2, Horse, Black).Put(2, 6, Soldier, Black);
        Assert.NotNull(Use(room, (1, 1)));   // 只能選敵方明子
        Assert.Null(Use(room, (1, 2)));
        room.CurrentTurnConnectionId = BlackId;
        Assert.False(Valid(room, BlackId, 1, 2, 1, 1));   // 不能吃
        Assert.False(Valid(room, BlackId, 1, 2, 2, 2));   // 也不能走
        BlackMoves(room, 2, 6, 2, 5);
        Assert.Single(room.Skill!.Effects);
        room.CurrentTurnConnectionId = BlackId;
        Assert.False(Valid(room, BlackId, 1, 2, 2, 2));
        BlackMoves(room, 2, 5, 2, 6);
        Assert.Empty(room.Skill.Effects);
        room.CurrentTurnConnectionId = BlackId;
        Assert.True(Valid(room, BlackId, 1, 2, 2, 2));
    }

    // ──────────── 掃地僧・佛門止戈 ────────────

    [Fact]
    public void Zhige_NoCaptureByAnyone_UntilOpponentsNextMoveDone()
    {
        var room = Fill(Room("saodiseng")).Put(1, 1, Chariot, Red).Put(1, 2, Soldier, Black).Put(0, 4, General, Red)
            .Put(0, 5, Advisor, Black).Put(2, 5, Soldier, Red);
        Assert.True(Valid(room, RedId, 1, 1, 1, 2));          // 發動前吃得到
        Assert.Null(Use(room));
        Assert.False(Valid(room, RedId, 1, 1, 1, 2));         // 自己這一手不能吃
        Assert.False(Valid(room, RedId, 0, 4, 0, 5));         // 將／帥也一樣
        _logic.ExecuteMove(room, 2, 5, 2, 4);                 // 紅走一手
        Assert.Single(room.Skill!.Effects);
        room.CurrentTurnConnectionId = BlackId;
        Assert.False(Valid(room, BlackId, 0, 5, 0, 4));       // 黑的士本可吃帥，止戈中不行
        BlackMoves(room, 3, 7, 2, 7);
        Assert.Empty(room.Skill.Effects);                     // 對手這一手後結束
        room.CurrentTurnConnectionId = RedId;
        Assert.True(Valid(room, RedId, 1, 1, 1, 2));
    }

    // ──────────── 黃蓉・瞞天過海 ────────────

    [Fact]
    public void Mantian_HidesAnyFaceUpNonGeneralPiece()
    {
        var room = Fill(Room("huangrong")).Put(1, 1, Chariot, Red).Put(1, 2, Horse, Black).Put(2, 2, General, Black);
        Assert.NotNull(Use(room, (2, 2), (1, 1), (1, 2)));   // 將／帥不能指定
        Assert.NotNull(Use(room, (1, 2)));                   // 要選滿 3 枚
        Assert.NotNull(Use(room, (1, 2), (1, 2), (1, 1)));   // 不能重複
        Assert.Null(Use(room, (1, 2), (1, 1), (3, 7)));      // 敵我皆可
        Assert.True(room.Board[1, 2]!.IsFaceDown);
        Assert.True(room.Board[1, 1]!.IsFaceDown);
        Assert.True(room.Board[3, 7]!.IsFaceDown);
        Assert.Equal(Horse, room.Board[1, 2]!.Type);
        var cell = GameStateMapper.ToCells(room).Single(c => c is { Row: 1, Col: 2 });
        Assert.Null(cell.PieceType);   // 公開資料不外洩
    }

    [Fact]
    public void Mantian_CanHideOwnPiece()
    {
        var room = Fill(Room("huangrong")).Put(1, 1, Chariot, Red).Put(1, 2, Horse, Black);
        Assert.Contains(SkillCatalog.For("huangrong")!.Candidates(room, 0), c => c is { Row: 1, Col: 1 });
        Assert.Equal(3, SkillCatalog.For("huangrong")!.TargetCount(room));
        Assert.Null(Use(room, (1, 1), (1, 2), (0, 7)));
        Assert.True(room.Board[1, 1]!.IsFaceDown);
    }

    [Fact]
    public void Mantian_FewerThanThreeFaceUp_PicksAllOfThem()
    {
        var room = Room("huangrong").Put(1, 1, Chariot, Red).Put(1, 2, Horse, Black).Put(2, 2, General, Black)
            .Put(3, 7, Soldier, Black).Put(0, 7, Soldier, Red);
        foreach (var (r, c) in new[] { (3, 7), (0, 7) }) room.Board[r, c]!.IsFaceDown = true;
        var skill = SkillCatalog.For("huangrong")!;
        Assert.Equal(2, skill.TargetCount(room));
        Assert.Null(Use(room, (1, 1), (1, 2)));
    }

    // ──────────── 楊過・黯然銷魂 ────────────

    [Fact]
    public void Yangguo_CanCaptureOneRankHigher_OnlyThisMove()
    {
        var room = Fill(Room("yangguo")).Put(1, 1, Horse, Red).Put(1, 2, Chariot, Black).Put(2, 1, Elephant, Black);
        Assert.False(Valid(room, RedId, 1, 1, 1, 2));        // 馬本來吃不到車
        Assert.NotNull(Use(room, (1, 2)));                    // 要先選己方棋子
        Assert.Null(Use(room, (1, 1)));
        Assert.True(Valid(room, RedId, 1, 1, 1, 2));          // 大一級：車
        Assert.False(Valid(room, RedId, 1, 1, 2, 1));         // 大兩級：象不行
        var view = SkillEngine.View(room, RedId);
        Assert.Equal("Enhanced", view.Mode);
        Assert.Contains(view.ExtraMoves!, m => m is { FromRow: 1, FromCol: 1, ToRow: 1, ToCol: 2 });
        var result = _logic.ExecuteMove(room, 1, 1, 1, 2);
        Assert.True(result.IsCapture);
        Assert.Null(room.Skill!.Pending);                     // 用掉了
    }

    [Fact]
    public void Yangguo_ChosenPieceShowsRiseTagUntilMoveIsDone()
    {
        var room = Fill(Room("yangguo")).Put(1, 1, Horse, Red).Put(1, 2, Chariot, Black);
        Assert.Null(Use(room, (1, 1)));
        Assert.Contains(SkillEngine.DescribeEffects(room), e => e is { Kind: "Rise", Row: 1, Col: 1, Remaining: 1 });
        _logic.ExecuteMove(room, 1, 1, 1, 2);
        Assert.DoesNotContain(SkillEngine.DescribeEffects(room), e => e.Kind == "Rise");
    }

    [Fact]
    public void Yangguo_NeverCapturesGeneral_NotForCannon_AndUnusedPendingExpires()
    {
        var room = Fill(Room("yangguo")).Put(1, 1, Advisor, Red).Put(1, 2, General, Black).Put(2, 5, Cannon, Red).Put(2, 4, Horse, Black)
            .Put(3, 3, Horse, Red).Put(3, 4, Chariot, Black);   // 讓絕技至少有一個合法用途
        Assert.Null(Use(room, (3, 3)));
        Assert.False(Valid(room, RedId, 1, 1, 1, 2));         // 士不能靠絕技吃將
        Assert.False(Valid(room, RedId, 2, 5, 2, 4));         // 砲不適用
        _logic.ExecuteMove(room, 1, 1, 0, 1);                 // 這一手改走別的，加強作廢
        Assert.Null(room.Skill!.Pending);
    }

    // ──────────── 蕭峰・擒龍功 ────────────

    [Fact]
    public void Qinlong_MovesEnemyPieceOneStepToChosenEmptyCell()
    {
        var room = Fill(Room("xiaofeng")).Put(1, 1, Soldier, Red).Put(1, 2, Horse, Black).Put(1, 3, Soldier, Black);
        var skill = SkillCatalog.For("xiaofeng")!;
        Assert.Equal(2, skill.TargetCount(room));
        Assert.NotNull(Use(room, (1, 1), (0, 1)));            // 第一個必須是敵子
        Assert.NotNull(Use(room, (1, 2), (1, 3)));            // 目的格被佔
        Assert.NotNull(Use(room, (1, 2), (3, 3)));            // 不是旁邊一格
        var next = skill.NextMap(room, 0)!;
        Assert.Contains(new CellRef(2, 2), next[new CellRef(1, 2)]);
        Assert.Null(Use(room, (1, 2), (2, 2)));
        Assert.Null(room.Board[1, 2]);
        Assert.Equal(Horse, room.Board[2, 2]!.Type);
    }

    // ──────────── 段譽・凌波微步 ────────────

    [Fact]
    public void Lingbo_TwoStepsToEmptyCells_CanTurn_NotThroughBlockers()
    {
        var room = Fill(Room("duanyu")).Put(1, 1, Soldier, Red).Put(2, 1, Horse, Black);
        Assert.Null(Use(room, (1, 1)));
        Assert.True(Valid(room, RedId, 1, 1, 1, 3));          // 直走兩步
        Assert.True(Valid(room, RedId, 1, 1, 2, 2));          // 轉彎：(1,2) 空
        Assert.False(Valid(room, RedId, 1, 1, 3, 1));         // 中間 (2,1) 有子
        Assert.False(Valid(room, RedId, 1, 1, 2, 1));         // 吃子不行（本來也吃得到，這裡是敵馬…卒吃馬不合等級）
        room.Put(1, 2, Soldier, Black);
        Assert.True(Valid(room, RedId, 1, 1, 2, 2) == false || room.Board[2, 1] == null);   // 兩條路都被擋才不行
    }

    [Fact]
    public void Lingbo_DiagonalNeedsAtLeastOneOpenPath()
    {
        var room = Fill(Room("duanyu")).Put(1, 1, Soldier, Red).Put(1, 2, Horse, Black).Put(2, 1, Horse, Black);
        Assert.Null(Use(room, (1, 1)));
        Assert.False(Valid(room, RedId, 1, 1, 2, 2));         // (1,2)、(2,1) 都被擋
    }

    // ──────────── 令狐沖・醉劍斜斬 ────────────

    [Fact]
    public void Zuijian_DiagonalMoveAndCapture_ByRank_NotGeneral_NotCannon()
    {
        var room = Fill(Room("linghuchong")).Put(1, 1, Horse, Red).Put(0, 0, Soldier, Black).Put(2, 0, Chariot, Black)
            .Put(0, 2, General, Black).Put(2, 5, Cannon, Red).Put(1, 6, Soldier, Black);
        Assert.Null(Use(room, (1, 1)));
        Assert.True(Valid(room, RedId, 1, 1, 2, 2));          // 斜走到空格
        Assert.True(Valid(room, RedId, 1, 1, 0, 0));          // 斜吃卒
        Assert.False(Valid(room, RedId, 1, 1, 2, 0));         // 車太大
        Assert.False(Valid(room, RedId, 1, 1, 0, 2));         // 不能吃將
        Assert.False(Valid(room, RedId, 2, 5, 1, 6));         // 砲不適用
    }

    // ──────────── 風清揚・獨孤劍意 ────────────

    [Fact]
    public void Dugu_CaptureAcrossOneEmptyCell_ByRank()
    {
        var room = Fill(Room("fengqingyang")).Put(1, 0, Chariot, Red).Put(1, 2, Horse, Black).Put(0, 0, General, Black);
        Assert.Null(Use(room, (1, 0)));
        Assert.True(Valid(room, RedId, 1, 0, 1, 2));
        room.Put(1, 1, Soldier, Black);
        Assert.False(Valid(room, RedId, 1, 0, 1, 2));         // 中間不是空格
        room.Board[1, 1] = null;
        room.Board[1, 2] = new Piece { Type = General, Color = Black, IsFaceDown = false };
        Assert.False(Valid(room, RedId, 1, 0, 1, 2));         // 不能吃將
    }

    // ──────────── 金輪法王・金輪飛擊 ────────────

    [Fact]
    public void Jinlun_CaptureOverExactlyOnePiece_ByRank()
    {
        var room = Fill(Room("jinlunfawang")).Put(1, 0, Chariot, Red).Put(1, 2, Soldier, Black).Put(1, 5, Horse, Black);
        Assert.Null(Use(room, (1, 0)));
        Assert.True(Valid(room, RedId, 1, 0, 1, 5));          // 隔著 (1,2) 一子
        room.Put(1, 3, Soldier, Red);
        Assert.False(Valid(room, RedId, 1, 0, 1, 5));         // 隔兩子不行
        room.Board[1, 3] = null;
        room.Board[1, 2] = new Piece { Type = Soldier, Color = Black, IsFaceDown = true };   // 炮架可以是暗子
        Assert.True(Valid(room, RedId, 1, 0, 1, 5));
    }

    [Theory]
    [InlineData("yangguo")]
    [InlineData("duanyu")]
    [InlineData("linghuchong")]
    [InlineData("fengqingyang")]
    [InlineData("jinlunfawang")]
    public void EnhancedMoveSkills_CannotSelectGeneral(string characterId)
    {
        var room = Fill(Room(characterId)).Put(1, 1, General, Red);
        Assert.DoesNotContain(new CellRef(1, 1), SkillCatalog.For(characterId)!.Candidates(room, 0));
        Assert.NotNull(Use(room, (1, 1)));
    }

    // ──────────── 韋小寶・神行百變 ────────────

    [Fact]
    public void Shenxing_TeleportsOwnPieceToRandomEmptyCell()
    {
        var room = Fill(Room("weixiaobao")).Put(1, 1, Chariot, Red).Put(1, 2, General, Red);
        Assert.NotNull(Use(room, (1, 2)));                    // 不能選將／帥
        var (err, outcome, _) = SkillEngine.Use(room, RedId, Cells((1, 1)));
        Assert.Null(err);
        Assert.Null(room.Board[1, 1]);
        var dest = outcome!.Cells[1];
        Assert.Equal(Chariot, room.Board[dest.Row, dest.Col]!.Type);
        Assert.True(outcome.Swapped);
    }

    [Fact]
    public void Shenxing_NeedsAnEmptyCell()
    {
        var room = Room("weixiaobao");
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 8; c++)
                room.Put(r, c, r == 0 && c == 0 ? Chariot : Soldier, c == 0 ? Red : Black, faceDown: r != 0 || c != 0);
        Assert.Equal(SkillAvailability.NoTarget, SkillEngine.Check(room, 0));
    }

    // ──────────── 周伯通・左右互搏 ────────────

    [Fact]
    public void Zuoyou_FlipTwice_TurnPassesAfterSecond()
    {
        var room = Fill(Room("zhoubotong")).Put(0, 0, Soldier, Red, faceDown: true).Put(0, 1, Soldier, Black, faceDown: true)
            .Put(0, 2, Chariot, Red, faceDown: true);
        Assert.Null(Use(room));
        var first = _logic.ExecuteFlip(room, 0, 0);
        Assert.Equal(RedId, first.NextTurnConnectionId);       // 沒換手
        Assert.Equal(3, room.Skill!.Seats[0].Moves);
        Assert.Equal("SecondFlip", SkillEngine.View(room, RedId).Mode);
        Assert.False(Valid(room, RedId, 3, 0, 2, 0));          // 這時不能走子
        var second = _logic.ExecuteFlip(room, 0, 1);
        Assert.Equal(BlackId, second.NextTurnConnectionId);
        Assert.Equal(4, room.Skill.Seats[0].Moves);
        Assert.Null(room.Skill.Step);
    }

    [Fact]
    public void Zuoyou_CanSkipSecondFlip()
    {
        var room = Fill(Room("zhoubotong")).Put(0, 0, Soldier, Red, faceDown: true).Put(0, 1, Soldier, Black, faceDown: true);
        Assert.Null(Use(room));
        _logic.ExecuteFlip(room, 0, 0);
        var (err, winner, _) = _logic.SkipStep(room, RedId);
        Assert.Null(err);
        Assert.Null(winner);
        Assert.Equal(BlackId, room.CurrentTurnConnectionId);
        Assert.Equal(4, room.Skill!.Seats[0].Moves);
    }

    [Fact]
    public void Zuoyou_NeedsTwoFaceDownPieces()
    {
        var room = Fill(Room("zhoubotong")).Put(0, 0, Soldier, Red, faceDown: true).Put(2, 3, Soldier, Red).Put(2, 4, Soldier, Black);
        Assert.Equal(SkillAvailability.NoTarget, SkillEngine.Check(room, 0));
    }

    // ──────────── 陳近南・天地會援軍 ────────────

    [Fact]
    public void Tiandihui_RevivesCapturedSoldier_NotNextToEnemy()
    {
        var room = Fill(Room("chenjinnan")).Put(1, 1, Soldier, Red).Put(1, 2, Chariot, Black).Put(2, 7, Soldier, Black).Put(0, 6, Soldier, Red);
        Assert.Equal(SkillAvailability.NoTarget, SkillEngine.Check(room, 0));   // 還沒有兵被吃
        room.CurrentTurnConnectionId = BlackId;
        _logic.ExecuteMove(room, 1, 2, 1, 1);                                    // 黑車吃掉紅卒
        Assert.Equal(1, room.Skill!.CapturedSoldiers[0]);
        room.CurrentTurnConnectionId = RedId;
        var skill = SkillCatalog.For("chenjinnan")!;
        var candidates = skill.Candidates(room, 0);
        Assert.DoesNotContain(new CellRef(1, 2), candidates);                    // 敵車旁邊
        Assert.DoesNotContain(new CellRef(0, 1), candidates);
        Assert.NotNull(Use(room, (1, 2)));
        Assert.Null(Use(room, (2, 4)));
        Assert.Equal(Soldier, room.Board[2, 4]!.Type);
        Assert.Equal(Red, room.Board[2, 4]!.Color);
        Assert.Equal(0, room.Skill.CapturedSoldiers[0]);
    }

    // ──────────── 東方不敗・葵花神速 ────────────

    [Fact]
    public void Kuihua_AfterCaptureSamePieceMovesOneMore_OrSkips()
    {
        var room = Fill(Room("dongfangbubai")).Put(1, 1, Chariot, Red).Put(1, 2, Soldier, Black).Put(2, 3, Soldier, Red);
        Assert.Null(Use(room));
        var result = _logic.ExecuteMove(room, 1, 1, 1, 2);
        Assert.True(result.IsCapture);
        Assert.Equal(RedId, result.NextTurnConnectionId);      // 沒換手
        var view = SkillEngine.View(room, RedId);
        Assert.Equal("BonusMove", view.Mode);
        Assert.All(view.ExtraMoves!, m => Assert.Equal((1, 2), (m.FromRow, m.FromCol)));
        Assert.False(Valid(room, RedId, 2, 3, 2, 4));          // 別的棋子不能動
        Assert.False(Valid(room, RedId, 1, 2, 1, 2));
        Assert.True(Valid(room, RedId, 1, 2, 1, 3));
        var bonus = _logic.ExecuteMove(room, 1, 2, 1, 3);
        Assert.Equal(BlackId, bonus.NextTurnConnectionId);
        Assert.Null(room.Skill!.Step);
        Assert.Equal(4, room.Skill.Seats[0].Moves);            // 兩步只算一手
    }

    [Fact]
    public void Kuihua_NoCapture_TurnPassesNormally_AndSkipWorks()
    {
        var room = Fill(Room("dongfangbubai")).Put(1, 1, Chariot, Red).Put(1, 2, Soldier, Black);
        Assert.Null(Use(room));
        var plain = _logic.ExecuteMove(room, 1, 1, 2, 1);
        Assert.Equal(BlackId, plain.NextTurnConnectionId);
        Assert.Null(room.Skill!.Pending);

        var room2 = Fill(Room("dongfangbubai")).Put(1, 1, Chariot, Red).Put(1, 2, Soldier, Black);
        Assert.Null(Use(room2));
        _logic.ExecuteMove(room2, 1, 1, 1, 2);
        var (err, _, _) = _logic.SkipStep(room2, RedId);
        Assert.Null(err);
        Assert.Equal(BlackId, room2.CurrentTurnConnectionId);
    }

    // ──────────── 歐陽鋒・蛇毒 ────────────

    [Fact]
    public void Shedu_PoisonedPieceDisappearsAfterFourOpponentMoves()
    {
        var room = Room("ouyangfeng").Put(1, 1, Soldier, Red).Put(0, 7, Soldier, Red).Put(3, 0, Soldier, Red)
            .Put(1, 5, Horse, Black).Put(3, 7, Soldier, Black);
        Assert.NotNull(Use(room, (1, 1)));                     // 只能選敵方明子
        Assert.Null(Use(room, (1, 5)));
        List<CellRef>? removed = null;
        for (int i = 0; i < 4; i++)
        {
            Assert.NotNull(room.Board[1, 5]);
            room.CurrentTurnConnectionId = BlackId;
            var r = _logic.ExecuteMove(room, i % 2 == 0 ? 3 : 2, 7, i % 2 == 0 ? 2 : 3, 7);
            removed = r.Removed;
        }
        Assert.Null(room.Board[1, 5]);
        Assert.NotNull(removed);
        Assert.Contains(new CellRef(1, 5), removed!);
        Assert.Empty(room.Skill!.Effects);
    }

    [Fact]
    public void Shedu_PiecesKeepMovingAndCapturingWhilePoisoned()
    {
        var room = Fill(Room("ouyangfeng")).Put(1, 1, Soldier, Red).Put(1, 2, Horse, Black);
        Assert.Null(Use(room, (1, 2)));
        room.CurrentTurnConnectionId = BlackId;
        Assert.True(Valid(room, BlackId, 1, 2, 1, 1));         // 照常能吃
    }
}
