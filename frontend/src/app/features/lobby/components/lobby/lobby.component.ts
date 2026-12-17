import { Component, ElementRef, HostListener, OnInit, OnDestroy } from '@angular/core';
import { Router, ActivatedRoute } from '@angular/router';
import { Subscription, interval } from 'rxjs';
import * as QRCode from 'qrcode';
import { SignalrService } from '../../../../core/services/signalr.service';
import { ContentService } from '../../../../core/services/content.service';
import { ShareUrlService } from '../../../../core/services/share-url.service';
import { copyText } from '../../../../core/copy-text';
import {
  CharacterInfo, DIFFICULTIES, DIFFICULTY_LABEL, Difficulty, MatchSeat, SeatInfo, SeatType, VenueInfo, VenueState, VenueStatus,
  WuxiaContent
} from '../../../../models/content.model';
import { GameVariant, VARIANT_LABEL } from '../../../../models/enums';
import { basePrefix } from '../../../../core/base-path';
import { TOURNAMENT_TAB, VENUE_TAB_PREFIX, closeTabOrGoLobby, isApp, openInNamedTab } from '../../../../core/venue-tab';

/**
 * 大廳有兩種模式：
 * - overview（/lobby）：12 個場地的即時總覽，點場地另開瀏覽器視窗。
 * - setup（/lobby/venue/:venueId）：該場地的玩家設定。step：seatA / seatB 設定兩位玩家 → 建立對局；
 *   join：加入別人等候中的對局；watch：觀看進行中的對局；venue：場地無法使用（顯示訊息與關閉鈕）。
 */
type Step = 'venue' | 'seatA' | 'seatB' | 'join' | 'watch';
type Mode = 'overview' | 'setup';

interface SeatSetup {
  type: SeatType | null;   // null＝尚未選擇
  characterId: string;     // AI 可為 RANDOM；'' ＝尚未選擇
  difficulty: Difficulty | null;
}

const RANDOM = 'random';

@Component({
  selector: 'app-lobby',
  standalone: false,
  templateUrl: './lobby.component.html',
  styleUrls: ['./lobby.component.scss'],
})
export class LobbyComponent implements OnInit, OnDestroy {
  readonly RANDOM = RANDOM;
  readonly seatNames = ['玩家A', '玩家B'];
  readonly difficulties: { id: Difficulty; label: string }[] =
    DIFFICULTIES.map(id => ({ id, label: DIFFICULTY_LABEL[id] }));

  content: WuxiaContent | null = null;
  mode: Mode = 'overview';
  step: Step = 'venue';
  venue: VenueInfo | null = null;
  venueStatus: Record<string, VenueStatus> = {};

  seats: SeatSetup[] = [
    { type: null, characterId: '', difficulty: null },
    { type: null, characterId: '', difficulty: null },
  ];
  joinCharacterId: string | null = null;
  /** 開新局時選擇的棋種。 */
  variant: GameVariant | null = null;
  readonly variantLabels = VARIANT_LABEL;
  readonly variants: { id: GameVariant; label: string }[] =
    (['Dark', 'DarkSkill', 'Xiangqi'] as GameVariant[]).map(id => ({ id, label: VARIANT_LABEL[id] }));

  // 大廳 QR Code（給其他裝置掃描進入）；電腦有多個網路時可切換網址
  lobbyUrl = '';
  lobbyQrUrl = '';
  qrModalOpen = false;   // 大廳 QR Code 放大視窗
  shareCandidates: string[] = [];
  shareOrigin = location.origin + basePrefix();
  /** 手機 App 沒有連上任何區域網路：沒有可以給別人的網址。 */
  noLan = false;

  waitingVenue: VenueInfo | null = null;
  joinUrl = '';
  qrDataUrl = '';
  copied = false;
  copyFailed = false;
  errorMsg = '';

  // setup 模式要設定的場地，載入完成後套用
  // 總覽頁按下按鈕時看到的場地狀態（?expect=），用來發現狀態已過時
  private expectedState: VenueState | null = null;
  private pendingVenueId: string | null = null;
  private statusLoaded = false;
  // 已送出建立／加入對局，等待伺服器回應（期間場地狀態變動是自己造成的）
  private submitting = false;
  private subs = new Subscription();

