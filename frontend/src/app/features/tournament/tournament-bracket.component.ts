import { Component, ElementRef, OnDestroy, OnInit } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { SignalrService } from '../../core/services/signalr.service';
import { ContentService } from '../../core/services/content.service';
import { GameStateService } from '../../core/services/game-state.service';
import { ConfirmDialogService } from '../../core/services/confirm-dialog.service';
import { SoundService } from '../../core/services/sound.service';
import { CharacterInfo, DIFFICULTY_LABEL, Difficulty, VenueInfo, WuxiaContent } from '../../models/content.model';
import { GameStatus, VARIANT_LABEL } from '../../models/enums';
import { StoryKey, Tournament, TournamentMatch, TournamentStories } from '../../models/tournament.model';
import { closeTabOrGoLobby, isTournamentTab } from '../../core/venue-tab';

/** 晉級對戰表：每輪開戰前顯示，標出各場對戰的場地；對局由伺服器推進，開打時自動進入對局頁。 */
/** 小劇場逐句淡入的間隔（秒）。 */
const SENT_GAP = 1.08;

const STORY_LABEL: Record<StoryKey, string> = {
  opening: '開場', quarterfinal: '八強勝出', semifinal: '四強勝出', champion: '奪得盟主', eliminated: '落敗淘汰',
};

interface StoryView {
  label: string;
  character: CharacterInfo | null;
  paragraphs: { text: string; delay: number }[][];
  fast: boolean;
  btnDelay: number;
  button: string;
}

