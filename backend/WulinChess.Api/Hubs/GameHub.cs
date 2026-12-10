using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Interfaces;
using WulinChess.Api.Services.Skills;
using Microsoft.AspNetCore.SignalR;

namespace WulinChess.Api.Hubs;

public class GameHub : Hub
{
    // 場地房間的建立／加入／移除需互斥，避免兩人同時操作同一場地
    private static readonly object VenueLock = new();
    private static readonly HashSet<string> Difficulties = new(AiPlayerService.Difficulties);

    private readonly IGameRoomService _roomService;
    private readonly IGameRulesProvider _rules;
    private readonly IAiPlayerService _aiService;
    private readonly GameEventService _events;
    private readonly WuxiaContentService _content;
    private readonly TournamentService _tournaments;

    public GameHub(
        IGameRoomService roomService,
        IGameRulesProvider rules,
        IAiPlayerService aiService,
        GameEventService events,
        WuxiaContentService content,
        TournamentService tournaments)
    {
        _roomService = roomService;
        _rules = rules;
        _aiService = aiService;
        _events = events;
        _content = content;
        _tournaments = tournaments;
    }

    // ──────────────────────── 場地與對局 ────────────────────────

    public List<VenueStatusDto> GetVenueStatuses() => _events.GetVenueStatuses();