  constructor(
    private signalr: SignalrService,
    private contentService: ContentService,
    private shareUrl: ShareUrlService,
    private router: Router,
    private route: ActivatedRoute,
    private host: ElementRef<HTMLElement>,
  ) {}

  ngOnInit(): void {
    // 從對局頁被迫返回時帶來的說明（例如對局已結束、無法重連）
    const notice = history.state?.notice;
    if (typeof notice === 'string') this.errorMsg = notice;

    // 舊版邀請連結（/lobby?venue=）改導向場地設定頁
    const legacyVenue = this.route.snapshot.queryParams['venue'];
    if (legacyVenue) {
      this.router.navigate(['/lobby/venue', legacyVenue], { replaceUrl: true });
      return;
    }

    this.pendingVenueId = this.route.snapshot.paramMap.get('venueId');
    this.expectedState = this.route.snapshot.queryParams['expect'] ?? null;
    // 用過即清除，重新整理此頁時不會再拿舊狀態比對
    if (this.expectedState)
      this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
    if (this.pendingVenueId) this.mode = 'setup';
    else document.title = '棋盤論劍闖江湖';

    this.subs.add(this.contentService.content$.subscribe({
      next: c => {
        this.content = c;
        if (!this.character(this.joinCharacterId)) this.joinCharacterId = this.firstCharacterId;
        this.applyPendingVenue();
      },
      error: () => this.errorMsg = '無法載入人物與場地資料',
    }));
    this.loadShareUrls();
    // 手機上開關熱點或切換 Wi-Fi 不一定會觸發任何事件，定時重查
    if (this.inApp) this.subs.add(interval(5000).subscribe(() => this.loadShareUrls()));
    this.subs.add(this.signalr.onWaitingForOpponent$.subscribe(({ venueId }) => this.showWaiting(venueId)));
    this.subs.add(this.signalr.onGameStart$.subscribe(dto => this.router.navigate(['/game', dto.roomId])));
    this.subs.add(this.signalr.onError$.subscribe(({ message }) => {
      this.errorMsg = message;
      this.waitingVenue = null;
      this.submitting = false;
      if (this.step === 'watch') this.step = 'venue';
    }));
    this.subs.add(this.signalr.onVenuesUpdated$.subscribe(list => this.applyVenueStatus(list)));

    this.signalr.ready
      .then(() => this.signalr.getVenueStatuses())
      .then(list => {
        this.applyVenueStatus(list);
        this.statusLoaded = true;
        this.applyPendingVenue();
      })
      .catch(() => this.errorMsg = '無法連線到伺服器');
  }

  ngOnDestroy(): void { this.subs.unsubscribe(); }

  // ── 共用 ─────────────────────────────────────────────────

  character(id: string | null | undefined): CharacterInfo | null {
    return ContentService.findCharacter(this.content, id);
  }

  difficultyLabel(d: Difficulty | null | undefined): string {
    return d ? DIFFICULTY_LABEL[d] : '';
  }

  /** 場地背景圖加上暗色遮罩，讓上面的文字清楚可讀。 */
  venueImage(v: VenueInfo, shade = 0.6): string | null {
    return v.background
      ? `linear-gradient(rgba(0,0,0,${shade}), rgba(0,0,0,${shade})), url("${v.background}")`
      : null;
  }

  // ── ① 場地 ───────────────────────────────────────────────

  venueState(id: string): VenueState {
    return this.venueStatus[id]?.state ?? 'Empty';
  }

  venueStateText(id: string): string {
    switch (this.venueState(id)) {
      case 'Waiting': return '等待對手';
      case 'Playing': return '對戰中';
      default:        return '空戰場';
    }
  }

  /** 總覽頁場地右側按鈕的文字。 */
  venueActionText(id: string): string {
    switch (this.venueState(id)) {
      case 'Waiting': return '加入戰局';
      case 'Playing': return '觀戰';
      default:        return '開新局';
    }
  }

  /** 場地卡片上要列出的已入座玩家（等待中的空位不列，改顯示「等待挑戰者」）。 */
  seatedOf(id: string): SeatInfo[] {
    return (this.venueStatus[id]?.seats ?? []).filter(s => !s.isPending);
  }