@Component({
  selector: 'app-tournament-bracket',
  standalone: false,
  template: `
    <div class="page" *ngIf="t" [style.visibility]="story || !storyChecked ? 'hidden' : null">
      <header>
        <h1>武林盟主爭霸賽</h1>
        <div class="phase">{{ variantLabel }}・{{ phaseText }}</div>
        <div class="notice" *ngIf="t.notice && t.phase !== 'Finished'">{{ t.notice }}</div>
      </header>

      <!-- 賽事結果 -->
      <section class="result" *ngIf="t.phase === 'Finished'" [class.champion]="t.result === 'Champion'">
        <div class="result-title" *ngIf="t.result === 'Champion'">🏆 你奪得武林盟主！</div>
        <div class="result-title" *ngIf="t.result === 'Eliminated'">你在{{ eliminatedRound }}落敗，已被淘汰</div>
        <div class="result-title" *ngIf="t.result === 'Closed'">賽事已結束</div>
        <div class="result-sub" *ngIf="champion !== null && t.result !== 'Champion'">本屆武林盟主：{{ character(champion)?.name }}</div>
      </section>

      <!-- 晉級樹狀圖：左側八強，逐輪向右晉級，最右為盟主寶座 -->
      <div class="tree-scroll">
        <div class="tree">
          <div class="scroll-hint" style="grid-column: 2; grid-row: 2">← 左右滑動 →</div>
          <h2 class="stage mid" style="grid-column: 2; grid-row: 5 / span 2" [class.current]="t.round === 1 && t.phase !== 'Finished'">四強賽</h2>

          <ng-container *ngFor="let round of t.rounds; let r = index">
            <div class="cell" *ngFor="let m of round"
                 [style.grid-column]="r + 1"
                 [style.grid-row]="(2 + m.index * span(r)) + ' / span ' + span(r)"
                 [class.has-in]="r > 0"
                 [class.final]="r === 2"
                 [class.done]="m.winner >= 0"
                 [class.odd]="m.index % 2 === 1">
              <div class="match" [style.background-image]="venueBg(m.venueId)" [class.mine]="m.isMine" [class.live]="r === t.round && t.phase === 'Playing' && m.isMine">
                <div class="seat" *ngFor="let slot of [m.a, m.b]"
                     [class.spin]="spinning >= 0 && spinning === slot"
                     [class.win]="m.winner >= 0 && m.winner === slot"
                     [class.lose]="m.winner >= 0 && slot >= 0 && m.winner !== slot"
                     [class.out]="m.winner >= 0 && slot >= 0 && m.winner !== slot && t.entrants[slot].isMain">
                  <ng-container *ngIf="shown(slot); else tbd">
                    <app-avatar class="rise" [character]="charOf(slot)" [size]="30"></app-avatar>
                    <span class="name rise">{{ charOf(slot)?.name }}</span>
                    <ng-container *ngIf="spinning !== slot">
                      <span class="tag me" *ngIf="t.entrants[slot].isMain">你</span>
                      <span class="tag foe" *ngIf="m.isMine && !t.entrants[slot].isMain && m.difficulty">{{ diffLabel(m.difficulty) }}</span>
                      <span class="tag ko" *ngIf="m.winner >= 0 && m.winner !== slot">淘汰</span>
                      <span class="tag up" *ngIf="m.winner === slot && r < 2">晉級 ▶</span>
                    </ng-container>
                  </ng-container>
                  <ng-template #tbd><span class="name tbd">{{ slot >= 0 && intro ? '？？？' : '待定' }}</span></ng-template>
                </div>
                <h2 class="stage above" *ngIf="r === 2" [class.current]="t.round === 2 && t.phase !== 'Finished'">盟主決戰</h2>
                <div class="venue">
                  <span>📍 {{ venueName(m.venueId) }}</span>
                  <span class="lottery" *ngIf="m.byLottery">抽籤晉級</span>
                  <span class="lottery" *ngIf="m.byMaterial">子力判定</span>
                  <span class="redo" *ngIf="m.redos > 0 && !m.byLottery && !m.byMaterial">和局重打 {{ m.redos }} 次</span>
                </div>
              </div>
            </div>
          </ng-container>

          <!-- 盟主寶座 -->
          <div class="cell throne has-in" [style.grid-column]="4" [style.grid-row]="'2 / span 8'" [class.done]="champion !== null">
            <div class="crown" [class.crowned]="champion !== null">
              <h2 class="stage above">武林盟主</h2>
              <img class="crown-icon" src="assets/wuxia/meng-zhu-plaque.webp" alt="武林盟主令牌">
              <ng-container *ngIf="champion !== null; else noChamp">
                <app-avatar class="rise" [character]="character(champion)" [size]="64"></app-avatar>
                <div class="champ-name rise">{{ character(champion)?.name }}</div>
              </ng-container>
              <ng-template #noChamp><div class="champ-name tbd">虛位以待</div></ng-template>
            </div>
          </div>
        </div>
      </div>

      <div class="actions">
        <button type="button" class="btn" (click)="leave()">{{ t.phase === 'Finished' ? (ownTab ? '關閉分頁' : '返回大廳') : '離開賽事' }}</button>
        <button type="button" class="btn" *ngIf="intro" (click)="skipIntro()">跳過抽籤</button>
        <button type="button" class="btn primary" *ngIf="t.waitingStart && !intro" (click)="start()">
          開戰
        </button>
      </div>
    </div>

    <div class="page" *ngIf="!t"><div class="spinner"></div></div>

    <!-- 角色專屬的內心小劇場：開場、八強／四強勝出（看對戰表之前）、奪冠、落敗 -->
    <div class="story" *ngIf="story">
      <div class="story-card" [style.border-color]="story.character?.color || '#d4a017'" (click)="fastForward()" title="點一下可跳過動畫">
        <div class="story-head">
          <app-avatar [character]="story.character" [size]="84"></app-avatar>
          <div class="story-name">{{ story.character?.name }}<span>{{ story.character?.title }}</span></div>
        </div>
        <div class="story-body">
          <p *ngFor="let para of story.paragraphs">
            <span class="sent" *ngFor="let sn of para" [style.animation-delay.s]="story.fast ? 0 : sn.delay" [style.animation-duration.s]="story.fast ? 0 : null">{{ sn.text }}</span>
          </p>
        </div>
        <button type="button" class="btn primary story-btn" #storyBtn (click)="closeStory()" [style.animation-delay.s]="story.fast ? 0 : story.btnDelay">{{ story.button }}</button>
      </div>
    </div>
  `,
  styles: [`
    .page { min-height: 100vh; min-height: 100dvh; background: #1a0a00; color: #f5deb3; padding: 30px .8rem 30px;
            display: flex; flex-direction: column; align-items: center; gap: .4rem; }
    header { text-align: center; }
    h1 { margin: 0; color: #d4a017; font-size: clamp(1.32rem, 5.18vw, 1.84rem); text-shadow: 0 0 10px rgba(212,160,23,.55); }
    .phase { margin-top: .1rem; font-size: .95rem; }
    .notice { margin-top: .1rem; color: #ffd27a; font-size: .9rem; }
    .result { text-align: center; padding: .3rem 1rem; border-radius: 10px; background: rgba(90,40,10,.6); border: 1px solid #8b5e1a; }
    .result.champion { border-color: #d4a017; box-shadow: 0 0 18px rgba(212,160,23,.5); }
    .result-title { font-size: 1.05rem; font-weight: 800; color: #ffd27a; }
    .result-sub { opacity: .8; font-size: .85rem; }

    /* 樹狀圖：欄＝輪次，列＝8 個八強位置；後一輪的格子跨越前一輪兩格，連線以格子邊緣的偽元素畫出 */
    .scroll-hint { display: none; font-size: .88rem; color: #b08a3a; text-align: left; white-space: nowrap; padding-left: .3rem; align-self: center; pointer-events: none; }
    @media (max-width: 810px) { .scroll-hint { display: block; } }
    .tree-scroll { width: 100%; overflow-x: auto; padding-bottom: .2rem; flex: 1 1 auto; display: flex; flex-direction: column;
                   scrollbar-width: thin; scrollbar-color: #8b5e1a #2a1505; }
    /* 捲軸配合深色主題：深褐軌道、金褐滑塊（取代瀏覽器預設的白色捲軸） */
    .tree-scroll::-webkit-scrollbar { height: 8px; }
    .tree-scroll::-webkit-scrollbar-track { background: #2a1505; border-radius: 999px; }
    .tree-scroll::-webkit-scrollbar-thumb { background: #8b5e1a; border-radius: 999px; border: 1px solid #2a1505; }
    .tree-scroll::-webkit-scrollbar-thumb:hover { background: #d4a017; }
    .tree { --line: #5c3a10; --gold: #d4a017; display: grid; grid-template-columns: repeat(3, minmax(220px, 1fr)) minmax(120px, .6fr);
            grid-template-rows: auto repeat(8, minmax(52px, 1fr)); min-width: 780px; max-width: 1144px; margin: 0 auto; width: 100%; flex: 1 1 auto; }
    .stage { margin: 0; text-align: center; font-size: 1.2rem; font-weight: 800; color: #d4a017; white-space: nowrap; }
    .stage.current { color: #ffd27a; text-shadow: 0 0 8px rgba(212,160,23,.8); }
    .stage.mid { align-self: center; padding: 0 14px; }
    .stage.above { position: absolute; left: 0; right: 0; bottom: 100%; margin-bottom: .35rem; }
    .cell { position: relative; display: flex; align-items: center; padding: 0 14px; }
    .cell > .match { flex: 1; min-width: 0; position: relative; z-index: 1; }
    /* 右側連線：橫線接出卡片；偶數場往下、奇數場往上接成「⊐」，通往下一輪 */
    .cell:not(.throne)::after { content: ''; position: absolute; right: 0; top: 50%; width: 14px; height: 2px; background: var(--line); }
    .cell:not(.throne)::before { content: ''; position: absolute; right: -1px; width: 2px; background: var(--line); top: 50%; bottom: 0; }
    .cell.odd:not(.throne)::before { top: 0; bottom: 50%; }
    /* 最後一輪（決賽）直接橫向接到盟主寶座，不需垂直線 */
    .cell.final::before { display: none; }
    /* 左側連線：接進卡片 */
    .cell.has-in .match::before { content: ''; position: absolute; left: -14px; top: 50%; width: 14px; height: 2px; background: var(--line); }
    /* 已分出勝負：連線亮金色，表示勝者沿線晉級 */
    .cell.done:not(.throne)::after, .cell.done:not(.throne)::before { background: var(--gold); box-shadow: 0 0 6px rgba(212,160,23,.7); }
    .cell.done.has-in .match::before { background: var(--gold); }
    .match { background: #2a1505 center / cover no-repeat; border: 1px solid #5c3a10; border-radius: 8px; padding: 3px; display: flex; flex-direction: column; gap: .1rem; }
    .match.mine { border-color: #d4a017; box-shadow: 0 0 8px rgba(212,160,23,.35); }
    .match.live { animation: pulse 1.4s ease-in-out infinite; }
    @keyframes pulse { 50% { box-shadow: 0 0 16px rgba(255,210,122,.9); } }
    .seat { display: flex; align-items: center; gap: 1px; padding: .1rem .3rem; border-radius: 6px; min-height: 36px; transition: background .4s, opacity .4s; }
    .seat.win { background: rgba(212,160,23,.25); font-weight: 800; box-shadow: inset 3px 0 0 #d4a017; }
    .seat.lose { opacity: .4; }
    .seat.lose .name { text-decoration: line-through; }
    .seat.out { background: rgba(160,40,40,.3); opacity: .75; }
    .match .name, .match .venue { text-shadow: 0 1px 3px rgba(0,0,0,.9); }
    .name { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 1.06rem; }
    .name.tbd { opacity: .45; }
    .tag { font-size: .71rem; padding: .05rem .35rem; border-radius: 999px; background: #4a2a0a; border: 1px solid #8b5e1a; white-space: nowrap; }
    .tag.me { background: #b8860b; color: #1a0a00; border-color: #d4a017; font-weight: 800; }
    .tag.foe { background: #5a1a1a; border-color: #a33; font-size: .6rem; padding: 0 .3rem; }
    .tag.ko { background: #6b1a1a; border-color: #c44; color: #ffb3b3; }
    .tag.up { background: #3d5a1a; border-color: #8c4; color: #d6ffb0; }
    .venue { display: flex; justify-content: space-between; gap: .3rem; font-size: .8rem; opacity: .75; padding: 0 .3rem; flex-wrap: wrap; line-height: 1.3; }
    .lottery, .redo { color: #ffd27a; }
    /* 新晉級的選手從左側滑入，有「往上爬」的感覺 */
    .seat.spin { background: rgba(255,210,122,.18); box-shadow: inset 0 0 0 1px #ffd27a, 0 0 10px rgba(255,210,122,.5); }
    .seat.spin .name { color: #ffd27a; }
    .rise { animation: rise .7s ease-out both; }
    @keyframes rise { from { opacity: 0; transform: translateX(-26px); } to { opacity: 1; transform: none; } }
    .throne { justify-content: center; }
    .throne::before { content: ''; position: absolute; left: 0; top: 50%; width: 14px; height: 2px; background: var(--line); }
    .throne.done::before { background: var(--gold); box-shadow: 0 0 6px rgba(212,160,23,.7); }
    .crown { position: relative; display: flex; flex-direction: column; align-items: center; gap: .4rem; padding: .9rem .5rem; border-radius: 12px;
             border: 2px dashed #5c3a10; width: 100%; background: rgba(40,20,5,.6); }
    .crown.crowned { border: 2px solid #d4a017; background: rgba(120,80,10,.35); box-shadow: 0 0 22px rgba(212,160,23,.6); }
    .crown-icon { width: 6.5rem; max-width: 100%; height: auto; filter: grayscale(.8) brightness(.8) opacity(.75); }
    .crowned .crown-icon { filter: none; }
    .champ-name { font-weight: 800; color: #ffd27a; }
    .champ-name.tbd { opacity: .45; font-weight: 400; color: inherit; }
    /* 內心小劇場：全螢幕蓋住對戰表，逐句淡入 */
    .story { position: fixed; inset: 0; z-index: 50; display: flex; align-items: center; justify-content: center; padding: 1rem;
             background: radial-gradient(ellipse at center, #2a1202 0%, #0d0500 80%); animation: storyIn .7s ease both; }
    @keyframes storyIn { from { opacity: 0; } to { opacity: 1; } }
    .story-card { width: 100%; max-width: 560px; max-height: calc(100dvh - 2rem); overflow-y: auto; box-sizing: border-box;
                  padding: 1.3rem 1.4rem 1.2rem; border: 2px solid #d4a017; border-radius: 14px; background: rgba(60,30,5,.6);
                  box-shadow: 0 0 30px rgba(212,160,23,.25); display: flex; flex-direction: column; align-items: center; gap: .6rem; }
    .story-head { display: flex; align-items: center; gap: 1rem; }
    .story-name { font-size: 1.3rem; font-weight: 800; color: #ffd27a; display: flex; flex-direction: column; gap: .15rem; }
    .story-name span { font-size: .85rem; font-weight: 400; opacity: .7; }
    .story-body { align-self: stretch; text-align: left; line-height: 1.6; font-size: 1.17rem; color: #f0dcb0; }
    .story-body p { margin: 0 0 .6rem; text-indent: 2em; }
    .sent { opacity: 0; animation: sentIn 1.08s ease forwards; }
    @keyframes sentIn { from { opacity: 0; transform: translateY(4px); } to { opacity: 1; transform: none; } }
    .story-btn { margin-top: .3rem; opacity: 0; visibility: hidden; animation: btnIn .6s ease forwards; }
    @keyframes btnIn { from { opacity: 0; visibility: hidden; } to { opacity: 1; visibility: visible; } }
    .actions { display: flex; gap: .6rem; margin-top: .3rem; padding-bottom: .2rem; }
    .btn { padding: .5rem 1.3rem; border-radius: 8px; border: 1px solid #8b5e1a; background: #3d2208; color: inherit; font: inherit; font-weight: 700; cursor: pointer; }
    .btn.primary { background: #b8860b; border-color: #d4a017; color: #1a0a00; }
    .spinner { width: 36px; height: 36px; border: 4px solid #5c3a10; border-top-color: #d4a017; border-radius: 50%; animation: spin 1s linear infinite; }
    @keyframes spin { to { transform: rotate(360deg); } }
  `],
})
export class TournamentBracketComponent implements OnInit, OnDestroy {
  t: Tournament | null = null;
  readonly ownTab = isTournamentTab();

