using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Xiangqi;
using static WulinChess.Api.Services.Xiangqi.XiangqiPlyKind;

namespace WulinChess.Tests;

public class XiangqiRepetitionTests
{
    private const string RedId = "red", BlackId = "black";
    private readonly XiangqiLogicService _logic = new();

    private static GameRoom Room(string fen)
    {
        var position = XiangqiPosition.FromFen(fen);
        var room = new GameRoom
        {
            RoomId = "test", Variant = GameVariant.Xiangqi, Status = GameStatus.InProgress,
            Board = position.ToBoard(),
            CurrentTurnConnectionId = position.SideToMove == XiangqiPosition.Red ? RedId : BlackId,
        };
        room.Players.Add(new Player { ConnectionId = RedId, Color = PieceColor.Red });
        room.Players.Add(new Player { ConnectionId = BlackId, Color = PieceColor.Black });
        return room;
    }

    /// <summary>驗證並執行一步（起列、起行、終列、終行）。</summary>
    private MoveResultDto Play(GameRoom room, (int Fr, int Fc, int Tr, int Tc) m)
    {
        var check = _logic.ValidateMove(room, room.CurrentTurnConnectionId!, m.Fr, m.Fc, m.Tr, m.Tc);
        Assert.True(check.IsValid, $"{m}: {check.ErrorMsg}");
        return _logic.ExecuteMove(room, m.Fr, m.Fc, m.Tr, m.Tc);
    }

    /// <summary>先走 opening，再反覆走 cycle 直到分出結果；回傳每一步的結果。</summary>
    private List<MoveResultDto> Repeat(GameRoom room, (int, int, int, int)[] opening, (int, int, int, int)[] cycle)
    {
        var results = opening.Select(m => Play(room, m)).ToList();
        for (int i = 0; i < 40 && results.LastOrDefault()?.WinnerId == null; i++)
            results.Add(Play(room, cycle[i % cycle.Length]));
        return results;
    }

    // ──────────── 固定棋譜重播 ────────────

    // 紅車在 4、5 兩路來回將軍，黑將左右閃避
    private const string CheckFen = "4k4/9/9/9/9/R8/9/9/9/3K5 w";
    private static readonly (int, int, int, int)[] CheckOpening = { (5, 0, 5, 4) };
    private static readonly (int, int, int, int)[] CheckCycle = { (0, 4, 0, 5), (5, 4, 5, 5), (0, 5, 0, 4), (5, 5, 5, 4) };

    [Fact]
    public void PerpetualCheck_AgainstIdle_Loses()
    {
        var room = Room(CheckFen);

        var results = Repeat(room, CheckOpening, CheckCycle);

        Assert.Equal(9, results.Count);                       // 第 3 次出現同一局面
        Assert.Equal(BlackId, results[^1].WinnerId);
        Assert.Equal("PerpetualCheck", room.EndReason);
        Assert.Equal("Check", results[4].RepetitionWarning);  // 第 2 次出現時警告
        Assert.All(results.Take(4), r => Assert.Null(r.RepetitionWarning));
        Assert.Null(results[5].RepetitionWarning);            // 閒著的一方不警告
    }

    [Fact]
    public void PerpetualChase_OfUndefendedCannon_Loses()
    {
        var room = Room("3k5/9/1c7/9/9/R8/9/9/9/5K3 w");

        var results = Repeat(room, new[] { (5, 0, 5, 1) }, new[] { (2, 1, 2, 2), (5, 1, 5, 2), (2, 2, 2, 1), (5, 2, 5, 1) });

        Assert.Equal(BlackId, results[^1].WinnerId);
        Assert.Equal("PerpetualChase", room.EndReason);
        Assert.Equal("Chase", results[4].RepetitionWarning);
    }

    [Fact]
    public void IdleRepetition_IsDraw()
    {
        var room = Room(XiangqiPosition.StartFen);

        var results = Repeat(room, Array.Empty<(int, int, int, int)>(),
            new[] { (9, 1, 7, 2), (0, 1, 2, 2), (7, 2, 9, 1), (2, 2, 0, 1) });

        Assert.Equal(8, results.Count);
        Assert.Equal("draw", results[^1].WinnerId);
        Assert.Equal("Repetition", room.EndReason);
        Assert.All(results, r => Assert.Null(r.RepetitionWarning));
    }

