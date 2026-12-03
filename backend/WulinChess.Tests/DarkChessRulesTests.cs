using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using static WulinChess.Api.Models.Enums.PieceColor;
using static WulinChess.Api.Models.Enums.PieceType;
using static WulinChess.Tests.DarkTestRoom;

namespace WulinChess.Tests;

public class DarkChessRulesTests
{
    private readonly GameLogicService _logic = new();

    // ──────────── 吃子等級 ────────────

    // 列＝攻擊方、欄＝防守方，順序：將 士 象 車 馬 砲 卒（砲的吃子另測）
    [Theory]
    [InlineData(General,  "ooooooX")]
    [InlineData(Advisor,  "Xoooooo")]
    [InlineData(Elephant, "XXooooo")]
    [InlineData(Chariot,  "XXXoooo")]
    [InlineData(Horse,    "XXXXooo")]
    [InlineData(Soldier,  "oXXXXXo")]
    public void AdjacentCapture_FollowsRankTable(PieceType attacker, string expected)
    {
        PieceType[] order = { General, Advisor, Elephant, Chariot, Horse, Cannon, Soldier };
        for (int i = 0; i < order.Length; i++)
        {
            var room = Empty().Put(1, 1, attacker, Red).Put(1, 2, order[i], Black);
            Assert.True(_logic.ValidateMove(room, RedId, 1, 1, 1, 2).IsValid == (expected[i] == 'o'),
                $"{attacker} 吃 {order[i]}");
        }
    }