  /** 玩家身分：（AI·大師兄）或（真人玩家）。 */
  seatKindText(s: SeatInfo): string {
    return s.isAi ? `（AI·${this.difficultyLabel(s.difficulty)}）` : '（真人玩家）';
  }

  seatText(s: SeatInfo): string {
    if (s.isPending) return '？';
    const name = this.character(s.characterId)?.name ?? '無名氏';
    return s.isAi ? `${name}（AI·${this.difficultyLabel(s.difficulty)}）` : name;
  }

  /** 有對局的場地正在下哪一種棋。 */
  venueVariantText(id: string): string {
    const status = this.venueStatus[id];
    return status && status.state !== 'Empty' ? VARIANT_LABEL[status.variant] : '';
  }

  venuePlayersText(id: string): string {
    const seats = this.venueStatus[id]?.seats ?? [];
    if (seats.length < 2) return '';
    const text = `【${this.venueVariantText(id)}】${this.seatText(seats[0])} 對 ${this.seatText(seats[1])}`;
    return this.venueState(id) === 'Waiting' ? `${text}，等候挑戰者` : text;
  }

  readonly inApp = isApp();

  /** 另開瀏覽器分頁進入武林盟主爭霸賽（重複點會回到同一個分頁）。 */
  openTournament(): void {
    this.errorMsg = '';
    openInNamedTab(this.router, TOURNAMENT_TAB, '/tournament');
  }

  /** 總覽頁點場地：另開瀏覽器分頁（開新局／加入戰局／觀戰；同一場地重複點會回到同一個分頁）。 */
  selectVenue(id: string): void {
    this.errorMsg = '';
    this.refreshVenueStatus();   // 順便更新總覽（可能已錯過狀態變動）
    // 帶上按下時看到的狀態，場地分頁可據此提示「此戰局稍早已結束」等
    const url = this.router.serializeUrl(this.router.createUrlTree(['/lobby/venue', id],
      { queryParams: { expect: this.venueState(id) } }));
    openInNamedTab(this.router, `${VENUE_TAB_PREFIX}${id}`, url);
  }

  private get firstCharacterId(): string | null {
    return this.content?.characters[0]?.id ?? null;
  }

  /** 第一位沒有被另一方選走的人物。 */
  private firstFreeCharacterId(taken: string | null): string | null {
    return this.content?.characters.find(c => c.id !== taken)?.id ?? null;
  }

  /**
   * 另一個座位已選定的人物（同一局雙方不能選同一位）。
   * 另一方是「隨機」或線上加入者（自選人物）時為 null。
   */
  takenCharacterId(i: number): string | null {
    const j = 1 - i;
    const other = this.seats[j];
    if (this.isRemoteSeat(j) || !other.characterId || other.characterId === RANDOM) return null;
    return other.characterId;
  }

  /** 目前步驟的座位不能選的人物（被另一方選走）。 */
  get takenByOther(): string | null { return this.takenCharacterId(this.seatIndex); }

  /** 加入等候中的對局時，建立者已選的人物。 */
  get joinTakenId(): string | null {
    const seats = this.venue ? this.venueStatus[this.venue.id]?.seats ?? [] : [];
    return seats.find(s => !s.isPending)?.characterId ?? null;
  }

  /** 玩家A 設定完成：進入玩家B，捲回頁面最上方；B 若與 A 撞到同一位人物，改回預設。 */
  nextSeat(): void {
    const b = this.seats[1];
    if (b.characterId && b.characterId === this.takenCharacterId(1))
      b.characterId = '';
    this.step = 'seatB';
    window.scrollTo({ top: 0 });
  }

  back(): void {
    this.errorMsg = '';
    if (this.step === 'seatB') { this.step = 'seatA'; window.scrollTo({ top: 0 }); }
    else this.closeWindow();
  }

  /** 關閉這個場地分頁；若無法關閉（例如由邀請連結直接開啟），回到場地總覽。 */
  closeWindow(): void {
    closeTabOrGoLobby(this.router);
  }

  // ── ②③ 玩家設定 ─────────────────────────────────────────

  get seatIndex(): number { return this.step === 'seatB' ? 1 : 0; }
  get seat(): SeatSetup { return this.seats[this.seatIndex]; }

  /** 建立者本人坐的座位：第一個真人座位；兩邊都是 AI 時為 -1（觀戰）。 */
  get creatorSeat(): number { return this.seats.findIndex(s => s.type === 'Human'); }

