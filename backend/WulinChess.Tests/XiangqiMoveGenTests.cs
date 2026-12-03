using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Tests;

public class XiangqiMoveGenTests
{
    [Theory]
    [InlineData(1, 44)]
    [InlineData(2, 1_920)]
    [InlineData(3, 79_666)]
    [InlineData(4, 3_290_240)]
    public void Perft_FromStartPosition(int depth, long expected) =>
        Assert.Equal(expected, XiangqiMoveGen.Perft(XiangqiPosition.FromFen(XiangqiPosition.StartFen), depth));

    /// <summary>
    /// 隨機對局的每個局面：合法著法須與下方獨立寫的直觀版一致，雜湊增量更新須與重新計算一致，還原後局面不變。
    /// </summary>
    [Fact]
    public void RandomGames_MatchNaiveReference()
    {
        int positions = 0, checks = 0;
        for (int seed = 0; seed < 120; seed++)
        {
            var rng = new Random(seed);
            var position = XiangqiPosition.FromFen(XiangqiPosition.StartFen);
            for (int ply = 0; ply < 160; ply++)
            {
                var board = position.ToBoard();
                var side = position.SideToMove == XiangqiPosition.Red ? PieceColor.Red : PieceColor.Black;
                var moves = XiangqiMoveGen.LegalMoves(position);

                var actual = moves.Select(m => (m.FromRow, m.FromCol, m.ToRow, m.ToCol)).ToHashSet();
                var expected = Naive.LegalMoves(board, side);
                Assert.True(expected.SetEquals(actual), $"著法不一致：{position.ToFen()}");
                bool inCheck = XiangqiMoveGen.InCheck(position, position.SideToMove);
                Assert.Equal(Naive.InCheck(board, side), inCheck);
                positions++;
                if (inCheck) checks++;
                if (moves.Count == 0) break;

                var move = moves[rng.Next(moves.Count)];
                var (fen, hash) = (position.ToFen(), position.Hash);
                int captured = position.Make(move);
                position.Unmake(move, captured);
                Assert.Equal((fen, hash), (position.ToFen(), position.Hash));

                position.Make(move);
                Assert.Equal(XiangqiPosition.FromFen(position.ToFen()).Hash, position.Hash);
            }
        }
        Assert.True(positions > 5000 && checks > 100, $"覆蓋不足：{positions} 局面、{checks} 次將軍");
    }

    /// <summary>以「逐一檢查每個起點與終點是否符合幾何規則」實作的參考版：慢但直觀。</summary>
    private static class Naive
    {
        public static HashSet<(int, int, int, int)> LegalMoves(Piece?[,] board, PieceColor side)
        {
            var result = new HashSet<(int, int, int, int)>();
            for (int fr = 0; fr < 10; fr++)
                for (int fc = 0; fc < 9; fc++)
                {
                    var piece = board[fr, fc];
                    if (piece == null || piece.Color != side) continue;
                    for (int tr = 0; tr < 10; tr++)
                        for (int tc = 0; tc < 9; tc++)
                        {
                            var target = board[tr, tc];
                            if (target?.Color == side || !CanReach(board, fr, fc, tr, tc)) continue;
                            board[tr, tc] = piece; board[fr, fc] = null;
                            if (!InCheck(board, side)) result.Add((fr, fc, tr, tc));
                            board[fr, fc] = piece; board[tr, tc] = target;
                        }
                }
            return result;
        }

        public static bool InCheck(Piece?[,] board, PieceColor side)
        {
            var (kr, kc) = King(board, side);
            for (int r = 0; r < 10; r++)
                for (int c = 0; c < 9; c++)
                {
                    var p = board[r, c];
                    if (p == null || p.Color == side) continue;
                    if (p.Type == PieceType.General) { if (c == kc && Between(board, r, c, kr, kc) == 0) return true; }
                    else if (CanReach(board, r, c, kr, kc)) return true;
                }
            return false;
        }

        private static (int, int) King(Piece?[,] board, PieceColor side)
        {
            for (int r = 0; r < 10; r++)
                for (int c = 0; c < 9; c++)
                    if (board[r, c] is { Type: PieceType.General } p && p.Color == side) return (r, c);
            throw new InvalidOperationException("沒有將帥");
        }

        private static bool CanReach(Piece?[,] board, int fr, int fc, int tr, int tc)
        {
            var piece = board[fr, fc]!;
            bool red = piece.Color == PieceColor.Red;
            int dr = tr - fr, dc = tc - fc, ar = Math.Abs(dr), ac = Math.Abs(dc);
            if (ar + ac == 0) return false;
            bool palace = tc is >= 3 and <= 5 && (red ? tr >= 7 : tr <= 2);
            bool straight = dr == 0 || dc == 0;
            return piece.Type switch
            {
                PieceType.General => palace && ar + ac == 1,
                PieceType.Advisor => palace && ar == 1 && ac == 1,
                PieceType.Elephant => ar == 2 && ac == 2 && (red ? tr >= 5 : tr <= 4) && board[fr + dr / 2, fc + dc / 2] == null,
                PieceType.Horse => (ar == 2 && ac == 1 && board[fr + dr / 2, fc] == null)
                                   || (ar == 1 && ac == 2 && board[fr, fc + dc / 2] == null),
                PieceType.Chariot => straight && Between(board, fr, fc, tr, tc) == 0,
                PieceType.Cannon => straight && Between(board, fr, fc, tr, tc) == (board[tr, tc] == null ? 0 : 1),
                _ => (dc == 0 && dr == (red ? -1 : 1)) || (dr == 0 && ac == 1 && (red ? fr <= 4 : fr >= 5)),
            };
        }

        private static int Between(Piece?[,] board, int r1, int c1, int r2, int c2)
        {
            int sr = Math.Sign(r2 - r1), sc = Math.Sign(c2 - c1), count = 0;
            for (int r = r1 + sr, c = c1 + sc; r != r2 || c != c2; r += sr, c += sc)
                if (board[r, c] != null) count++;
            return count;
        }
    }
}