    // ──────────── 移動限制 ────────────

    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(2, 1, true)]
    [InlineData(1, 0, true)]
    [InlineData(1, 2, true)]
    [InlineData(2, 2, false)]   // 斜走
    [InlineData(1, 3, false)]   // 走兩格
    [InlineData(-1, 1, false)]  // 出界
    public void RegularPiece_MovesOneOrthogonalStep(int row, int col, bool valid)
    {
        var room = Empty().Put(1, 1, Chariot, Red);
        Assert.Equal(valid, _logic.ValidateMove(room, RedId, 1, 1, row, col).IsValid);
    }

    [Fact]
    public void Move_IsRejected_ForWrongTurnOpponentPieceFaceDownOrOwnTarget()
    {
        var room = Empty().Put(0, 0, Chariot, Red).Put(0, 1, Soldier, Red).Put(1, 0, Soldier, Black, faceDown: true)
            .Put(3, 3, Horse, Black).Put(3, 5, Horse, Red, faceDown: true);

        Assert.False(_logic.ValidateMove(room, BlackId, 3, 3, 3, 4).IsValid);  // 尚未輪到
        Assert.False(_logic.ValidateMove(room, RedId, 3, 3, 3, 4).IsValid);    // 對方棋子
        Assert.False(_logic.ValidateMove(room, RedId, 3, 5, 3, 6).IsValid);    // 暗子不能動
        Assert.False(_logic.ValidateMove(room, RedId, 0, 0, 0, 1).IsValid);    // 吃自己
        Assert.False(_logic.ValidateMove(room, RedId, 0, 0, 1, 0).IsValid);    // 吃暗子
        Assert.False(_logic.ValidateMove(room, RedId, 2, 2, 2, 3).IsValid);    // 空格
    }

    // ──────────── 砲 ────────────

    [Fact]
    public void Cannon_MovesOnlyOneStepAndCannotCaptureAdjacent()
    {
        var room = Empty().Put(1, 1, Cannon, Red).Put(1, 2, Soldier, Black);
        Assert.True(_logic.ValidateMove(room, RedId, 1, 1, 0, 1).IsValid);
        Assert.False(_logic.ValidateMove(room, RedId, 1, 1, 3, 1).IsValid);
        Assert.False(_logic.ValidateMove(room, RedId, 1, 1, 1, 2).IsValid);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // 暗子也能當砲架
    public void Cannon_CapturesAnyRankOverExactlyOneScreen(bool screenFaceDown)
    {
        var room = Empty().Put(0, 0, Cannon, Red).Put(0, 3, Soldier, Red, screenFaceDown).Put(0, 7, General, Black);
        Assert.True(_logic.ValidateMove(room, RedId, 0, 0, 0, 7).IsValid);

        room.Put(0, 5, Horse, Black);   // 兩個砲架
        Assert.False(_logic.ValidateMove(room, RedId, 0, 0, 0, 7).IsValid);
    }

    [Fact]
    public void Cannon_CannotCaptureFaceDownOrOwnPieceOrDiagonally()
    {
        var room = Empty().Put(0, 0, Cannon, Red).Put(0, 1, Soldier, Black).Put(0, 2, General, Black, faceDown: true)
            .Put(1, 0, Soldier, Black).Put(2, 0, Horse, Red);
        Assert.False(_logic.ValidateMove(room, RedId, 0, 0, 0, 2).IsValid);
        Assert.False(_logic.ValidateMove(room, RedId, 0, 0, 2, 0).IsValid);
        Assert.False(_logic.ValidateMove(room, RedId, 0, 0, 1, 1).IsValid);
    }

    // ──────────── 翻牌 ────────────

    [Fact]
    public void FirstFlip_AssignsColorsAndPassesTurn()
    {
        var room = Empty().Put(0, 0, Horse, Black, faceDown: true).Put(3, 7, Horse, Red, faceDown: true);
        foreach (var p in room.Players) p.Color = null;
        room.IdleMoveCount = 7;

        var result = _logic.ExecuteFlip(room, 0, 0);

        Assert.Equal(Black, room.Players[0].Color);
        Assert.Equal(Red, room.Players[1].Color);
        Assert.Equal(BlackId, result.NextTurnConnectionId);
        Assert.Equal(0, room.IdleMoveCount);
        Assert.Null(result.WinnerId);
    }

    [Fact]
    public void Flip_IsRejected_ForEmptyFaceUpOutOfBoundsOrWrongTurn()
    {
        var room = Empty().Put(0, 0, Horse, Black).Put(0, 1, Horse, Red, faceDown: true);
        Assert.False(_logic.ValidateFlip(room, RedId, 0, 0).IsValid);
        Assert.False(_logic.ValidateFlip(room, RedId, 1, 1).IsValid);
        Assert.False(_logic.ValidateFlip(room, RedId, 4, 0).IsValid);
        Assert.False(_logic.ValidateFlip(room, RedId, 0, 8).IsValid);
        Assert.False(_logic.ValidateFlip(room, BlackId, 0, 1).IsValid);
        Assert.True(_logic.ValidateFlip(room, RedId, 0, 1).IsValid);
    }

    // ──────────── 勝負、和局與計數 ────────────

    [Fact]
    public void CapturingLastPiece_Wins()
    {
        var room = Empty().Put(0, 0, Chariot, Red).Put(0, 1, Soldier, Black);
        var result = _logic.ExecuteMove(room, 0, 0, 0, 1);
        Assert.Equal(RedId, result.WinnerId);
        Assert.True(result.IsCapture);
        Assert.Equal(nameof(Soldier), result.CapturedPieceType);
    }

    [Fact]
    public void NoWinnerWhileAnyPieceIsFaceDown()
    {
        var room = Empty().Put(0, 0, Chariot, Red).Put(0, 1, Soldier, Black).Put(3, 7, Horse, Red, faceDown: true);
        Assert.Null(_logic.ExecuteMove(room, 0, 0, 0, 1).WinnerId);
    }

    [Fact]
    public void OpponentWithoutLegalMove_Loses()
    {
        // 黑卒困在角落：右邊是它吃不到的紅車，下方的紅車走到位後封死
        var room = Empty().Put(0, 0, Soldier, Black).Put(0, 1, Chariot, Red).Put(2, 0, Chariot, Red);
        Assert.Equal(RedId, _logic.ExecuteMove(room, 2, 0, 1, 0).WinnerId);
    }

    [Fact]
    public void NoPossibleCaptureLeft_IsDraw()
    {
        // 雙方只剩一顆砲：沒有炮架，永遠吃不到
        var room = Empty().Put(0, 0, Cannon, Red).Put(3, 7, Cannon, Black);
        Assert.Equal("draw", _logic.ExecuteMove(room, 0, 0, 0, 1).WinnerId);
    }

    [Fact]
    public void IdleCounterHistoryAndWarnings()
    {
        var room = Empty().Put(0, 0, Chariot, Red).Put(3, 7, Chariot, Black);
        room.IdleMoveCount = 28;

        var first = _logic.ExecuteMove(room, 0, 0, 0, 1);
        Assert.Equal(29, room.IdleMoveCount);
        Assert.False(first.IdleMoveWarning);
        var second = _logic.ExecuteMove(room, 3, 7, 3, 6);
        Assert.True(second.IdleMoveWarning);

        var warned = new List<bool>();
        for (int i = 0; i < 5; i++)
        {
            _logic.ExecuteMove(room, 0, 1, 0, 0);
            _logic.ExecuteMove(room, 3, 6, 3, 7);
            warned.Add(_logic.ExecuteMove(room, 0, 0, 0, 1).PerpetualChaseWarning);
            _logic.ExecuteMove(room, 3, 7, 3, 6);
        }
        Assert.Equal(10, room.MoveHistory.Count);
        Assert.Contains(true, warned);
    }
}