  /** 第二個真人座位留給線上加入的玩家，由對方自選人物。 */
  isRemoteSeat(i: number): boolean {
    return this.seats[i].type === 'Human' && this.creatorSeat !== i;
  }

  setVariant(variant: GameVariant): void { this.variant = variant; }

  setType(type: SeatType): void {
    const s = this.seat;
    if (s.type === type) return;
    s.type = type;
    // 切換類型時清除強度與人物，重新選擇
    s.difficulty = null;
    s.characterId = '';
  }

  setDifficulty(d: Difficulty): void {
    if (this.seat.difficulty === d) return;
    this.seat.difficulty = d;
    this.seat.characterId = '';
  }

  /** 目前座位是否已到「選人物」的步驟（類型選好；AI 還要選好強度；線上加入的座位不用選）。 */
  get showCharacters(): boolean {
    const s = this.seat;
    if (!s.type || this.isRemoteSeat(this.seatIndex)) return false;
    return s.type === 'Human' || !!s.difficulty;
  }

  /** 選好人物頭像後，捲動並聚焦到下方的主要按鈕（下一步／開戰）。 */
  pickCharacter(id: string): void {
    if (id === this.takenByOther) return;   // 已被另一方選走
    // 絕技暗棋的真人座位：先看人物簡介與絕技，確認後才選取；AI 座位（含「隨機」）沒有絕技，直接選
    const c = this.character(id);
    if (this.variant === 'DarkSkill' && this.seat.type === 'Human' && c) {
      this.confirmPick = { character: c, join: false };
      return;
    }
    this.seat.characterId = id;
    this.focusPrimaryAction();
  }

  pickJoinCharacter(id: string): void {
    if (id === this.joinTakenId) return;   // 建立者已選這位人物
    const c = this.character(id);
    if (c && this.venue && this.venueStatus[this.venue.id]?.variant === 'DarkSkill') {
      this.confirmPick = { character: c, join: true };
      return;
    }
    this.joinCharacterId = id;
    this.focusPrimaryAction();
  }

  /** 選角確認視窗（絕技暗棋）：目前等待確認的人物。 */
  confirmPick: { character: CharacterInfo; join: boolean } | null = null;

  /** 按「確認選取」：才把人物卡設為選取中，再接原本的動作（焦點移到下一步、捲到底）。 */
  confirmPickCharacter(): void {
    const p = this.confirmPick;
    this.confirmPick = null;
    if (!p) return;
    if (p.join) this.joinCharacterId = p.character.id;
    else this.seat.characterId = p.character.id;
    this.focusPrimaryAction();
  }

  private focusPrimaryAction(): void {
    // 等按鈕的 disabled 狀態更新後再聚焦
    setTimeout(() => {
      const btn = this.host.nativeElement.querySelector<HTMLButtonElement>('.setup .actions .btn.primary');
      if (!btn) return;
      btn.scrollIntoView({ behavior: 'smooth', block: 'end' });
      btn.focus({ preventScroll: true });
    });
  }

  seatValid(i: number): boolean {
    const s = this.seats[i];
    if (!s.type) return false;
    if (this.isRemoteSeat(i)) return true;
    if (s.characterId && s.characterId === this.takenCharacterId(i)) return false;
    if (s.type === 'Ai') return !!s.difficulty && (s.characterId === RANDOM || !!this.character(s.characterId));
    return !!this.character(s.characterId);
  }

  seatSummary(i: number): string {
    const s = this.seats[i];
    if (this.isRemoteSeat(i)) return '線上玩家（自選人物）';
    const name = s.characterId === RANDOM ? '隨機人物' : this.character(s.characterId)?.name ?? '？';
    if (s.type === 'Ai') return `${name}（AI·${this.difficultyLabel(s.difficulty)}）`;
    return `${name}（你）`;
  }

  get startLabel(): string {
    if (this.isRemoteSeat(0) || this.isRemoteSeat(1)) return '建立棋局\n等待真人對手';   // 按鈕上分兩行顯示
    if (this.creatorSeat < 0) return '開始觀戰';
    return '開戰';
  }