    /// <summary>後台總覽：訂閱所有場地的即時盤面，回傳目前快照。</summary>
    public async Task<List<VenueOverviewDto>> WatchOverview()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, GameEventService.OverviewGroup);
        return _events.GetOverview();
    }

    /// <summary>
    /// 在空場地建立對局。每個座位可為真人或 AI：
    /// 第一個真人座位是建立者本人；第二個真人座位留給線上玩家加入（加入者自選角色）；
    /// 沒有真人座位（AI 對 AI）時，建立者在旁觀戰。
    /// </summary>
    public async Task CreateMatch(string venueId, MatchSeatDto seatA, MatchSeatDto seatB, string variant)
    {
        var connId = Context.ConnectionId;
        var seats = new[] { seatA, seatB };
        var error = ValidateSeats(venueId, seats);
        if (!Enum.TryParse<GameVariant>(variant, out var gameVariant) || !Enum.IsDefined(gameVariant))
            error ??= "不支援的棋種";
        if (error != null) { await SendError("INVALID_SETUP", error); return; }

        await _tournaments.CloseOwnedAsync(connId);
        await AbandonOtherGamesAsync(connId);

        GameRoom? room = null;
        lock (VenueLock)
        {
            var existing = _roomService.GetRoom(venueId);
            if (existing != null && IsStale(existing))
            {
                existing.Status = GameStatus.Finished;
                _roomService.RemoveRoom(venueId);
                existing = null;
            }

            if (existing == null)
            {
                room = _roomService.CreateRoom(venueId, _rules.For(gameVariant));
                bool creatorSeated = false;
                for (int i = 0; i < seats.Length; i++)
                {
                    var s = seats[i];
                    if (s.Type == "Ai")
                        room.Players.Add(new Player
                        {
                            ConnectionId = AiPlayerService.AiConnectionId(i),
                            CharacterId = s.CharacterId!,
                            IsAi = true,
                            AiDifficulty = s.Difficulty!,
                        });
                    else if (!creatorSeated)
                    {
                        room.Players.Add(new Player { ConnectionId = connId, CharacterId = s.CharacterId! });
                        creatorSeated = true;
                    }
                    else
                        room.Players.Add(new Player());   // 等待線上玩家加入
                }
                if (!creatorSeated) room.Spectators.Add(connId);

                if (!room.Players.Any(p => p.IsPending)) StartGame(room);
            }
        }

        if (room == null) { await SendError("VENUE_BUSY", "此場地已有對局，請選擇其他場地"); return; }

        await Groups.AddToGroupAsync(connId, venueId);
        if (room.Status == GameStatus.Waiting)
        {
            await Clients.Caller.SendAsync("WaitingForOpponent", new { roomId = venueId, venueId });
        }
        else
        {
            await Clients.Group(venueId).SendAsync("GameStart", GameStateMapper.ToGameState(room));
            await _events.SendOpeningAsync(room);
            await _aiService.TriggerAiMoveAsync(room);
        }
        await _events.BroadcastVenuesAsync();
    }

    /// <summary>加入場地中等待線上玩家的真人空位，並以自選的角色入座開戰。</summary>
    public async Task JoinVenue(string venueId, string characterId)
    {
        var connId = Context.ConnectionId;
        if (_content.GetVenue(venueId) == null) { await SendError("VENUE_NOT_FOUND", "找不到這個場地"); return; }
        if (!_content.HasCharacter(characterId)) { await SendError("CHARACTER_NOT_FOUND", "找不到這位人物"); return; }

        await _tournaments.CloseOwnedAsync(connId);
        await AbandonOtherGamesAsync(connId, keepRoomId: venueId);

        GameRoom? room;
        string? error = null;
        lock (VenueLock)
        {
            room = _roomService.GetRoom(venueId);
            var seat = room?.Players.FirstOrDefault(p => p.IsPending);
            if (room == null || room.Status != GameStatus.Waiting || IsStale(room) || seat == null)
                error = "此場地目前沒有等待加入的對局";
            else if (room.Players.Any(p => p.ConnectionId == connId))
                error = "請等待其他玩家加入";
            else if (room.Players.Any(p => !p.IsPending && p.CharacterId == characterId))
                error = "這位人物已被對手選用，請改選其他人物";
            else
            {
                seat.ConnectionId = connId;
                seat.CharacterId = characterId;
                seat.IsConnected = true;
                StartGame(room);
            }
        }
        if (error != null) { await SendError("JOIN_FAILED", error); return; }

        await Groups.AddToGroupAsync(connId, venueId);
        await Clients.Group(venueId).SendAsync("GameStart", GameStateMapper.ToGameState(room!));
        await _events.SendOpeningAsync(room!);
        await _aiService.TriggerAiMoveAsync(room!);
        await _events.BroadcastVenuesAsync();
    }

    /// <summary>以觀戰者身份進入場地中進行中的對局（收到 GameStart 後前端進入觀戰模式）。</summary>
    public async Task WatchMatch(string venueId)
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoom(venueId);
        if (room == null || room.Status != GameStatus.InProgress || room.TournamentId != null)
        {
            await SendError("WATCH_FAILED", "這個場地目前沒有進行中的對局");
            return;
        }
        if (room.Players.Any(p => p.ConnectionId == connId)) return;   // 本來就是對局玩家

        await _tournaments.CloseOwnedAsync(connId);
        await AbandonOtherGamesAsync(connId, keepRoomId: venueId);
        lock (VenueLock) room.Spectators.Add(connId);

        await Groups.AddToGroupAsync(connId, venueId);
        await Clients.Caller.SendAsync("GameStart", GameStateMapper.ToGameState(room));
        await _events.PushVenueBoardAsync(room);
    }

    /// <summary>離開目前的對局：取消等候、結束觀戰，或在進行中的對局認輸。</summary>
    public Task LeaveMatch() => AbandonOtherGamesAsync(Context.ConnectionId);

    // ──────────────────────── 棋步 ────────────────────────

    public async Task FlipCard(int row, int col)
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        if (room == null) { await SendError("ROOM_NOT_FOUND", "找不到您的對局"); return; }

        var logic = _rules.For(room.Variant);
        var (isValid, errorMsg) = logic.ValidateFlip(room, connId, row, col);
        if (!isValid) { await SendError("INVALID_FLIP", errorMsg!); return; }

        var result = logic.ExecuteFlip(room, row, col);
        await _events.BroadcastFlipAsync(room, result);
        await _aiService.TriggerAiMoveAsync(room);
    }

    public async Task MovePiece(int fromRow, int fromCol, int toRow, int toCol)
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        if (room == null) { await SendError("ROOM_NOT_FOUND", "找不到您的對局"); return; }

        var logic = _rules.For(room.Variant);
        var (isValid, errorMsg) = logic.ValidateMove(room, connId, fromRow, fromCol, toRow, toCol);
        if (!isValid) { await SendError("INVALID_MOVE", errorMsg!); return; }

        var moverType = room.Board[fromRow, fromCol]!.Type;   // 走完（含自爆）後棋子可能已不在目標格
        var result = logic.ExecuteMove(room, fromRow, fromCol, toRow, toCol);
        await _events.BroadcastMoveAsync(room, connId, moverType, result);
        await _aiService.TriggerAiMoveAsync(room);
    }

    // ──────────────────────── 絕技（絕技暗棋） ────────────────────────

    /// <summary>發動絕技（不佔手，發動後仍要翻牌或走子）。targets 由前端依 <see cref="GetSkillView"/> 的可選格子選出。</summary>
    public async Task UseSkill(List<CellRef> targets)
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        if (room == null) { await SendError("ROOM_NOT_FOUND", "找不到您的對局"); return; }

        var (error, outcome, skill) = SkillEngine.Use(room, connId, targets ?? new());
        if (error != null) { await SendError("INVALID_SKILL", error); return; }
        await _events.BroadcastSkillUsedAsync(room, connId, skill!, outcome!);
    }

    /// <summary>略過額外一步（周伯通第二翻、東方不敗再走一步），這手到此結束。</summary>
    public async Task SkipSkillStep()
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        if (room == null) { await SendError("ROOM_NOT_FOUND", "找不到您的對局"); return; }
        if (_rules.For(room.Variant) is not SkillDarkLogicService logic) { await SendError("INVALID_SKILL", "這個棋種沒有絕技"); return; }

        var (error, winner, removed) = logic.SkipStep(room, connId);
        if (error != null) { await SendError("INVALID_SKILL", error); return; }
        await _events.BroadcastStepSkippedAsync(room, winner, removed);
        await _aiService.TriggerAiMoveAsync(room);
    }

    /// <summary>自己的絕技面板：能不能用、要選幾個目標、可選的格子，以及已偷看到的暗子（重新整理後補發）。</summary>
    public SkillViewDto? GetSkillView()
    {
        var room = _roomService.GetRoomByConnectionId(Context.ConnectionId);
        return room == null ? null : SkillEngine.View(room, Context.ConnectionId);
    }

    // ──────────────────────── 罐頭訊息 ─────────────────────

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> LastQuickChat = new();
    private static readonly TimeSpan QuickChatCooldown = TimeSpan.FromSeconds(3);

    /// <summary>對戰中的真人玩家送出罐頭訊息（以索引指定），以台詞泡泡廣播給同局的人。</summary>
    public async Task SendQuickChat(int index)
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        var player = room?.Players.FirstOrDefault(p => p.ConnectionId == connId);
        if (room == null || player == null || room.Status != GameStatus.InProgress) return;
        if (index < 0 || index >= _content.QuickChats.Count) return;

        // 防洗版：每人每 3 秒最多一則
        var now = DateTime.UtcNow;
        if (LastQuickChat.TryGetValue(connId, out var last) && now - last < QuickChatCooldown) return;
        LastQuickChat[connId] = now;

        await Clients.Group(room.RoomId).SendAsync("Dialogue",
            new DialogueDto(room.RoomId, connId, player.CharacterId, "QuickChat", _content.QuickChats[index]));
    }

    // ──────────────────────── 和局（僅真人對真人） ─────────────────────

    public async Task ProposeDraw()
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        if (room == null || room.Status != GameStatus.InProgress || room.HasAi) return;
        if (room.DrawProposerConnectionId != null) return; // 已有提議中，忽略重複

        room.DrawProposerConnectionId = connId;
        var opponent = room.GetOpponent(connId);
        if (opponent != null)
            await Clients.Client(opponent.ConnectionId)
                .SendAsync("DrawProposed", new { proposerConnectionId = connId });
    }

    public async Task RespondDraw(bool accept)
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        if (room == null || room.DrawProposerConnectionId == null) return;
        if (room.DrawProposerConnectionId == connId) return; // 不能自己回應自己

        room.DrawProposerConnectionId = null;

        if (accept)
        {
            await _events.FinishAsync(room, "draw");
        }
        else
        {
            var proposer = room.GetOpponent(connId);
            if (proposer != null)
                await Clients.Client(proposer.ConnectionId)
                    .SendAsync("DrawDeclined", new { });
        }
    }

    // ──────────────────────── 上訴再戰 ─────────────────────

    /// <summary>輸家上訴要求再戰：AI 贏家自動接受，真人贏家需同意。</summary>
    public async Task RequestAppeal()
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        var me = room?.Players.FirstOrDefault(p => p.ConnectionId == connId);
        if (room == null || me == null || room.Status != GameStatus.Finished || room.TournamentId != null) return;
        if (!ReferenceEquals(_roomService.GetRoom(room.RoomId), room)) return;   // 場地已被其他對局取代
        if (room.WinnerId == null || room.WinnerId == "draw" || room.WinnerId == connId) return;
        if (room.AppealerConnectionId != null || !me.IsConnected) return;

        var winner = room.GetOpponent(connId);
        if (winner == null) return;
        if (winner.IsHuman && !winner.IsConnected)
        {
            await Clients.Caller.SendAsync("AppealDeclined", new { });
            return;
        }

        room.AppealerConnectionId = connId;
        // 按「投降」會先退出房間群組；上訴時要補回，才收得到再戰的 GameStart 與棋步
        await Groups.AddToGroupAsync(connId, room.RoomId);
        if (winner.IsAi)
        {
            await StartRematchAsync(room);
            return;
        }
        await Clients.Caller.SendAsync("AppealPending", new { });
        await Clients.Client(winner.ConnectionId).SendAsync("AppealRequested", new { });
        _events.ScheduleAppealTimeout(room, connId);
    }

    /// <summary>贏家回應上訴：同意就在同一場地重新開局，拒絕則雙方結束。</summary>
    public async Task RespondAppeal(bool accept)
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        if (room == null || room.Status != GameStatus.Finished || room.AppealerConnectionId == null) return;
        if (room.WinnerId != connId) return;

        if (accept) await StartRematchAsync(room);
        else
        {
            room.AppealerConnectionId = null;
            await Clients.Group(room.RoomId).SendAsync("AppealDeclined", new { });
        }
    }

    /// <summary>沿用雙方人物與場地，重洗棋盤並重新決定先手。</summary>
    private async Task StartRematchAsync(GameRoom room)
    {
        lock (VenueLock)
        {
            if (room.Status != GameStatus.Finished || !ReferenceEquals(_roomService.GetRoom(room.RoomId), room)) return;
            room.Board = _rules.For(room.Variant).CreateBoard();
            foreach (var p in room.Players)
            {
                p.Color = null;
                if (p.IsHuman) p.IsConnected = true;
            }
            room.MoveHistory.Clear();
            room.IdleMoveCount = 0;
            room.NearDefeatSaid.Clear();
            room.DrawProposerConnectionId = null;
            room.AppealerConnectionId = null;
            room.WinnerId = null;
            StartGame(room);
        }
        if (room.Status != GameStatus.InProgress) return;

        await Clients.Group(room.RoomId).SendAsync("AppealAccepted", new { });
        await Clients.Group(room.RoomId).SendAsync("GameStart", GameStateMapper.ToGameState(room));
        await _events.SendOpeningAsync(room);
        await _aiService.TriggerAiMoveAsync(room);
        await _events.BroadcastVenuesAsync();
    }

    // ──────────────────────── 重連與斷線 ───────────────────────

    public async Task Reconnect(string roomId, string oldConnectionId)
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoom(roomId);
        // 已結束（例如斷線逾時判負）的對局不再接回
        if (room == null || room.Status != GameStatus.InProgress || !_roomService.TryReconnect(roomId, connId, oldConnectionId))
        {
            await SendError("RECONNECT_FAILED", "無法回到對局：對局已結束或已過期");
            return;
        }

        await Groups.AddToGroupAsync(connId, roomId);
        _tournaments.OwnerReconnected(room.TournamentId, oldConnectionId, connId);

        // 通知本人補發棋盤狀態
        await Clients.Caller.SendAsync("GameStateSync", GameStateMapper.ToGameState(room));

        // 通知對手已重連
        var opponent = room.GetOpponent(connId);
        if (opponent is { IsHuman: true })
            await Clients.Client(opponent.ConnectionId).SendAsync("OpponentReconnected", new { });
        await _events.PushVenueBoardAsync(room);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var connId = Context.ConnectionId;
        bool venueChanged = false;
        LastQuickChat.TryRemove(connId, out _);

        foreach (var room in _roomService.GetRoomsByConnectionId(connId))
        {
            // 觀戰者斷線（例如重新整理頁面）：保留觀戰位置一段時間，讓 AI 對 AI 的對局能接回
            if (room.Status == GameStatus.InProgress && room.Spectators.Contains(connId))
            {
                _events.ScheduleSpectatorRelease(room, connId);
                continue;
            }

            if (room.Spectators.Remove(connId) || room.Status == GameStatus.Waiting)
            {
                // 等候中的場地、或沒人觀看的 AI 對局，沒有保留的必要，直接釋出
                if (room.Status == GameStatus.Waiting || !room.HasWatcher)
                {
                    CloseRoom(room);
                    venueChanged = true;
                }
                continue;
            }

            // 進行中的真人玩家：保留座位等待重連，逾時判負
            var player = room.Players.FirstOrDefault(p => p.ConnectionId == connId);
            if (player != null && room.Status == GameStatus.Finished) player.IsConnected = false;   // 結束後離開：不能再回應上訴
            if (room.Status != GameStatus.InProgress || player == null) continue;
            player.IsConnected = false;
            player.LastSeen = DateTime.UtcNow;
            _events.ScheduleDisconnectForfeit(room, player);

            var opponent = room.GetOpponent(connId);
            if (opponent is { IsHuman: true, IsConnected: true })
                await Clients.Client(opponent.ConnectionId).SendAsync("OpponentDisconnected",
                    new { timeoutSeconds = (int)GameEventService.DisconnectGrace.TotalSeconds });
            await _events.PushVenueBoardAsync(room);
        }

        _tournaments.OnOwnerDisconnected(connId);
        if (venueChanged) await _events.BroadcastVenuesAsync();
        await base.OnDisconnectedAsync(exception);
    }

    // ──────────────────────── 武林盟主爭霸賽 ────────────────────────

    /// <summary>建立爭霸賽。variant：Dark｜Xiangqi；mode：Human（自己下）｜Ai（AI 代打，自己觀戰）；AI 模式需指定強度。</summary>
    public async Task<TournamentDto?> CreateTournament(string mode, string characterId, string? difficulty, string variant)
    {
        var connId = Context.ConnectionId;
        if (mode != "Human" && mode != "Ai") { await SendError("INVALID_SETUP", "請選擇參賽方式"); return null; }
        if (!Enum.TryParse<GameVariant>(variant, out var gameVariant) || !Enum.IsDefined(gameVariant))
        {
            await SendError("INVALID_SETUP", "不支援的棋種");
            return null;
        }

        await _tournaments.CloseOwnedAsync(connId);
        await AbandonOtherGamesAsync(connId);
        var (t, error) = _tournaments.Create(connId, mode == "Human", characterId, difficulty, gameVariant);
        if (t == null) { await SendError("INVALID_SETUP", error!); return null; }
        return _tournaments.ToDto(t);
    }

    public TournamentDto? GetTournament(string id)
    {
        var t = _tournaments.Get(id);
        return t != null && t.OwnerConnectionId == Context.ConnectionId ? _tournaments.ToDto(t) : null;
    }

    /// <summary>頁面重新整理或斷線後，以舊連線 ID 接回賽事（對局進行中時一併接回座位）。</summary>
    public async Task<TournamentDto?> TournamentReconnect(string id, string oldConnectionId)
    {
        var connId = Context.ConnectionId;
        var t = _tournaments.Reconnect(id, oldConnectionId, connId);
        if (t == null)
        {
            await SendError("TOURNAMENT_NOT_FOUND", "賽事已結束或已過期");
            return null;
        }

        var room = t.Phase == "Playing" && t.CurrentRoomId != null ? _roomService.GetRoom(t.CurrentRoomId) : null;
        if (room is { Status: GameStatus.InProgress } && _roomService.TryReconnect(room.RoomId, connId, oldConnectionId))
        {
            await Groups.AddToGroupAsync(connId, room.RoomId);
            await Clients.Caller.SendAsync("GameStateSync", GameStateMapper.ToGameState(room));
        }
        return _tournaments.ToDto(t);
    }

    /// <summary>跳過對戰表的停留，直接開戰。</summary>
    public Task SkipBracket(string id)
    {
        _tournaments.Skip(Context.ConnectionId, id);
        return Task.CompletedTask;
    }

    /// <summary>離開賽事（結束整個賽事）。</summary>
    public Task LeaveTournament(string id) => _tournaments.LeaveAsync(Context.ConnectionId, id);

    /// <summary>賽事中真人對 AI 無進展時，手動提出「和局重新再戰」（重打次數用完則為抽籤）。</summary>
    public async Task TournamentDraw()
    {
        var connId = Context.ConnectionId;
        var room = _roomService.GetRoomByConnectionId(connId);
        if (room == null) return;
        await _tournaments.RequestDrawAsync(room, connId);
    }

    // ──────────────────────── 私有輔助 ────────────────────────

    private string? ValidateSeats(string venueId, MatchSeatDto[] seats)
    {
        if (_content.GetVenue(venueId) == null) return "找不到這個場地";
        bool creatorSeat = true;
        foreach (var s in seats)
        {
            if (s == null) return "座位設定不完整";
            if (s.Type == "Ai")
            {
                if (!_content.HasCharacter(s.CharacterId)) return "請為 AI 選擇人物";
                if (s.Difficulty == null || !Difficulties.Contains(s.Difficulty)) return "請為 AI 選擇難度";
            }
            else if (s.Type == "Human")
            {
                // 第一個真人座位是建立者本人，需選人物；第二個由加入者自選
                if (creatorSeat && !_content.HasCharacter(s.CharacterId)) return "請選擇你的人物";
                creatorSeat = false;
            }
            else return "座位類型不正確";
        }
        // 同一局雙方不能是同一位人物（線上加入者的座位此時尚未選人物，為 null）
        if (seats[0].CharacterId != null && seats[0].CharacterId == seats[1].CharacterId)
            return "玩家A 與玩家B 不能選擇同一位人物";
        return null;
    }

    private void StartGame(GameRoom room)
    {
        room.CurrentTurnConnectionId = room.Players[Random.Shared.Next(2)].ConnectionId;
        _rules.For(room.Variant).StartGame(room);
        room.Status = GameStatus.InProgress;
        room.LastActivityAt = DateTime.UtcNow;
    }

    /// <summary>釋出場地。先標記為已結束，讓背景中的 AI 落子流程停止。</summary>
    private void CloseRoom(GameRoom room)
    {
        room.Status = GameStatus.Finished;
        lock (VenueLock) _roomService.RemoveRoom(room.RoomId);
        _events.NotifyRoomAbandoned(room);
    }

    /// <summary>可被新對局取代的房間：已結束、等候中但建立者已離線、或沒有人在看的對局。</summary>
    private static bool IsStale(GameRoom room) =>
        room.Status == GameStatus.Finished || !room.HasWatcher;

    /// <summary>開新局或離開時，退出其他對局：等候中的場地釋出、觀戰者離場（沒人看的 AI 對局結束）、進行中的對局認輸。</summary>
    private async Task AbandonOtherGamesAsync(string connId, string? keepRoomId = null)
    {
        bool venueChanged = false;
        foreach (var room in _roomService.GetRoomsByConnectionId(connId))
        {
            if (room.RoomId == keepRoomId && (room.Status == GameStatus.Waiting || room.Spectators.Contains(connId))) continue;

            if (room.Status == GameStatus.InProgress && room.Players.Any(p => p.ConnectionId == connId))
            {
                // 認輸：先結算（讓本人也收到結果）再離開群組
                var opponent = room.GetOpponent(connId);
                await _events.FinishAsync(room, opponent?.ConnectionId ?? "draw", "Forfeit");
                await Groups.RemoveFromGroupAsync(connId, room.RoomId);
                continue;
            }
            await Groups.RemoveFromGroupAsync(connId, room.RoomId);
            if (room.Status == GameStatus.Finished)
            {
                foreach (var p in room.Players.Where(p => p.ConnectionId == connId)) p.IsConnected = false;
                if (room.AppealerConnectionId != null && room.WinnerId == connId)   // 贏家離開＝拒絕上訴
                {
                    room.AppealerConnectionId = null;
                    await Clients.Group(room.RoomId).SendAsync("AppealDeclined", new { });
                }
            }

            if (room.Spectators.Remove(connId))
            {
                if (!room.HasWatcher)
                {
                    CloseRoom(room);
                    venueChanged = true;
                }
            }
            else if (room.Status == GameStatus.Waiting)
            {
                CloseRoom(room);
                venueChanged = true;
            }
        }
        if (venueChanged) await _events.BroadcastVenuesAsync();
    }

    private Task SendError(string code, string message) =>
        Clients.Caller.SendAsync("Error", new { code, message });
}
