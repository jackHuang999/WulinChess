using System.Collections.Concurrent;
using WulinChess.Api.Dtos;
using WulinChess.Api.Hubs;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Xiangqi;
using Microsoft.AspNetCore.SignalR;

namespace WulinChess.Api.Services;

/// <summary>
/// 武林盟主爭霸賽（8 人淘汰賽）。每個賽事在背景以一條流程推進：
/// 顯示對戰表 → 結算非主玩家場次（隨機）→ 開主玩家的對局 → 依結果晉級／淘汰／和局重打。
/// 賽事對局使用獨立的房間 ID，不佔用大廳場地，也不出現在場地總覽與後台。
/// </summary>
public sealed class TournamentService
{
    /// <summary>和局後留給結算畫面的時間，再重打。</summary>
    private static readonly TimeSpan PostGameDelay = TimeSpan.FromSeconds(6);
    /// <summary>停在對戰表沒人按「開戰」超過這段時間就清除賽事。</summary>
    private static readonly TimeSpan BracketIdleLimit = TimeSpan.FromMinutes(10);
    /// <summary>已結束的賽事保留多久後清除。</summary>
    private static readonly TimeSpan FinishedRetention = TimeSpan.FromMinutes(30);

    private readonly ConcurrentDictionary<string, TournamentRoom> _tournaments = new();
    private readonly IHubContext<GameHub> _hub;
    private readonly IGameRoomService _rooms;
    private readonly GameEventService _events;
    private readonly WuxiaContentService _content;
    private readonly IAiPlayerService _ai;
    private readonly IGameRulesProvider _rules;
    private readonly ILogger<TournamentService> _logger;

    public TournamentService(IHubContext<GameHub> hub, IGameRoomService rooms, GameEventService events,
        WuxiaContentService content, IAiPlayerService ai, IGameRulesProvider rules, ILogger<TournamentService> logger)
    {
        _hub = hub;
        _rooms = rooms;
        _events = events;
        _content = content;
        _ai = ai;
        _rules = rules;
        _logger = logger;
        _events.GameFinished = OnGameFinished;
        _events.RoomAbandoned = room => _ = CloseByRoomAsync(room);
    }

    public TournamentRoom? Get(string? id) => id != null && _tournaments.TryGetValue(id, out var t) ? t : null;

    // ──────────────────────── 建立與查詢 ────────────────────────

