using WulinChess.Api.Dtos;
using WulinChess.Api.Hubs;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Skills;
using WulinChess.Api.Services.Xiangqi;
using Microsoft.AspNetCore.SignalR;

namespace WulinChess.Api.Services;

/// <summary>對局事件的廣播（真人與 AI 共用）：棋步、勝負、人物台詞與場地狀態。</summary>
public sealed class GameEventService
{
    public const string OverviewGroup = "admin-overview";

    /// <summary>暗棋：有 AI 參與的對局（AI 不會回應和局提議）連續這麼多步沒有吃子或翻牌即自動和局。</summary>
    public const int AiIdleDrawLimit = 50;

    /// <summary>連續這麼多步沒有吃子或翻牌後，只要還有暗子，AI 不再走無效步，改為翻子（能吃子時仍可吃）。</summary>
    public const int AiPreferFlipIdle = 30;

    /// <summary>真人玩家斷線後保留座位的時間（略長於前端自動重連的時間），逾時判負。</summary>
    public static readonly TimeSpan DisconnectGrace = TimeSpan.FromSeconds(60);

    /// <summary>爭霸賽：真人對 AI 連續這麼多步無吃子／翻牌且盤面已無暗子，玩家可手動提出「和局重新再戰」。</summary>
    public const int TournamentHumanIdleLimit = 20;
    /// <summary>象棋爭霸賽：連續這麼多步（30 回合）沒有吃子，真人玩家可手動提出和局重賽。</summary>
    public const int XiangqiTournamentHumanIdleLimit = 60;
    /// <summary>爭霸賽真人可手動提和的門檻（依棋種）。</summary>
    public static int HumanDrawLimit(GameVariant variant) =>
        variant == GameVariant.Xiangqi ? XiangqiTournamentHumanIdleLimit : TournamentHumanIdleLimit;

    /// <summary>爭霸賽：AI 對 AI 連續這麼多步無吃子／翻牌且盤面已無暗子，自動和局重打。</summary>
    public const int TournamentAiIdleLimit = 50;

    /// <summary>賽事對局結束時的回呼（由 TournamentService 設定）：房間、winnerId（"draw" 為和局）、reason。</summary>
    public Func<GameRoom, string, string?, Task>? GameFinished { get; set; }
    /// <summary>賽事對局因無人觀看而被關閉（觀戰者離開）時的回呼。</summary>
    public Action<GameRoom>? RoomAbandoned { get; set; }

    /// <summary>通知賽事：這個對局已被關閉但沒有結算（例如 AI 觀戰模式的觀戰者離開）。</summary>
    public void NotifyRoomAbandoned(GameRoom room)
    {
        if (room.TournamentId != null) RoomAbandoned?.Invoke(room);
    }

    /// <summary>賽事對局是否已達可和局的條件：盤面沒有暗子，且連續無吃子步數達 limit。</summary>
    public static bool TournamentDrawReady(GameRoom room, int limit)
    {
        if (room.IdleMoveCount < limit) return false;
        foreach (var piece in room.Board)
            if (piece is { IsFaceDown: true }) return false;
        return true;
    }

    private readonly IHubContext<GameHub> _hub;
    private readonly IGameRoomService _rooms;
    private readonly WuxiaContentService _content;
    private readonly ILogger<GameEventService> _logger;

    public GameEventService(IHubContext<GameHub> hub, IGameRoomService rooms, WuxiaContentService content,
        ILogger<GameEventService> logger)
    {
        _hub = hub;
        _rooms = rooms;
        _content = content;
        _logger = logger;
    }

