using System.Diagnostics;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services.Xiangqi;

/// <summary>
/// 象棋搜尋：迭代加深的 Negamax Alpha-Beta，靜態搜尋、將軍延伸，著法以置換表著法、吃子（MVV-LVA）、殺手著法、歷史表排序。
/// <see cref="Profile.Advanced"/>（掌門人、一代宗師）再啟用置換表、PVS、期望窗口、空著裁剪、後期著法縮減、
/// 殺棋距離裁剪與搜尋樹內的重複局面偵測。一個實例只用於一次思考，非執行緒安全。
/// </summary>
public sealed class XiangqiSearch
{
    /// <param name="MaxDepth">迭代加深的層數上限。</param>
    /// <param name="MaxQuiesceDepth">靜態搜尋（延伸算完吃子交換）的層數上限。</param>
    /// <param name="ThinkTime">每步思考時間上限。</param>
    /// <param name="CheckEvasions">被將軍時延伸一層，靜態搜尋中也搜全部應將。</param>
    /// <param name="Margin">在最佳分數往下這麼多以內的著法中隨機挑選（放水幅度）。</param>
    /// <param name="Advanced">啟用置換表與進階剪枝。</param>
    public sealed record Profile(
        int MaxDepth, int MaxQuiesceDepth, TimeSpan ThinkTime, XiangqiKnowledge Knowledge, bool CheckEvasions, int Margin,
        bool Advanced = false);

    public const int Mate = 100_000;
    private const int Infinity = Mate + 1000, MaxPly = 64, MaxMoves = 128;
    /// <summary>絕對值超過此值的分數代表看到了將死。</summary>
    private const int MateThreshold = Mate - 1000;
    /// <summary>搜尋樹內長將違例的分數：遠大於任何子力，但低於殺棋。</summary>
    private const int ViolationScore = 20_000;
    /// <summary>走回對局中出現過的局面，每出現一次扣的分數，避免來回空轉。</summary>
    private const int RepetitionPenalty = 60;
    /// <summary>淺層一定算完，確保看得到一步殺與被一步殺。</summary>
    private const int GuaranteedDepth = 2;
    private const int AspirationWindow = 40, NullReduction = 2, DeltaMargin = 250;

    private readonly XiangqiPosition _position;
    private readonly Profile _profile;
    private readonly Random _random;
    private readonly Func<bool> _cancelled;
    private readonly TranspositionTable? _table;
    private readonly XiangqiMove[] _killers = new XiangqiMove[(MaxPly + 1) * 2];
    private readonly int[] _history = new int[256 * 256];
    private readonly XiangqiMove[] _moves = new XiangqiMove[(MaxPly + 1) * MaxMoves];
    private readonly int[] _keys = new int[(MaxPly + 1) * MaxMoves];

    // 重複局面偵測：對局中最後一次吃子以來的局面，後面接搜尋路徑
    private readonly ulong[] _lineHash;
    private readonly bool[] _lineCheck;     // 該局面的輪走方是否被將軍（即上一步是將軍）
    private readonly int _root;

    private long _deadline = long.MaxValue;
    private int _nodes;
    private bool _aborted;

    /// <summary>上一次 <see cref="Choose"/> 完整算完的深度。</summary>
    public int CompletedDepth { get; private set; }

