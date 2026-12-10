import { Injectable, OnDestroy } from '@angular/core';
import { Subject, Subscription } from 'rxjs';
import { BoardMove, CellRef, PeekedPieceDto, SkillUsedDto, SkillViewDto } from '../../models/game-state.model';
import { GameStatus } from '../../models/enums';
import { ConfirmDialogService } from './confirm-dialog.service';
import { GameStateService } from './game-state.service';
import { SignalrService } from './signalr.service';

/**
 * 絕技暗棋的操作狀態：自己的絕技面板、偷看到的暗子、選目標的過程。
 * 規則與可選的目標都由伺服器決定，這裡只負責顯示與把選好的目標送出去。
 */
@Injectable({ providedIn: 'root' })
export class SkillService implements OnDestroy {
  /** 自己的絕技面板；非絕技暗棋、觀戰時為 null。 */
  view: SkillViewDto | null = null;
  /** 偷看到的暗子（鍵為「列,欄」），只有自己看得到。 */
  peeked = new Map<string, PeekedPieceDto>();
  /** 正在選目標。 */
  targeting = false;
  picked: CellRef[] = [];

  /** 絕技發動（公開廣播）：對局頁據此播橫幅與文字紀錄。 */
  readonly used$ = new Subject<SkillUsedDto>();

  private subs = new Subscription();
  private seq = 0;
  private roomId: string | null = null;

  constructor(
    private signalr: SignalrService,
    private gameState: GameStateService,
    private confirm: ConfirmDialogService,
  ) {
    this.subs.add(this.gameState.state$.subscribe(s => {
      const active = !!s && s.variant === 'DarkSkill' && !s.isSpectator && s.status === GameStatus.InProgress;
      if (!active) { this.reset(); return; }
      if (s!.roomId !== this.roomId) { this.roomId = s!.roomId; this.reset(); }
      if (!s!.isMyTurn) this.cancel();
      this.refresh();
    }));
    this.subs.add(this.signalr.onSkillPeek$.subscribe(list => {
      for (const p of list) this.peeked.set(`${p.row},${p.col}`, p);
    }));
    this.subs.add(this.signalr.onSkillUsed$.subscribe(d => {
      this.targeting = false;
      this.picked = [];
      this.used$.next(d);
    }));
    this.subs.add(this.signalr.onError$.subscribe(e => { if (e.code === 'INVALID_SKILL') this.cancel(); }));
  }

  ngOnDestroy(): void { this.subs.unsubscribe(); }

  private reset(): void {
    this.view = null;
    this.peeked.clear();
    this.cancel();
  }

  private async refresh(): Promise<void> {
    const mine = ++this.seq;
    const view = await this.signalr.getSkillView().catch(() => null);
    if (mine !== this.seq || !this.roomId) return;
    this.view = view;
    this.peeked = new Map((view?.peeked ?? []).map(p => [`${p.row},${p.col}`, p]));
  }

  // ── 面板 ─────────────────────────────────────────────────

  /** 這位真人有沒有絕技可看（沒有就不顯示整個絕技列）。 */
  get hasSkill(): boolean { return !!this.view?.skillId; }

  get canActivate(): boolean { return this.view?.status === 'Available'; }

  /** 狀態說明：可用／第 N 手起可用／棋子不足／無合法目標／已使用。 */
  get statusText(): string {
    const v = this.view;
    if (!v) return '';
    switch (v.status) {
      case 'Available':    return '可以發動';
      case 'TooEarly':     return `再下 ${v.movesUntilAvailable} 手後可用`;
      case 'TooFewPieces': return '盤上棋子不足 5 枚';
      case 'NoTarget':     return '目前沒有合法目標';
      case 'Used':         return '本局已使用';
      case 'NoSkill':      return '絕技尚未修練成熟';
      default:             return '';
    }
  }

  // ── 選目標 ───────────────────────────────────────────────

  async activate(): Promise<void> {
    const v = this.view;
    if (!v || v.status !== 'Available') return;
    if (v.targetCount === 0) {
      const ok = await this.confirm.ask({
        title: v.name ?? '絕技', message: `${v.description}\n\n確定發動嗎？本局只能用一次。`, okText: '發動',
      });
      if (ok) await this.send([]);
      return;
    }
    this.targeting = true;
    this.picked = [];
  }

  cancel(): void {
    this.targeting = false;
    this.picked = [];
  }

  /** 現在可以點的目標：兩階段招式（蕭峰）選了第一個後，改成第二階段的格子。 */
  private get currentCandidates(): CellRef[] {
    const v = this.view;
    if (!v) return [];
    if (v.next && this.picked.length === 1) {
      const first = this.picked[0];
      return v.next.find(n => n.from.row === first.row && n.from.col === first.col)?.to ?? [];
    }
    return v.candidates;
  }

  isCandidate(row: number, col: number): boolean {
    return this.targeting && this.currentCandidates.some(c => c.row === row && c.col === col);
  }

  // ── 加強走法與額外一步 ───────────────────────────────────

  /** Enhanced＝這一手有加強走法；SecondFlip／BonusMove＝同一手內還可以再做一步（可略過）。 */
  get mode(): 'Enhanced' | 'SecondFlip' | 'BonusMove' | null { return this.view?.mode ?? null; }

  /** 這一手新增的可走位置。 */
  get extraMoves(): BoardMove[] { return this.view?.extraMoves ?? []; }

  /** 這一手有新增走法的起點（沒有選棋子時，用來標出哪些棋子可以用）。 */
  hasExtraFrom(row: number, col: number): boolean {
    return this.extraMoves.some(m => m.fromRow === row && m.fromCol === col);
  }

  /** 已選的棋子（selRow, selCol）這一手新增的落點。 */
  isExtraDest(row: number, col: number, selRow: number, selCol: number): boolean {
    return this.extraMoves.some(m => m.fromRow === selRow && m.fromCol === selCol && m.toRow === row && m.toCol === col);
  }

  /** 略過額外一步，這手到此結束。 */
  skip(): void {
    this.signalr.skipSkillStep().catch(() => { /* 錯誤由 onError$ 處理 */ });
  }

  isPicked(row: number, col: number): boolean {
    return this.picked.some(c => c.row === row && c.col === col);
  }

  /** 選目標時吃掉棋盤上的點擊；回傳 true 表示這次點擊已處理，棋盤不再照一般流程處理。 */
  handleCell(row: number, col: number): boolean {
    if (!this.targeting || !this.view) return false;
    if (!this.isCandidate(row, col)) {
      // 兩階段招式：點回第一個已選的目標＝取消這個選擇，重選
      if (this.isPicked(row, col)) this.picked = this.picked.filter(c => !(c.row === row && c.col === col));
      return true;
    }
    if (this.isPicked(row, col)) {
      this.picked = this.picked.filter(c => !(c.row === row && c.col === col));
    } else {
      this.picked = [...this.picked, { row, col }];
      if (this.picked.length === this.view.targetCount) void this.send(this.picked);
    }
    return true;
  }

  private async send(targets: CellRef[]): Promise<void> {
    await this.signalr.useSkill(targets).catch(() => { /* 錯誤由 onError$ 處理 */ });
    this.cancel();
  }
}