  // ── 開局抽籤動畫：七位對手逐一隨機選定（快速切換頭像與人名，由快到慢，最後停在真正抽到的人）──
  /** 抽籤動畫進行中（此時不顯示「開戰」）。 */
  intro = false;
  /** 正在轉動的選手編號。 */
  spinning = -1;
  private spinChar: CharacterInfo | null = null;
  private revealed: boolean[] = [];
  private introStarted = false;
  private introCancelled = false;
  content: WuxiaContent | null = null;

  // ── 角色內心小劇場（文本在 Content/tournament-stories.json，缺文本就略過）──
  story: StoryView | null = null;
  private stories: TournamentStories | null = null;
  /** 已判斷過是否要演小劇場；在這之前先不顯示對戰表，避免對戰表一閃而過。 */
  storyChecked = false;

  private id = '';
  private toGame = false;
  private left = false;
  private subs = new Subscription();

  constructor(
    private signalr: SignalrService,
    private contentService: ContentService,
    private gameState: GameStateService,
    private confirmDialog: ConfirmDialogService,
    private sound: SoundService,
    private router: Router,
    private host: ElementRef<HTMLElement>,
    route: ActivatedRoute,
  ) {
    this.id = route.snapshot.paramMap.get('id') ?? '';
  }

  ngOnInit(): void {
    document.title = '武林盟主爭霸賽｜棋盤論劍闖江湖';
    this.subs.add(this.contentService.content$.subscribe(c => { this.content = c; this.maybeShowStory(); this.maybeStartIntro(); }));
    this.subs.add(this.contentService.stories$.subscribe(s => { this.stories = s; this.maybeShowStory(); this.maybeStartIntro(); }));
    this.subs.add(this.signalr.onTournamentUpdate$.subscribe(t => { if (t.id === this.id) this.apply(t); }));
    // 對局開打（含重連後補發的狀態）：進入對局頁
    this.subs.add(this.signalr.onGameStart$.subscribe(dto => { if (dto.tournamentId === this.id) this.enterGame(dto.roomId); }));
    this.subs.add(this.signalr.onError$.subscribe(({ code }) => {
      if (code === 'TOURNAMENT_NOT_FOUND') this.exit('賽事已結束或已過期');
    }));

    this.signalr.ready
      .then(() => this.signalr.getTournament(this.id))
      .then(t => { if (t) this.apply(t); else if (!this.t) this.exit('賽事已結束或已過期'); })
      .catch(() => this.exit('無法連線到伺服器'));
  }