    /// <param name="position">會在搜尋中走子與還原，請傳入專用的複本。</param>
    /// <param name="table">置換表（只有 <see cref="Profile.Advanced"/> 使用）；未提供時自行建立。</param>
    /// <param name="gameHistory">本局的局面紀錄，供搜尋樹內判斷重複局面。</param>
    public XiangqiSearch(XiangqiPosition position, Profile profile, Random? random = null, Func<bool>? cancelled = null,
        TranspositionTable? table = null, IReadOnlyList<XiangqiPly>? gameHistory = null)
    {
        _position = position;
        _profile = profile;
        _random = random ?? Random.Shared;
        _cancelled = cancelled ?? (() => false);
        if (profile.Advanced) _table = table ?? new TranspositionTable();

        // 只保留最後一次吃子以來的局面（更早的不可能再重複），不含目前這個局面
        var recent = new List<XiangqiPly>();
        if (gameHistory != null)
            for (int i = gameHistory.Count - 1; i >= 0; i--)
            {
                recent.Add(gameHistory[i]);
                if (gameHistory[i].Capture) break;
            }
        recent.Reverse();
        if (recent.Count > 0 && recent[^1].Hash == position.Hash) recent.RemoveAt(recent.Count - 1);

        _root = recent.Count;
        _lineHash = new ulong[_root + MaxPly + 2];
        _lineCheck = new bool[_root + MaxPly + 2];
        for (int i = 0; i < _root; i++)
        {
            _lineHash[i] = recent[i].Hash;
            _lineCheck[i] = recent[i].Kind == XiangqiPlyKind.Check;
        }
        _lineHash[_root] = position.Hash;
        _lineCheck[_root] = XiangqiMoveGen.InCheck(position, position.SideToMove);
    }

    /// <param name="seen">對局中出現過的局面雜湊與次數，用來避免來回空轉。</param>
    /// <param name="forbidden">不可選的著法（會依重複局面判負）；若沒有別的合法著法仍只能從中挑。</param>
    /// <returns>挑出的著法；沒有合法著法或思考被取消時為 null。</returns>
    public XiangqiMove? Choose(IReadOnlyDictionary<ulong, int>? seen = null, IReadOnlySet<XiangqiMove>? forbidden = null)
    {
        var moves = XiangqiMoveGen.LegalMoves(_position);
        if (moves.Count == 0) return null;
        if (forbidden != null && moves.Any(m => !forbidden.Contains(m))) moves.RemoveAll(forbidden.Contains);
        if (moves.Count == 1) return moves[0];

        var order = moves.Select(m => (Move: m, Score: CaptureKey(m))).OrderByDescending(x => x.Score).ToList();
        List<(XiangqiMove Move, int Score)>? completed = null;
        long start = Stopwatch.GetTimestamp();
        int previousBest = 0;

        for (int depth = 1; depth <= _profile.MaxDepth; depth++)
        {
            if (depth > GuaranteedDepth)
                _deadline = start + (long)(_profile.ThinkTime.TotalSeconds * Stopwatch.Frequency);

            var scores = new List<(XiangqiMove Move, int Score)>(order.Count);
            int best = -Infinity;
            foreach (var (move, _) in order)
            {
                // 視窗下緣放在「最佳分 − 放水幅度」：範圍內的著法得到精確分數，其餘只需確認更差
                int floor = best == -Infinity ? -Infinity : best - _profile.Margin - 1;
                bool capture = _position.At(move.To) != 0;
                int captured = Make(move, 0, out bool givesCheck);
                int penalty = seen != null && seen.TryGetValue(_position.Hash, out var times) ? times * RepetitionPenalty : 0;
                int alpha = Math.Max(floor + penalty, -Infinity);
                int score = SearchRootMove(depth, alpha, best == -Infinity, previousBest + penalty, capture, givesCheck) - penalty;
                _position.Unmake(move, captured);
                if (_aborted) break;

                scores.Add((move, score));
                if (score > best) best = score;
            }

            if (_aborted)
            {
                // 進階搜尋採用未完成層的結果：第一步是上一層的最佳著法，其後超過它的確實更好
                if (_profile.Advanced && scores.Count > 0) completed = scores;
                break;
            }
            completed = scores;
            CompletedDepth = depth;
            previousBest = best;
            order = scores.OrderByDescending(x => x.Score).ToList();
            if (Math.Abs(best) > MateThreshold) break;   // 勝負已定，不必再加深
        }

        if (completed == null || _cancelled()) return null;
        return Pick(completed);
    }