    [Fact]
    public void ChasingADefendedPiece_IsOnlyIdle()
    {
        // 同樣的追炮，但 2 路兩個落點都有黑車保護
        var room = Room("3k5/9/1c6r/9/9/R8/9/9/9/5K3 w");

        Repeat(room, new[] { (5, 0, 5, 1) }, new[] { (2, 1, 2, 2), (5, 1, 5, 2), (2, 2, 2, 1), (5, 2, 5, 1) });

        Assert.Equal("Repetition", room.EndReason);
        Assert.Equal("draw", room.WinnerId);
    }

    // ──────────── 2.7 判定表（含雙方同時違例的組合）────────────

    [Theory]
    [InlineData(Check, Idle, XiangqiPosition.Red, "PerpetualCheck")]
    [InlineData(Idle, Check, XiangqiPosition.Black, "PerpetualCheck")]
    [InlineData(Check, Check, -1, "Repetition")]
    [InlineData(Chase, Idle, XiangqiPosition.Red, "PerpetualChase")]
    [InlineData(Idle, Chase, XiangqiPosition.Black, "PerpetualChase")]
    [InlineData(Chase, Chase, -1, "Repetition")]
    [InlineData(Check, Chase, XiangqiPosition.Red, "PerpetualCheck")]
    [InlineData(Chase, Check, XiangqiPosition.Black, "PerpetualCheck")]
    [InlineData(Idle, Idle, -1, "Repetition")]
    public void VerdictTable(XiangqiPlyKind red, XiangqiPlyKind black, int loser, string reason)
    {
        var verdict = RepetitionJudge.Judge(Cycle(red, red, black, black));

        Assert.Equal((loser < 0 ? (int?)null : loser, reason), (verdict!.LoserSide, verdict.Reason));
    }

    [Fact]
    public void AlternatingCheckAndChase_CountsAsPerpetualChase()
    {
        var verdict = RepetitionJudge.Judge(Cycle(Check, Chase, Idle, Idle));

        Assert.Equal((XiangqiPosition.Red, "PerpetualChase"), (verdict!.LoserSide!.Value, verdict.Reason));
    }

    [Fact]
    public void OneIdleMoveInTheCycle_BreaksTheViolation() =>
        Assert.Null(RepetitionJudge.Judge(Cycle(Check, Idle, Idle, Idle))!.LoserSide);

    /// <summary>虛構紀錄：同一局面出現三次，紅兩步性質為 r1、r2，黑為 b1、b2。</summary>
    private static List<XiangqiPly> Cycle(XiangqiPlyKind r1, XiangqiPlyKind r2, XiangqiPlyKind b1, XiangqiPlyKind b2)
    {
        var history = new List<XiangqiPly> { new(1, -1, Idle, false) };
        for (int i = 0; i < 2; i++)
        {
            history.Add(new(2, XiangqiPosition.Red, r1, false));
            history.Add(new(3, XiangqiPosition.Black, b1, false));
            history.Add(new(4, XiangqiPosition.Red, r2, false));
            history.Add(new(1, XiangqiPosition.Black, b2, false));
        }
        return history;
    }

    // ──────────── 「捉」的判定 ────────────

