using System.Diagnostics;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Skills;

namespace WulinChess.Api.Services;

/// <summary>
/// 搜尋型 AI（大師兄／掌門人／一代宗師共用，差別在 <see cref="SearchProfile"/>）：評估函數 + Alpha-Beta 搜尋（含吃子延伸搜尋），翻牌視為機率節點依剩餘暗子池取期望值。
/// 棋盤以 32 格整數陣列表示：0 空格、-1 暗子、其餘為棋子代碼 = PieceType + (黑方 ? 8 : 0)。
/// 絕技暗棋另帶真人絕技的持續效果（<see cref="GameRoom.Skill"/>）：走法產生、吃子與評估都依效果調整；
/// 沒有效果時（含標準暗棋）行為完全相同。
/// </summary>
public sealed class HardAiSearch
{
    /// <summary>搜尋強度：最大迭代深度、吃子延伸深度、每步思考時間。</summary>
    /// <param name="SearchFlipReply">搜尋內部把「改為翻牌」算成讓出一手、由對手接著走；否則直接取靜態評估。</param>
    /// <param name="UseEndgame">盤面全翻開且棋子夠少時查殘局表（<see cref="DarkEndgame"/>）。</param>
    public sealed record SearchProfile(int MaxDepth, int MaxQuiesceDepth, TimeSpan ThinkTime,
        bool SearchFlipReply = false, bool UseEndgame = false);

    private const int Size = 32, Empty = 0, Hidden = -1;
    private const int General = (int)PieceType.General;
    private const int Cannon  = (int)PieceType.Cannon;
    private const int Soldier = (int)PieceType.Soldier;
    private const int Win = 1_000_000, Infinity = Win + 1000;
    private const int MaxPly = 32, MaxMoves = 128;
    private const int MobilityWeight = 3, PursuitWeight = 3, RepetitionPenalty = 40;
    // 這一手就吃到子的加分（棋子價值除以此數）：否則「現在吃」與「下一手再吃」同分，會一直拖
    private const int EarlyCaptureDivisor = 5;

    // 以卒 = 100 為單位；砲翻山吃子不限等級，價值高於車、馬
    private static readonly int[] BaseValue = { 0, 1200, 600, 300, 180, 120, 280, 100 };
    private static readonly int[] Dr = { -1, 1, 0, 0 };
    private static readonly int[] Dc = { 0, 0, -1, 1 };

    // 絕技效果：低 8 位是下列旗標，其餘是剩餘手數（AI 方還要走幾手才解除）。效果跟著棋子移動。
    private const int Frozen = 1, Sealed = 2, Guarded = 4, Trap = 8, Poisoned = 16;

    private readonly int[] _cells = new int[Size];
    private readonly int[] _fx = new int[Size];
    private int _truce;      // 佛門止戈剩餘手數（雙方每一手都算）
    private bool _hasFx;
    private readonly int[] _pool = new int[16];
    private int _poolTotal;

    private readonly int[][] _moveBuf = new int[MaxPly][];
    private readonly int[][] _orderBuf = new int[MaxPly][];
    private readonly int[] _evalBuf = new int[MaxMoves];
    private int _maxQuiesceDepth = 8;
    private bool _searchFlipReply;
    private long _deadline = long.MaxValue;
    private int _nodes;
    private bool _aborted;