    private int SearchRootMove(int depth, int alpha, bool first, int expected, bool capture, bool givesCheck)
    {
        int child = depth - 1, barrier = capture ? _root + 1 : 0;
        if (!_profile.Advanced)
            return -Negamax(child, -Infinity, -alpha, 1, barrier, givesCheck, false);

        if (first)
        {
            if (depth >= 4 && Math.Abs(expected) < MateThreshold)
            {
                int low = expected - AspirationWindow, high = expected + AspirationWindow;
                int guess = -Negamax(child, -high, -low, 1, barrier, givesCheck, true);
                if (guess > low && guess < high) return guess;
            }
            return -Negamax(child, -Infinity, Infinity, 1, barrier, givesCheck, true);
        }

        int score = -Negamax(child, -alpha - 1, -alpha, 1, barrier, givesCheck, true);
        if (score > alpha && !_aborted) score = -Negamax(child, -Infinity, -alpha, 1, barrier, givesCheck, true);
        return score;
    }

    /// <summary>在放水幅度內隨機挑一步；看得到殺棋時不放水，也不在有選擇時走進被殺。</summary>
    private XiangqiMove Pick(List<(XiangqiMove Move, int Score)> scores)
    {
        int best = scores.Max(x => x.Score);
        int floor = best > MateThreshold ? best : Math.Max(best - _profile.Margin, -MateThreshold);
        var candidates = scores.Where(x => x.Score >= Math.Min(floor, best)).ToList();
        return candidates[_random.Next(candidates.Count)].Move;
    }

    /// <summary>走子並記到路徑上第 ply + 1 格；回傳被吃的棋子。</summary>
    private int Make(XiangqiMove move, int ply, out bool givesCheck)
    {
        int captured = _position.Make(move);
        givesCheck = XiangqiMoveGen.InCheck(_position, _position.SideToMove);
        _lineHash[_root + ply + 1] = _position.Hash;
        _lineCheck[_root + ply + 1] = givesCheck;
        return captured;
    }

    /// <param name="barrier">路徑上這一格之前的局面不可能再重複（之後有吃子或空著）。</param>
    private int Negamax(int depth, int alpha, int beta, int ply, int barrier, bool inCheck, bool allowNull)
    {
        if (Stopped()) return 0;
        bool advanced = _profile.Advanced;

        if (advanced)
        {
            if (RepetitionScore(ply, barrier) is { } repeated) return repeated;
            // 殺棋距離裁剪：已找到更快的殺時，不必再看更慢的
            alpha = Math.Max(alpha, -Mate + ply);
            beta = Math.Min(beta, Mate - ply - 1);
            if (alpha >= beta) return alpha;
        }

        if (inCheck && _profile.CheckEvasions && ply < Math.Min(_profile.MaxDepth * 2, MaxPly - 8)) depth++;
        if (depth <= 0 || ply >= MaxPly - 1) return Quiesce(alpha, beta, ply, 0, inCheck);

        XiangqiMove hashMove = default;
        bool pvNode = beta - alpha > 1;
        if (_table != null && _table.TryGet(_position.Hash, out var entry))
        {
            hashMove = entry.Move;
            if (!pvNode && entry.Depth >= depth)
            {
                int stored = FromTable(entry.Score, ply);
                if (entry.Bound == BoundType.Exact
                    || (entry.Bound == BoundType.Lower && stored >= beta)
                    || (entry.Bound == BoundType.Upper && stored <= alpha))
                    return stored;
            }
        }

        // 空著裁剪：讓一手仍不低於 beta，就不必細看。被將軍或進攻子力太少（怕等著）時停用
        if (advanced && allowNull && !inCheck && !pvNode && depth >= 3 && Math.Abs(beta) < MateThreshold
            && AttackingPieces(_position.SideToMove) >= 2)
        {
            _position.PassTurn();
            _lineHash[_root + ply + 1] = _position.Hash;
            _lineCheck[_root + ply + 1] = false;
            int passed = -Negamax(depth - 1 - NullReduction, -beta, -beta + 1, ply + 1, _root + ply + 1, false, false);
            _position.PassTurn();
            if (_aborted) return 0;
            if (passed >= beta) return beta;
        }

        var moves = _moves.AsSpan(ply * MaxMoves, MaxMoves);
        var keys = _keys.AsSpan(ply * MaxMoves, MaxMoves);
        int count = XiangqiMoveGen.PseudoMoves(_position, moves, capturesOnly: false);
        ScoreMoves(moves, keys, count, ply, hashMove);

        int best = -Infinity, searched = 0, originalAlpha = alpha;
        XiangqiMove bestMove = default;
        for (int i = 0; i < count; i++)
        {
            var move = PickNext(moves, keys, count, i);
            int mover = _position.SideToMove;
            bool quiet = _position.At(move.To) == 0;
            int captured = Make(move, ply, out bool givesCheck);
            if (XiangqiMoveGen.InCheck(_position, mover)) { _position.Unmake(move, captured); continue; }
            int childBarrier = quiet ? barrier : _root + ply + 1;
            searched++;

            int score;
            if (!advanced || searched == 1)
                score = -Negamax(depth - 1, -beta, -alpha, ply + 1, childBarrier, givesCheck, true);
            else
            {
                // 後期著法縮減：排序靠後的安靜著法先淺算
                int reduction = depth >= 3 && searched > 4 && quiet && !inCheck && !givesCheck && !IsKiller(move, ply)
                    ? (searched > 12 && depth >= 6 ? 2 : 1) : 0;
                score = -Negamax(depth - 1 - reduction, -alpha - 1, -alpha, ply + 1, childBarrier, givesCheck, true);
                if (score > alpha && reduction > 0)
                    score = -Negamax(depth - 1, -alpha - 1, -alpha, ply + 1, childBarrier, givesCheck, true);
                if (score > alpha && score < beta)
                    score = -Negamax(depth - 1, -beta, -alpha, ply + 1, childBarrier, givesCheck, true);
            }
            _position.Unmake(move, captured);
            if (_aborted) return 0;

            if (score > best) { best = score; bestMove = move; }
            if (score > alpha) alpha = score;
            if (alpha >= beta)
            {
                if (quiet) Remember(move, depth, ply);
                break;
            }
        }

        // 沒有合法著法：將死與困斃都是負；越快取勝分數越高
        if (searched == 0) return -Mate + ply;

        if (_table != null)
        {
            var bound = best >= beta ? BoundType.Lower : best > originalAlpha ? BoundType.Exact : BoundType.Upper;
            _table.Store(_position.Hash, depth, ToTable(best, ply), bound, bound == BoundType.Upper ? default : bestMove);
        }
        return best;
    }