    [Theory]
    [InlineData("3k5/9/1c7/9/9/R8/9/9/9/5K3 w", 5, 0, 5, 1, Chase)]    // 車捉無根炮
    [InlineData("3k5/9/1c6r/9/9/R8/9/9/9/5K3 w", 5, 0, 2, 0, Idle)]    // 目標有保護
    [InlineData("3k5/9/9/1p7/9/R8/9/9/9/5K3 w", 5, 0, 5, 1, Idle)]     // 捉未過河的卒不算
    [InlineData("3k5/9/9/9/9/9/1p7/R8/9/5K3 w", 7, 0, 7, 1, Chase)]    // 過河卒可被捉
    [InlineData("3k5/9/9/9/9/9/c8/1P7/9/5K3 w", 7, 1, 6, 1, Idle)]     // 兵卒發起的不算
    [InlineData("3k5/9/9/9/1r7/9/9/9/R8/5K3 w", 8, 0, 8, 1, Idle)]     // 車對車可互吃是兌子
    public void Classify_Chase(string fen, int fr, int fc, int tr, int tc, XiangqiPlyKind expected) =>
        Assert.Equal(expected, RepetitionJudge.Classify(XiangqiPosition.FromFen(fen), XiangqiMove.Of(fr, fc, tr, tc)));

    [Fact]
    public void HorseAttackingADefendedChariot_IsStillAChase()
    {
        // 紅馬 (7,1)→(5,2) 威脅 (4,0) 的黑車，黑車有 (0,0) 的車保護
        var position = XiangqiPosition.FromFen("r2k5/9/9/9/r8/9/9/1N7/9/5K3 w");

        Assert.Equal(Chase, RepetitionJudge.Classify(position, XiangqiMove.Of(7, 1, 5, 2)));
    }

    [Fact]
    public void ExistingThreat_IsNotANewChase()
    {
        // 紅車本來就沿 1 路瞄著黑炮，沿同一路前進沒有產生新威脅
        var position = XiangqiPosition.FromFen("3k5/9/1c7/9/9/1R7/9/9/9/5K3 w");

        Assert.Equal(Idle, RepetitionJudge.Classify(position, XiangqiMove.Of(5, 1, 4, 1)));
        Assert.Equal("3k5/9/1c7/9/9/1R7/9/9/9/5K3 w - - 0 1", position.ToFen());
    }

    // ──────────── 自然限著 ────────────

    private static List<XiangqiPly> Quiet(int plies, Func<int, XiangqiPlyKind>? kind = null) =>
        Enumerable.Range(0, plies + 1)
            .Select(i => new XiangqiPly((ulong)i, i == 0 ? -1 : (i - 1) % 2, i == 0 ? Idle : kind?.Invoke(i) ?? Idle, false))
            .ToList();

    [Fact]
    public void NaturalLimit_IsSixtyRoundsWithoutCapture()
    {
        Assert.False(RepetitionJudge.NaturalLimitReached(Quiet(119)));
        Assert.True(RepetitionJudge.NaturalLimitReached(Quiet(120)));

        var history = Quiet(130);
        history[20] = history[20] with { Capture = true };
        Assert.False(RepetitionJudge.NaturalLimitReached(history));
    }

    [Fact]
    public void NaturalLimit_CountsAtMostTenChecksPerSide()
    {
        // 紅方前 15 步都在將軍：超出的 5 步與黑方的 5 步應將不計
        XiangqiPlyKind Kind(int i) => i % 2 == 1 && i <= 29 ? Check : Idle;

        Assert.False(RepetitionJudge.NaturalLimitReached(Quiet(129, Kind)));
        Assert.True(RepetitionJudge.NaturalLimitReached(Quiet(130, Kind)));
    }

    [Fact]
    public void NaturalLimit_EndsTheGame()
    {
        var room = Room(XiangqiPosition.StartFen);
        room.PositionHistory.AddRange(Quiet(119).Select(p => p with { Hash = p.Hash + 1000 }));

        var result = Play(room, (7, 1, 7, 4));

        Assert.Equal("draw", result.WinnerId);
        Assert.Equal("NaturalLimit", room.EndReason);
    }

    // ──────────── AI 不自犯 ────────────

    [Theory]
    [InlineData("Easy")]
    [InlineData("Normal")]
    [InlineData("Advanced")]
    [InlineData("Hard")]
    public async Task Ai_DoesNotMakeTheLosingRepetition(string difficulty)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            var room = Room(CheckFen);
            foreach (var m in CheckOpening.Concat(CheckCycle).Concat(CheckCycle.Take(3))) Play(room, m);
            Assert.Equal(RedId, room.CurrentTurnConnectionId);   // 再走 (5,5)→(5,4) 就長將判負