    /// <summary>斷線的真人玩家若在寬限時間內沒有重連，判對手獲勝（雙方都斷線則和局）。</summary>
    public void ScheduleDisconnectForfeit(GameRoom room, Player player)
    {
        var disconnectedAt = player.LastSeen;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(DisconnectGrace);
                // 已重連（IsConnected / LastSeen 會更新）或對局已結束
                if (room.Status != GameStatus.InProgress || player.IsConnected || player.LastSeen != disconnectedAt)
                    return;
                var opponent = room.Players.FirstOrDefault(p => !ReferenceEquals(p, player));
                var winner = opponent == null || opponent is { IsHuman: true, IsConnected: false }
                    ? "draw"
                    : opponent.ConnectionId;
                await FinishAsync(room, winner, "Disconnect");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "斷線判負失敗：{RoomId}", room.RoomId);
            }
        });
    }

    /// <summary>
    /// 觀戰者斷線（含重新整理頁面）：保留觀戰位置 DisconnectGrace，期間可用舊連線 ID 接回；
    /// 逾時仍未回來就移除，若已沒有任何人在看（例如 AI 對 AI），結束對局並釋出場地。
    /// </summary>
    public void ScheduleSpectatorRelease(GameRoom room, string connectionId)
    {
        var disconnectedAt = DateTime.UtcNow;
        room.DisconnectedSpectators[connectionId] = disconnectedAt;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(DisconnectGrace);
                // 已重連（TryReconnect 會移除這筆紀錄）
                if (!room.DisconnectedSpectators.TryGetValue(connectionId, out var at) || at != disconnectedAt) return;
                room.DisconnectedSpectators.Remove(connectionId);
                room.Spectators.Remove(connectionId);
                if (room.Status == GameStatus.InProgress && !room.HasWatcher)
                {
                    room.Status = GameStatus.Finished;   // 讓背景中的 AI 落子流程停止
                    _rooms.RemoveRoom(room.RoomId);
                    NotifyRoomAbandoned(room);
                    await BroadcastVenuesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "釋出觀戰位置失敗：{RoomId}", room.RoomId);
            }
        });
    }

    /// <summary>上訴等待贏家回應的時間，逾時視為拒絕。</summary>
    public static readonly TimeSpan AppealTimeout = TimeSpan.FromSeconds(20);

    /// <summary>真人贏家在時限內沒有回應上訴就當作拒絕。</summary>
    public void ScheduleAppealTimeout(GameRoom room, string appealerId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(AppealTimeout);
                if (room.Status != GameStatus.Finished || room.AppealerConnectionId != appealerId) return;
                room.AppealerConnectionId = null;
                await Group(room).SendAsync("AppealDeclined", new { });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "上訴逾時處理失敗：{RoomId}", room.RoomId);
            }
        });
    }

    /// <summary>前端開局「先攻／後攻」抽籤動畫的總長（略長於前端 FIRST_DRAW_MS）。</summary>
    public static readonly TimeSpan FirstDrawTime = TimeSpan.FromMilliseconds(2600);

    public async Task SendOpeningAsync(GameRoom room)
    {
        room.FirstMoveNotBefore = DateTime.UtcNow + FirstDrawTime;
        // 先手方先開口
        foreach (var player in room.Players.OrderBy(p => p.ConnectionId == room.CurrentTurnConnectionId ? 0 : 1))
            await SayAsync(room, player, DialogueEvent.Opening);
    }

    public async Task BroadcastFlipAsync(GameRoom room, FlipResultDto result)
    {
        await Group(room).SendAsync("CardFlipped", result);
        await PushSkillEffectsAsync(room);
        await PushVenueBoardAsync(room);

        // 翻出將／帥：由該將帥所屬的一方發言（第一手翻牌後雙方顏色已確定）
        if (result.PieceType == nameof(PieceType.General))
        {
            var owner = room.Players.FirstOrDefault(p => p.Color?.ToString() == result.PieceColor);
            if (owner != null) await SayAsync(room, owner, DialogueEvent.FlipGeneral);
        }

        if (result.WinnerId != null) await FinishAsync(room, result.WinnerId);
    }

    /// <summary>吃將／帥時，棋步與後續台詞要等大絕招演出播完才送出（略長於前端的 ULTIMATE_MS）。</summary>
    public static readonly TimeSpan UltimateShowTime = TimeSpan.FromMilliseconds(4000);

    public async Task BroadcastMoveAsync(GameRoom room, string moverId, PieceType moverType, MoveResultDto result)
    {
        if (room.Variant == GameVariant.Xiangqi)
        {
            await BroadcastXiangqiMoveAsync(room, moverId, moverType, result);
            return;
        }

        PieceType? captured = result.IsCapture && Enum.TryParse<PieceType>(result.CapturedPieceType, out var type)
            ? type : null;
        var mover = room.Players.FirstOrDefault(p => p.ConnectionId == moverId);

        // 剛發動絕技就吃到將／帥：等絕技演完再放大絕招，兩者不重疊
        if (captured == PieceType.General && room.SkillShowUntil - DateTime.UtcNow is var wait && wait > TimeSpan.Zero)
            await Task.Delay(wait);

        // 吃將／帥：先放大絕招，播完才顯示走子與雙方對白；這段期間 AI 也不會接著下
        if (captured == PieceType.General && mover != null && await SayAsync(room, mover, DialogueEvent.CaptureGeneral))
        {
            await Task.Delay(UltimateShowTime);
            if (room.Status != GameStatus.InProgress)
            {
                // 演出期間對局已由其他原因結束（投降、斷線逾時等）：只補上棋步，不再結算
                await Group(room).SendAsync("PieceMoved", result);
                return;
            }
        }

        await Group(room).SendAsync("PieceMoved", result);
        await PushSkillEffectsAsync(room);
        await PushVenueBoardAsync(room);

        if (captured != null)
        {
            bool isBig = captured is PieceType.General or PieceType.Advisor;
            var victim = room.GetOpponent(moverId);

            // 吃士／仕為一般的吃大子台詞（吃將／帥的大絕招已在走子前送出）
            if (mover != null && captured == PieceType.Advisor) await SayAsync(room, mover, DialogueEvent.CaptureBig);
            if (victim != null)
            {
                // 快輸了的台詞優先（同一顆棋子被吃只說一句，避免泡泡被下一句蓋掉）
                if (result.WinnerId == null && IsNearDefeat(room, victim) && room.NearDefeatSaid.Add(victim.ConnectionId))
                    await SayAsync(room, victim, DialogueEvent.NearDefeat);
                else if (moverType == PieceType.Cannon) await SayAsync(room, victim, DialogueEvent.HitByCannon);
                else if (isBig) await SayAsync(room, victim, DialogueEvent.LostBig);
            }
        }

        if (result.WinnerId != null) await FinishAsync(room, result.WinnerId);
        else if (room.TournamentId != null) await CheckTournamentDrawAsync(room);
        else if (room.HasAi && room.IdleMoveCount >= AiIdleDrawLimit) await FinishAsync(room, "draw");
    }

    // ──────────────────────── 絕技暗棋 ────────────────────────

    /// <summary>每手之後送出生效中的絕技效果（剩餘手數、位置），前端據此更新棋子上的圖示。非絕技暗棋不送。</summary>
    private async Task PushSkillEffectsAsync(GameRoom room)
    {
        if (room.Skill != null) await Group(room).SendAsync("SkillEffects", SkillEngine.DescribeEffects(room));
    }

    /// <summary>
    /// 廣播絕技發動（公開部分含發動後的盤面與效果）；偷看到的暗子只送給發動者本人。
    /// 絕技不佔手，發動後仍輪到發動者。
    /// </summary>
    public async Task BroadcastSkillUsedAsync(GameRoom room, string casterId, ISkill skill, SkillOutcome outcome)
    {
        var caster = room.Players.First(p => p.ConnectionId == casterId);
        room.LastActivityAt = DateTime.UtcNow;
        await Group(room).SendAsync("SkillUsed", new SkillUsedDto(
            room.RoomId, casterId, caster.CharacterId, skill.Id, skill.Name, outcome.Text, outcome.Cells,
            GameStateMapper.ToCells(room), SkillEngine.DescribeEffects(room), outcome.Swapped, outcome.Countered));
        if (outcome.Peeked != null)
            await _hub.Clients.Client(casterId).SendAsync("SkillPeek", outcome.Peeked);
        room.SkillShowUntil = DateTime.UtcNow + SkillShowTime;
        await PushVenueBoardAsync(room);
        if (outcome.Countered) _ = SayCounteredAsync(room, caster);
        else await SayAsync(room, caster, DialogueEvent.Skill);
    }

    /// <summary>絕技橫幅的演出長度；期間吃到將／帥時，大絕招等它播完才開始。</summary>
    public static readonly TimeSpan SkillShowTime = TimeSpan.FromMilliseconds(4000);

    /// <summary>絕技被識破：橫幅滑出後對手先開口，發動者再回應。</summary>
    public static readonly TimeSpan CounterLineDelay = TimeSpan.FromMilliseconds(1200);
    public static readonly TimeSpan CounterReplyDelay = TimeSpan.FromMilliseconds(2800);

    private async Task SayCounteredAsync(GameRoom room, Player caster)
    {
        try
        {
            var state = room.Skill;   // 重打會換一份新的絕技狀態，舊對白就不再送
            var opponent = room.GetOpponent(caster.ConnectionId);
            var lines = _content.SkillCounter;

            await Task.Delay(CounterLineDelay);
            if (opponent == null || room.Status != GameStatus.InProgress || room.Skill != state) return;
            await Group(room).SendAsync("Dialogue",
                new DialogueDto(room.RoomId, opponent.ConnectionId, opponent.CharacterId, "SkillCountered", lines.Opponent));

            await Task.Delay(CounterReplyDelay);
            if (room.Status != GameStatus.InProgress || room.Skill != state) return;
            await Group(room).SendAsync("Dialogue",
                new DialogueDto(room.RoomId, caster.ConnectionId, caster.CharacterId, "SkillConcede", lines.Reply));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "識破對白送出失敗：{RoomId}", room.RoomId);
        }
    }

    /// <summary>略過額外一步後換手：通知雙方輪到誰、有沒有分出勝負（蛇毒消失的棋子也在這裡帶出）。</summary>
    public async Task BroadcastStepSkippedAsync(GameRoom room, string? winnerId, List<CellRef>? removed)
    {
        await Group(room).SendAsync("SkillStepSkipped",
            new SkillStepSkippedDto(room.RoomId, room.CurrentTurnConnectionId!, winnerId, removed));
        await PushSkillEffectsAsync(room);
        await PushVenueBoardAsync(room);
        if (winnerId != null) await FinishAsync(room, winnerId);
    }

    // ──────────────────────── 象棋 ────────────────────────

    /// <summary>將死後先讓雙方看清這步棋，再放大絕招。</summary>
    public static readonly TimeSpan MatePause = TimeSpan.FromMilliseconds(900);
    /// <summary>同一人兩次「將軍」台詞至少間隔的步數。</summary>
    public const int CheckLineInterval = 6;
    /// <summary>子力落後超過一車半視為快輸了。</summary>
    private static readonly int NearDefeatGap = XiangqiEvaluator.PieceValue(PieceType.Chariot) * 3 / 2;

    /// <summary>
    /// 象棋的棋步廣播。台詞：吃車、將軍（走子方）；快輸了、被炮打掉車馬炮、失車（被吃方）。
    /// 將死或困斃時依序送出棋步、大絕招，演出播完才結算。
    /// </summary>
    private async Task BroadcastXiangqiMoveAsync(GameRoom room, string moverId, PieceType moverType, MoveResultDto result)
    {
        PieceType? captured = result.IsCapture && Enum.TryParse<PieceType>(result.CapturedPieceType, out var type)
            ? type : null;
        var mover = room.Players.FirstOrDefault(p => p.ConnectionId == moverId);
        var victim = room.GetOpponent(moverId);

        await Group(room).SendAsync("PieceMoved", result);
        await PushVenueBoardAsync(room);

        if (result.WinnerId == null)
        {
            if (mover != null)
            {
                if (captured == PieceType.Chariot) await SayAsync(room, mover, DialogueEvent.CaptureBig);
                else if (result.InCheck && CheckLineDue(room, moverId)) await SayAsync(room, mover, DialogueEvent.Check);
            }
            if (victim != null && captured != null)
            {
                if (IsFarBehind(room, victim) && room.NearDefeatSaid.Add(victim.ConnectionId))
                    await SayAsync(room, victim, DialogueEvent.NearDefeat);
                else if (moverType == PieceType.Cannon && captured is PieceType.Chariot or PieceType.Horse or PieceType.Cannon)
                    await SayAsync(room, victim, DialogueEvent.HitByCannon);
                else if (captured == PieceType.Chariot)
                    await SayAsync(room, victim, DialogueEvent.LostBig);
            }
            // 象棋的和局由規則判定，爭霸賽只需通知真人可以提早提和
            if (room.TournamentId != null && room.Players.Any(p => p.IsHuman)) await CheckTournamentDrawAsync(room);
            return;
        }

        if (mover != null && result.WinnerId == moverId && room.EndReason is "Checkmate" or "Stalemate")
        {
            await Task.Delay(MatePause);
            if (room.Status != GameStatus.InProgress) return;   // 等待期間已因斷線等原因結束
            if (await SayAsync(room, mover, DialogueEvent.CaptureGeneral)) await Task.Delay(UltimateShowTime);
            if (room.Status != GameStatus.InProgress) return;
        }
        await FinishAsync(room, result.WinnerId, room.EndReason);
    }

    private static bool CheckLineDue(GameRoom room, string playerId)
    {
        int ply = room.MoveHistory.Count;
        if (room.CheckLineAt.TryGetValue(playerId, out var last) && ply - last < CheckLineInterval) return false;
        room.CheckLineAt[playerId] = ply;
        return true;
    }

    private static bool IsFarBehind(GameRoom room, Player player)
    {
        int gap = 0;
        foreach (var piece in room.Board)
            if (piece != null && piece.Type != PieceType.General)
                gap += (piece.Color == player.Color ? -1 : 1) * XiangqiEvaluator.PieceValue(piece.Type);
        return gap > NearDefeatGap;
    }

    /// <summary>
    /// 爭霸賽的和局規則（取代一般的 AI 局 50 步和局），兩者都要盤面已無暗子：AI 對 AI 滿 50 步自動和局；
    /// 真人對 AI 滿 20 步時通知真人玩家出現手動按鈕（最後一次重打機會用完則為「和局抽籤」）。
    /// </summary>
    private async Task CheckTournamentDrawAsync(GameRoom room)
    {
        var human = room.Players.FirstOrDefault(p => p.IsHuman);
        if (human == null)
        {
            if (TournamentDrawReady(room, TournamentAiIdleLimit)) await FinishAsync(room, "draw");
            return;
        }
        if (TournamentDrawReady(room, HumanDrawLimit(room.Variant)))
            await _hub.Clients.Client(human.ConnectionId).SendAsync("TournamentDrawAvailable",
                new { lottery = room.TournamentAttempt >= (room.Variant == GameVariant.Xiangqi ? 2 : 3) });
    }

    /// <summary>
    /// 結束對局；winnerId 為 "draw" 表示和局（不觸發勝負台詞）。
    /// reason：null＝正常分出勝負；Forfeit＝認輸／中途離開；Disconnect＝斷線未歸；Timeout＝閒置逾時。
    /// </summary>
    public async Task FinishAsync(GameRoom room, string winnerId, string? reason = null)
    {
        room.Status = GameStatus.Finished;
        room.WinnerId = winnerId;
        room.AppealerConnectionId = null;
        room.LastActivityAt = DateTime.UtcNow;   // 上訴等待期間不被閒置清除

        var winner = room.Players.FirstOrDefault(p => p.ConnectionId == winnerId);
        await Group(room).SendAsync("GameOver", new
        {
            winnerId,
            winnerColor = winner?.Color?.ToString(),
            reason,
        });

        if (winner != null)
        {
            await SayAsync(room, winner, DialogueEvent.Win);
            var loser = room.GetOpponent(winnerId);
            if (loser != null) await SayAsync(room, loser, DialogueEvent.Lose);
        }

        await BroadcastVenuesAsync();

        if (room.TournamentId != null && GameFinished != null)
        {
            try { await GameFinished(room, winnerId, reason); }
            catch (Exception ex) { _logger.LogError(ex, "賽事結算失敗：{RoomId}", room.RoomId); }
        }
    }

    public List<VenueStatusDto> GetVenueStatuses() =>
        _content.Venues.Select(v =>
        {
            var room = _rooms.GetRoom(v.Id);
            if (room == null || room.Status == GameStatus.Finished)
                return new VenueStatusDto(v.Id, "Empty", new List<SeatInfoDto>());
            var state = room.Status == GameStatus.Waiting ? "Waiting" : "Playing";
            var seats = room.Players
                .Select(p => new SeatInfoDto(p.CharacterId, p.IsAi, p.IsAi ? p.AiDifficulty : null, p.IsPending))
                .ToList();
            return new VenueStatusDto(v.Id, state, seats, room.Variant.ToString());
        }).ToList();

    public async Task BroadcastVenuesAsync()
    {
        await _hub.Clients.All.SendAsync("VenuesUpdated", GetVenueStatuses());
        await _hub.Clients.Group(OverviewGroup).SendAsync("OverviewUpdated", GetOverview());
    }

    // ──────────────────────── 後台總覽 ────────────────────────

    public List<VenueOverviewDto> GetOverview() =>
        _content.Venues.Select(v => BuildOverview(v.Id, _rooms.GetRoom(v.Id))).ToList();

    /// <summary>場地對局的盤面有變化時，只推送該場地給總覽頁。</summary>
    public Task PushVenueBoardAsync(GameRoom room) =>
        room.TournamentId != null   // 賽事對局不出現在後台總覽
            ? Task.CompletedTask
            : _hub.Clients.Group(OverviewGroup).SendAsync("VenueBoardUpdated", BuildOverview(room.RoomId, room));

    private static VenueOverviewDto BuildOverview(string venueId, GameRoom? room)
    {
        if (room == null)
            return new VenueOverviewDto(venueId, "Empty", null, new List<OverviewPlayerDto>(), false, 0);

        var state = room.Status switch
        {
            GameStatus.Waiting => "Waiting",
            GameStatus.InProgress => "Playing",
            _ => "Finished",
        };
        var players = room.Players.Select(p => new OverviewPlayerDto(
            p.CharacterId,
            p.Color?.ToString(),
            room.Status == GameStatus.InProgress && p.ConnectionId == room.CurrentTurnConnectionId,
            p.IsConnected,
            room.Status == GameStatus.Finished && p.ConnectionId == room.WinnerId,
            p.IsAi,
            p.IsAi ? p.AiDifficulty : null,
            p.IsPending)).ToList();

        return new VenueOverviewDto(
            venueId,
            state,
            room.Status == GameStatus.Waiting ? null : GameStateMapper.ToCells(room),
            players,
            room.Status == GameStatus.Finished && room.WinnerId == "draw",
            room.Spectators.Count,
            room.Variant.ToString());
    }

    /// <returns>是否有台詞可說（已送出）。</returns>
    private async Task<bool> SayAsync(GameRoom room, Player speaker, DialogueEvent ev)
    {
        var opponent = room.GetOpponent(speaker.ConnectionId);
        var text = _content.PickLine(speaker.CharacterId, ev, opponent?.CharacterId, room.Variant);
        if (text == null) return false;
        await Group(room).SendAsync("Dialogue",
            new DialogueDto(room.RoomId, speaker.ConnectionId, speaker.CharacterId, ev.ToString(), text));
        return true;
    }

    private IClientProxy Group(GameRoom room) => _hub.Clients.Group(room.RoomId);

    /// <summary>快輸了：剩下的棋子（含未翻開的暗子）在 3 顆以下，且比對手少 2 顆以上。</summary>
    private static bool IsNearDefeat(GameRoom room, Player player)
    {
        if (player.Color == null) return false;
        int mine = 0, theirs = 0;
        foreach (var piece in room.Board)
        {
            if (piece == null) continue;
            if (piece.Color == player.Color) mine++; else theirs++;
        }
        return mine <= 3 && theirs >= mine + 2;
    }
}
