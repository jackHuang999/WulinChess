import { Component, OnInit, OnDestroy, AfterViewInit, ElementRef, HostListener, NgZone } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { Subscription, Subject, fromEvent } from 'rxjs';
import { debounceTime, takeUntil } from 'rxjs/operators';
import { GameStateService } from '../../../../core/services/game-state.service';
import { SignalrService } from '../../../../core/services/signalr.service';
import { ContentService } from '../../../../core/services/content.service';
import { BoardMove, GameState, PlayerInfo, SkillSeatDto, SkillUsedDto } from '../../../../models/game-state.model';
import {
  CharacterInfo, DIFFICULTY_LABEL, DialogueDto, Difficulty, VenueInfo, WuxiaContent
} from '../../../../models/content.model';
import { GameStatus, PieceColor } from '../../../../models/enums';
import { PIECE_LABELS } from '../../../../models/piece-labels';
import { isVenueTab, isTournamentTab, closeTabOrGoLobby } from '../../../../core/venue-tab';
import { PlayerPanelComponent } from '../player-panel/player-panel.component';
import { ConfirmDialogService } from '../../../../core/services/confirm-dialog.service';
import { SoundService } from '../../../../core/services/sound.service';
import { MusicService } from '../../../../core/services/music.service';
import { SkillService } from '../../../../core/services/skill.service';
import { SKILL_IMPACT_MS, SKILL_METEOR_AT_MS, SKILL_METEOR_FLIGHT_MS } from '../../../../core/skill-timing';
import { PeekedPieceDto, SkillEffectDto } from '../../../../models/game-state.model';

const BUBBLE_MS = 4000;

/** 逾時或斷線落敗的原因：隨機挑一句，{who} 換成落敗的一方（我／對手／人物名）。 */
const TIMEOUT_REASONS = [
  '{who}被蛇魔女石化了',
  '{who}被點穴不能動了',
  '{who}好像在升天的路上',
  '{who}中毒麻痺中',
];

const GAME_OVER_REASON: Record<string, string> = {
  Forfeit: '有人落荒而逃了',
  Disconnect: '一方斷線未歸',
  Timeout: '閒置過久，輪到的一方超時判負',
  Checkmate: '將死',
  PerpetualCheck: '長將違例判負',
  PerpetualChase: '長捉違例判負',
  Repetition: '重複局面，雙方不變作和',
  NaturalLimit: '60 回合沒有吃子',
  Stalemate: '困斃：無子可動',
  Insufficient: '雙方都沒有能過河進攻的棋子',
  MoveLimit: '已達總步數上限',
};

/** 象棋棋盤較高：畫面高度低於此值時隱藏場地卡片（與 scss 的 @media 一致）。 */
const XIANGQI_COMPACT_HEIGHT = 900;

/** 視為手機直向的寬度（px），與 scss 的 @media 斷點一致。 */
const NARROW_SCREEN = 500;

@Component({
  selector: 'app-game-board',
  standalone: false,
  templateUrl: './game-board.component.html',
  styleUrls: ['./game-board.component.scss', './game-board.ultimate.scss'],
})
export class GameBoardComponent implements OnInit, AfterViewInit, OnDestroy {
  state: GameState | null = null;
  selectedRow = -1;
  selectedCol = -1;
  errorMsg = '';
  opponentDisconnected = false;
  reconnectSeconds = 0;   // 伺服器保留斷線對手座位的時間，逾時判對手負
  gameOverReason = '';
  private leaving = false;   // 已確認離開（或被迫離開），不再詢問

  // ── 和局相關狀態 ──────────────────────────────────────────
  canProposeDraw = false;   // 是否解鎖「協議和局」按鈕（20步警告後才顯示）
  drawPending    = false;   // 我已提議，等待對方回應
  drawProposed   = false;   // 對方向我提議，等待我回應
  /** 爭霸賽：真人對 AI 無進展滿 20 步時出現的「和局重新再戰」（lottery＝重打次數已用完，改為抽籤）。 */
  tournamentDraw: { lottery: boolean } | null = null;
  /** 爭霸賽象棋重賽仍和時的晉級判定說明（顯示在結算畫面）。 */
  tournamentDecision = '';

  // ── 勝負結果覆蓋層 ───────────────────────────────────────
  gameOverMsg  = '';
  gameOverType: 'win' | 'lose' | 'draw' | '' = '';
  /** 從場地總覽另開的分頁：對局結束後倒數自動關閉。 */
  readonly venueTab = isVenueTab();
  static readonly AUTO_CLOSE_SECONDS = 10;
  autoCloseSeconds = 0;
  private autoCloseTimer?: ReturnType<typeof setInterval>;

  // ── 上訴再戰 ─────────────────────────────────────────────
  /** 輸家在結算畫面倒數內可上訴；按下後倒數停止。 */
  appealSeconds = 0;
  appealPending = false;      // 我已上訴，等對手回應
  appealRequested = false;    // 對手上訴，等我回應
  appealDeclined = false;     // 上訴被拒，即將結束

  // ── 自動縮放 ─────────────────────────────────────────────
  cellSize = 78;

  // ── 拖曳狀態 ─────────────────────────────────────────────
  dragRow = -1;
  dragCol = -1;
  dragOverRow = -1;
  dragOverCol = -1;

  // ── 觸控拖曳狀態 ─────────────────────────────────────────
  touchDragging = false;
  private touchStartRow = -1;
  private touchStartCol = -1;
  private touchOriginX = 0;
  private touchOriginY = 0;
  private touchMoved = false;
  ghostX = 0;
  ghostY = 0;
  ghostLabel = '';
  ghostColor = '';
  ghostFaceDown = false;

  private destroy$ = new Subject<void>();

  // ── 吃子動畫 ─────────────────────────────────────────────
  captureAnimPos: { row: number; col: number } | null = null;
  private captureAnimTimer: any;

  // ── 對手動作提示：移動軌跡與翻牌效果 ────────────────────
  moveAnim: { fromRow: number; fromCol: number; toRow: number; toCol: number } | null = null;
  flipAnimPos: { row: number; col: number } | null = null;
  private moveAnimTimer: any;
  private flipAnimTimer: any;

  // ── 被吃棋子記錄 ─────────────────────────────────────────
  capturedByMe:       { pieceType: string; pieceColor: string }[] = [];
  capturedByOpponent: { pieceType: string; pieceColor: string }[] = [];

  // ── 武俠人物與場地 ───────────────────────────────────────
  content: WuxiaContent | null = null;
  bubbles: Record<string, string> = {};       // connectionId → 目前顯示的台詞
  endLines: { character: CharacterInfo | null; text: string }[] = [];   // 勝負結語
  /** 吃將帥時的大絕招演出（全畫面招式名稱＋頭像）：蓄力 2.5 秒後爆發，約 3.9 秒後消失。 */
  ultimate: { key: number; character: CharacterInfo | null; move: string; rest: string; moveLen: number } | null = null;
  /** 正在顯示大絕招台詞的玩家（泡泡改為特殊樣式）。 */
  ultimateSpeaker: string | null = null;
  shake = false;
  /** 投降演出（舉白旗），約 2.6 秒後消失。 */
  surrender: { key: number; character: CharacterInfo | null } | null = null;
  private surrenderTimer?: ReturnType<typeof setTimeout>;
  private ultimateTimer?: ReturnType<typeof setTimeout>;
  /** 大絕招演出長度（與 scss 的 ult-overlay 一致；伺服器等它播完才送出棋步）。 */
  private static readonly ULTIMATE_MS = 3900;
  /** 大絕招播完後才冒出的招式台詞泡泡。 */
  private ultimateBubble?: { connectionId: string; timer: ReturnType<typeof setTimeout> };
  /** 罐頭訊息：清單是否展開、送出後冷卻中（3 秒，與伺服器一致）。 */
  quickChatOpen = false;
  quickChatCooling = false;
  private quickChatTimer?: ReturnType<typeof setTimeout>;
  /**
   * 結算畫面延後出現：先讓雙方的勝／負台詞逐字講完並停留一下，避免一分出勝負就被蓋掉。
   * 沒有台詞（和局）時等 1.2 秒；最多等 6 秒。
   */
  gameOverShown = false;
  private gameOverAt = 0;
  private revealAt = 0;
  private revealTimer?: ReturnType<typeof setTimeout>;
  private static readonly REVEAL_BASE_MS = 1200;
  private static readonly REVEAL_READ_MS = 1800;
  private static readonly REVEAL_MAX_MS = 6000;
  /** 象棋將死或困斃：大絕招播完後多停留一段時間，讓雙方看清最後的盤面。 */
  private static readonly MATE_BOARD_MS = 3000;
  /** 本局結算畫面要額外延後的時間。 */
  private revealHold = 0;
  showVenueIntro = true;   // 開局時於棋盤上浮現場地名與氛圍詩句
  /** 開局先攻／後攻抽籤動畫：兩張人物卡旁的標籤快速互換、漸慢後停在實際的先手方。 */
  firstDraw: { topFirst: boolean; done: boolean } | null = null;
  private firstDrawKey = '';
  private firstDrawTimer?: ReturnType<typeof setTimeout>;
  /** 標籤停下後再停留多久（總長須略短於後端 GameEventService.FirstDrawTime）。 */
  private static readonly FIRST_DRAW_HOLD_MS = 700;
  private bubbleTimers: Record<string, ReturnType<typeof setTimeout>> = {};
  private introTimer?: ReturnType<typeof setTimeout>;