            var a = (await new XiangqiAi().ChooseActionAsync(room, RedId, difficulty))!;

            Assert.NotEqual((5, 5, 5, 4), (a.FromRow, a.FromCol, a.ToRow, a.ToCol));
        }
    }

    /// <summary>第 3 次重複由對手的應手完成時（長將的一方照樣判負），AI 也要提早避開。</summary>
    [Theory]
    [InlineData("Easy")]
    [InlineData("Advanced")]
    public async Task Ai_DoesNotLetTheOpponentCompleteALosingRepetition(string difficulty)
    {
        // 開局局面輪到紅方，所以第 3 次重複會落在黑方的步上
        const string fen = "5k3/9/9/9/9/4R4/9/9/9/3K5 w";
        var line = new[] { (5, 4, 5, 5), (0, 5, 0, 4), (5, 5, 5, 4), (0, 4, 0, 5), (5, 4, 5, 5), (0, 5, 0, 4) };
        var replay = Room(fen);
        foreach (var m in line.Append((5, 5, 5, 4)).Append((0, 4, 0, 5))) Play(replay, m);
        Assert.Equal((BlackId, "PerpetualCheck"), (replay.WinnerId, replay.EndReason));

        for (int attempt = 0; attempt < 10; attempt++)
        {
            var room = Room(fen);
            foreach (var m in line) Play(room, m);

            var a = (await new XiangqiAi().ChooseActionAsync(room, RedId, difficulty))!;

            Assert.NotEqual((5, 5, 5, 4), (a.FromRow, a.FromCol, a.ToRow, a.ToCol));
        }
    }

    // ──────────── 記譜 ────────────

    [Theory]
    [InlineData(XiangqiPosition.StartFen, 7, 7, 7, 4, "炮二平五")]
    [InlineData(XiangqiPosition.StartFen, 0, 7, 2, 6, "馬８進７")]
    [InlineData(XiangqiPosition.StartFen, 9, 7, 7, 6, "傌二進三")]
    [InlineData(XiangqiPosition.StartFen, 0, 8, 1, 8, "車９進１")]
    [InlineData(XiangqiPosition.StartFen, 9, 4, 8, 4, "帥五進一")]
    [InlineData(XiangqiPosition.StartFen, 6, 4, 5, 4, "兵五進一")]
    [InlineData(XiangqiPosition.StartFen, 9, 6, 7, 4, "相三進五")]
    [InlineData("3k5/9/9/9/9/4C4/9/4C4/9/5K3 w", 5, 4, 5, 0, "前炮平九")]
    [InlineData("3k5/9/9/9/9/4C4/9/4C4/9/5K3 w", 7, 4, 8, 4, "後炮退一")]
    [InlineData("3k5/4r4/9/4r4/9/9/9/9/9/5K3 b", 3, 4, 3, 0, "前車平１")]
    [InlineData("3k5/9/4P4/4P4/4P4/9/9/9/9/5K3 w", 3, 4, 3, 3, "中兵平六")]
    [InlineData("3k5/9/2P1P4/2P1P4/9/9/9/9/9/5K3 w", 2, 4, 2, 5, "前五平四")]
    public void Notation(string fen, int fr, int fc, int tr, int tc, string expected) =>
        Assert.Equal(expected, XiangqiNotation.Describe(XiangqiPosition.FromFen(fen).ToBoard(), fr, fc, tr, tc));

    [Fact]
    public void MoveList_IsRecordedAndClearedOnRestart()
    {
        var room = Room(XiangqiPosition.StartFen);

        Assert.Equal("炮二平五", Play(room, (7, 7, 7, 4)).Notation);
        Play(room, (0, 7, 2, 6));
        Assert.Equal(new[] { "炮二平五", "馬８進７" }, GameStateMapper.ToGameState(room).MoveList);

        room.Board = _logic.CreateBoard();
        _logic.StartGame(room);
        Assert.Empty(room.MoveList);
        Assert.Single(room.PositionHistory);
    }
}
