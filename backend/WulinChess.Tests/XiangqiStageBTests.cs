using System.Diagnostics;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Tests;

public class XiangqiStageBTests
{
    private static readonly XiangqiSearch.Profile[] Strong = { XiangqiAi.HardProfile, XiangqiAi.MasterProfile };

    // ──────────── 三步殺 ────────────

    /// <summary>
    /// 暴力驗算：輪走方能否在 n 步內必勝（將死或困斃）。checksOnly 只考慮連將（用來快速找題目）；
    /// 否則所有著法都算（含靜著殺）。
    /// </summary>
    private static bool ForcedMate(XiangqiPosition position, int n, bool checksOnly) =>
        XiangqiMoveGen.LegalMoves(position).Any(m => Mates(position, m, n, checksOnly));

    private static bool Mates(XiangqiPosition position, XiangqiMove move, int n, bool checksOnly)
    {
        int captured = position.Make(move);
        var replies = XiangqiMoveGen.LegalMoves(position);
        bool result = replies.Count == 0;
        if (!result && n > 1 && (!checksOnly || XiangqiMoveGen.InCheck(position, position.SideToMove)))
            result = replies.All(reply =>
            {
                int taken = position.Make(reply);
                bool still = ForcedMate(position, n - 1, checksOnly);
                position.Unmake(reply, taken);
                return still;
            });
        position.Unmake(move, captured);
        return result;
    }

    /// <summary>從隨機對局中收集「恰好三步殺」的局面。</summary>
    private static List<string> MateInThreePuzzles(int count)
    {
        var puzzles = new List<string>();
        var rng = new Random(11);
        for (int game = 0; game < 20000 && puzzles.Count < count; game++)
        {
            var position = XiangqiPosition.FromFen(XiangqiPosition.StartFen);
            for (int ply = 0; ply < 90; ply++)
            {
                var moves = XiangqiMoveGen.LegalMoves(position);
                if (moves.Count == 0) break;
                if (ply > 24 && ForcedMate(position, 3, checksOnly: true) && !ForcedMate(position, 2, checksOnly: false))
                {
                    puzzles.Add(position.ToFen());
                    break;
                }
                // 偏好吃子與將軍，讓局面較快變得尖銳
                var sharp = moves.Where(m => position.At(m.To) != 0).ToList();
                position.Make(sharp.Count > 0 && rng.Next(2) == 0 ? sharp[rng.Next(sharp.Count)] : moves[rng.Next(moves.Count)]);
            }
        }
        return puzzles;
    }

    [Fact]
    public void HardAndMaster_SolveMateInThree()
    {
        var puzzles = MateInThreePuzzles(8);
        Assert.Equal(8, puzzles.Count);

        foreach (var profile in Strong)
            foreach (var fen in puzzles)
            {
                var move = new XiangqiSearch(XiangqiPosition.FromFen(fen), profile, new Random(1)).Choose()!.Value;
                Assert.True(Mates(XiangqiPosition.FromFen(fen), move, 3, checksOnly: false), $"{profile.MaxDepth} 層漏掉三步殺：{fen} 走了 {move}");
            }
    }

    // ──────────── 搜尋 ────────────

    [Theory]
    [InlineData("4k4/R8/8R/9/9/9/9/9/9/3K5 w - - 0 1")]
    [InlineData("3k5/9/9/9/9/9/9/8r/r8/4K4 b - - 0 1")]
    public void HardAndMaster_TakeMateInOne(string fen)
    {
        foreach (var profile in Strong)
        {
            var position = XiangqiPosition.FromFen(fen);
            var move = new XiangqiSearch(position, profile).Choose()!.Value;
            position.Make(move);
            Assert.False(XiangqiMoveGen.HasLegalMove(position));
        }
    }