    public (TournamentRoom? Tournament, string? Error) Create(string connectionId, bool humanMode,
        string? characterId, string? difficulty, GameVariant variant = GameVariant.Dark)
    {
        if (!_content.HasCharacter(characterId)) return (null, "請選擇你的人物");
        if (!humanMode && (difficulty == null || !AiPlayerService.Difficulties.Contains(difficulty)))
            return (null, "請為 AI 選擇強度");
        // AI 不會發動絕技，AI 代打等同標準暗棋
        if (!humanMode && variant == GameVariant.DarkSkill)
            return (null, "絕技暗棋爭霸賽只能親自下場");

        var others = _content.Public.Characters.Where(c => c.Id != characterId).Select(c => c.Id).ToList();
        if (others.Count < 7 || _content.Venues.Count < 7) return (null, "人物或場地不足，無法舉辦賽事");

        var rng = Random.Shared;
        var entrants = others.OrderBy(_ => rng.Next()).Take(7)
            .Select(id => new TournamentEntrant { CharacterId = id })
            .Append(new TournamentEntrant { CharacterId = characterId!, IsMain = true })
            .OrderBy(_ => rng.Next())   // 主玩家的位置也隨機
            .ToList();
        var venues = _content.Venues.Select(v => v.Id).OrderBy(_ => rng.Next()).Take(7).ToList();

        var t = new TournamentRoom
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Variant = variant,
            IsHumanMode = humanMode,
            MainDifficulty = difficulty ?? "Normal",
            OwnerConnectionId = connectionId,
            Entrants = entrants,
        };
        int venueAt = 0;
        int[] counts = { 4, 2, 1 };
        for (int r = 0; r < counts.Length; r++)
        {
            var matches = new TournamentMatch[counts[r]];
            for (int i = 0; i < matches.Length; i++)
            {
                matches[i] = new TournamentMatch { Round = r, Index = i, VenueId = venues[venueAt++] };
                if (r == 0) { matches[i].A = i * 2; matches[i].B = i * 2 + 1; }
            }
            t.Rounds.Add(matches);
        }
        _tournaments[t.Id] = t;
        _ = Task.Run(() => RunAsync(t));
        return (t, null);
    }

    public TournamentDto ToDto(TournamentRoom t)
    {
        var rounds = t.Rounds.Select(round => round.Select(m =>
        {
            bool mine = m.A == t.MainSlot || m.B == t.MainSlot;
            // 本輪其他場次已先結算，但主玩家的對局打完前不公開結果
            bool hidden = !mine && m.Round == t.Round && !t.RoundRevealed;
            return new TournamentMatchDto(
                m.Round, m.Index, m.VenueId, m.A, m.B,
                hidden ? -1 : m.Winner, !hidden && m.ByLottery, m.Redos, mine,
                mine && m.Round <= t.Round ? TournamentRoom.RoundDifficulty[m.Round] : null,
                !hidden && m.ByMaterial);
        }).ToList()).ToList();

        return new TournamentDto(
            t.Id,
            t.IsHumanMode ? "Human" : "Ai",
            t.Phase,
            t.Round,
            TournamentRoom.RoundNames,
            t.Entrants.Select(e => new TournamentEntrantDto(
                e.CharacterId, e.IsMain, e.IsMain && !t.IsHumanMode ? t.MainDifficulty : null)).ToList(),
            rounds,
            t.Result,
            t.Notice,
            t.Phase == "Playing" ? t.CurrentRoomId : null,
            t.WaitingStart,
            t.Variant.ToString());
    }

    // ──────────────────────── 玩家操作 ────────────────────────

    /// <summary>主玩家按「開戰」跳過對戰表的停留。</summary>
    public void Skip(string connectionId, string id)
    {
        var t = Get(id);
        if (t == null || t.OwnerConnectionId != connectionId || !t.WaitingStart) return;
        t.SkipSignal.TrySetResult();
    }

    /// <summary>此連線擁有的賽事一律結束（開始別的對局、或重新建立賽事前）。</summary>
    public async Task CloseOwnedAsync(string connectionId)
    {
        foreach (var t in _tournaments.Values.Where(x => x.OwnerConnectionId == connectionId).ToList())
            await CloseAsync(t);
    }

    public async Task LeaveAsync(string connectionId, string id)
    {
        var t = Get(id);
        if (t != null && t.OwnerConnectionId == connectionId) await CloseAsync(t);
    }

    /// <summary>主玩家以新連線接回賽事（頁面重新整理或網路中斷後）。</summary>
    public TournamentRoom? Reconnect(string id, string oldConnectionId, string newConnectionId)
    {
        var t = Get(id);
        if (t == null || t.Closed || t.OwnerConnectionId != oldConnectionId) return null;
        t.OwnerConnectionId = newConnectionId;
        t.OwnerConnected = true;
        t.LastActivityAt = DateTime.UtcNow;
        return t;
    }

    /// <summary>連線 ID 更換（對局頁的 Reconnect 已接回座位）時同步賽事擁有者。</summary>
    public void OwnerReconnected(string? id, string oldConnectionId, string newConnectionId)
    {
        var t = Get(id);
        if (t == null || t.OwnerConnectionId != oldConnectionId) return;
        t.OwnerConnectionId = newConnectionId;
        t.OwnerConnected = true;
    }

    /// <summary>主玩家斷線：停在對戰表／已結束時，寬限時間內沒回來就結束賽事；對局中由對局本身的斷線機制處理。</summary>
    public void OnOwnerDisconnected(string connectionId)
    {
        foreach (var t in _tournaments.Values.Where(x => x.OwnerConnectionId == connectionId))
        {
            t.OwnerConnected = false;
            t.OwnerLastSeen = DateTime.UtcNow;
            _ = Task.Run(async () =>
            {
                await Task.Delay(GameEventService.DisconnectGrace);
                if (t.OwnerConnectionId == connectionId && !t.OwnerConnected && t.Phase != "Playing")
                    await CloseAsync(t);
            });
        }
    }

    /// <summary>真人在賽事對局中提出「和局重新再戰」／「和局抽籤」；條件由伺服器檢查。</summary>
    public async Task<bool> RequestDrawAsync(GameRoom room, string connectionId)
    {
        if (room.TournamentId == null || room.Status != GameStatus.InProgress) return false;
        if (!room.Players.Any(p => p.IsHuman && p.ConnectionId == connectionId)) return false;
        if (!GameEventService.TournamentDrawReady(room, GameEventService.HumanDrawLimit(room.Variant))) return false;
        await _events.FinishAsync(room, "draw");
        return true;
    }

    // ──────────────────────── 賽事流程 ────────────────────────

    private async Task RunAsync(TournamentRoom t)
    {
        try
        {
            int main = t.MainSlot;
            for (int r = 0; r < 3; r++)
            {
                if (t.Closed || OwnerGone(t)) { await CloseAsync(t); return; }
                t.Round = r;
                if (r > 0) Propagate(t, r);

                // ① 顯示晉級對戰表
                t.Phase = "Bracket";
                t.Notice = null;
                t.WaitingStart = true;
                t.SkipSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await PushAsync(t);
                await t.SkipSignal.Task;   // 等主玩家按「開戰」（不自動倒數）；賽事被關閉時也會放行
                t.WaitingStart = false;
                if (t.Closed) return;

                // ② 結算非主玩家的場次：不分強弱，各 50%
                foreach (var m in t.Rounds[r].Where(m => m.A != main && m.B != main))
                    m.Winner = Random.Shared.Next(2) == 0 ? m.A : m.B;
                t.RoundRevealed = false;   // 結果先藏起來，等主玩家的對局打完才公開

                // ③ 主玩家的對局
                var mine = t.Rounds[r].First(m => m.A == main || m.B == main);
                t.Phase = "Playing";
                await PushAsync(t);
                int? winner = await PlayMatchAsync(t, mine);
                if (winner == null || t.Closed) { await CloseAsync(t); return; }
                mine.Winner = winner.Value;
                t.RoundRevealed = true;

                if (winner.Value != main)
                {
                    FinishRandomly(t, r);
                    await EndAsync(t, "Eliminated", "你已被淘汰");
                    return;
                }
            }
            await EndAsync(t, "Champion", "武林盟主");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "賽事流程失敗：{Id}", t.Id);
            await CloseAsync(t);
        }
    }

    /// <summary>第 r 輪的 A/B 由前一輪相鄰兩場的勝者遞補。</summary>
    private static void Propagate(TournamentRoom t, int r)
    {
        foreach (var m in t.Rounds[r])
        {
            m.A = t.Rounds[r - 1][m.Index * 2].Winner;
            m.B = t.Rounds[r - 1][m.Index * 2 + 1].Winner;
        }
    }

    /// <summary>主玩家出局後，把剩下的場次隨機決勝，讓最終對戰表完整。</summary>
    private static void FinishRandomly(TournamentRoom t, int fromRound)
    {
        for (int r = fromRound; r < 3; r++)
        {
            if (r > fromRound) Propagate(t, r);
            foreach (var m in t.Rounds[r].Where(m => m.Winner < 0))
                m.Winner = Random.Shared.Next(2) == 0 ? m.A : m.B;
        }
    }

    private async Task EndAsync(TournamentRoom t, string result, string notice)
    {
        t.RoundRevealed = true;
        t.Phase = "Finished";
        t.Result = result;
        t.Notice = notice;
        await PushAsync(t);
    }

    /// <summary>
    /// 進行主玩家的一場對戰：和局換邊重打（最多重打 2 次），仍和局則抽籤。
    /// 回傳勝者的選手編號；賽事被關閉時回傳 null。
    /// </summary>
    private async Task<int?> PlayMatchAsync(TournamentRoom t, TournamentMatch m)
    {
        GameRoom? room = null;
        Player? nextFirst = null;   // 象棋重賽：指定上一盤的黑方改執紅先走
        try
        {
            for (int attempt = 1; attempt <= t.MaxAttempts; attempt++)
            {
                if (t.Closed) return null;
                m.Redos = attempt - 1;
                t.GameResult = new TaskCompletionSource<TournamentGameOutcome?>(TaskCreationOptions.RunContinuationsAsynchronously);

                if (attempt == 1) room = await CreateRoomAsync(t, m);
                else nextFirst = ReshuffleRoom(room!, attempt);
                t.CurrentRoomId = room!.RoomId;
                t.Notice = attempt > 1 ? $"和局，雙方換邊重打（第 {attempt} 次）" : null;
                await StartRoomAsync(t, room, first: attempt == 1, nextFirst);

                var outcome = await t.GameResult.Task;
                if (outcome == null || t.Closed) return null;

                if (OwnerGone(t)) return null;

                // 分出勝負立即推進賽事：結算畫面由前端停留，按「繼續前進」時對戰表已是最新結果
                if (outcome.WinnerId != "draw")
                {
                    var winner = room.Players.FirstOrDefault(p => p.ConnectionId == outcome.WinnerId);
                    return winner?.TournamentSlot ?? (Random.Shared.Next(2) == 0 ? m.A : m.B);
                }
                if (attempt == t.MaxAttempts)
                {
                    if (t.Variant == GameVariant.Xiangqi) return await DecideByMaterialAsync(room, m);
                    m.ByLottery = true;
                    return Random.Shared.Next(2) == 0 ? m.A : m.B;
                }
                t.Notice = $"和局，雙方換邊重打（第 {attempt + 1} 次）";
                await PushAsync(t);

                // 留時間給和局的結算畫面，再開下一盤
                await Task.Delay(PostGameDelay);
                if (t.Closed || OwnerGone(t)) return null;
            }
            return null;
        }
        finally
        {
            if (room != null) await RemoveRoomAsync(t, room);
            t.CurrentRoomId = null;
        }
    }

    private async Task<GameRoom> CreateRoomAsync(TournamentRoom t, TournamentMatch m)
    {
        var room = _rooms.CreateRoom($"t{t.Id}_{m.Round}", _rules.For(t.Variant));
        room.VenueId = m.VenueId;
        room.TournamentId = t.Id;
        // 越後面的對手越容易識破主玩家的絕技
        room.SkillSuccessRate = TournamentRoom.RoundSkillSuccess[m.Round];
        int main = t.MainSlot;
        int[] slots = { m.A, m.B };
        for (int i = 0; i < slots.Length; i++)
        {
            var entrant = t.Entrants[slots[i]];
            if (slots[i] == main && t.IsHumanMode)
                room.Players.Add(new Player
                {
                    ConnectionId = t.OwnerConnectionId,
                    CharacterId = entrant.CharacterId,
                    IsConnected = t.OwnerConnected,
                    TournamentSlot = slots[i],
                    IsMain = true,
                });
            else
                room.Players.Add(new Player
                {
                    ConnectionId = AiPlayerService.AiConnectionId(i),
                    CharacterId = entrant.CharacterId,
                    IsAi = true,
                    // 主玩家自己的 AI 用設定的強度；對手依輪次遞增
                    AiDifficulty = slots[i] == main ? t.MainDifficulty : TournamentRoom.RoundDifficulty[m.Round],
                    TournamentSlot = slots[i],
                    IsMain = slots[i] == main,
                });
        }
        if (!t.IsHumanMode) room.Spectators.Add(t.OwnerConnectionId);
        await _hub.Groups.AddToGroupAsync(t.OwnerConnectionId, room.RoomId);
        return room;
    }

    /// <summary>
    /// 象棋重賽仍和：終局子力高的一方晉級，相同則抽籤。結果另外通知對局頁的結算畫面。
    /// </summary>
    private async Task<int> DecideByMaterialAsync(GameRoom room, TournamentMatch m)
    {
        var scored = room.Players
            .Select(p => (Player: p, Score: p.Color is { } color ? XiangqiEvaluator.Material(room.Board, color) : 0))
            .OrderByDescending(x => x.Score)
            .ToList();
        bool even = scored[0].Score == scored[1].Score;
        var winner = scored[even ? Random.Shared.Next(2) : 0].Player;
        if (even) m.ByLottery = true;
        else m.ByMaterial = true;

        var name = _content.Public.Characters.FirstOrDefault(c => c.Id == winner.CharacterId)?.Name ?? "";
        var text = even
            ? $"重賽仍和且子力相同（{scored[0].Score}），抽籤由{name}晉級"
            : $"重賽仍和，比終局子力 {scored[0].Score}：{scored[1].Score}，{name}晉級";
        await _hub.Clients.Group(room.RoomId).SendAsync("TournamentDecided",
            new { text, winnerConnectionId = winner.ConnectionId });
        return winner.TournamentSlot;
    }

    /// <summary>
    /// 和局重打：重設盤面、雙方換邊（座位對調），沿用同一個場地。
    /// 暗棋的先手重新隨機（回傳 null）；象棋回傳應改執紅先走的一方（上一盤的黑方）。
    /// </summary>
    private Player? ReshuffleRoom(GameRoom room, int attempt)
    {
        var nextFirst = room.Variant == GameVariant.Xiangqi
            ? room.Players.FirstOrDefault(p => p.Color == PieceColor.Black)
            : null;
        room.Board = _rules.For(room.Variant).CreateBoard();
        room.Players.Reverse();
        foreach (var p in room.Players) p.Color = null;
        room.MoveHistory.Clear();
        room.IdleMoveCount = 0;
        room.NearDefeatSaid.Clear();
        room.DrawProposerConnectionId = null;
        room.WinnerId = null;
        room.TournamentAttempt = attempt;
        return nextFirst;
    }

    private async Task StartRoomAsync(TournamentRoom t, GameRoom room, bool first, Player? firstMover = null)
    {
        room.CurrentTurnConnectionId = (firstMover ?? room.Players[Random.Shared.Next(2)]).ConnectionId;
        _rules.For(room.Variant).StartGame(room);
        room.Status = GameStatus.InProgress;
        room.LastActivityAt = DateTime.UtcNow;

        var group = _hub.Clients.Group(room.RoomId);
        // 重打：前端收到後清掉上一局的結算畫面（與上訴再戰共用）
        if (!first) await group.SendAsync("AppealAccepted", new { });
        await group.SendAsync("GameStart", GameStateMapper.ToGameState(room));
        await _events.SendOpeningAsync(room);
        await _ai.TriggerAiMoveAsync(room);
    }

    private async Task RemoveRoomAsync(TournamentRoom t, GameRoom room)
    {
        room.Status = GameStatus.Finished;   // 讓背景中的 AI 落子流程停止
        _rooms.RemoveRoom(room.RoomId);
        try { await _hub.Groups.RemoveFromGroupAsync(t.OwnerConnectionId, room.RoomId); }
        catch { /* 連線已不在 */ }
    }

    // ──────────────────────── 回呼 ────────────────────────

    private Task OnGameFinished(GameRoom room, string winnerId, string? reason)
    {
        var t = Get(room.TournamentId);
        if (t != null && t.CurrentRoomId == room.RoomId)
            t.GameResult.TrySetResult(new TournamentGameOutcome(winnerId, reason));
        return Task.CompletedTask;
    }

    private Task CloseByRoomAsync(GameRoom room)
    {
        var t = Get(room.TournamentId);
        return t == null ? Task.CompletedTask : CloseAsync(t);
    }

    // ──────────────────────── 結束與清理 ────────────────────────

    /// <summary>結束賽事（主玩家離開、AI 觀戰者離開、斷線逾時）：不判勝負，移除賽事與進行中的對局。</summary>
    public async Task CloseAsync(TournamentRoom t)
    {
        if (t.Closed) return;
        t.Closed = true;
        t.Phase = "Finished";
        t.Result ??= "Closed";
        t.GameResult.TrySetResult(null);
        t.SkipSignal.TrySetResult();
        _tournaments.TryRemove(t.Id, out _);

        var room = t.CurrentRoomId != null ? _rooms.GetRoom(t.CurrentRoomId) : null;
        if (room != null) await RemoveRoomAsync(t, room);
    }

    /// <summary>移除已結束超過保留時間的賽事，以及停在對戰表太久沒人按「開戰」的賽事。</summary>
    public void CleanUp()
    {
        var now = DateTime.UtcNow;
        foreach (var t in _tournaments.Values.ToList())
        {
            // 對局進行中的有自己的閒置清理（CleanUpService）
            if (t.Phase == "Playing") continue;
            var limit = t.Phase == "Finished" ? FinishedRetention : BracketIdleLimit;
            if (now - t.LastActivityAt > limit) _ = CloseAsync(t);
        }
    }

    private static bool OwnerGone(TournamentRoom t) =>
        !t.OwnerConnected && DateTime.UtcNow - t.OwnerLastSeen > GameEventService.DisconnectGrace;

    private async Task PushAsync(TournamentRoom t)
    {
        t.LastActivityAt = DateTime.UtcNow;
        try { await _hub.Clients.Client(t.OwnerConnectionId).SendAsync("TournamentUpdate", ToDto(t)); }
        catch (Exception ex) { _logger.LogWarning(ex, "推送賽事狀態失敗：{Id}", t.Id); }
    }
}
