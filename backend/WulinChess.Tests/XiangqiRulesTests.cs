using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Tests;

public class XiangqiRulesTests
{
    private const string RedId = "red", BlackId = "black";
    private readonly XiangqiLogicService _logic = new();

    /// <summary>由 FEN 組房間；輪走方依 FEN（w 紅、b 黑）。</summary>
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

    /// <summary>指定棋子在該局面的合法落點。</summary>
    private static HashSet<(int, int)> Targets(string fen, int row, int col)
    {
        var from = XiangqiPosition.Square(row, col);
        return XiangqiMoveGen.LegalMoves(XiangqiPosition.FromFen(fen))
            .Where(m => m.From == from).Select(m => (m.ToRow, m.ToCol)).ToHashSet();
    }

    private static HashSet<(int, int)> Set(params (int, int)[] points) => points.ToHashSet();

    // ──────────── 開局 ────────────

    [Fact]
    public void NewBoard_IsTheStartPosition()
    {
        var board = _logic.CreateBoard();

        Assert.Equal((10, 9), (board.GetLength(0), board.GetLength(1)));
        Assert.Equal(32, board.Cast<Piece?>().Count(p => p != null));
        Assert.Equal(XiangqiPosition.StartFen, XiangqiPosition.FromBoard(board, XiangqiPosition.Red).ToFen());
        Assert.Equal((PieceType.General, PieceColor.Red), (board[9, 4]!.Type, board[9, 4]!.Color));
        Assert.Equal((PieceType.Cannon, PieceColor.Black), (board[2, 1]!.Type, board[2, 1]!.Color));
    }

    [Theory]
    [InlineData(RedId)]
    [InlineData(BlackId)]
    public void StartGame_GivesRedToTheFirstPlayer(string first)
    {
        var room = Room(XiangqiPosition.StartFen);
        foreach (var p in room.Players) p.Color = null;
        room.CurrentTurnConnectionId = first;

        _logic.StartGame(room);

        Assert.Equal(PieceColor.Red, room.CurrentPlayer!.Color);
        Assert.Equal(PieceColor.Black, room.GetOpponent(first)!.Color);
    }

    // ──────────── 走法 ────────────

    [Fact]
    public void Horse_IsBlockedByItsLeg()
    {
        // 紅馬 (5,4)，上方 (4,4) 有子：往上的兩個落點被蹩
        var targets = Targets("3k5/9/9/9/4p4/4N4/9/9/9/5K3 w", 5, 4);
        Assert.Equal(Set((7, 3), (7, 5), (4, 2), (6, 2), (4, 6), (6, 6)), targets);
    }

    [Fact]
    public void Elephant_IsBlockedByItsEyeAndCannotCrossRiver()
    {
        // 紅相 (5,2)：不能過河；右下象眼 (6,3) 有子
        var targets = Targets("3k5/9/9/9/9/2B6/3P5/9/9/5K3 w", 5, 2);
        Assert.Equal(Set((7, 0)), targets);
    }

    [Fact]
    public void GeneralAndAdvisor_StayInThePalace()
    {
        const string fen = "3k5/9/9/9/9/9/9/3A5/9/5K3 w";
        Assert.Equal(Set((8, 4)), Targets(fen, 7, 3));
        Assert.Equal(Set((8, 5), (9, 4)), Targets(fen, 9, 5));
    }

    [Fact]
    public void Chariot_SlidesUntilBlocked_AndCannonNeedsOneScreen()
    {
        // 紅車 (5,0)、紅炮 (6,0)…炮向右：(6,1)(6,2) 可走，(6,3) 是炮架，(6,6) 黑馬可打
        const string fen = "4k4/9/9/9/9/R8/C2P2n2/9/9/5K3 w";
        Assert.DoesNotContain((6, 0), Targets(fen, 5, 0));
        Assert.Contains((0, 0), Targets(fen, 5, 0));
        Assert.Equal(Set((6, 1), (6, 2), (6, 6), (7, 0), (8, 0), (9, 0)), Targets(fen, 6, 0));
    }

    [Theory]
    [InlineData("3k5/9/9/9/9/9/4P4/9/9/5K3 w", 6, 4, "5,4")]                 // 過河前只能前進
    [InlineData("3k5/9/9/9/4P4/9/9/9/9/5K3 w", 4, 4, "3,4;4,3;4,5")]         // 過河後可橫走
    [InlineData("3k4P/9/9/9/9/9/9/9/9/5K3 w", 0, 8, "0,7")]                  // 到底線只能橫走
    [InlineData("3k5/9/9/9/9/4p4/9/9/9/5K3 b", 5, 4, "5,3;5,5;6,4")]         // 黑卒方向相反
    public void Soldier_Moves(string fen, int row, int col, string expected)
    {
        var points = expected.Split(';').Select(p => p.Split(',')).Select(p => (int.Parse(p[0]), int.Parse(p[1]))).ToArray();
        Assert.Equal(Set(points), Targets(fen, row, col));
    }

    // ──────────── 照面與應將 ────────────

    [Fact]
    public void PieceBetweenGenerals_CannotLeaveTheFile()
    {
        var targets = Targets("4k4/9/9/9/9/4R4/9/9/9/4K4 w", 5, 4);
        Assert.All(targets, t => Assert.Equal(4, t.Item2));
        Assert.Contains((0, 4), targets);
    }

    [Fact]
    public void GeneralCannotStepIntoAFacingFile()
    {
        var room = Room("4k4/9/9/9/9/9/9/9/9/3K5 w");
        var (valid, error) = _logic.ValidateMove(room, RedId, 9, 3, 9, 4);
        Assert.False(valid);
        Assert.Equal("不能這樣走：將帥會被將軍", error);
    }