  private subs = new Subscription();
  private errorTimer: any;

  constructor(
    private gameStateService: GameStateService,
    private signalr: SignalrService,
    private contentService: ContentService,
    private router: Router,
    private route: ActivatedRoute,
    private el: ElementRef,
    private ngZone: NgZone,
    private confirmDialog: ConfirmDialogService,
    private sound: SoundService,
    private music: MusicService,
    readonly skill: SkillService,
  ) {}

  ngOnInit(): void {
    this.subs.add(
      this.gameStateService.state$.subscribe(s => {
        const variantChanged = s?.variant !== this.state?.variant;
        this.state = s;
        if (variantChanged) this.computeCellSize();
        this.updateMusic();
        this.maybeStartFirstDraw(s);
        this.syncTurnClock(s);
        // 象棋沒有「久無進展」門檻，真人對真人隨時可以提和
        // 將死後、結算送達前（絕殺演出中）棋局已結束，按鈕一併收起
        if (s?.variant === 'Xiangqi') this.canProposeDraw = s.status === GameStatus.InProgress && this.drawAllowed;
        if (s?.status === GameStatus.Finished) {
          this.selectedRow = -1;
          this.selectedCol = -1;
        }
      })
    );
    this.subs.add(this.contentService.content$.subscribe(c => { this.content = c; this.updateMusic(); }));
    this.subs.add(this.skill.used$.subscribe(d => this.onSkillUsed(d)));
    this.introTimer = setTimeout(() => this.showVenueIntro = false, 3200);
    // 需在 state 訂閱之後，才能以 roomId 過濾掉上一局殘留的台詞
    this.subs.add(this.signalr.onDialogue$.subscribe(d => this.onDialogue(d)));
    this.subs.add(
      this.signalr.onError$.subscribe(({ code, message }) => {
        if (code === 'RECONNECT_FAILED') { this.exitToLobby(message); return; }
        this.showError(message);
        this.selectedRow = -1;
        this.selectedCol = -1;
      })
    );
    // 直接開啟對局網址、或重新整理後無法接回對局：沒有可顯示的對局就回大廳
    // 網址上的對局必須是目前持有（或正在重連）的對局；直接開啟舊網址、或無法接回時回大廳
    this.signalr.ready.then(() => {
      const roomId = this.route.snapshot.paramMap.get('roomId');
      const showing = this.state?.roomId === roomId;
      const reconnecting = !this.state && this.signalr.currentRoomId === roomId;
      if (!showing && !reconnecting) this.exitToLobby('找不到這個對局，可能已經結束');
      // 以瀏覽紀錄回到已結束的賽事對局：結算畫面早已看過，直接回對戰表
      else if (showing && this.state?.tournamentId && this.state.status === GameStatus.Finished)
        this.goToBracket(this.state.tournamentId);
    });
    this.subs.add(
      this.signalr.onOpponentDisconnected$.subscribe(({ timeoutSeconds }) => {
        this.opponentDisconnected = true;
        this.reconnectSeconds = timeoutSeconds;
      })
    );
    this.subs.add(
      this.signalr.onOpponentReconnected$.subscribe(() => {
        this.opponentDisconnected = false;
      })
    );
    this.subs.add(
      this.signalr.onGameOver$.subscribe(({ winnerId, reason }) => {
        if (winnerId === 'draw') {
          this.gameOverMsg  = '🤝 和局';
          this.gameOverType = 'draw';
        } else if (this.state?.isSpectator) {
          // 觀戰以下方玩家為視角判定勝負：自由切磋為玩家A、爭霸賽為主玩家
          const bottom = this.bottomPlayer;
          const won = winnerId === bottom?.connectionId;
          const name = this.characterOf(bottom)?.name ?? '';
          this.gameOverMsg  = won ? `🏆 ${name} 獲勝` : `💀 ${name} 落敗`;
          this.gameOverType = won ? 'win' : 'lose';
        } else {
          const isWinner = winnerId === this.signalr.connectionId;
          this.gameOverMsg  = isWinner ? '🎉 你贏了！' : '💀 你輸了…';
          this.gameOverType = isWinner ? 'win' : 'lose';
        }
        if (reason === 'Forfeit' && winnerId !== 'draw') {
          const loser = this.state?.players.find(p => p.connectionId !== winnerId) ?? null;
          this.surrender = { key: Date.now(), character: this.characterOf(loser) };
          clearTimeout(this.surrenderTimer);
          this.surrenderTimer = setTimeout(() => this.surrender = null, 2600);
        }
        this.gameOverReason = GAME_OVER_REASON[reason ?? ''] ?? '';
        if ((reason === 'Timeout' || reason === 'Disconnect') && winnerId !== 'draw') {
          const loser = this.state?.players.find(p => p.connectionId !== winnerId) ?? null;
          const who = this.isSpectator ? (this.characterOf(loser)?.name ?? '對手')
            : loser?.connectionId === this.signalr.connectionId ? '我' : '對手';
          this.gameOverReason = TIMEOUT_REASONS[Math.floor(Math.random() * TIMEOUT_REASONS.length)].replace('{who}', who);
        }
        this.revealHold = this.isXiangqi && (reason === 'Checkmate' || reason === 'Stalemate')
          ? GameBoardComponent.MATE_BOARD_MS : 0;
        this.gameOverAt = Date.now();
        this.scheduleGameOverReveal(GameBoardComponent.REVEAL_BASE_MS);
        this.opponentDisconnected = false;
        this.canProposeDraw = false;
        this.drawPending    = false;
        this.drawProposed   = false;
        this.tournamentDraw = null;
      })
    );

    // 吃子動畫：伺服器確認移動後，若為吃子則觸發；同時處理警告訊息
    this.subs.add(
      this.signalr.onPieceMoved$.subscribe(dto => {
        this.sound.play(dto.isCapture ? 'capture' : 'move');
        if (dto.inCheck) this.sound.play('check', 250);   // 錯開落子聲
        if (dto.perpetualChaseWarning) this.showError('⚠️ 禁止長追！');
        if (dto.repetitionWarning) this.onRepetitionWarning(dto.repetitionWarning, dto.nextTurnConnectionId);
        if (dto.idleMoveWarning) this.onIdleWarning();
        clearTimeout(this.moveAnimTimer);
        this.moveAnim = null;
        setTimeout(() => {
          this.moveAnim = { fromRow: dto.fromRow, fromCol: dto.fromCol, toRow: dto.toRow, toCol: dto.toCol };
          this.moveAnimTimer = setTimeout(() => this.moveAnim = null, 900);
        });
        if (dto.isCapture) {
          clearTimeout(this.captureAnimTimer);
          this.captureAnimPos = { row: dto.toRow, col: dto.toCol };
          this.captureAnimTimer = setTimeout(() => {
            this.captureAnimPos = null;
          }, 600);

          // 吃子托盤記錄下方那位玩家（我；觀戰時為玩家A）的戰果
          const bottom = this.bottomPlayer;
          if (dto.capturedPieceType && bottom?.color) {
            const bottomColor = bottom.color as string;
            const topColor = bottomColor === 'Red' ? 'Black' : 'Red';
            if (dto.nextTurnConnectionId === bottom.connectionId) {
              this.capturedByOpponent.push({ pieceType: dto.capturedPieceType, pieceColor: bottomColor });
            } else {
              this.capturedByMe.push({ pieceType: dto.capturedPieceType, pieceColor: topColor });
            }
          }
        }
      })
    );

    // 翻牌警告（翻牌本身重置計數，idleMoveWarning 恆為 false；預留供未來擴充）
    this.subs.add(
      this.signalr.onCardFlipped$.subscribe(dto => {
        this.sound.play('flip');
        clearTimeout(this.flipAnimTimer);
        this.flipAnimPos = null;
        setTimeout(() => {
          this.flipAnimPos = { row: dto.row, col: dto.col };
          this.flipAnimTimer = setTimeout(() => this.flipAnimPos = null, 900);
        });
        if (dto.idleMoveWarning) this.onIdleWarning();
      })
    );

    // 上訴再戰
    this.subs.add(this.signalr.onAppealPending$.subscribe(() => { this.appealPending = true; this.stopCountdown(); }));
    this.subs.add(this.signalr.onAppealRequested$.subscribe(() => { this.appealRequested = true; this.stopCountdown(); }));
    this.subs.add(this.signalr.onAppealDeclined$.subscribe(() => {
      this.appealPending = this.appealRequested = false;
      this.appealDeclined = true;
      this.autoCloseSeconds = 0;
      // 雙方結束：場地分頁關閉，其他分頁回大廳
      setTimeout(() => closeTabOrGoLobby(this.router), 1500);
    }));
    this.subs.add(this.signalr.onAppealAccepted$.subscribe(() => this.resetForRematch()));

    // 對方提議和局
    this.subs.add(
      this.signalr.onDrawProposed$.subscribe(() => {
        this.drawProposed = true;
      })
    );

    // 對方拒絕我的提議
    this.subs.add(
      this.signalr.onDrawDeclined$.subscribe(() => {
        this.drawPending = false;
        this.showError('對方拒絕和局提議');
      })
    );

    // 爭霸賽：可提出和局重打的通知；對局結束後不再自動跳轉，由玩家按「繼續前進」回到對戰表（接著播放小劇場）
    this.subs.add(this.signalr.onTournamentDrawAvailable$.subscribe(d => {
      if (this.state?.status === GameStatus.InProgress && !this.isSpectator) this.tournamentDraw = d;
    }));

    this.subs.add(this.signalr.onTournamentDecided$.subscribe(d => this.tournamentDecision = d.text));
    // 象棋的提和資格在吃子後重新累計
    this.subs.add(this.signalr.onPieceMoved$.subscribe(d => { if (d.isCapture && this.isXiangqi) this.tournamentDraw = null; }));

    // ── 自動縮放初始化 ────────────────────────────────────────
    this.computeCellSize();
    this.ngZone.runOutsideAngular(() => {
      fromEvent(window, 'resize')
        .pipe(debounceTime(100), takeUntil(this.destroy$))
        .subscribe(() => this.ngZone.run(() => this.computeCellSize()));
    });
  }

