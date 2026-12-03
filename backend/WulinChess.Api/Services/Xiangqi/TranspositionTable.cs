namespace WulinChess.Api.Services.Xiangqi;

public enum BoundType : byte { None, Exact, Lower, Upper }

/// <summary>置換表：以局面雜湊記住搜過的結果。固定大小、直接覆蓋；一次只供一個搜尋使用。</summary>
public sealed class TranspositionTable
{
    public const int DefaultBits = 18;   // 2^18 筆，約數 MB

    public struct Entry
    {
        public ulong Key;
        public int Score;
        public XiangqiMove Move;
        public short Depth;
        public BoundType Bound;
    }

    private readonly Entry[] _entries;
    private readonly ulong _mask;

    public TranspositionTable(int bits = DefaultBits)
    {
        _entries = new Entry[1 << bits];
        _mask = (ulong)(_entries.Length - 1);
    }

    public bool TryGet(ulong key, out Entry entry)
    {
        entry = _entries[key & _mask];
        return entry.Bound != BoundType.None && entry.Key == key;
    }

    public void Store(ulong key, int depth, int score, BoundType bound, XiangqiMove move)
    {
        ref var slot = ref _entries[key & _mask];
        // 同一局面保留較深的結果；沒有新的最佳著法時沿用舊的（排序仍有用）
        if (slot.Key == key)
        {
            if (depth < slot.Depth && bound != BoundType.Exact) return;
            if (move == default) move = slot.Move;
        }
        slot = new Entry { Key = key, Depth = (short)depth, Score = score, Bound = bound, Move = move };
    }
}