    [Fact]
    public void WhenInCheck_OtherMovesAreRejected()
    {
        var room = Room("3k5/9/9/9/9/4r4/9/9/9/R3K4 w");
        var (valid, error) = _logic.ValidateMove(room, RedId, 9, 0, 8, 0);
        Assert.False(valid);
        Assert.Equal("您正被將軍，必須先應將", error);
        Assert.True(_logic.ValidateMove(room, RedId, 9, 4, 9, 5).IsValid);
    }

    [Theory]
    [InlineData(BlackId, 0, 3, 1, 3, "尚未輪到您行動")]
    [InlineData(RedId, 0, 0, 1, 0, "無法移動對方棋子")]
    [InlineData(RedId, 5, 5, 4, 5, "來源棋子無效")]
    [InlineData(RedId, 9, 0, 10, 0, "超出棋盤範圍")]
    [InlineData(RedId, 9, 0, 8, 1, "移動路徑不合法")]
    [InlineData(RedId, 9, 0, 9, 4, "移動路徑不合法")]   // 吃自己
    public void InvalidMoves_AreRejected(string who, int fr, int fc, int tr, int tc, string expected)
    {
        var room = Room("r2k5/9/9/9/9/9/9/9/9/R3K4 w");
        Assert.Equal((false, expected), _logic.ValidateMove(room, who, fr, fc, tr, tc));
    }

    [Fact]
    public void Flipping_IsNotAllowed() =>
        Assert.False(_logic.ValidateFlip(Room(XiangqiPosition.StartFen), RedId, 0, 0).IsValid);

    // ──────────── 勝負與和局 ────────────

    [Fact]
    public void Checkmate_Wins()
    {
        var room = Room("4k4/R8/8R/9/9/9/9/9/9/3K5 w");
        var result = _logic.ExecuteMove(room, 2, 8, 0, 8);
        Assert.Equal(RedId, result.WinnerId);
        Assert.Equal("Checkmate", room.EndReason);
    }

    [Fact]
    public void Stalemate_AlsoWins()
    {
        var room = Room("3k5/9/8R/9/9/9/9/9/9/4K4 w");
        var result = _logic.ExecuteMove(room, 2, 8, 1, 8);
        Assert.Equal(RedId, result.WinnerId);
        Assert.Equal("Stalemate", room.EndReason);
    }

    [Fact]
    public void NoAttackingPieceLeft_IsDraw()
    {
        var room = Room("3k5/9/9/9/9/9/9/9/4p4/4K4 w");
        var result = _logic.ExecuteMove(room, 9, 4, 8, 4);
        Assert.Equal("draw", result.WinnerId);
        Assert.Equal("Insufficient", room.EndReason);
        Assert.Equal("Soldier", result.CapturedPieceType);
    }

    [Fact]
    public void PlyLimit_IsDraw_AndFullHistoryIsKept()
    {
        var room = Room(XiangqiPosition.StartFen);
        room.MoveHistory.AddRange(Enumerable.Repeat(new MoveRecord(RedId, 0, 0, 0, 0), XiangqiLogicService.PlyLimit - 2));

        Assert.Null(_logic.ExecuteMove(room, 7, 1, 7, 4).WinnerId);
        Assert.Equal("draw", _logic.ExecuteMove(room, 2, 1, 2, 4).WinnerId);
        Assert.Equal("MoveLimit", room.EndReason);
        Assert.Equal(XiangqiLogicService.PlyLimit, room.MoveHistory.Count);
    }

    [Fact]
    public void ExecuteMove_PassesTurnAndCountsIdleMoves()
    {
        var room = Room(XiangqiPosition.StartFen);

        var quiet = _logic.ExecuteMove(room, 7, 1, 7, 4);
        Assert.Equal(BlackId, quiet.NextTurnConnectionId);
        Assert.Equal(1, room.IdleMoveCount);

        _logic.ExecuteMove(room, 0, 1, 2, 2);
        var capture = _logic.ExecuteMove(room, 7, 4, 3, 4);   // 當頭炮打中卒
        Assert.True(capture.IsCapture);
        Assert.Equal(0, room.IdleMoveCount);
        Assert.Null(room.EndReason);
    }

    // ──────────── 下發給前端的資料 ────────────

    [Fact]
    public void GameState_CarriesVariantAndLegalMoves()
    {
        var room = Room(XiangqiPosition.StartFen);

        var state = GameStateMapper.ToGameState(room);

        Assert.Equal("Xiangqi", state.Variant);
        Assert.Equal(90, state.Board.Count);
        Assert.Equal(44, state.LegalMoves!.Count);
        Assert.False(state.InCheck);
        Assert.Null(state.LastMove);
    }

    [Fact]
    public void MoveResult_ReportsCheckAndRepliesOfNextPlayer()
    {
        var room = Room("4k4/9/9/9/9/9/9/9/9/R2K5 w");

        var result = _logic.ExecuteMove(room, 9, 0, 0, 0);   // 沉底車將軍

        Assert.True(result.InCheck);
        Assert.Null(result.WinnerId);
        Assert.All(result.LegalMoves!, m => Assert.Equal((0, 4), (m.FromRow, m.FromCol)));
        var state = GameStateMapper.ToGameState(room);
        Assert.True(state.InCheck);
        Assert.Equal(new BoardMoveDto(9, 0, 0, 0), state.LastMove);
    }

    [Fact]
    public void FinishedGame_HasNoLegalMoves()
    {
        var room = Room("4k4/R8/8R/9/9/9/9/9/9/3K5 w");

        var result = _logic.ExecuteMove(room, 2, 8, 0, 8);

        Assert.True(result.InCheck);
        Assert.Null(result.LegalMoves);
    }
}