  ngAfterViewInit(): void {
    // 以 non-passive 方式註冊 touchmove，允許 preventDefault() 阻擋頁面捲動
    const boardEl = this.el.nativeElement.querySelector('.board');
    if (boardEl) {
      this.ngZone.runOutsideAngular(() => {
        boardEl.addEventListener('touchmove', (e: TouchEvent) => {
          this.ngZone.run(() => this.onTouchMove(e));
        }, { passive: false });
      });
    }
  }

  ngOnDestroy(): void {
    this.stopTurnClock();
    this.subs.unsubscribe();
    this.music.stop();
    this.destroy$.next();
    this.destroy$.complete();
    clearTimeout(this.errorTimer);
    clearTimeout(this.captureAnimTimer);
    clearTimeout(this.moveAnimTimer);
    clearTimeout(this.flipAnimTimer);
    Object.values(this.bubbleTimers).forEach(t => clearTimeout(t));
    clearTimeout(this.introTimer);
    clearTimeout(this.ultimateTimer);
    clearTimeout(this.ultimateBubble?.timer);
    clearTimeout(this.revealTimer);
    clearTimeout(this.surrenderTimer);
    clearTimeout(this.quickChatTimer);
    clearInterval(this.autoCloseTimer);
  }

  // ── 人物與場地 ───────────────────────────────────────────

  private updateMusic(): void {
    const url = this.venue?.music;
    if (url && !this.gameOverShown) this.music.play(url);   // 結算後不再重播（上訴再戰時 gameOverShown 會重設）
  }

  get isSpectator(): boolean { return !!this.state?.isSpectator; }

  /** 下方面板：我；觀戰時為玩家A。 */
  get bottomPlayer(): PlayerInfo | null {
    const s = this.state;
    if (!s) return null;
    // 觀戰爭霸賽 AI 模式時，主玩家固定在下方（換邊重打也不變）
    if (s.isSpectator) return s.players.find(p => p.isMain) ?? s.players[0] ?? null;
    return s.players.find(p => p.connectionId === s.myConnectionId) ?? null;
  }

  /** 上方面板：對手；觀戰時為玩家B。 */
  get topPlayer(): PlayerInfo | null {
    const s = this.state;
    if (!s) return null;
    if (s.isSpectator) { const b = this.bottomPlayer; return s.players.find(p => p !== b) ?? null; }
    return s.players.find(p => p.connectionId !== s.myConnectionId) ?? null;
  }

  /** 連續 30 步無吃子/翻牌：真人局開放提議和局；有 AI 的對局提醒滿 50 步將自動和局。 */
  private onIdleWarning(): void {
    if (this.state?.tournamentId) return;   // 爭霸賽有自己的和局規則（無暗子後 20／50 步）
    this.canProposeDraw = this.drawAllowed;
    this.showError(this.drawAllowed
      ? '⚠️ 30步無進展，可議和'
      : '⚠️ 30步無進展，50步和局', 4000);
  }

  /** 象棋：剛走子的一方正在長將或長捉，下一次重複就會判負。 */
  private onRepetitionWarning(kind: 'Check' | 'Chase', nextTurnId: string): void {
    const what = kind === 'Check' ? '長將' : '長捉';
    const mover = this.state?.players.find(p => p.connectionId !== nextTurnId) ?? null;
    const who = this.isSpectator ? this.characterOf(mover)?.name ?? ''
      : mover?.connectionId === this.state?.myConnectionId ? '你' : '對手';
    this.showError(`⚠️ ${who}${what}中，再重複將判負`, 6000);
  }

  /** 手機上棋譜以按鈕開合；寬螢幕固定顯示在右側。 */
  moveListOpen = false;

  /** 和局需由對手同意，只開放給真人對真人。 */
  get drawAllowed(): boolean {
    return !this.isSpectator && !!this.topPlayer && !this.topPlayer.isAi;
  }

  seatLabel(player: PlayerInfo | null): string {
    const s = this.state;
    if (!s || !player) return '';
    const seat = s.players.indexOf(player) === 0 ? '玩家A' : '玩家B';
    const kind = player.isAi ? `AI·${DIFFICULTY_LABEL[player.aiDifficulty as Difficulty] ?? ''}` : '真人';
    if (s.isSpectator) return `${seat}・${kind}`;
    return player.connectionId === s.myConnectionId ? `${seat}・你` : `${seat}・${kind}`;
  }