    private HardAiSearch(Piece?[,] board)
    {
        for (int i = 0; i < MaxPly; i++)
        {
            _moveBuf[i] = new int[MaxMoves];
            _orderBuf[i] = new int[MaxMoves];
        }

        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 8; c++)
            {
                var p = board[r, c];
                int i = r * 8 + c;
                if (p == null) _cells[i] = Empty;
                else if (p.IsFaceDown)
                {
                    // 只統計暗子池的種類數量，不使用個別暗子的位置資訊
                    _cells[i] = Hidden;
                    _pool[Code(p)]++;
                    _poolTotal++;
                }
                else _cells[i] = Code(p);
            }
    }

    private void LoadEffects(GameRoom room)
    {
        if (room.Skill is not { Effects.Count: > 0 } skill) return;
        _hasFx = true;
        foreach (var e in skill.Effects)
        {
            if (e.Kind == SkillEffectKind.Truce) { _truce = Math.Max(_truce, e.Remaining); continue; }
            if (e.Target == null || SkillBoard.Find(room.Board, e.Target) is not var (r, c)) continue;
            int flag = e.Kind switch
            {
                SkillEffectKind.Freeze => Frozen,
                SkillEffectKind.NoCapture => Sealed,
                SkillEffectKind.Protect => Guarded,
                SkillEffectKind.Detonate => Trap,
                SkillEffectKind.Poison => Poisoned,
                _ => 0,
            };
            int i = r * 8 + c;
            // AI 對局只有一位真人、一次絕技，同一枚棋子不會疊兩種效果
            _fx[i] = (_fx[i] & 0xFF) | flag | (Math.Max(_fx[i] >> 8, e.Remaining) << 8);
        }
    }

    /// <summary>第 ply 手時（0 = AI 現在這手），第 i 格棋子身上的效果是否還在。</summary>
    private bool Has(int i, int flag, int ply) => (_fx[i] & flag) != 0 && (ply + 1) / 2 < _fx[i] >> 8;

    // ──────────────────────── 走子與復原 ────────────────────────

    private readonly record struct Undo(int Mover, int Captured, int FromFx, int ToFx);

    /// <summary>走一步；吃到「玉石俱焚」的棋子時（將／帥除外），雙方一起移出棋盤。</summary>
    private Undo Make(int move, int ply)
    {
        int from = From(move), to = To(move);
        var undo = new Undo(_cells[from], _cells[to], _fx[from], _fx[to]);
        bool boom = _hasFx && undo.Captured > 0 && (undo.Mover & 7) != General && Has(to, Trap, ply);
        _cells[to] = boom ? Empty : undo.Mover;
        _fx[to] = boom ? 0 : undo.FromFx;
        _cells[from] = Empty;
        _fx[from] = 0;
        return undo;
    }

    private void Unmake(int move, Undo undo)
    {
        int from = From(move), to = To(move);
        _cells[from] = undo.Mover;
        _cells[to] = undo.Captured;
        _fx[from] = undo.FromFx;
        _fx[to] = undo.ToFx;
    }

    // ──────────────────────── 對外入口 ────────────────────────

    /// <param name="preferFlip">久無進展：只要還有暗子，就只在翻子與吃子之間選擇。</param>
    public static AiAction? ChooseAction(GameRoom room, string aiConnectionId, SearchProfile profile, bool preferFlip = false)
    {
        var ai = room.Players.FirstOrDefault(p => p.ConnectionId == aiConnectionId);
        var search = new HardAiSearch(room.Board)
        {
            _maxQuiesceDepth = profile.MaxQuiesceDepth,
            _searchFlipReply = profile.SearchFlipReply,
        };
        search.LoadEffects(room);

        // 開局尚未分配顏色：只能翻牌
        if (ai?.Color == null) return search.RandomFlip();

        // 殘局表有必勝（或只能拖延）的著法就直接走；否則只在不會輸的著法中搜尋
        HashSet<int>? allowed = null;
        if (profile.UseEndgame)
        {
            var (move, safe) = DarkEndgame.Consult(room, ai.Color.Value);
            if (move != null) return move;
            allowed = safe;
        }

        var repeats = room.QuietMoves
            .Where(m => m.ConnectionId == aiConnectionId)
            .GroupBy(m => Encode(m.FromRow * 8 + m.FromCol, m.ToRow * 8 + m.ToCol))
            .ToDictionary(g => g.Key, g => g.Count());

        return search.Run(ai.Color == PieceColor.Red ? 0 : 1, profile.MaxDepth, profile.ThinkTime, repeats, preferFlip, allowed);
    }

    // ──────────────────────── 根節點：迭代加深 ────────────────────────

    private AiAction? Run(int side, int maxDepth, TimeSpan budget, Dictionary<int, int> repeats, bool preferFlip,
        HashSet<int>? allowed)
    {
        var rootMoves = new int[MaxMoves];
        int moveCount = GenMoves(side, rootMoves, capturesOnly: false, ply: 0);
        var hidden = Enumerable.Range(0, Size).Where(i => _cells[i] == Hidden).ToArray();
        if (moveCount == 0 && hidden.Length == 0) return null;

        int[]? moveScores = null;
        double[]? flipScores = null;
        var start = Stopwatch.GetTimestamp();

        for (int depth = 1; depth <= maxDepth; depth++)
        {
            // 第一層一定算完，之後才受時限約束（時間從第一層開始起算）；超時的那一層整層丟棄，沿用上一個完整層
            if (depth == 2)
                _deadline = start + (long)(budget.TotalSeconds * Stopwatch.Frequency);

            var ms = new int[moveCount];
            for (int k = 0; k < moveCount && !_aborted; k++)
            {
                var undo = Make(rootMoves[k], 0);
                ms[k] = -Negamax(depth - 1, -Infinity, Infinity, 1 - side, 1);
                Unmake(rootMoves[k], undo);
            }

            var fs = new double[hidden.Length];
            for (int h = 0; h < hidden.Length && !_aborted; h++)
                fs[h] = ExpectedFlipScore(hidden[h], side, depth - 1);

            if (_aborted) break;
            moveScores = ms;
            flipScores = fs;
        }

        // 同分時加入些微隨機，避免每局走法完全相同
        int bestIndex = -1;
        double bestScore = double.NegativeInfinity;
        bool skipIdleMoves = preferFlip && hidden.Length > 0;
        for (int k = 0; k < moveCount; k++)
        {
            if (allowed != null && !allowed.Contains(rootMoves[k])) continue;
            int target = _cells[To(rootMoves[k])];
            if (skipIdleMoves && target == Empty) continue; // 走到空格＝無效步
            // 重複扣分只針對走到空格：吃子不會回到走過的局面
            double s = moveScores![k] + Random.Shared.Next(8)
                       + (target == Empty
                           ? -repeats.GetValueOrDefault(rootMoves[k]) * RepetitionPenalty
                           : BaseValue[target & 7] / EarlyCaptureDivisor);
            if (s > bestScore) { bestScore = s; bestIndex = k; }
        }
        for (int h = 0; h < hidden.Length; h++)
        {
            double s = flipScores![h] + Random.Shared.Next(8);
            if (s > bestScore) { bestScore = s; bestIndex = moveCount + h; }
        }

        if (bestIndex >= moveCount)
        {
            int i = hidden[bestIndex - moveCount];
            return new AiAction(AiActionType.Flip, 0, 0, i >> 3, i & 7);
        }

        int best = rootMoves[bestIndex];
        int victim = _cells[To(best)];
        return new AiAction(AiActionType.Move,
            From(best) >> 3, From(best) & 7, To(best) >> 3, To(best) & 7,
            IsCapture: victim > 0, CaptureValue: victim > 0 ? BaseValue[victim & 7] : 0);
    }

    /// <summary>翻開 index 的期望分數：對暗子池中每種可能的棋子加權平均。</summary>
    private double ExpectedFlipScore(int index, int side, int childDepth)
    {
        double sum = 0;
        int total = _poolTotal;
        for (int code = 1; code < 16; code++)
        {
            int count = _pool[code];
            if (count == 0) continue;

            _cells[index] = code; _pool[code]--; _poolTotal--;
            int v = -Negamax(childDepth, -Infinity, Infinity, 1 - side, 1);
            _pool[code]++; _poolTotal++; _cells[index] = Hidden;

            if (_aborted) return 0;
            sum += (double)count / total * v;
        }
        return sum;
    }

    private AiAction? RandomFlip()
    {
        var hidden = Enumerable.Range(0, Size).Where(i => _cells[i] == Hidden).ToArray();
        if (hidden.Length == 0) return null;
        int i = hidden[Random.Shared.Next(hidden.Length)];
        return new AiAction(AiActionType.Flip, 0, 0, i >> 3, i & 7);
    }

    // ──────────────────────── 搜尋 ────────────────────────

    /// <param name="mayPass">是否可用「讓一手」近似翻牌；不可連續兩手。</param>
    private int Negamax(int depth, int alpha, int beta, int side, int ply, bool mayPass = true)
    {
        if (TimedOut()) return 0;
        int terminal = TerminalScore(side, ply);
        if (terminal != 0) return terminal;
        if (depth <= 0) return Quiesce(alpha, beta, side, ply, 0);

        var moves = _moveBuf[ply];
        int n = GenMoves(side, moves, capturesOnly: false, ply);
        bool canFlip = _poolTotal > 0;
        // 困斃判負；但若是被絕技效果卡住，規則是解除效果而不判負
        if (n == 0 && !canFlip) return _hasFx ? Evaluate(side, ply) : -Win + ply;

        int best = -Infinity;
        if (canFlip)
        {
            // 搜尋內部不展開翻牌：以靜態評估近似，或（SearchFlipReply）讓出一手由對手接著走
            if (!_searchFlipReply) best = Evaluate(side, ply);
            else if (mayPass)
            {
                best = -Negamax(depth - 2, -beta, -alpha, 1 - side, ply + 1, mayPass: false);
                if (_aborted) return 0;
            }
            if (best >= beta) return best;
            if (best > alpha) alpha = best;
        }
        if (n == 0 && best == -Infinity) return Evaluate(side, ply); // 只能翻牌、但不可連讓兩手

        OrderMoves(moves, n, ply);
        for (int k = 0; k < n; k++)
        {
            var undo = Make(moves[k], ply);
            int v = -Negamax(depth - 1, -beta, -alpha, 1 - side, ply + 1);
            Unmake(moves[k], undo);

            if (_aborted) return 0;
            if (v > best) best = v;
            if (v > alpha) alpha = v;
            if (alpha >= beta) break;
        }
        return best;
    }

    /// <summary>吃子延伸搜尋：把連續的吃子交換算完再評估，避免只看一步造成的送子。</summary>
    private int Quiesce(int alpha, int beta, int side, int ply, int qDepth)
    {
        if (TimedOut()) return 0;
        int terminal = TerminalScore(side, ply);
        if (terminal != 0) return terminal;

        int standPat = Evaluate(side, ply);
        if (standPat >= beta || qDepth >= _maxQuiesceDepth || ply >= MaxPly - 1) return standPat;
        if (standPat > alpha) alpha = standPat;

        var moves = _moveBuf[ply];
        int n = GenMoves(side, moves, capturesOnly: true, ply);
        OrderMoves(moves, n, ply);

        int best = standPat;
        for (int k = 0; k < n; k++)
        {
            var undo = Make(moves[k], ply);
            int v = -Quiesce(-beta, -alpha, 1 - side, ply + 1, qDepth + 1);
            Unmake(moves[k], undo);

            if (_aborted) return 0;
            if (v > best) best = v;
            if (v > alpha) alpha = v;
            if (alpha >= beta) break;
        }
        return best;
    }

    private bool TimedOut()
    {
        if (_aborted) return true;
        if ((++_nodes & 1023) == 0 && Stopwatch.GetTimestamp() > _deadline) _aborted = true;
        return _aborted;
    }

    /// <summary>一方棋子（含暗子池）全滅時回傳勝負分；越快獲勝分數越高。</summary>
    private int TerminalScore(int side, int ply)
    {
        int mine = 0, theirs = 0;
        for (int i = 0; i < Size; i++)
        {
            int p = _cells[i];
            if (p <= 0) continue;
            if (ColorOf(p) == side) mine++; else theirs++;
        }
        for (int code = 1; code < 16; code++)
        {
            if (_pool[code] == 0) continue;
            if (ColorOf(code) == side) mine += _pool[code]; else theirs += _pool[code];
        }
        if (mine == 0) return -Win + ply;
        if (theirs == 0) return Win - ply;
        return 0;
    }

    // ──────────────────────── 評估函數 ────────────────────────

    /// <summary>以 side 視角評分：子力（含暗子池）+ 機動性 + 殘局逼近。</summary>
    private int Evaluate(int side, int ply)
    {
        Span<bool> generalAlive = stackalloc bool[2];
        int totalAlive = 0;
        for (int i = 0; i < Size; i++)
        {
            int p = _cells[i];
            if (p <= 0) continue;
            totalAlive++;
            if ((p & 7) == General) generalAlive[ColorOf(p)] = true;
        }
        for (int code = 1; code < 16; code++)
        {
            if (_pool[code] == 0) continue;
            totalAlive += _pool[code];
            if ((code & 7) == General) generalAlive[ColorOf(code)] = true;
        }

        int score = 0;
        for (int i = 0; i < Size; i++)
        {
            int p = _cells[i];
            if (p <= 0) continue;
            int v = PieceValue(p, generalAlive, totalAlive);
            if (_hasFx && (_fx[i] & Poisoned) != 0) v /= 4;   // 中毒的棋子遲早消失，拿去換子很划算
            score += ColorOf(p) == side ? v : -v;
        }
        for (int code = 1; code < 16; code++)
        {
            if (_pool[code] == 0) continue;
            int v = PieceValue(code, generalAlive, totalAlive) * _pool[code];
            score += ColorOf(code) == side ? v : -v;
        }

        score += (GenMoves(side, _evalBuf, false, ply) - GenMoves(1 - side, _evalBuf, false, ply)) * MobilityWeight;

        if (_poolTotal == 0)
            score += Pursuit(side) - Pursuit(1 - side);

        return score;
    }

    private static int PieceValue(int code, ReadOnlySpan<bool> generalAlive, int totalAlive)
    {
        int type = code & 7;
        // 敵將已亡的卒只剩「吃卒」的用途
        if (type == Soldier) return generalAlive[1 - ColorOf(code)] ? 100 : 50;
        // 棋子越少越難找到炮架
        if (type == Cannon) return totalAlive < 6 ? 170 : BaseValue[Cannon];
        return BaseValue[type];
    }

    /// <summary>殘局（無暗子）時，鼓勵棋子靠近自己吃得到的敵子。</summary>
    private int Pursuit(int side)
    {
        int sum = 0;
        for (int i = 0; i < Size; i++)
        {
            int p = _cells[i];
            if (p <= 0 || ColorOf(p) != side || (p & 7) == Cannon) continue;

            int nearest = int.MaxValue;
            for (int j = 0; j < Size; j++)
            {
                int q = _cells[j];
                if (q <= 0 || ColorOf(q) == side || !CanCapture(p & 7, q & 7)) continue;
                int d = Math.Abs((i >> 3) - (j >> 3)) + Math.Abs((i & 7) - (j & 7));
                if (d < nearest) nearest = d;
            }
            if (nearest != int.MaxValue) sum += (11 - nearest) * PursuitWeight;
        }
        return sum;
    }

    // ──────────────────────── 走法產生（與 GameLogicService 規則一致） ────────────────────────

    private int GenMoves(int side, int[] buf, bool capturesOnly, int ply)
    {
        int n = 0;
        bool truce = ply < _truce;
        for (int i = 0; i < Size; i++)
        {
            int p = _cells[i];
            if (p <= 0 || ColorOf(p) != side) continue;
            int type = p & 7, r = i >> 3, c = i & 7;
            if (_hasFx && Has(i, Frozen, ply)) continue;
            bool mayCapture = !_hasFx || (!truce && !Has(i, Sealed, ply));

            for (int d = 0; d < 4; d++)
            {
                int nr = r + Dr[d], nc = c + Dc[d];
                if (type == Cannon)
                {
                    // 砲：移動只能走一格；吃子需隔剛好一子（炮架），距離與等級不限
                    int between = 0;
                    bool adjacent = true;
                    for (; InBounds(nr, nc); nr += Dr[d], nc += Dc[d], adjacent = false)
                    {
                        int j = nr * 8 + nc, t = _cells[j];
                        if (t == Empty)
                        {
                            if (adjacent && !capturesOnly) buf[n++] = Encode(i, j);
                            continue;
                        }
                        if (++between == 2)
                        {
                            if (t > 0 && ColorOf(t) != side && mayCapture && !Shielded(j, type, ply)) buf[n++] = Encode(i, j);
                            break;
                        }
                    }
                }
                else if (InBounds(nr, nc))
                {
                    int j = nr * 8 + nc, t = _cells[j];
                    if (t == Empty)
                    {
                        if (!capturesOnly) buf[n++] = Encode(i, j);
                    }
                    else if (t > 0 && ColorOf(t) != side && CanCapture(type, t & 7) && mayCapture && !Shielded(j, type, ply))
                        buf[n++] = Encode(i, j);
                }
            }
        }
        return n;
    }

    /// <summary>「死守襄陽」保護中的棋子只有將／帥吃得到。</summary>
    private bool Shielded(int target, int attackerType, int ply) =>
        _hasFx && attackerType != General && Has(target, Guarded, ply);

    /// <summary>吃子優先，且優先吃高價值目標、用低價值棋子去吃（MVV-LVA）。</summary>
    private void OrderMoves(int[] moves, int n, int ply)
    {
        var keys = _orderBuf[ply];
        for (int k = 0; k < n; k++)
        {
            int victim = _cells[To(moves[k])];
            keys[k] = victim > 0 ? BaseValue[victim & 7] * 16 - (_cells[From(moves[k])] & 7) : 0;
        }
        for (int a = 1; a < n; a++)
        {
            int m = moves[a], key = keys[a], b = a - 1;
            while (b >= 0 && keys[b] < key)
            {
                moves[b + 1] = moves[b]; keys[b + 1] = keys[b]; b--;
            }
            moves[b + 1] = m; keys[b + 1] = key;
        }
    }

    // ──────────────────────── 工具 ────────────────────────

    /// <summary>PieceType 數字越小等級越高；卒可吃將、將不可吃卒。</summary>
    private static bool CanCapture(int attacker, int defender)
    {
        if (attacker == Soldier && defender == General) return true;
        if (attacker == General && defender == Soldier) return false;
        return attacker <= defender;
    }

    private static int Code(Piece p) => (int)p.Type + (p.Color == PieceColor.Black ? 8 : 0);
    private static int ColorOf(int code) => code >= 8 ? 1 : 0;
    private static bool InBounds(int r, int c) => r >= 0 && r < 4 && c >= 0 && c < 8;
    private static int Encode(int from, int to) => from | (to << 5);
    private static int From(int move) => move & 31;
    private static int To(int move) => move >> 5;
}