    [Fact]
    public void Master_ReachesItsTargetDepthWithinThinkTime()
    {
        var position = XiangqiPosition.FromFen("r1bakab1r/9/1cn3nc1/p1p1p1p1p/9/2P6/P3P1P1P/1C2C1N2/9/RNBAKABR1 w");
        var (fen, hash) = (position.ToFen(), position.Hash);
        var search = new XiangqiSearch(position, XiangqiAi.MasterProfile, new Random(1));
        var watch = Stopwatch.StartNew();

        Assert.NotNull(search.Choose());

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"花了 {watch.Elapsed}");
        Assert.True(search.CompletedDepth == XiangqiAi.MasterProfile.MaxDepth, $"只算完 {search.CompletedDepth} 層");
        Assert.Equal((fen, hash), (position.ToFen(), position.Hash));
    }

    [Fact]
    public void ReusedTranspositionTable_StillGivesLegalMoves()
    {
        var table = new TranspositionTable(10);   // 刻意很小，讓覆蓋頻繁發生
        var position = XiangqiPosition.FromFen(XiangqiPosition.StartFen);
        var profile = XiangqiAi.MasterProfile with { ThinkTime = TimeSpan.FromMilliseconds(100) };

        for (int ply = 0; ply < 30; ply++)
        {
            var legal = XiangqiMoveGen.LegalMoves(position);
            if (legal.Count == 0) break;
            var move = new XiangqiSearch(position, profile, new Random(ply), table: table).Choose()!.Value;
            Assert.Contains(move, legal);
            position.Make(move);
        }
    }

    [Fact]
    public void PieceLists_StayConsistentThroughRandomGames()
    {
        var rng = new Random(5);
        var position = XiangqiPosition.FromFen(XiangqiPosition.StartFen);
        var undo = new Stack<(XiangqiMove Move, int Captured)>();
        for (int ply = 0; ply < 150; ply++)
        {
            var moves = XiangqiMoveGen.LegalMoves(position);
            if (moves.Count == 0) break;
            var move = moves[rng.Next(moves.Count)];
            undo.Push((move, position.Make(move)));
            AssertLists(position);
        }
        while (undo.Count > 0)
        {
            var (move, captured) = undo.Pop();
            position.Unmake(move, captured);
            AssertLists(position);
        }
        Assert.Equal(XiangqiPosition.StartFen, position.ToFen());
    }

    private static void AssertLists(XiangqiPosition position)
    {
        var expected = XiangqiPosition.FromFen(position.ToFen());
        for (int color = 0; color < 2; color++)
            Assert.Equal(expected.PiecesOf(color).ToArray().Order(), position.PiecesOf(color).ToArray().Order());
    }

    [Fact]
    public void ShapeKnowledge_IsSymmetricAndRewardsHollowCannon()
    {
        Assert.Equal(0, XiangqiEvaluator.Evaluate(XiangqiPosition.FromFen(XiangqiPosition.StartFen), XiangqiKnowledge.Shapes));

        const string hollow = "4k4/9/9/9/4C4/9/9/9/9/3K5 w";
        var position = XiangqiPosition.FromFen(hollow);
        Assert.True(XiangqiEvaluator.Evaluate(position, XiangqiKnowledge.Shapes)
                    > XiangqiEvaluator.Evaluate(position, XiangqiKnowledge.Full));
    }

    // ──────────── 開局庫 ────────────

    [Fact]
    public void OpeningBook_LoadsEveryLine_AndMirrorsIt()
    {
        var book = XiangqiOpeningBook.LoadDefault();

        Assert.Equal(11, book.LineCount);
        Assert.True(book.PositionCount > 100, $"只有 {book.PositionCount} 個局面");

        var start = XiangqiPosition.FromFen(XiangqiPosition.StartFen);
        var firstMoves = Enumerable.Range(0, 400).Select(i => book.Pick(start, new Random(i))!.Value).ToHashSet();
        Assert.Contains(XiangqiMove.Of(7, 7, 7, 4), firstMoves);   // 炮二平五
        Assert.Contains(XiangqiMove.Of(7, 1, 7, 4), firstMoves);   // 鏡像：炮八平五
    }

    [Fact]
    public void OpeningBook_RejectsAnIllegalLine()
    {
        const string json = """{"lines":[{"name":"錯誤","weight":1,"moves":["炮二平五","車9平5"]}]}""";

        var error = Assert.Throws<FormatException>(() => XiangqiOpeningBook.Parse(json));
        Assert.Contains("第 2 步", error.Message);
    }

    [Theory]
    [InlineData("Easy", 0)]
    [InlineData("Normal", 0)]
    [InlineData("Advanced", 8)]
    [InlineData("Hard", 16)]
    [InlineData("Master", int.MaxValue)]
    public void BookDepth_DependsOnLevel(string difficulty, int plies) => Assert.Equal(plies, XiangqiAi.BookPlies(difficulty));

    [Fact]
    public async Task Master_PlaysFromTheBookImmediately()
    {
        var logic = new XiangqiLogicService();
        var room = new GameRoom { RoomId = "t", Variant = GameVariant.Xiangqi, Board = logic.CreateBoard(), Status = GameStatus.InProgress };
        room.Players.Add(new Player { ConnectionId = "AI_A", IsAi = true });
        room.Players.Add(new Player { ConnectionId = "AI_B", IsAi = true });
        room.CurrentTurnConnectionId = "AI_A";
        logic.StartGame(room);
        var ai = new XiangqiAi(XiangqiOpeningBook.LoadDefault());
        var watch = Stopwatch.StartNew();

        for (int ply = 0; ply < 6; ply++)
        {
            var id = room.CurrentTurnConnectionId!;
            var a = (await ai.ChooseActionAsync(room, id, "Master"))!;
            Assert.True(logic.ValidateMove(room, id, a.FromRow, a.FromCol, a.ToRow, a.ToCol).IsValid);
            logic.ExecuteMove(room, a.FromRow, a.FromCol, a.ToRow, a.ToCol);
        }

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"花了 {watch.Elapsed}");
    }
}