  isActive(player: PlayerInfo | null): boolean {
    const s = this.state;
    return !!s && !!player && !this.firstDraw && s.status === GameStatus.InProgress && s.currentTurnConnectionId === player.connectionId;
  }

  /** 觀戰時頁首顯示輪到誰。 */
  get spectatorStatus(): string {
    const s = this.state;
    if (!s?.isSpectator || s.status !== GameStatus.InProgress) return '';
    const turn = s.players.find(p => p.connectionId === s.currentTurnConnectionId) ?? null;
    return `觀戰中・輪到 ${this.characterOf(turn)?.name ?? ''}`;
  }

  get venue(): VenueInfo | null {
    return ContentService.findVenue(this.content, this.state?.venueId);
  }

  /** 場地卡片背景：場地圖加暗色遮罩，讓上面的文字清楚可讀（同大廳）。 */
  get venueCardImage(): string | null {
    const bg = this.venue?.background;
    return bg ? `linear-gradient(rgba(0,0,0,0.35), rgba(0,0,0,0.35)), url("${bg}")` : null;
  }

  get venueImage(): string | null {
    const bg = this.venue?.background;
    return bg ? `url("${bg}")` : null;
  }

  characterOf(player: PlayerInfo | null): CharacterInfo | null {
    return ContentService.findCharacter(this.content, player?.characterId);
  }

  bubbleOf(player: PlayerInfo | null): string {
    return player ? this.bubbles[player.connectionId] ?? '' : '';
  }

  /** 顏色在第一次翻牌後才決定。 */
  colorTextOf(player: PlayerInfo | null): string {
    if (!player?.color) return '';
    return player.color === PieceColor.Red ? '紅方' : '黑方';
  }

  private onDialogue(d: DialogueDto): void {
    if (d.roomId !== this.state?.roomId) return;

    // 同一人有新台詞時，取消還沒冒出的招式泡泡，免得舊句蓋掉新句
    if (this.ultimateBubble?.connectionId === d.connectionId) clearTimeout(this.ultimateBubble.timer);

    if (d.event === 'CaptureGeneral') {
      // 先放大絕招，播完才顯示招式台詞（棋步與對手的台詞由伺服器在同一時間點送來）
      this.playUltimate(d);
      this.ultimateBubble = {
        connectionId: d.connectionId,
        timer: setTimeout(() => this.showBubble(d), GameBoardComponent.ULTIMATE_MS),
      };
      return;
    }
    if (this.ultimateSpeaker === d.connectionId) this.ultimateSpeaker = null;
    const typing = this.showBubble(d);

    if (d.event === 'Win' || d.event === 'Lose') {
      // 等這句逐字打完再多留閱讀時間，才顯示結算畫面
      this.scheduleGameOverReveal(typing + GameBoardComponent.REVEAL_READ_MS);
      this.endLines = [...this.endLines, {
        character: ContentService.findCharacter(this.content, d.characterId),
        text: d.text,
      }];
    }
  }

  /** 顯示台詞泡泡；回傳逐字打完所需的毫秒數。 */
  private showBubble(d: DialogueDto): number {
    this.bubbles = { ...this.bubbles, [d.connectionId]: d.text };
    clearTimeout(this.bubbleTimers[d.connectionId]);
    // 顯示時間＝逐字打完所需時間＋閱讀時間，長句不會還沒看完就消失
    const typing = [...d.text].length * PlayerPanelComponent.TYPE_MS;
    this.bubbleTimers[d.connectionId] = setTimeout(() => {
      const { [d.connectionId]: _, ...rest } = this.bubbles;
      this.bubbles = rest;
    }, Math.max(BUBBLE_MS, typing + 3000));
    return typing;
  }

  /**
   * 大絕招演出：招式名放大顯示，其餘為副標；棋盤同時震動。
   * 招式名取「——」之前；沒有「——」時取第一個「！」「，」「……」之前（以最早出現者為準）。
   * 例：「降龍十八掌——飛龍在天！」→「降龍十八掌」＋「飛龍在天！」
   *     「六脈神劍，六劍齊發！小生得罪了。」→「六脈神劍」＋「六劍齊發！小生得罪了。」
   */
  private playUltimate(d: DialogueDto): void {
    const text = d.text.trim();
    let move = text, rest = '';
    const dash = text.indexOf('——');
    if (dash > 0) {
      move = text.slice(0, dash); rest = text.slice(dash + 2);
    } else {
      const cut = ['！', '，', '……']
        .map(sep => ({ sep, at: text.indexOf(sep) }))
        .filter(x => x.at > 0 && x.at + x.sep.length < text.length)
        .sort((a, b) => a.at - b.at)[0];
      if (cut) {
        const keep = cut.sep === '！' ? 1 : 0;   // 「！」留在招式名後面，「，」「……」不留
        move = text.slice(0, cut.at + keep);
        rest = text.slice(cut.at + cut.sep.length);
      }
    }

    this.ultimate = {
      key: Date.now(),
      character: ContentService.findCharacter(this.content, d.characterId),
      move, rest,
      moveLen: Math.max([...move].length, 4),
    };
    this.ultimateSpeaker = d.connectionId;
    this.sound.play('ultimate');
    this.music.duck(GameBoardComponent.ULTIMATE_MS);
    this.shake = false;
    setTimeout(() => this.shake = true);          // 重新觸發震動動畫
    clearTimeout(this.ultimateTimer);
    this.ultimateTimer = setTimeout(() => { this.ultimate = null; this.shake = false; }, GameBoardComponent.ULTIMATE_MS);
  }

  // ── 象棋 ─────────────────────────────────────────────────

  get isXiangqi(): boolean { return this.state?.variant === 'Xiangqi'; }

  /** 下方玩家執黑時棋盤旋轉，自己（觀戰時為玩家A）永遠在下方。 */
  get boardFlipped(): boolean { return this.bottomPlayer?.color === PieceColor.Black; }

  /** 先後攻抽籤動畫還在跑（尚未停下）：暫不接受棋盤操作。 */
  get firstDrawRunning(): boolean { return !!this.firstDraw && !this.firstDraw.done; }

  /** 剛開局、盤面還沒有任何一步時，播放先攻／後攻抽籤動畫（同一局只播一次）。 */
  private maybeStartFirstDraw(s: GameState | null): void {
    if (!s || s.status !== GameStatus.InProgress || !s.currentTurnConnectionId) return;
    const key = s.roomId;
    if (this.firstDrawKey === key) return;
    const fresh = s.variant === 'Xiangqi'
      ? s.moveList.length === 0
      : s.board.every(r => r.every(c => c.isFaceDown));
    if (!fresh) { this.firstDrawKey = key; return; }
    this.firstDrawKey = key;

    const firstIsTop = s.currentTurnConnectionId === this.topPlayer?.connectionId;
    const delays: number[] = [];
    for (let d = 85; d < 420; d *= 1.2) delays.push(d);   // 越換越慢
    let topFirst = firstIsTop !== (delays.length % 2 === 1);   // 倒推起點，讓最後一次剛好停在實際先手
    clearTimeout(this.firstDrawTimer);
    this.firstDraw = { topFirst, done: false };
    this.sound.play('tick');
    let i = 0;
    const step = () => {
      if (i < delays.length) {
        this.firstDrawTimer = setTimeout(() => {
          topFirst = !topFirst;
          this.firstDraw = { topFirst, done: false };
          this.sound.play('tick');
          step();
        }, delays[i++]);
      } else {
        this.firstDraw = { topFirst, done: true };
        this.firstDrawTimer = setTimeout(() => this.firstDraw = null, GameBoardComponent.FIRST_DRAW_HOLD_MS);
      }
    };
    step();
  }

  // ── 每步限時倒數（只計真人的回合；實際的超時判負由伺服器執行，這裡只負責顯示）──
  turnSecondsLeft: number | null = null;
  private turnKey = '';
  private turnDeadline = 0;
  private turnTimer?: ReturnType<typeof setInterval>;
  private static readonly WARN_TICK_SECONDS = 5;

