using System.Diagnostics;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Tests;

public class XiangqiAiTests
{
    private static readonly XiangqiSearch.Profile[] Searchers = { XiangqiAi.NormalProfile, XiangqiAi.AdvancedProfile };

    private static XiangqiMove? Search(string fen, XiangqiSearch.Profile profile, int seed = 0) =>
        new XiangqiSearch(XiangqiPosition.FromFen(fen), profile, new Random(seed)).Choose();

    /// <summary>走完後是否讓對手無棋可走（將死或困斃）。</summary>
    private static bool Wins(XiangqiPosition position, XiangqiMove move)
    {
        int captured = position.Make(move);
        bool wins = !XiangqiMoveGen.HasLegalMove(position);
        position.Unmake(move, captured);
        return wins;
    }

    /// <summary>走完後對手是否有一步取勝。</summary>
    private static bool AllowsMateInOne(XiangqiPosition position, XiangqiMove move)
    {
        int captured = position.Make(move);
        bool allows = XiangqiMoveGen.LegalMoves(position).Any(reply => Wins(position, reply));
        position.Unmake(move, captured);
        return allows;
    }

    [Theory]
    [InlineData("4k4/R8/8R/9/9/9/9/9/9/3K5 w - - 0 1")]      // 雙車
    [InlineData("3k5/9/9/9/9/9/9/8r/r8/4K4 b - - 0 1")]      // 黑方取勝
    public void SearchLevels_AlwaysTakeMateInOne(string fen)
    {
        foreach (var profile in Searchers)
            for (int seed = 0; seed < 15; seed++)
            {
                var move = Search(fen, profile, seed);
                Assert.True(Wins(XiangqiPosition.FromFen(fen), move!.Value), $"{profile.MaxDepth} 層走了 {move}");
            }
    }

    /// <summary>隨機對局中取樣：只要有別的選擇，就不走進一步被殺。</summary>
    [Fact]
    public void SearchLevels_DoNotWalkIntoMateInOne_WhenAvoidable()
    {
        var rng = new Random(7);
        int tested = 0;
        for (int game = 0; game < 4000 && tested < 25; game++)
        {
            var position = XiangqiPosition.FromFen(XiangqiPosition.StartFen);
            for (int ply = 0; ply < 80 && tested < 25; ply++)
            {
                var moves = XiangqiMoveGen.LegalMoves(position);
                if (moves.Count == 0) break;
                // 只挑「有些走法會被一步殺、有些不會」的局面
                if (ply > 10 && ply % 7 == 0)
                {
                    int bad = moves.Count(m => AllowsMateInOne(position, m));
                    if (bad > 0 && bad < moves.Count && !moves.Any(m => Wins(position, m)))
                    {
                        tested++;
                        foreach (var profile in Searchers)
                        {
                            var fen = position.ToFen();
                            var chosen = Search(fen, profile, tested)!.Value;
                            Assert.False(AllowsMateInOne(position, chosen), $"{profile.MaxDepth} 層走進一步殺：{fen} {chosen}");
                        }
                    }
                }
                position.Make(moves[rng.Next(moves.Count)]);
            }
        }
        Assert.True(tested >= 10, $"只取到 {tested} 個局面");
    }

    [Fact]
    public void SearchLevels_TakeAFreeChariot()
    {
        const string fen = "3k5/9/9/9/9/R7r/9/9/9/5K3 w - - 0 1";
        foreach (var profile in Searchers)
            Assert.Equal(XiangqiMove.Of(5, 0, 5, 8), Search(fen, profile));
    }

    [Fact]
    public void SearchLevels_DoNotTradeChariotForDefendedSoldier()
    {
        // (4,0) 的黑卒有 (0,0) 的黑車保護
        const string fen = "r2k5/9/9/9/p8/9/9/9/9/R3K4 w - - 0 1";
        foreach (var profile in Searchers)
            for (int seed = 0; seed < 5; seed++)
                Assert.NotEqual(XiangqiMove.Of(9, 0, 4, 0), Search(fen, profile, seed));
    }

    [Fact]
    public void Advanced_CompletesItsDepthWithinThinkTime()
    {
        var search = new XiangqiSearch(XiangqiPosition.FromFen(XiangqiPosition.StartFen), XiangqiAi.AdvancedProfile, new Random(1));
        var watch = Stopwatch.StartNew();

        Assert.NotNull(search.Choose());

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2.5), $"花了 {watch.Elapsed}");
        Assert.True(search.CompletedDepth >= 3, $"只算完 {search.CompletedDepth} 層");
    }

    [Fact]
    public void Search_LeavesThePositionUntouched_AndStopsWhenCancelled()
    {
        var position = XiangqiPosition.FromFen(XiangqiPosition.StartFen);
        var (fen, hash) = (position.ToFen(), position.Hash);

        new XiangqiSearch(position, XiangqiAi.AdvancedProfile).Choose();
        Assert.Equal((fen, hash), (position.ToFen(), position.Hash));

        Assert.Null(new XiangqiSearch(position, XiangqiAi.AdvancedProfile, cancelled: () => true).Choose());
        Assert.Equal((fen, hash), (position.ToFen(), position.Hash));
    }

    [Fact]
    public void Search_AvoidsReturningToSeenPositions()
    {
        const string fen = XiangqiPosition.StartFen;
        var first = Search(fen, XiangqiAi.AdvancedProfile with { Margin = 0 })!.Value;
        var position = XiangqiPosition.FromFen(fen);
        position.Make(first);
        var seen = new Dictionary<ulong, int> { [position.Hash] = 20 };

        var second = new XiangqiSearch(XiangqiPosition.FromFen(fen), XiangqiAi.AdvancedProfile with { Margin = 0 }, new Random(0))
            .Choose(seen);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Evaluation_IsSymmetricAndRewardsMaterial()
    {
        foreach (var knowledge in Enum.GetValues<XiangqiKnowledge>())
            Assert.Equal(0, XiangqiEvaluator.Evaluate(XiangqiPosition.FromFen(XiangqiPosition.StartFen), knowledge));

        var missingBlackChariot = XiangqiPosition.FromFen("1nbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w");
        Assert.True(XiangqiEvaluator.Evaluate(missingBlackChariot, XiangqiKnowledge.Full) > 700);
    }

    [Theory]
    [InlineData("Easy")]
    [InlineData("Normal")]
    [InlineData("Advanced")]
    [InlineData("Hard")]
    [InlineData("Master")]
    public async Task EveryLevel_ReturnsALegalMove(string difficulty)
    {
        var logic = new XiangqiLogicService();
        var room = new GameRoom { RoomId = "t", Variant = GameVariant.Xiangqi, Board = logic.CreateBoard(), Status = GameStatus.InProgress };
        room.Players.Add(new Player { ConnectionId = "AI_A", IsAi = true });
        room.Players.Add(new Player { ConnectionId = "AI_B", IsAi = true });
        room.CurrentTurnConnectionId = "AI_A";
        logic.StartGame(room);
        var ai = new XiangqiAi();

        for (int ply = 0; ply < 6; ply++)
        {
            var id = room.CurrentTurnConnectionId!;
            var a = (await ai.ChooseActionAsync(room, id, difficulty))!;
            Assert.Equal(AiActionType.Move, a.Type);
            Assert.True(logic.ValidateMove(room, id, a.FromRow, a.FromCol, a.ToRow, a.ToCol).IsValid);
            logic.ExecuteMove(room, a.FromRow, a.FromCol, a.ToRow, a.ToCol);
        }
        Assert.Equal(7, room.PositionHistory.Count);
        Assert.Equal(6, room.MoveList.Count);
    }
}
