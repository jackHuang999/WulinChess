using System.Security.Cryptography;
using System.Text;
using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;

namespace WulinChess.Tests;

/// <summary>
/// 以固定亂數種子下大量隨機對局，把每一步的合法著法集合與結果串成指紋。
/// 重構暗棋規則時指紋必須不變；若是刻意修改規則，才更新期望值。
/// </summary>
public class DarkChessPlayoutTests
{
    private const string ExpectedFingerprint = "95F5454315D462A4DFC3FC9AC0E8EDAA3C952F99643F32FF598B4485F48CD1FD";

    [Fact]
    public void SeededRandomGames_ProduceSameTrace()
    {
        var logic = new GameLogicService();
        var trace = new StringBuilder();
        var endings = new Dictionary<string, int>();

        for (int seed = 0; seed < 300; seed++)
        {
            var rng = new Random(seed);
            var room = DarkTestRoom.Empty();
            foreach (var p in room.Players) p.Color = null;
            Deal(room, rng);

            string? winner = null;
            for (int ply = 0; ply < 400 && winner == null; ply++)
            {
                var me = room.CurrentTurnConnectionId!;
                var player = room.CurrentPlayer!;
                var flips = new List<(int R, int C)>();
                var moves = new List<(int Fr, int Fc, int Tr, int Tc)>();
                for (int r = 0; r < 4; r++)
                    for (int c = 0; c < 8; c++)
                    {
                        if (logic.ValidateFlip(room, me, r, c).IsValid) flips.Add((r, c));
                        if (player.Color == null) continue;
                        for (int tr = 0; tr < 4; tr++)
                            for (int tc = 0; tc < 8; tc++)
                                if ((tr != r || tc != c) && logic.ValidateMove(room, me, r, c, tr, tc).IsValid)
                                    moves.Add((r, c, tr, tc));
                    }
                trace.Append(string.Join(';', flips)).Append('|').Append(string.Join(';', moves));

                var captures = moves.Where(m => room.Board[m.Tr, m.Tc] != null).ToList();
                if (captures.Count > 0 && rng.Next(4) > 0)
                {
                    var m = captures[rng.Next(captures.Count)];
                    var result = logic.ExecuteMove(room, m.Fr, m.Fc, m.Tr, m.Tc);
                    trace.Append(Describe(result));
                    winner = result.WinnerId;
                }
                else if (flips.Count + moves.Count > 0)
                {
                    int pick = rng.Next(flips.Count + moves.Count);
                    if (pick < flips.Count)
                    {
                        var result = logic.ExecuteFlip(room, flips[pick].R, flips[pick].C);
                        trace.Append(Describe(result));
                        winner = result.WinnerId;
                    }
                    else
                    {
                        var m = moves[pick - flips.Count];
                        var result = logic.ExecuteMove(room, m.Fr, m.Fc, m.Tr, m.Tc);
                        trace.Append(Describe(result));
                        winner = result.WinnerId;
                    }
                }
                else break;
                trace.Append('\n');
            }
            var kind = winner == null ? "open" : winner == "draw" ? "draw" : "win";
            endings[kind] = endings.GetValueOrDefault(kind) + 1;
        }

        // 確認隨機對局確實走到分出勝負與和局兩種結局
        Assert.True(endings.GetValueOrDefault("win") > 0);
        Assert.True(endings.GetValueOrDefault("draw") > 0);
        var actual = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(trace.ToString())));
        Assert.True(ExpectedFingerprint == actual, "FINGERPRINT=" + actual);
    }

    /// <summary>只串暗棋用到的欄位（格式沿用最初 record 的 ToString），DTO 為其他棋種加欄位時指紋不受影響。</summary>
    private static string Describe(MoveResultDto m) =>
        $"MoveResultDto {{ FromRow = {m.FromRow}, FromCol = {m.FromCol}, ToRow = {m.ToRow}, ToCol = {m.ToCol}, " +
        $"IsCapture = {m.IsCapture}, CapturedPieceType = {m.CapturedPieceType}, NextTurnConnectionId = {m.NextTurnConnectionId}, " +
        $"WinnerId = {m.WinnerId}, PerpetualChaseWarning = {m.PerpetualChaseWarning}, IdleMoveWarning = {m.IdleMoveWarning} }}";

    /// <summary>同上，翻牌結果（格式沿用最初 record 的 ToString；後來新增的絕技欄位不列入）。</summary>
    private static string Describe(FlipResultDto f) =>
        $"FlipResultDto {{ Row = {f.Row}, Col = {f.Col}, PieceType = {f.PieceType}, PieceColor = {f.PieceColor}, " +
        $"NextTurnConnectionId = {f.NextTurnConnectionId}, WinnerId = {f.WinnerId}, IdleMoveWarning = {f.IdleMoveWarning} }}";

    /// <summary>以指定亂數發 32 顆暗子（不用 DarkBoardFactory：它沒有固定種子）。</summary>
    private static void Deal(GameRoom room, Random rng)
    {
        int[] counts = { 1, 2, 2, 2, 2, 2, 5 };
        var pieces = new List<Piece>();
        foreach (var color in new[] { PieceColor.Red, PieceColor.Black })
            for (int t = 0; t < counts.Length; t++)
                for (int n = 0; n < counts[t]; n++)
                    pieces.Add(new Piece { Type = (PieceType)(t + 1), Color = color });
        for (int i = pieces.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (pieces[i], pieces[j]) = (pieces[j], pieces[i]);
        }
        for (int i = 0; i < pieces.Count; i++) room.Board[i / 8, i % 8] = pieces[i];
    }
}