  private syncTurnClock(s: GameState | null): void {
    const limit = s?.turnLimitSeconds;
    const cur = s?.players.find(p => p.connectionId === s.currentTurnConnectionId);
    if (!s || s.status !== GameStatus.InProgress || !limit || !cur || cur.isAi) { this.stopTurnClock(); return; }
    if (this.turnKey === s.currentTurnConnectionId) return;   // 同一回合的狀態更新不重新計時
    this.turnKey = s.currentTurnConnectionId!;
    // 開局時先攻／後攻動畫約 2.5 秒，伺服器從動畫播完才開始算
    this.turnDeadline = Date.now() + (this.firstDraw ? 2500 : 0) + limit * 1000;
    this.turnSecondsLeft = limit;
    clearInterval(this.turnTimer);
    this.turnTimer = setInterval(() => this.tickTurnClock(cur.connectionId === s.myConnectionId), 250);
  }

  private tickTurnClock(myTurn: boolean): void {
    const left = Math.max(0, Math.ceil((this.turnDeadline - Date.now()) / 1000));
    const limit = this.state?.turnLimitSeconds ?? left;
    const shown = Math.min(left, limit);
    if (shown !== this.turnSecondsLeft) {
      this.turnSecondsLeft = shown;
      // 最後幾秒每秒響一聲，只提醒輪到我的時候
      if (myTurn && shown > 0 && shown <= GameBoardComponent.WARN_TICK_SECONDS && !this.firstDraw) this.sound.play('tick');
    }
    if (left === 0) clearInterval(this.turnTimer);   // 歸零後等伺服器判定
  }

  private stopTurnClock(): void {
    clearInterval(this.turnTimer);
    this.turnKey = '';
    this.turnSecondsLeft = null;
  }

  /** 該玩家這一步剩餘秒數（只在輪到他、且動畫結束後顯示）。 */
  countdownOf(player: PlayerInfo | null): number | null {
    const s = this.state;
    if (!s || !player || this.firstDraw || this.turnSecondsLeft === null) return null;
    return s.currentTurnConnectionId === player.connectionId ? this.turnSecondsLeft : null;
  }

  /** 人物卡旁的「先攻／後攻」標籤（動畫期間才有）。 */
  orderOf(side: 'top' | 'bottom'): '' | '先攻' | '後攻' {
    const d = this.firstDraw;
    if (!d) return '';
    return (side === 'top') === d.topFirst ? '先攻' : '後攻';
  }

  get canMoveNow(): boolean {
    return !this.ultimate && !this.skillBusy && !this.firstDrawRunning && !!this.state && this.state.isMyTurn && this.state.status === GameStatus.InProgress;
  }

  /** 正被將軍的一方：下一手方。 */
  get checkedColor(): PieceColor | null {
    const s = this.state;
    if (!s?.inCheck) return null;
    return s.players.find(p => p.connectionId === s.currentTurnConnectionId)?.color ?? null;
  }

  onXiangqiMove(m: BoardMove): void {
    this.signalr.movePiece(m.fromRow, m.fromCol, m.toRow, m.toCol);
  }

  get rows(): number[] { return [0, 1, 2, 3]; }
  get cols(): number[] { return [0, 1, 2, 3, 4, 5, 6, 7]; }

  /** 輪到對手時棋盤半透明遮罩（觀戰時不遮）。 */
  get isOpponentTurn(): boolean {
    return !!this.state && !this.state.isSpectator && this.state.status === GameStatus.InProgress && !this.state.isMyTurn;
  }

  getCapturedLabel(pieceType: string, pieceColor: string): string {
    return PIECE_LABELS[pieceColor]?.[pieceType] ?? pieceType;
  }

  isSelected(row: number, col: number): boolean {
    return this.selectedRow === row && this.selectedCol === col;
  }

  // ── 拖曳輔助 ─────────────────────────────────────────────

  isDraggable(row: number, col: number): boolean {
    const s = this.state;
    if (!s || !s.isMyTurn || s.status !== GameStatus.InProgress || this.firstDrawRunning || this.skill.targeting || this.skillBusy) return false;
    const cell = s.board[row][col];
    return !cell.isEmpty && !cell.isFaceDown && cell.pieceColor === s.myColor;
  }

  isDragSource(row: number, col: number): boolean {
    return this.dragRow === row && this.dragCol === col;
  }

  isDragTarget(row: number, col: number): boolean {
    return this.dragOverRow === row && this.dragOverCol === col;
  }

  isMoveDest(row: number, col: number): boolean {
    return this.moveAnim?.toRow === row && this.moveAnim?.toCol === col;
  }

  isMoveSource(row: number, col: number): boolean {
    return this.moveAnim?.fromRow === row && this.moveAnim?.fromCol === col;
  }

  isFlipAnim(row: number, col: number): boolean {
    return this.flipAnimPos?.row === row && this.flipAnimPos?.col === col;
  }

  /** 目的格的棋子從來源格滑入：起點偏移（格子間距 1px）。 */
  moveOffset(axis: 'x' | 'y'): string {
    const m = this.moveAnim;
    if (!m) return '0px';
    const d = axis === 'x' ? m.fromCol - m.toCol : m.fromRow - m.toRow;
    return `${d * (this.cellSize + 1)}px`;
  }

  isCaptureAnim(row: number, col: number): boolean {
    return this.captureAnimPos?.row === row && this.captureAnimPos?.col === col;
  }

  // ── 拖曳事件 ─────────────────────────────────────────────

  onDragStart(e: DragEvent, row: number, col: number): void {
    this.dragRow = row;
    this.dragCol = col;
    this.selectedRow = row;
    this.selectedCol = col;
    e.dataTransfer?.setData('text', `${row},${col}`);
    if (e.dataTransfer) e.dataTransfer.effectAllowed = 'move';
  }

  onDragOver(e: DragEvent, row: number, col: number): void {
    e.preventDefault();
    if (e.dataTransfer) e.dataTransfer.dropEffect = 'move';
    this.dragOverRow = row;
    this.dragOverCol = col;
  }

  onDragLeave(_e: DragEvent, row: number, col: number): void {
    if (this.dragOverRow === row && this.dragOverCol === col) {
      this.dragOverRow = -1;
      this.dragOverCol = -1;
    }
  }

  onDragEnd(): void {
    this.dragRow = -1;
    this.dragCol = -1;
    this.dragOverRow = -1;
    this.dragOverCol = -1;
  }

  onDrop(e: DragEvent, row: number, col: number): void {
    e.preventDefault();
    this.dragOverRow = -1;
    this.dragOverCol = -1;
    const fromRow = this.dragRow;
    const fromCol = this.dragCol;
    this.dragRow = -1;
    this.dragCol = -1;
    this.selectedRow = -1;
    this.selectedCol = -1;
    if (this.ultimate || fromRow < 0 || (fromRow === row && fromCol === col)) return;
    this.signalr.movePiece(fromRow, fromCol, row, col);
  }

  // ── 點擊事件 ─────────────────────────────────────────────

  private lastTouchTapAt = 0;

  /** 格子的 click 事件：觸控點擊已由 touchend 處理過，瀏覽器補送的 click 要略過。 */
  onCellClickEvent(row: number, col: number): void {
    if (Date.now() - this.lastTouchTapAt < 600) return;
    this.onCellClick(row, col);
  }

  onCellClick(row: number, col: number): void {
    // 選絕技目標時，點擊用來選目標，不翻牌也不走子
    if (this.skillBusy) return;
    if (this.skill.handleCell(row, col)) return;
    const state = this.state;
    // 大絕招演出中棋步尚未送達，盤面與輪次還是舊的，不接受操作
    if (this.ultimate || this.firstDrawRunning || !state || !state.isMyTurn || state.status !== GameStatus.InProgress) return;

    const cell = state.board[row][col];

    if (this.selectedRow >= 0) {
      if (this.selectedRow === row && this.selectedCol === col) {
        this.selectedRow = -1;
        this.selectedCol = -1;
        return;
      }
      this.signalr.movePiece(this.selectedRow, this.selectedCol, row, col);
      this.selectedRow = -1;
      this.selectedCol = -1;
      return;
    }

    if (!cell.isEmpty && cell.isFaceDown) {
      this.signalr.flipCard(row, col);
      return;
    }

    if (!cell.isEmpty && !cell.isFaceDown && cell.pieceColor === state.myColor) {
      this.selectedRow = row;
      this.selectedCol = col;
    }
  }