  ngOnDestroy(): void {
    this.introCancelled = true;
    this.subs.unsubscribe();
    // 沒有進入對局頁就離開（例如瀏覽器上一頁）：結束賽事。
    // 前往對局網址（例如瀏覽器「下一頁」回到已結束的棋局）不算離開，對局頁會再導回對戰表
    if (!this.toGame && !this.left && this.t && !this.router.url.startsWith('/game/')) this.signalr.leaveTournament(this.id).catch(() => { /* 連線中斷時忽略 */ });
  }

  // ── 顯示 ─────────────────────────────────────────────────

  /** 這個位置的選手目前是否要顯示（抽籤動畫中，尚未抽到的位置先隱藏）。 */
  shown(slot: number): boolean {
    if (slot < 0) return false;
    if (!this.intro) return true;
    return this.revealed[slot] || this.spinning === slot;
  }

  charOf(slot: number): CharacterInfo | null {
    return this.spinning === slot ? this.spinChar : this.entrant(slot);
  }

  skipIntro(): void { this.introCancelled = true; }

  /** 目前這個時機該演哪一段：開場／八強勝出／四強勝出（對戰表等待開戰時），奪冠／落敗（賽事結束時）。 */
  private storyKeyFor(t: Tournament): StoryKey | null {
    if (t.phase === 'Finished') return t.result === 'Champion' ? 'champion' : t.result === 'Eliminated' ? 'eliminated' : null;
    if (t.phase !== 'Bracket') return null;
    return t.round === 0 ? 'opening' : t.round === 1 ? 'quarterfinal' : t.round === 2 ? 'semifinal' : null;
  }