    /// <summary>
    /// 目前局面在路徑上出現過時的分數：只有一方步步將軍則該方違例，否則視為和局。
    /// （長捉不在搜尋樹內判斷，由 <see cref="XiangqiAi"/> 在根節點排除。）
    /// </summary>
    private int? RepetitionScore(int ply, int barrier)
    {
        int now = _root + ply;
        for (int i = now - 4; i >= barrier; i -= 2)
        {
            if (_lineHash[i] != _lineHash[now]) continue;
            bool theirsAll = true, mineAll = true;
            for (int j = now; j > i; j -= 2) theirsAll &= _lineCheck[j];       // 走到目前局面的是對手
            for (int j = now - 1; j > i; j -= 2) mineAll &= _lineCheck[j];
            return theirsAll == mineAll ? 0 : theirsAll ? ViolationScore - ply : -ViolationScore + ply;
        }
        return null;
    }

    /// <summary>葉節點把吃子交換算完再評估，避免停在送子的瞬間。</summary>
    private int Quiesce(int alpha, int beta, int ply, int quiesceDepth, bool inCheck)
    {
        if (Stopped()) return 0;
        if (inCheck && !XiangqiMoveGen.HasLegalMove(_position)) return -Mate + ply;

        bool evading = inCheck && _profile.CheckEvasions && quiesceDepth < _profile.MaxQuiesceDepth && ply < MaxPly - 1;
        int best = -Infinity, standPat = 0;
        if (!evading)
        {
            best = standPat = XiangqiEvaluator.Evaluate(_position, _profile.Knowledge);
            if (best >= beta || quiesceDepth >= _profile.MaxQuiesceDepth || ply >= MaxPly - 1) return best;
            if (best > alpha) alpha = best;
        }

        var moves = _moves.AsSpan(ply * MaxMoves, MaxMoves);
        var keys = _keys.AsSpan(ply * MaxMoves, MaxMoves);
        int count = XiangqiMoveGen.PseudoMoves(_position, moves, capturesOnly: !evading);
        ScoreMoves(moves, keys, count, ply, default);

        for (int i = 0; i < count; i++)
        {
            var move = PickNext(moves, keys, count, i);
            // 吃到這個子也追不回差距時略過
            if (_profile.Advanced && !evading
                && standPat + XiangqiEvaluator.PieceValue(XiangqiPosition.TypeOf(_position.At(move.To))) + DeltaMargin < alpha)
                continue;
            int mover = _position.SideToMove;
            int captured = Make(move, ply, out bool givesCheck);
            if (XiangqiMoveGen.InCheck(_position, mover)) { _position.Unmake(move, captured); continue; }
            int score = -Quiesce(-beta, -alpha, ply + 1, quiesceDepth + 1, givesCheck);
            _position.Unmake(move, captured);
            if (_aborted) return 0;

            if (score > best) best = score;
            if (score > alpha) alpha = score;
            if (alpha >= beta) break;
        }
        return best;
    }