  // ── 協議和局 ─────────────────────────────────────────────

  proposeDraw(): void {
    this.drawPending = true;
    this.signalr.proposeDraw();
  }

  acceptDraw(): void {
    this.drawProposed = false;
    this.signalr.respondDraw(true);
  }

  declineDraw(): void {
    this.drawProposed = false;
    this.signalr.respondDraw(false);
  }

  get isTournament(): boolean { return !!this.state?.tournamentId; }

  /** 爭霸賽：和局重新再戰／抽籤（條件由伺服器檢查）。 */
  requestTournamentDraw(): void {
    this.tournamentDraw = null;
    this.signalr.tournamentDraw().catch(() => { /* 連線中斷時忽略 */ });
  }

  private goToBracket(id: string): void {
    if (this.leaving) return;
    this.leaving = true;
    clearInterval(this.autoCloseTimer);
    // 取代目前這筆紀錄，「上一頁」才不會又回到打完的棋局
    this.router.navigate(['/tournament', id], { replaceUrl: true });
  }

  async backToLobby(): Promise<void> {
    const tid = this.state?.tournamentId;
    if (tid) {
      // 對局已結束：回到對戰表；進行中離開（真人判投降淘汰、AI 觀戰結束賽事）則關閉爭霸賽分頁或回大廳
      if (this.state?.status === GameStatus.Finished) { this.goToBracket(tid); return; }
      if (!(await this.confirmLeave())) return;
      await this.signalr.leaveTournament(tid).catch(() => { /* 連線中斷時忽略 */ });
      if (isTournamentTab()) closeTabOrGoLobby(this.router);
      else this.router.navigate(['/lobby']);
      return;
    }
    // 由場地總覽另開的分頁：直接關閉（總覽頁仍開著）；無法關閉時才回大廳。進行中的對局由 confirmLeave() 處理
    if (this.venueTab) {
      if (!(await this.confirmLeave())) return;
      clearInterval(this.autoCloseTimer);
      closeTabOrGoLobby(this.router);
      return;
    }
    this.router.navigate(['/lobby']);
  }

  // ── 絕技（絕技暗棋） ─────────────────────────────────────

  /** 絕技詳情視窗。 */
  skillDetailOpen = false;

  /** 角色絕技演出橫幅（約 1.2 秒）。 */
  skillBanner: { key: number; name: string; text: string; character: CharacterInfo | null; color: string; mine: boolean; countered: boolean } | null = null;
  private skillBannerTimer?: ReturnType<typeof setTimeout>;

  /** 點人物卡查看那位真人的絕技（對手；觀戰時雙方都可以）。null＝視窗沒開。 */
  seatSkill: SkillSeatDto | null = null;

  /** 這張人物卡有沒有可以查看的絕技：只有真人座位有；自己的用絕技列的「詳情」。 */
  skillSeatOf(player: PlayerInfo | null): SkillSeatDto | null {
    if (!player || this.state?.variant !== 'DarkSkill') return null;
    if (player.connectionId === this.signalr.connectionId) return null;
    return this.state.skillSeats.find(s => s.connectionId === player.connectionId && !!s.name) ?? null;
  }

  get seatSkillOwner(): string {
    return this.content?.characters.find(c => c.id === this.seatSkill?.characterId)?.name ?? '';
  }

  /** 以目前狀態為準：視窗開著時對方發動了，文字跟著變。 */
  get seatSkillUsed(): boolean {
    return !!this.state?.skillSeats.find(s => s.connectionId === this.seatSkill?.connectionId)?.used;
  }

  openSeatSkill(player: PlayerInfo | null): void {
    const seat = this.skillSeatOf(player);
    if (seat) this.seatSkill = seat;
  }

  /** 只有絕技暗棋中擁有絕技的真人玩家（非觀戰）才顯示絕技列。 */
  get showSkillBar(): boolean {
    return !!this.state && this.state.variant === 'DarkSkill' && !this.state.isSpectator && this.skill.hasSkill;
  }

  get skillHintText(): string {
    const v = this.skill.view;
    const need = v?.targetCount ?? 0;
    // 兩階段（蕭峰）：先選敵子，再選要挪到的空格
    if (v?.next) return this.skill.picked.length === 0
      ? '請點選要挪動的敵子（亮青色閃爍）'
      : '再點選要挪到的空格（亮青色閃爍）';
    return `請點選亮青色閃爍的目標（${this.skill.picked.length}／${need}），選滿後自動發動`;
  }

  /** 已發動、這一手有新增走法或額外一步時，絕技列顯示的提示。 */
  get skillModeText(): string {
    switch (this.skill.mode) {
      case 'SecondFlip': return '可以再翻一枚暗子，或按「略過」';
      case 'BonusMove':  return '同一枚棋子可再走一步（亮青色位置），或按「略過」';
      default:           return '這一手有新增走法：點亮青色閃爍的棋子，再點落點';
    }
  }

  /** 棋盤上要用亮青色標出的「新增走法」：沒選棋子時標起點，選了棋子後標它的落點。 */
  extraHint(row: number, col: number): boolean {
    if (!this.skill.mode || this.skill.mode === 'SecondFlip' || !this.state?.isMyTurn) return false;
    return this.selectedRow >= 0
      ? this.skill.isExtraDest(row, col, this.selectedRow, this.selectedCol)
      : this.skill.hasExtraFrom(row, col);
  }

  get skillStatusText(): string {
    if (this.skill.canActivate && !this.state?.isMyTurn) return '輪到你時可以發動';
    return this.skill.statusText;
  }

  /** 剛發動的絕技：標籤（盾 3、封、爆、偷看）要等流星打到棋子才顯示，格子先記在這裡。 */
  private pendingMarks = new Set<string>();
  private markTimers: ReturnType<typeof setTimeout>[] = [];

  effectAt(row: number, col: number): SkillEffectDto | null {
    if (this.pendingMarks.has(`${row},${col}`)) return null;
    const own = this.state?.skillEffects.find(e => e.row === row && e.col === col);
    if (own) return own;
    // 佛門止戈是全場效果：所有棋子都標「封 N」
    const truce = this.state?.skillEffects.find(e => e.kind === 'Truce');
    if (truce && this.state && !this.state.board[row][col].isEmpty) return { ...truce, row, col };
    return null;
  }

  peekAt(row: number, col: number): PeekedPieceDto | null {
    if (this.pendingMarks.has(`${row},${col}`)) return null;
    return this.skill.peeked.get(`${row},${col}`) ?? null;
  }

  private clearSkillMarks(): void {
    this.markTimers.forEach(clearTimeout);
    this.markTimers = [];
    this.pendingMarks.clear();
    this.skillBusy = false;
    this.swapAnimCells = [];
  }

  private onSkillUsed(d: SkillUsedDto): void {
    const character = this.content?.characters.find(c => c.id === d.characterId) ?? null;
    this.skillBanner = {
      key: Date.now(), name: d.name, text: d.text.replace(/^[^：]*：/, ''), character, color: character?.color ?? '#d4a017',
      mine: d.connectionId === this.signalr.connectionId,
      countered: !!d.countered,
    };
    clearTimeout(this.skillBannerTimer);
    // 橫幅停 4 秒（與 scss 的 skill-banner 動畫一致）；出現滿 2 秒就從橫幅射出流星，
    // 標籤（盾 3 等）要等流星打到棋子才浮現
    this.skillBannerTimer = setTimeout(() => this.skillBanner = null, 4000);
    this.clearSkillMarks();
    d.cells.forEach(c => this.pendingMarks.add(`${c.row},${c.col}`));
    this.markTimers.push(setTimeout(() => this.launchMeteors(d.cells, character?.color ?? '#ffd54a'),
      GameBoardComponent.METEOR_AT_MS));
    d.cells.forEach((c, i) => this.markTimers.push(setTimeout(
      () => this.pendingMarks.delete(`${c.row},${c.col}`),
      GameBoardComponent.METEOR_AT_MS + GameBoardComponent.METEOR_FLIGHT_MS + i * 180)));
    this.sound.play(d.countered ? 'countered' : 'skill');

    // 換位類絕技：流星打到前盤面還是舊的，這段時間不接受操作；換位發生時兩枚棋子播彈跳動畫
    if (d.swapped) {
      this.skillBusy = true;
      this.markTimers.push(setTimeout(() => {
        this.swapAnimCells = d.cells.map(c => `${c.row},${c.col}`);
        this.skillBusy = false;
        this.markTimers.push(setTimeout(() => this.swapAnimCells = [], 700));
      }, SKILL_IMPACT_MS));
    }
  }