  async startMatch(): Promise<void> {
    if (!this.venue || !this.content || !this.variant || !this.seatValid(0) || !this.seatValid(1)) return;

    // 隨機的 AI 人物在此決定，並盡量避開另一位玩家的人物
    const chosen = this.seats.map(s => s.characterId).filter(id => id && id !== RANDOM);
    const dto: MatchSeat[] = this.seats.map((s, i) => {
      if (s.type === 'Ai') {
        let id = s.characterId;
        if (id === RANDOM) {
          const pool = this.content!.characters.filter(c => !chosen.includes(c.id));
          const list = pool.length > 0 ? pool : this.content!.characters;
          id = list[Math.floor(Math.random() * list.length)].id;
          chosen.push(id);
        }
        return { type: 'Ai', characterId: id, difficulty: s.difficulty! };
      }
      if (this.isRemoteSeat(i)) return { type: 'Human', characterId: null, difficulty: null };
      return { type: 'Human', characterId: s.characterId, difficulty: null };
    });

    this.errorMsg = '';
    this.submitting = true;
    await this.signalr.ready;
    this.signalr.createMatch(this.venue.id, dto[0], dto[1], this.variant!)
      .catch(() => { this.errorMsg = '連線失敗，請稍後再試'; this.submitting = false; });
  }

  // ── 加入等候中的對局 ─────────────────────────────────────

  async joinMatch(): Promise<void> {
    if (!this.venue || !this.joinCharacterId) return;
    this.errorMsg = '';
    this.submitting = true;
    await this.signalr.ready;
    this.signalr.joinVenue(this.venue.id, this.joinCharacterId)
      .catch(() => { this.errorMsg = '連線失敗，請稍後再試'; this.submitting = false; });
  }

  // ── 觀戰 ─────────────────────────────────────────────────

  async watch(): Promise<void> {
    if (!this.venue) return;
    this.errorMsg = '';
    this.step = 'watch';
    this.submitting = true;
    await this.signalr.ready;
    this.signalr.watchMatch(this.venue.id)
      .catch(() => { this.errorMsg = '連線失敗，請稍後再試'; this.submitting = false; });
  }

  // ── 等候對手 ─────────────────────────────────────────────

  cancelWaiting(): void {
    this.waitingVenue = null;
    this.submitting = false;
    this.signalr.leaveMatch();
    this.closeWindow();
  }

  async copyLink(): Promise<void> {
    if (!await copyText(this.joinUrl)) {
      this.copyFailed = true;
      setTimeout(() => this.copyFailed = false, 3000);
      return;
    }
    this.copied = true;
    setTimeout(() => this.copied = false, 2000);
  }

  // ── 分享網址 ─────────────────────────────────────────────

