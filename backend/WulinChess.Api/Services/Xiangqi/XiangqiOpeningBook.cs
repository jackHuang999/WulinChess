using System.Text.Json;

namespace WulinChess.Api.Services.Xiangqi;

/// <summary>
/// 開局庫：Content/xiangqi-openings.json 以中文記譜列出常見佈局，載入時逐步比對合法著法（寫錯會在啟動時報錯），
/// 轉成「局面雜湊 → 候選著法與權重」。每條佈局自動加上左右鏡像。
/// </summary>
public sealed class XiangqiOpeningBook
{
    private sealed record Line(string Name, int Weight, string[] Moves);
    private sealed record BookFile(Line[] Lines);

    private readonly Dictionary<ulong, Dictionary<XiangqiMove, int>> _positions = new();

    public static XiangqiOpeningBook Empty { get; } = new();

    private XiangqiOpeningBook() { }

    public int PositionCount => _positions.Count;
    public int LineCount { get; private set; }

    public static XiangqiOpeningBook LoadDefault(ContentPaths? paths = null) =>
        Parse(File.ReadAllText((paths ?? ContentPaths.Default).File("xiangqi-openings.json")));

    public static XiangqiOpeningBook Parse(string json)
    {
        var file = JsonSerializer.Deserialize<BookFile>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? throw new FormatException("開局庫是空的");
        var book = new XiangqiOpeningBook();
        foreach (var line in file.Lines) book.Add(line);
        return book;
    }

    private void Add(Line line)
    {
        var position = XiangqiPosition.FromFen(XiangqiPosition.StartFen);
        var mirror = XiangqiPosition.FromFen(XiangqiPosition.StartFen);
        for (int i = 0; i < line.Moves.Length; i++)
        {
            var move = Find(position, line.Moves[i])
                       ?? throw new FormatException($"開局庫「{line.Name}」第 {i + 1} 步不合法或有歧義：{line.Moves[i]}");
            var reflected = XiangqiMove.Of(move.FromRow, XiangqiPosition.Cols - 1 - move.FromCol,
                move.ToRow, XiangqiPosition.Cols - 1 - move.ToCol);
            Record(position.Hash, move, line.Weight);
            Record(mirror.Hash, reflected, line.Weight);
            position.Make(move);
            mirror.Make(reflected);
        }
        LineCount++;
    }

    private void Record(ulong hash, XiangqiMove move, int weight)
    {
        if (!_positions.TryGetValue(hash, out var moves)) _positions[hash] = moves = new();
        moves[move] = moves.GetValueOrDefault(move) + weight;
    }

    /// <summary>依權重抽一手開局庫著法；沒有收錄（或候選全部不可用）時為 null。</summary>
    public XiangqiMove? Pick(XiangqiPosition position, Random random, IReadOnlySet<XiangqiMove>? forbidden = null)
    {
        if (!_positions.TryGetValue(position.Hash, out var moves)) return null;
        var legal = XiangqiMoveGen.LegalMoves(position);
        var candidates = moves.Where(m => legal.Contains(m.Key) && forbidden?.Contains(m.Key) != true).ToList();
        if (candidates.Count == 0) return null;
        int roll = random.Next(candidates.Sum(c => c.Value));
        foreach (var (move, weight) in candidates)
            if ((roll -= weight) < 0) return move;
        return candidates[^1].Key;
    }

    /// <summary>找出記譜為 text 的唯一合法著法；棋子名稱的紅黑異體字與各種數字寫法視為相同。</summary>
    private static XiangqiMove? Find(XiangqiPosition position, string text)
    {
        var board = position.ToBoard();
        var wanted = Normalize(text);
        var matches = XiangqiMoveGen.LegalMoves(position)
            .Where(m => Normalize(XiangqiNotation.Describe(board, m.FromRow, m.FromCol, m.ToRow, m.ToCol)) == wanted)
            .ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    private static string Normalize(string text) => string.Concat(text.Select(ch => ch switch
    {
        '俥' => '車', '傌' => '馬', '炮' => '砲', '兵' => '卒', '帥' => '將', '仕' => '士', '相' => '象',
        >= '１' and <= '９' => (char)('1' + (ch - '１')),
        _ => "一二三四五六七八九".IndexOf(ch) is var n and >= 0 ? (char)('1' + n) : ch,
    }));
}