  /** 換位演出期間（等流星打到）：盤面尚未更新，不接受操作。 */
  skillBusy = false;
  /** 剛換位的兩格，播彈跳動畫。 */
  swapAnimCells: string[] = [];
  isSwapAnim(row: number, col: number): boolean { return this.swapAnimCells.includes(`${row},${col}`); }

  /** 流星：從橫幅所在處飛向每個目標格，落點有一圈擴散的光環；多個目標依序錯開射出。 */
  meteors: { key: number; x0: number; y0: number; dx: number; dy: number; ang: number; len: number; delay: number; color: string }[] = [];
  private meteorTimer?: ReturnType<typeof setTimeout>;
  /** 橫幅出現後多久射出流星、流星飛行時間（與 scss 的 meteor-fly 0.55 秒一致）。 */
  private static readonly METEOR_AT_MS = SKILL_METEOR_AT_MS;
  private static readonly METEOR_FLIGHT_MS = SKILL_METEOR_FLIGHT_MS;
  trackMeteor = (_: number, m: { key: number }) => m.key;

  private launchMeteors(cells: { row: number; col: number }[], color: string): void {
    const banner = document.querySelector('.skill-banner')?.getBoundingClientRect();
    if (!banner || cells.length === 0) return;
    const x0 = banner.left + banner.width * 0.6;
    const y0 = banner.top + banner.height / 2;
    const list: typeof this.meteors = [];
    cells.forEach((c, i) => {
      const el = document.querySelector(`.board-cell[data-row="${c.row}"][data-col="${c.col}"]`);
      const r = el?.getBoundingClientRect();
      if (!r) return;
      const dx = r.left + r.width / 2 - x0;
      const dy = r.top + r.height / 2 - y0;
      list.push({ key: Date.now() + i, x0, y0, dx, dy, ang: Math.atan2(dy, dx) * 180 / Math.PI,
        len: Math.min(220, Math.hypot(dx, dy) * 0.6), delay: i * 0.18, color });
    });
    this.meteors = list;
    clearTimeout(this.meteorTimer);
    this.meteorTimer = setTimeout(() => this.meteors = [], 1800);
  }

  @HostListener('document:keydown.escape')
  onSkillEscape(): void { this.skillDetailOpen = false; }

  get quickChats(): string[] { return this.content?.quickChats ?? []; }

  /** 只有對戰中的真人玩家（非觀戰）可以送罐頭訊息。 */
  get canQuickChat(): boolean {
    return !!this.state && !this.state.isSpectator && this.state.status === GameStatus.InProgress
      && this.quickChats.length > 0;
  }

  sendQuickChat(index: number): void {
    this.quickChatOpen = false;
    this.quickChatCooling = true;
    this.signalr.sendQuickChat(index).catch(() => { /* 連線中斷時忽略 */ });
    clearTimeout(this.quickChatTimer);
    this.quickChatTimer = setTimeout(() => this.quickChatCooling = false, 3000);
  }

  /** 點清單以外的地方就收起罐頭訊息清單。 */
  @HostListener('document:click')
  closeQuickChat(): void { this.quickChatOpen = false; }

  /** 最晚在「現在＋ms」顯示結算畫面（多次呼叫取最晚者，但不超過分出勝負後 6 秒）；將死局另加停留時間。 */
  private scheduleGameOverReveal(ms: number): void {
    if (this.gameOverShown) return;
    const now = Date.now();
    const cap = (this.gameOverAt || now) + GameBoardComponent.REVEAL_MAX_MS + this.revealHold;
    this.revealAt = Math.min(Math.max(this.revealAt, now + ms + this.revealHold), cap);
    if (!this.gameOverMsg) return;   // 台詞比 GameOver 先到：先記下時間，等 GameOver 再排程
    clearTimeout(this.revealTimer);
    this.revealTimer = setTimeout(() => {
      this.gameOverShown = true;
      this.music.stop();   // 結算畫面出現後場地的背景音樂就結束了（勝負音效不受影響）
      this.playResultSound();
      this.startAutoClose();
    }, Math.max(0, this.revealAt - now));
  }

  /** 勝負音效與結算畫面同時出現；和局不播。 */
  private playResultSound(): void {
    if (this.gameOverType !== 'draw') this.music.duck(2500);
    if (this.gameOverType === 'win') this.sound.play('victory');
    else if (this.gameOverType === 'lose') this.sound.play('defeat');
  }

  /** 結算畫面倒數：場地分頁時間到自動關閉；輸家的上訴按鈕也只在倒數內有效。 */
  private startAutoClose(): void {
    if (this.autoCloseTimer || this.appealPending || this.appealRequested || this.appealDeclined) return;
    this.appealSeconds = GameBoardComponent.AUTO_CLOSE_SECONDS;
    if (this.venueTab) this.autoCloseSeconds = this.appealSeconds;
    this.autoCloseTimer = setInterval(() => {
      this.appealSeconds--;
      if (this.venueTab) this.autoCloseSeconds = this.appealSeconds;
      if (this.appealSeconds > 0) return;
      this.stopCountdown();
      if (this.venueTab) closeTabOrGoLobby(this.router);
    }, 1000);
  }

  private stopCountdown(): void {
    clearInterval(this.autoCloseTimer);
    this.autoCloseTimer = undefined;
    if (!this.appealPending && !this.appealRequested) this.appealSeconds = 0;
    this.autoCloseSeconds = 0;
  }

  /** 輸了且對手是（還在場的）對手，倒數內可以上訴。 */
  get canAppeal(): boolean {
    return this.gameOverType === 'lose' && !this.isSpectator && !this.state?.tournamentId && this.appealSeconds > 0
      && !this.appealPending && !this.appealDeclined;
  }

  appeal(): void {
    this.signalr.requestAppeal().catch(() => { /* 連線中斷時忽略 */ });
  }

  respondAppeal(accept: boolean): void {
    this.appealRequested = false;
    this.signalr.respondAppeal(accept).catch(() => { /* 連線中斷時忽略 */ });
  }

  /** 上訴成立：清掉上一局的結算與對局殘留，等待隨後的 GameStart 載入新盤面。 */
  private resetForRematch(): void {
    this.stopCountdown();
    clearTimeout(this.revealTimer);
    this.gameOverMsg = ''; this.gameOverType = ''; this.gameOverReason = '';
    this.gameOverShown = false; this.gameOverAt = 0; this.revealAt = 0; this.revealHold = 0;
    this.endLines = [];
    this.appealSeconds = 0;
    this.appealPending = this.appealRequested = this.appealDeclined = false;
    this.capturedByMe = []; this.capturedByOpponent = [];
    this.skillDetailOpen = false; this.seatSkill = null; this.skillBanner = null; clearTimeout(this.skillBannerTimer); this.meteors = []; this.clearSkillMarks();   // 上一局的絕技紀錄
    clearTimeout(this.ultimateBubble?.timer);
    this.bubbles = {}; this.surrender = null; this.ultimate = null; this.ultimateSpeaker = null; this.shake = false;
    this.moveAnim = null; this.flipAnimPos = null; this.captureAnimPos = null;
    this.canProposeDraw = false; this.drawPending = false; this.drawProposed = false;
    this.tournamentDraw = null;
    this.tournamentDecision = '';
    this.selectedRow = this.selectedCol = -1;
    this.moveListOpen = false;
    this.stopTurnClock();
    this.firstDrawKey = '';
    clearTimeout(this.firstDrawTimer);
    this.firstDraw = null;
    this.showVenueIntro = true;
    clearTimeout(this.introTimer);
    this.introTimer = setTimeout(() => this.showVenueIntro = false, 3200);
  }

