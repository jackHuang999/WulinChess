import { Injectable } from '@angular/core';
import { appPathname, withBase } from '../base-path';
import { HubConnection, HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr';
import { ReplaySubject, Subject } from 'rxjs';
import {
  CellRef, FlipResultDto, GameOverDto, GameStateDto, MoveResultDto,
  PeekedPieceDto, SkillEffectDto, SkillStepSkippedDto, SkillUsedDto, SkillViewDto
} from '../../models/game-state.model';
import { DialogueDto, MatchSeat, VenueOverview, VenueStatus } from '../../models/content.model';
import { Tournament } from '../../models/tournament.model';
import { GameVariant } from '../../models/enums';

@Injectable({ providedIn: 'root' })
export class SignalrService {
  private hub!: HubConnection;
  private _currentRoomId: string | null = null;
  // 建立對局後等待對手中：斷線時伺服器會釋出場地，重連後以同樣設定重新建立
  private waitingSetup: { venueId: string; seatA: MatchSeat; seatB: MatchSeat; variant: GameVariant } | null = null;
  private watchingOverview = false;

  private resolveReady!: () => void;
  /** 連線建立完成後才能呼叫 Hub 方法。 */
  readonly ready = new Promise<void>(resolve => this.resolveReady = resolve);

  // ── 對外 Observable ──────────────────────────────────────
  private _waitingForOpponent$ = new Subject<{ roomId: string; venueId: string }>();
  private _gameStart$           = new Subject<GameStateDto>();
  private _cardFlipped$         = new Subject<FlipResultDto>();
  private _pieceMoved$          = new Subject<MoveResultDto>();
  private _gameOver$            = new Subject<GameOverDto>();
  private _opponentDisconnected$= new Subject<{ timeoutSeconds: number }>();
  private _opponentReconnected$ = new Subject<void>();
  private _gameStateSync$       = new Subject<GameStateDto>();
  private _error$               = new Subject<{ code: string; message: string }>();
  private _drawProposed$        = new Subject<{ proposerConnectionId: string }>();
  private _drawDeclined$        = new Subject<void>();
  private _appealRequested$     = new Subject<void>();
  private _appealPending$       = new Subject<void>();
  private _appealDeclined$      = new Subject<void>();
  private _appealAccepted$      = new Subject<void>();
  private _venuesUpdated$       = new Subject<VenueStatus[]>();
  // 開局台詞可能在對局頁載入前就送達，保留最近幾秒的台詞給稍後訂閱者
  private _dialogue$            = new ReplaySubject<DialogueDto>(10, 5000);
  private _overviewUpdated$     = new Subject<VenueOverview[]>();
  private _venueBoardUpdated$   = new Subject<VenueOverview>();
  private _tournamentUpdate$    = new Subject<Tournament>();
  private _tournamentDraw$      = new Subject<{ lottery: boolean }>();
  private _tournamentDecided$   = new Subject<{ text: string }>();
  private _skillUsed$           = new Subject<SkillUsedDto>();
  private _skillEffects$        = new Subject<SkillEffectDto[]>();
  private _skillPeek$           = new Subject<PeekedPieceDto[]>();
  private _skillStepSkipped$    = new Subject<SkillStepSkippedDto>();

  onWaitingForOpponent$ = this._waitingForOpponent$.asObservable();
  onGameStart$          = this._gameStart$.asObservable();
  onCardFlipped$        = this._cardFlipped$.asObservable();
  onPieceMoved$         = this._pieceMoved$.asObservable();
  onGameOver$           = this._gameOver$.asObservable();
  onOpponentDisconnected$ = this._opponentDisconnected$.asObservable();
  onOpponentReconnected$  = this._opponentReconnected$.asObservable();
  onGameStateSync$      = this._gameStateSync$.asObservable();
  onError$              = this._error$.asObservable();
  onDrawProposed$       = this._drawProposed$.asObservable();
  onDrawDeclined$       = this._drawDeclined$.asObservable();
  onAppealRequested$    = this._appealRequested$.asObservable();
  onAppealPending$      = this._appealPending$.asObservable();
  onAppealDeclined$     = this._appealDeclined$.asObservable();
  onAppealAccepted$     = this._appealAccepted$.asObservable();
  onVenuesUpdated$      = this._venuesUpdated$.asObservable();
  onDialogue$           = this._dialogue$.asObservable();
  onOverviewUpdated$    = this._overviewUpdated$.asObservable();
  onVenueBoardUpdated$  = this._venueBoardUpdated$.asObservable();
  onTournamentUpdate$   = this._tournamentUpdate$.asObservable();
  onTournamentDrawAvailable$ = this._tournamentDraw$.asObservable();
  onTournamentDecided$  = this._tournamentDecided$.asObservable();
  onSkillUsed$          = this._skillUsed$.asObservable();
  onSkillEffects$       = this._skillEffects$.asObservable();
  onSkillPeek$          = this._skillPeek$.asObservable();
  onSkillStepSkipped$   = this._skillStepSkipped$.asObservable();

  get connectionId(): string | null { return this.hub?.connectionId ?? null; }
  get currentRoomId(): string | null { return this._currentRoomId; }

  // ── 建立連線 ─────────────────────────────────────────────

  async startConnection(): Promise<void> {
    this.hub = new HubConnectionBuilder()
      .withUrl(withBase('/gamehub'))
      .withAutomaticReconnect()
      .build();

    this.registerHandlers();

    this.hub.onreconnected(async () => {
      const session = this.readSession();
      if (this.watchingOverview) {
        this._overviewUpdated$.next(await this.hub.invoke('WatchOverview'));
      } else if (this.waitingSetup) {
        const s = this.waitingSetup;
        await this.hub.invoke('CreateMatch', s.venueId, s.seatA, s.seatB, s.variant);
      } else if (session) {
        await this.hub.invoke('Reconnect', session.roomId, session.connectionId);
      } else {
        const ts = this.readTournamentSession();
        if (ts) await this.reconnectTournament(ts);
      }
      // 斷線期間可能錯過 VenuesUpdated（例如手機把背景分頁暫停），重連後補抓一次場地狀態
      this._venuesUpdated$.next(await this.hub.invoke('GetVenueStatuses'));
    });

    await this.hub.start();

    // 在對局頁重新整理：以舊連線 ID 接回原本的座位（伺服器在斷線後保留座位一段時間）
    const session = this.readSession();
    const tournament = this.readTournamentSession();
    // 賽事對局結束後（對局紀錄已清除）在結算畫面重新整理：仍要接回賽事，才回得了對戰表
    const path = appPathname();
    const finishedTournamentGame = !session && !!tournament && path.startsWith(`/game/t${tournament.id}_`);
    if (tournament && (path.startsWith('/tournament/') || finishedTournamentGame)) {
      await this.reconnectTournament(tournament);
    } else if (session && path.startsWith('/game/')) {
      this._currentRoomId = session.roomId;
      await this.hub.invoke('Reconnect', session.roomId, session.connectionId).catch(() => this.clearSession());
    } else {
      this.clearSession();
    }
    this.resolveReady();
  }

  /** 連線已完全中斷（自動重連放棄）時重新連上；回到前景時呼叫。 */
  async ensureConnected(): Promise<void> {
    await this.ready;
    if (this.hub.state === HubConnectionState.Disconnected) await this.hub.start();
  }

  // ── 對局連線紀錄（每個分頁各自一份，重新整理後仍在） ─────────

  private static readonly SESSION_KEY = 'wulinchess_session';

  private readSession(): { roomId: string; connectionId: string } | null {
    try {
      return JSON.parse(sessionStorage.getItem(SignalrService.SESSION_KEY) ?? 'null');
    } catch {
      return null;
    }
  }

  private saveSession(): void {
    if (this._currentRoomId && this.hub.connectionId)
      sessionStorage.setItem(SignalrService.SESSION_KEY,
        JSON.stringify({ roomId: this._currentRoomId, connectionId: this.hub.connectionId }));
    // 賽事對局重連後連線 ID 已更換，賽事紀錄一併更新
    const ts = this.readTournamentSession();
    if (ts && this.hub.connectionId) this.saveTournamentSession(ts.id);
  }

  // ── 爭霸賽連線紀錄 ───────────────────────────────────────

  private static readonly TOURNAMENT_KEY = 'wulinchess_tournament';

  private readTournamentSession(): { id: string; connectionId: string } | null {
    try {
      return JSON.parse(sessionStorage.getItem(SignalrService.TOURNAMENT_KEY) ?? 'null');
    } catch {
      return null;
    }
  }

  private saveTournamentSession(id: string): void {
    if (this.hub.connectionId)
      sessionStorage.setItem(SignalrService.TOURNAMENT_KEY, JSON.stringify({ id, connectionId: this.hub.connectionId }));
  }

  clearTournamentSession(): void {
    sessionStorage.removeItem(SignalrService.TOURNAMENT_KEY);
  }

  get tournamentSessionId(): string | null { return this.readTournamentSession()?.id ?? null; }

  /** 以舊連線 ID 接回賽事；成功後更新紀錄並推送最新狀態，賽事已不存在則清除紀錄。 */
  private async reconnectTournament(ts: { id: string; connectionId: string }): Promise<void> {
    const t: Tournament | null = await this.hub.invoke('TournamentReconnect', ts.id, ts.connectionId).catch(() => null);
    if (t) {
      this.saveTournamentSession(t.id);
      this._tournamentUpdate$.next(t);
    } else {
      this.clearTournamentSession();
    }
  }

  private clearSession(): void {
    sessionStorage.removeItem(SignalrService.SESSION_KEY);
  }

  // ── Hub 呼叫方法 ─────────────────────────────────────────

  getVenueStatuses(): Promise<VenueStatus[]> {
    return this.hub.invoke('GetVenueStatuses');
  }

  /** 在空場地建立對局（每個座位可為真人或 AI）。 */
  createMatch(venueId: string, seatA: MatchSeat, seatB: MatchSeat, variant: GameVariant): Promise<void> {
    this.waitingSetup = { venueId, seatA, seatB, variant };
    this._currentRoomId = venueId;
    return this.hub.invoke('CreateMatch', venueId, seatA, seatB, variant);
  }

  /** 加入場地中等待線上玩家的空位。 */
  joinVenue(venueId: string, characterId: string): Promise<void> {
    this.waitingSetup = null;
    this._currentRoomId = venueId;
    return this.hub.invoke('JoinVenue', venueId, characterId);
  }

  /** 觀看場地中進行中的對局（伺服器回傳 GameStart，以觀戰者身份進入）。 */
  watchMatch(venueId: string): Promise<void> {
    this.waitingSetup = null;
    this._currentRoomId = venueId;
    return this.hub.invoke('WatchMatch', venueId);
  }

  /** 離開目前的對局：取消等候、結束觀戰，或在進行中的對局認輸。 */
  leaveMatch(): Promise<void> {
    this.waitingSetup = null;
    this._currentRoomId = null;
    this.clearSession();
    return this.hub.invoke('LeaveMatch');
  }

  // ── 武林盟主爭霸賽 ───────────────────────────────────────

  async createTournament(mode: 'Human' | 'Ai', characterId: string, difficulty: string | null,
    variant: GameVariant): Promise<Tournament | null> {
    this.waitingSetup = null;
    const t: Tournament | null = await this.hub.invoke('CreateTournament', mode, characterId, difficulty, variant);
    if (t) this.saveTournamentSession(t.id);
    return t;
  }

  getTournament(id: string): Promise<Tournament | null> {
    return this.hub.invoke('GetTournament', id);
  }

  skipBracket(id: string): Promise<void> {
    return this.hub.invoke('SkipBracket', id);
  }

  async leaveTournament(id: string): Promise<void> {
    this.clearTournamentSession();
    await this.hub.invoke('LeaveTournament', id);
  }

  /** 賽事中真人對 AI 無進展時，提出「和局重新再戰」（或抽籤）。 */
  tournamentDraw(): Promise<void> {
    return this.hub.invoke('TournamentDraw');
  }

  watchOverview(): Promise<VenueOverview[]> {
    this.watchingOverview = true;
    return this.hub.invoke('WatchOverview');
  }

  flipCard(row: number, col: number): Promise<void> {
    return this.hub.invoke('FlipCard', row, col);
  }

  movePiece(fromRow: number, fromCol: number, toRow: number, toCol: number): Promise<void> {
    return this.hub.invoke('MovePiece', fromRow, fromCol, toRow, toCol);
  }

  proposeDraw(): Promise<void> {
    return this.hub.invoke('ProposeDraw');
  }

  respondDraw(accept: boolean): Promise<void> {
    return this.hub.invoke('RespondDraw', accept);
  }

  /** 輸家上訴要求再戰。 */
  requestAppeal(): Promise<void> {
    return this.hub.invoke('RequestAppeal');
  }

  /** 贏家回應上訴。 */
  respondAppeal(accept: boolean): Promise<void> {
    return this.hub.invoke('RespondAppeal', accept);
  }

  /** 發動絕技（不佔手，發動後仍要翻牌或走子）；targets 為選好的目標格，不用選目標的招式傳空陣列。 */
  useSkill(targets: CellRef[]): Promise<void> {
    return this.hub.invoke('UseSkill', targets);
  }

  /** 略過額外一步（周伯通第二翻、東方不敗再走一步），這手到此結束。 */
  skipSkillStep(): Promise<void> {
    return this.hub.invoke('SkipSkillStep');
  }

  /** 自己的絕技面板（能不能用、可選的格子、已偷看到的暗子）。 */
  getSkillView(): Promise<SkillViewDto | null> {
    return this.hub.invoke('GetSkillView');
  }

  /** 送出罐頭訊息（以清單索引指定，伺服器以台詞泡泡廣播）。 */
  sendQuickChat(index: number): Promise<void> {
    return this.hub.invoke('SendQuickChat', index);
  }

  // ── 私有輔助 ─────────────────────────────────────────────

  private registerHandlers(): void {
    this.hub.on('WaitingForOpponent', d => this._waitingForOpponent$.next(d));
    this.hub.on('GameStart', (d: GameStateDto) => {
      this.waitingSetup = null;
      this._currentRoomId = d.roomId;
      this.saveSession();
      this._gameStart$.next(d);
    });
    this.hub.on('CardFlipped',        d => this._cardFlipped$.next(d));
    this.hub.on('PieceMoved',         d => this._pieceMoved$.next(d));
    this.hub.on('GameOver', (d: GameOverDto) => {
      this.clearSession();
      this._gameOver$.next(d);
    });
    this.hub.on('OpponentDisconnected', d => this._opponentDisconnected$.next(d));
    this.hub.on('OpponentReconnected',  () => this._opponentReconnected$.next());
    this.hub.on('GameStateSync', (d: GameStateDto) => {
      this._currentRoomId = d.roomId;
      this.saveSession();   // 重連後連線 ID 已更換
      this._gameStateSync$.next(d);
    });
    this.hub.on('Error', (d: { code: string; message: string }) => {
      if (d.code === 'RECONNECT_FAILED') {
        this._currentRoomId = null;
        this.clearSession();
      }
      this._error$.next(d);
    });
    this.hub.on('DrawProposed',       d => this._drawProposed$.next(d));
    this.hub.on('DrawDeclined',       () => this._drawDeclined$.next());
    this.hub.on('AppealRequested',    () => this._appealRequested$.next());
    this.hub.on('AppealPending',      () => this._appealPending$.next());
    this.hub.on('AppealDeclined',     () => this._appealDeclined$.next());
    this.hub.on('AppealAccepted',     () => this._appealAccepted$.next());
    this.hub.on('VenuesUpdated',      d => this._venuesUpdated$.next(d));
    this.hub.on('Dialogue',           d => this._dialogue$.next(d));
    this.hub.on('OverviewUpdated',    d => this._overviewUpdated$.next(d));
    this.hub.on('VenueBoardUpdated',  d => this._venueBoardUpdated$.next(d));
    this.hub.on('TournamentUpdate',   (d: Tournament) => this._tournamentUpdate$.next(d));
    this.hub.on('TournamentDrawAvailable', d => this._tournamentDraw$.next(d));
    this.hub.on('TournamentDecided',  d => this._tournamentDecided$.next(d));
    this.hub.on('SkillUsed',          d => this._skillUsed$.next(d));
    this.hub.on('SkillEffects',       d => this._skillEffects$.next(d));
    this.hub.on('SkillPeek',          d => this._skillPeek$.next(d));
    this.hub.on('SkillStepSkipped',   d => this._skillStepSkipped$.next(d));
  }
}