  /** 該顯示小劇場時顯示（每個時機每場賽事只演一次，重新整理不重播）；找不到文本就不演、也不記錄。 */
  private maybeShowStory(): void {
    const t = this.t;
    if (this.story || !t || !this.content || !this.stories || this.intro) return;
    this.storyChecked = true;
    const key = this.storyKeyFor(t);
    if (!key) return;
    const storageKey = `wulinchess_story_${t.id}_${key}`;
    if (sessionStorage.getItem(storageKey)) return;
    const main = t.entrants.find(e => e.isMain);
    const raw = main ? this.stories[main.characterId]?.[key] : null;
    const texts = (Array.isArray(raw) ? raw : raw ? [raw] : []).map(x => x.trim()).filter(x => x);
    if (!texts.length) return;
    sessionStorage.setItem(storageKey, '1');

    let n = 0;
    const paragraphs = texts.map(txt =>
      (txt.match(/[^。！？!?]+[。！？!?]*[」』）)]?/g) ?? [txt]).map(sentence => ({ text: sentence, delay: 0.36 + SENT_GAP * n++ })));
    this.story = {
      label: STORY_LABEL[key],
      character: ContentService.findCharacter(this.content, main!.characterId),
      paragraphs,
      fast: false,
      btnDelay: 0.36 + SENT_GAP * n + 0.2,   // 文字全部顯示完才出現按鈕
      button: key === 'champion' || key === 'eliminated' ? '查看結果' : key === 'opening' ? '開始抽籤' : '查看對戰表',
    };
    this.focusStoryButton(this.story.btnDelay);
  }

  private focusStoryButton(delaySec: number): void {
    clearTimeout(this.storyFocusTimer);
    this.storyFocusTimer = setTimeout(() => (this.host.nativeElement.querySelector('.story-btn') as HTMLElement | null)?.focus(), delaySec * 1000 + 700);
  }
  private storyFocusTimer: ReturnType<typeof setTimeout> | undefined;

  /** 點一下卡片：直接顯示全部文字與按鈕。 */
  fastForward(): void {
    if (!this.story || this.story.fast) return;
    this.story.fast = true;
    this.focusStoryButton(0);
  }

  closeStory(): void {
    this.story = null;
    this.maybeStartIntro();
    if (this.t) this.scrollToActiveRound(this.t);   // 看完小劇場、對戰表出現後才捲動橫向捲軸   // 開場小劇場結束後才進入抽籤動畫
  }

  /** 第一次看到本賽事的對戰表時，播放七位對手的抽籤動畫（重新整理不重播）。 */
  private maybeStartIntro(): void {
    const t = this.t;
    if (this.introStarted || !t || !this.content || !this.stories || this.story) return;   // 開場小劇場演完才開始抽籤
    if (t.phase !== 'Bracket' || t.round !== 0 || !t.waitingStart) return;
    const key = `wulinchess_intro_${t.id}`;
    if (sessionStorage.getItem(key)) return;
    sessionStorage.setItem(key, '1');
    this.introStarted = true;
    this.runIntro();
  }

  private async runIntro(): Promise<void> {
    const t = this.t!;
    const pool = this.content!.characters;
    this.revealed = t.entrants.map(e => e.isMain);   // 主玩家一開始就在位置上
    this.intro = true;
    const wait = (ms: number) => new Promise<void>(r => setTimeout(r, ms / 1.3));   // 節奏加快 30%

    for (let slot = 0; slot < t.entrants.length && !this.introCancelled; slot++) {
      if (t.entrants[slot].isMain) continue;
      const target = this.entrant(slot);
      this.spinning = slot;
      let delay = 50;
      let last: CharacterInfo | null = null;
      // 先快後慢：每次切換間隔放大 25%，直到約 0.35 秒就停下
      while (delay < 350 && !this.introCancelled) {
        let pick: CharacterInfo;
        do { pick = pool[Math.floor(Math.random() * pool.length)]; } while (pick === last || pick === target);
        last = pick;
        this.spinChar = pick;
        this.sound.play('tick');
        await wait(delay);
        delay *= 1.25;
      }
      this.spinChar = target;   // 停下，選定
      await wait(this.introCancelled ? 0 : 550);
      this.revealed[slot] = true;
      this.spinning = -1;
      await wait(this.introCancelled ? 0 : 250);
    }
    if (this.introCancelled) this.revealed = this.revealed.map(() => true);
    this.spinning = -1;
    this.intro = false;
  }

  /** 第 r 輪每場佔幾列（八強 2、四強 4、決賽 8）。 */
  span(r: number): number { return 2 << r; }

  /** 主玩家落敗的輪次名稱。 */
  get eliminatedRound(): string {
    const t = this.t!;
    const m = t.rounds.flat().find(x => x.winner >= 0 && x.isMine && !t.entrants[x.winner].isMain);
    return m ? t.roundNames[m.round] : '';
  }

  get variantLabel(): string { return this.t ? VARIANT_LABEL[this.t.variant] : ''; }

  get phaseText(): string {
    const t = this.t!;
    if (t.phase === 'Finished') return t.result === 'Champion' ? '賽事結束・你是武林盟主' : '賽事結束';
    const name = t.roundNames[t.round];
    if (this.intro) return `${name}・抽籤中，正在選出七位對手…`;
    if (t.phase === 'Playing') return `${name}・對局進行中`;
    return t.waitingStart ? `${name}・請按「開戰」進入下一戰` : `${name}・準備開戰`;
  }

  /** 冠軍的選手編號（決賽勝者）。 */
  get champion(): number | null {
    const w = this.t?.rounds[2]?.[0]?.winner ?? -1;
    return w >= 0 ? w : null;
  }

  character(slot: number | null): CharacterInfo | null {
    return slot == null ? null : this.entrant(slot);
  }

  entrant(slot: number): CharacterInfo | null {
    return ContentService.findCharacter(this.content, this.t?.entrants[slot]?.characterId);
  }

  venueName(id: string): string {
    const v: VenueInfo | null = ContentService.findVenue(this.content, id);
    return v?.name ?? id;
  }

  /** 卡片背景：該場地的背景圖，加一層半透明暗色遮罩讓文字清楚又不搶眼。 */
  venueBg(id: string): string | null {
    const bg = ContentService.findVenue(this.content, id)?.background;
    return bg ? `linear-gradient(rgba(26,10,0,0.8), rgba(26,10,0,0.8)), url("${bg}")` : null;
  }

  diffLabel(d: string | null): string {
    return d ? DIFFICULTY_LABEL[d as Difficulty] ?? '' : '';
  }

  // ── 操作 ─────────────────────────────────────────────────

  start(): void {
    if (this.t) this.t.waitingStart = false;   // 立刻隱藏按鈕，避免重複按
    this.signalr.skipBracket(this.id).catch(() => { /* 連線中斷時忽略 */ });
  }

  async leave(): Promise<void> {
    if (this.t && this.t.phase !== 'Finished') {
      const ok = await this.confirmDialog.ask({
        title: '離開賽事', message: '離開後整個賽事將結束，確定要離開嗎？',
        okText: '離開', cancelText: '留下', danger: true,
      });
      if (!ok) return;
    }
    this.left = true;
    // 等伺服器收到再關分頁
    await this.signalr.leaveTournament(this.id).catch(() => { /* 連線中斷時忽略 */ });
    if (this.ownTab) closeTabOrGoLobby(this.router);
    else this.router.navigate(['/lobby']);
  }

  // ── 私有 ─────────────────────────────────────────────────

  private apply(t: Tournament): void {
    this.t = t;
    this.maybeShowStory();
    this.maybeStartIntro();
    this.scrollToActiveRound(t);

    // 重新整理後接回進行中的對局。對局剛結束、賽事尚未推進時仍是 Playing，不可再送回那盤棋
    const game = this.gameState.currentState;
    if (t.phase === 'Playing' && t.roomId && game?.roomId === t.roomId && game.status === GameStatus.InProgress)
      this.enterGame(t.roomId);
    if (t.phase === 'Finished') this.signalr.clearTournamentSession();
    if (t.result === 'Champion') this.cheer(t.id);
  }

  /** 奪得盟主的歡呼聲，每屆只播一次（重新整理不重播）。 */
  private cheer(id: string): void {
    const key = `wulinchess_cheer_${id}`;
    if (sessionStorage.getItem(key)) return;
    sessionStorage.setItem(key, '1');
    this.sound.play('champion');
  }

  private lastScrollKey = '';

  /** 對戰表有橫向捲軸時：八強賽結果出來後把四強賽欄捲到畫面中央；四強賽結果出來後（或賽事結束）捲到最右邊。 */
  private scrollToActiveRound(t: Tournament): void {
    const key = t.phase === 'Finished' ? 'end' : t.round >= 2 ? 'final' : t.round === 1 ? 'semi' : '';
    if (!key || key === this.lastScrollKey || this.intro || this.story || !this.storyChecked) return;   // 小劇場演完才捲
    this.lastScrollKey = key;
    setTimeout(() => {
      const sc = this.host.nativeElement.querySelector('.tree-scroll') as HTMLElement | null;
      if (!sc || sc.scrollWidth <= sc.clientWidth) return;
      let left = sc.scrollWidth;   // 決賽／結束：最右邊
      if (key === 'semi') {
        const semi = sc.querySelectorAll('.cell')[4] as HTMLElement | undefined;   // 第二輪第一場（四強賽欄）
        if (semi) {   // 四強賽那一欄捲到畫面中央
          const r = semi.getBoundingClientRect(), v = sc.getBoundingClientRect();
          left = r.left + r.width / 2 - (v.left + v.width / 2) + sc.scrollLeft;
        }
      }
      sc.scrollTo({ left, behavior: 'smooth' });
    }, 500);   // 對戰表出現後先停頓 0.5 秒再捲動
  }

  private enterGame(roomId: string): void {
    if (this.toGame) return;
    this.toGame = true;
    this.router.navigate(['/game', roomId]);
  }

  private exit(notice: string): void {
    this.left = true;
    this.signalr.clearTournamentSession();
    this.router.navigate(['/lobby'], { state: { notice } });
  }
}
