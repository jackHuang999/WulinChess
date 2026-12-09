using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using static WulinChess.Api.Models.Enums.PieceColor;
using static WulinChess.Api.Models.Enums.PieceType;
using static WulinChess.Tests.DarkTestRoom;

namespace WulinChess.Tests;

public class DarkEndgameTests
{
    /// <summary>必勝局面照表下（守方撐最久），用正式規則下完必須在和局步數內獲勝。</summary>
    [Theory]
    [InlineData(2, 40)]
    [InlineData(3, 40)]
    [InlineData(4, 12)]
    public void ForcedWins_AreConvertedUnderTheRealRules(int pieceCount, int samples)
    {
        var logic = new GameLogicService();
        var random = new Random(1234 + pieceCount);

        for (int tested = 0; tested < samples;)
        {
            var room = Empty();
            var squares = Enumerable.Range(0, 32).OrderBy(_ => random.Next()).Take(pieceCount).ToArray();
            for (int i = 0; i < pieceCount; i++)
                room.Put(squares[i] / 8, squares[i] % 8, (PieceType)random.Next(1, 8), i % 2 == 0 ? Red : Black);
            if (DarkEndgame.Probe(room.Board, Red)!.Value.Outcome != DarkEndgame.Outcome.Win) continue;
            tested++;

            string? winner = null;
            while (winner == null && room.IdleMoveCount < GameEventService.AiIdleDrawLimit)
            {
                var side = room.CurrentTurnConnectionId == RedId ? Red : Black;
                var (move, allowed) = DarkEndgame.Consult(room, side);
                var (fromRow, fromCol, toRow, toCol) = move != null
                    ? (move.FromRow, move.FromCol, move.ToRow, move.ToCol)
                    : Decode(allowed!.First());
                var (valid, error) = logic.ValidateMove(room, room.CurrentTurnConnectionId!, fromRow, fromCol, toRow, toCol);
                Assert.True(valid, error);
                winner = logic.ExecuteMove(room, fromRow, fromCol, toRow, toCol).WinnerId;
            }

            Assert.Equal(RedId, winner);
        }

        static (int, int, int, int) Decode(int move) => ((move & 31) / 8, (move & 31) % 8, (move >> 5) / 8, (move >> 5) % 8);
    }

    [Fact]
    public void NotUsed_WithHiddenPiecesOrTooManyPieces()
    {
        var hidden = Empty().Put(0, 0, Chariot, Red).Put(3, 7, Horse, Black, faceDown: true);
        var crowded = Empty().Put(0, 0, Chariot, Red).Put(0, 2, Horse, Red).Put(0, 4, Soldier, Red)
            .Put(3, 5, Horse, Black).Put(3, 7, Soldier, Black);

        Assert.Equal((null, null), DarkEndgame.Consult(hidden, Red));
        Assert.Equal((null, null), DarkEndgame.Consult(crowded, Red));
        Assert.Null(DarkEndgame.Probe(crowded.Board, Red));
    }

    /// <summary>要走兩手以上才吃得到子時，剩餘步數不足就不能當必勝。</summary>
    [Fact]
    public void Consult_RespectsTheRemainingIdleMoves()
    {
        var room = Empty().Put(0, 0, Chariot, Red).Put(0, 1, Chariot, Red).Put(3, 7, Horse, Black);
        Assert.NotNull(DarkEndgame.Consult(room, Red).Move);

        room.IdleMoveCount = GameEventService.AiIdleDrawLimit - 1;
        var (move, allowed) = DarkEndgame.Consult(room, Red);

        Assert.Null(move);
        Assert.NotEmpty(allowed!);
    }

    [Fact]
    public void SearchAi_TakesACapture_EvenAfterWalkingThatRouteRepeatedly()
    {
        var room = Empty().Put(1, 1, Chariot, Red).Put(1, 2, Horse, Black).Put(3, 7, Soldier, Black);
        room.QuietMoves.AddRange(Enumerable.Repeat(new MoveRecord(RedId, 1, 1, 1, 2), 5));

        var action = HardAiSearch.ChooseAction(room, RedId, new(2, 2, TimeSpan.FromSeconds(1)));

        Assert.Equal((1, 1, 1, 2), (action!.FromRow, action.FromCol, action.ToRow, action.ToCol));
    }

    [Fact]
    public void QuietMoves_ResetOnCaptureAndFlip()
    {
        var logic = new GameLogicService();
        var room = Empty().Put(0, 0, Chariot, Red).Put(0, 2, Horse, Black).Put(2, 0, Soldier, Black)
            .Put(3, 7, Soldier, Black, faceDown: true);

        logic.ExecuteMove(room, 0, 0, 0, 1);
        Assert.Single(room.QuietMoves);

        logic.ExecuteFlip(room, 3, 7);
        Assert.Empty(room.QuietMoves);

        logic.ExecuteMove(room, 0, 1, 1, 1);
        logic.ExecuteMove(room, 2, 0, 2, 1);
        Assert.Equal(2, room.QuietMoves.Count);

        logic.ExecuteMove(room, 1, 1, 2, 1);   // 紅車吃黑卒
        Assert.Empty(room.QuietMoves);
    }
}