  get shareHost(): string {
    return this.shareOrigin.replace(/^https?:\/\//, '');
  }

  @HostListener('document:keydown.escape')
  closeQrModal(): void { this.qrModalOpen = false; }

  /** 換用下一個區域網路網址（手機掃不到時，可能是電腦連著多個網路）。 */
  nextShareOrigin(): void {
    const list = this.shareCandidates;
    if (list.length < 2) return;
    const next = list[(list.indexOf(this.shareOrigin) + 1) % list.length];
    this.shareUrl.remember(next);
    this.setShareOrigin(next);
  }

  private loadShareUrls(): void {
    this.subs.add(this.shareUrl.candidates$.subscribe(list => {
      this.shareCandidates = list;
      this.noLan = list.length === 0;
      const origin = this.noLan ? '' : this.shareUrl.pick(list);
      if (origin !== this.shareOrigin || !this.lobbyUrl) this.setShareOrigin(origin);
    }));
  }

  /** origin 為空字串表示沒有可分享的網址。 */
  private setShareOrigin(origin: string): void {
    this.shareOrigin = origin;
    if (origin) {
      this.lobbyUrl = `${origin}/lobby`;
      QRCode.toDataURL(this.lobbyUrl, { width: 480, margin: 2, color: { dark: '#2d1a00', light: '#f5deb3' } })
        .then((url: string) => this.lobbyQrUrl = url);
    } else {
      this.lobbyUrl = this.lobbyQrUrl = '';
      this.qrModalOpen = false;
    }
    if (this.waitingVenue) this.showWaiting(this.waitingVenue.id);
  }

  // ── 私有 ─────────────────────────────────────────────────

  /** setup 模式：資料與場地狀態都載入後，依場地狀態進入對應步驟。 */
  private applyPendingVenue(): void {
    if (!this.content || !this.statusLoaded || !this.pendingVenueId) return;
    const id = this.pendingVenueId;
    this.pendingVenueId = null;

    const v = ContentService.findVenue(this.content, id);
    if (!v) { this.errorMsg = '找不到這個場地'; return; }
    this.venue = v;
    document.title = `${v.name}｜棋盤論劍闖江湖`;
    const actual = this.venueState(id);
    const expected = this.expectedState;
    this.expectedState = null;

    // 總覽頁顯示的狀態已過時：先提示，不要直接進入另一種流程（例如按「觀戰」卻變成開新局）
    if (expected && expected !== actual) {
      this.step = 'venue';
      if (expected === 'Playing' && actual === 'Empty')        this.errorMsg = '此戰局稍早已結束';
      else if (expected === 'Waiting' && actual === 'Empty')   this.errorMsg = '等候中的對局已取消';
      else if (expected === 'Waiting' && actual === 'Playing') this.errorMsg = '這個對局已經開始了';
      else if (expected === 'Empty' && actual === 'Waiting')   this.errorMsg = '已有其他人在此場地建立對局，可加入戰局';
      else if (expected === 'Empty' && actual === 'Playing')   this.errorMsg = '此場地已有對局在進行';
      else this.errorMsg = '場地狀況已變動';
      return;
    }

    switch (actual) {
      case 'Waiting':
        this.step = 'join';
        // 預設人物若與建立者相同，改選第一位可選的人物
        if (this.joinCharacterId === this.joinTakenId) this.joinCharacterId = this.firstFreeCharacterId(this.joinTakenId);
        break;
      case 'Playing': this.watch(); break;
      default:        this.step = 'seatA';
    }
  }

  /**
   * 回到前景時重新抓場地狀態：手機會暫停背景分頁的連線，期間錯過的 VenuesUpdated 不會補送，
   * 例如對局分頁結束並自動關閉、回到總覽時，該場地仍顯示「對戰中」。
   */
  @HostListener('document:visibilitychange')
  @HostListener('window:focus')
  onPageVisible(): void {
    if (document.visibilityState !== 'visible') return;
    this.refreshVenueStatus();
    this.loadShareUrls();
  }

  private refreshVenueStatus(): void {
    this.signalr.ensureConnected()
      .then(() => this.signalr.getVenueStatuses())
      .then(list => this.applyVenueStatus(list))
      .catch(() => { /* 連線中斷時由自動重連補抓 */ });
  }

  private applyVenueStatus(list: VenueStatus[]): void {
    this.venueStatus = Object.fromEntries(list.map(s => [s.venueId, s]));
    // 等候中的場地被伺服器釋出（例如逾時清除）時，離開等候畫面
    if (this.waitingVenue && this.venueState(this.waitingVenue.id) === 'Empty') {
      this.waitingVenue = null;
      this.submitting = false;
      this.step = 'seatA';
      this.errorMsg = '等候逾時，場地已釋出，可重新建立對局';
    }
    // 正要加入的對局已經開打或取消
    if (this.submitting) return;
    if (this.step === 'join' && this.venue && this.venueState(this.venue.id) !== 'Waiting') {
      this.step = 'venue';
      this.errorMsg = '這個對局已經開始或取消了';
    }
    // 正在設定玩家時，場地被別人先佔用了
    if ((this.step === 'seatA' || this.step === 'seatB') && this.venue
        && this.venueState(this.venue.id) !== 'Empty') {
      this.step = 'venue';
      this.errorMsg = `「${this.venue.name}」已被其他人使用，請改選其他場地`;
    }
  }

  private showWaiting(venueId: string): void {
    this.waitingVenue = ContentService.findVenue(this.content, venueId);
    if (!this.shareOrigin) { this.joinUrl = this.qrDataUrl = ''; return; }
    this.joinUrl = `${this.shareOrigin}/lobby/venue/${encodeURIComponent(venueId)}`;
    QRCode.toDataURL(this.joinUrl, { width: 180, margin: 2, color: { dark: '#2d1a00', light: '#f5deb3' } })
      .then((url: string) => this.qrDataUrl = url);
  }
}