    private bool Stopped()
    {
        if (_aborted) return true;
        if ((++_nodes & 511) == 0 && (Stopwatch.GetTimestamp() > _deadline || _cancelled())) _aborted = true;
        return _aborted;
    }

    private int AttackingPieces(int color)
    {
        int count = 0;
        foreach (int square in _position.PiecesOf(color))
            if (XiangqiPosition.TypeOf(_position.At(square)) is PieceType.Chariot or PieceType.Horse or PieceType.Cannon)
                count++;
        return count;
    }

    // 置換表中的殺棋分數以「距該節點幾步」儲存
    private static int ToTable(int score, int ply) =>
        score > MateThreshold ? score + ply : score < -MateThreshold ? score - ply : score;

    private static int FromTable(int score, int ply) =>
        score > MateThreshold ? score - ply : score < -MateThreshold ? score + ply : score;

    // ──────────────────────── 著法排序 ────────────────────────

    /// <summary>吃子優先：目標越大、出手棋子越小越先。</summary>
    private int CaptureKey(XiangqiMove move)
    {
        int victim = _position.At(move.To);
        if (victim == 0) return 0;
        return 1_000_000 + XiangqiEvaluator.PieceValue(XiangqiPosition.TypeOf(victim)) * 16
               - XiangqiEvaluator.PieceValue(XiangqiPosition.TypeOf(_position.At(move.From))) / 16;
    }

    private bool IsKiller(XiangqiMove move, int ply) => move == _killers[ply * 2] || move == _killers[ply * 2 + 1];

    private void ScoreMoves(Span<XiangqiMove> moves, Span<int> keys, int count, int ply, XiangqiMove hashMove)
    {
        for (int i = 0; i < count; i++)
        {
            var move = moves[i];
            if (move == hashMove) { keys[i] = int.MaxValue; continue; }
            int key = CaptureKey(move);
            if (key == 0)
                key = move == _killers[ply * 2] ? 900_000
                    : move == _killers[ply * 2 + 1] ? 800_000
                    : _history[(move.From << 8) | move.To];
            keys[i] = key;
        }
    }

    /// <summary>把剩下分數最高的著法換到第 index 格（多半很早就剪枝，不必整批排序）。</summary>
    private static XiangqiMove PickNext(Span<XiangqiMove> moves, Span<int> keys, int count, int index)
    {
        int top = index;
        for (int i = index + 1; i < count; i++)
            if (keys[i] > keys[top]) top = i;
        (moves[index], moves[top]) = (moves[top], moves[index]);
        (keys[index], keys[top]) = (keys[top], keys[index]);
        return moves[index];
    }

    private void Remember(XiangqiMove move, int depth, int ply)
    {
        if (_killers[ply * 2] != move)
        {
            _killers[ply * 2 + 1] = _killers[ply * 2];
            _killers[ply * 2] = move;
        }
        int index = (move.From << 8) | move.To;
        _history[index] = Math.Min(_history[index] + depth * depth, 700_000);
    }
}