  /** 投降：以模態視窗確認，留在對局頁看結算。 */
  async resign(): Promise<void> {
    const ok = await this.confirmDialog.ask({
      title: '投降',
      message: this.isTournament ? '確定要投降嗎？投降即被淘汰，整個賽事就此結束。' : '確定要投降嗎？此局將判你落敗。',
      okText: '投降', cancelText: '繼續對局', danger: true,
    });
    if (ok && this.state?.status === GameStatus.InProgress) this.signalr.leaveMatch();
  }

  /**
   * 離開對局頁前（含瀏覽器「上一頁」）呼叫：進行中的對局離開即判投降，以模態視窗確認；
   * 觀戰者離開則通知伺服器，沒人觀看的 AI 對局會結束並釋出場地。
   * 路由的 canDeactivate 可直接等待回傳的 Promise。
   */
  async confirmLeave(): Promise<boolean> {
    const s = this.state;
    if (this.leaving || !s || s.status !== GameStatus.InProgress) return true;
    if (!s.isSpectator) {
      const ok = await this.confirmDialog.ask({
        title: '離開對局',
        message: s.tournamentId ? '對局進行中，離開將判你投降並被淘汰，賽事結束。確定要離開嗎？' : '對局進行中，離開將判你投降。確定要離開嗎？',
        okText: '離開', cancelText: '留下', danger: true,
      });
      if (!ok) return false;
    }
    this.leaving = true;
    this.signalr.leaveMatch();
    return true;
  }

  private exitToLobby(notice: string): void {
    this.leaving = true;
    // 爭霸賽的對局已不在（例如結束後重新整理）：回對戰表，由賽事頁決定顯示最終結果或回大廳
    const tid = this.signalr.tournamentSessionId;
    if (tid) { this.router.navigate(['/tournament', tid], { replaceUrl: true }); return; }
    this.router.navigate(['/lobby'], { state: { notice } });
  }

  // ── 自動縮放 ─────────────────────────────────────────────

  private computeCellSize(): void {
    // 窄螢幕（手機直向）縮小棋盤外圍留白，對應 scss 的 .board-wrapper padding
    // 手機上 innerWidth 可能因頁面縮放而大於實際版面寬度，取較小者才不會把棋盤算得太寬
    const vw = Math.min(window.innerWidth, document.documentElement.clientWidth || window.innerWidth);
    const vh = Math.min(window.innerHeight, document.documentElement.clientHeight || window.innerHeight);
    const padX = vw < NARROW_SCREEN ? 2 : 16;   // 左右留白（傾斜後棋盤上緣較窄，手機上兩側可貼近邊緣）
    const padY = vw < NARROW_SCREEN ? 6 : 16;
    // 橫向佔用：wrapper padding(2×pad) + board border(8) + board padding(2) + gap×7(7)
    // 縱向佔用：header(≈52) + wrapper padding(2×pad) + board border(8) + board padding(2) + gap×3(3) + 吃子清單(標題列＋棋子 ≈60)
    //          + 上下人物面板(2×62) + 面板間距(2×8) + 場地卡片(≈64＋間距 8)
    if (this.isXiangqi) {
      // 9 欄 10 列、外框 8px；高度不足時隱藏場地卡片（見 scss），多留給棋盤
      const compact = vh < XIANGQI_COMPACT_HEIGHT;
      const used = 2 * padY + (compact ? 262 : 334);
      const size = Math.min(Math.floor((vw - 2 * padX - 12) / 9), Math.floor((vh - used) / 10));
      this.cellSize = Math.min(Math.max(size, 26), 64);
      return;
    }
    const hUsed = 2 * padX + 17;
    const vUsed = 2 * padY + 337;
    const byW = Math.floor((vw - hUsed) / 8);
    const byH = Math.floor((vh - vUsed) / 4);
    // 下限 30：最窄的手機（約 320px 寬）也能放下 8 欄而不被裁切
    this.cellSize = Math.min(Math.max(Math.min(byW, byH), 30), 78);
  }

  // ── 觸控拖曳輔助 ─────────────────────────────────────────

  isTouchDragSource(row: number, col: number): boolean {
    return this.touchDragging && this.touchStartRow === row && this.touchStartCol === col;
  }

  // ── 觸控事件 ─────────────────────────────────────────────

  onTouchStart(e: TouchEvent, row: number, col: number): void {
    if (e.touches.length !== 1) return;
    const t = e.touches[0];
    this.touchStartRow = row;
    this.touchStartCol = col;
    this.touchOriginX  = t.clientX;
    this.touchOriginY  = t.clientY;
    this.touchMoved    = false;
    this.touchDragging = false;

    // 預載幽靈資料
    const cell = this.state?.board[row][col];
    this.ghostFaceDown = cell?.isFaceDown ?? false;
    this.ghostColor    = cell?.pieceColor ?? '';
    this.ghostLabel    = this.ghostFaceDown
      ? '？'
      : (PIECE_LABELS[this.ghostColor]?.[cell?.pieceType ?? ''] ?? '');
  }

  onTouchMove(e: TouchEvent): void {
    if (e.touches.length !== 1 || this.touchStartRow < 0) return;
    const t = e.touches[0];
    const dx = t.clientX - this.touchOriginX;
    const dy = t.clientY - this.touchOriginY;

    if (!this.touchMoved && Math.sqrt(dx * dx + dy * dy) >= 8) {
      this.touchMoved    = true;
      this.touchDragging = true;
      this.dragRow       = this.touchStartRow;
      this.dragCol       = this.touchStartCol;
      this.selectedRow   = this.touchStartRow;
      this.selectedCol   = this.touchStartCol;
    }

    if (this.touchDragging) {
      e.preventDefault();  // 阻擋頁面捲動（需 non-passive listener）
      this.ghostX = t.clientX;
      this.ghostY = t.clientY;

      // 找出手指下方的格子
      const target = document.elementFromPoint(t.clientX, t.clientY)?.closest('[data-row]');
      if (target) {
        const r = parseInt(target.getAttribute('data-row') ?? '-1', 10);
        const c = parseInt(target.getAttribute('data-col') ?? '-1', 10);
        this.dragOverRow = (r >= 0) ? r : -1;
        this.dragOverCol = (c >= 0) ? c : -1;
      } else {
        this.dragOverRow = this.dragOverCol = -1;
      }
    }
  }

  onTouchEnd(_e: TouchEvent): void {
    const fromRow = this.touchStartRow;
    const fromCol = this.touchStartCol;
    const toRow   = this.dragOverRow;
    const toCol   = this.dragOverCol;
    const wasDrag = this.touchDragging;

    // 清除觸控狀態
    this.touchDragging = false;
    this.touchMoved    = false;
    this.touchStartRow = this.touchStartCol = -1;
    this.dragRow = this.dragCol = -1;
    this.dragOverRow = this.dragOverCol = -1;
    this.selectedRow = this.selectedCol = -1;
    this.ghostLabel  = '';

    if (!wasDrag) {
      // 視為點擊；瀏覽器隨後還會補送一個 click，記下時間讓它略過，否則同一下會處理兩次（選目標又取消選取）
      this.lastTouchTapAt = Date.now();
      this.onCellClick(fromRow, fromCol);
    } else if (!this.ultimate && toRow >= 0 && !(toRow === fromRow && toCol === fromCol)) {
      this.signalr.movePiece(fromRow, fromCol, toRow, toCol);
    }
  }

  private showError(msg: string, duration = 3000): void {
    this.errorMsg = msg;
    clearTimeout(this.errorTimer);
    if (duration > 0)
      this.errorTimer = setTimeout(() => this.errorMsg = '', duration);
  }
}
