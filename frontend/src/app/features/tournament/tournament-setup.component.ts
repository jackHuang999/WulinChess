import { Component, ElementRef, OnDestroy, OnInit, ViewChild } from '@angular/core';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { SignalrService } from '../../core/services/signalr.service';
import { ContentService } from '../../core/services/content.service';
import { closeTabOrGoLobby, isTournamentTab } from '../../core/venue-tab';
import {
  CharacterInfo, DIFFICULTIES, DIFFICULTY_LABEL, Difficulty, WuxiaContent
} from '../../models/content.model';
import { GameVariant, VARIANT_LABEL } from '../../models/enums';

/** 武林盟主爭霸賽的賽事設定：選真人下棋或 AI 代打、選人物（AI 另選強度）。 */
@Component({
  selector: 'app-tournament-setup',
  standalone: false,
  template: `
    <div class="page">
      <header>
        <h1>武林盟主爭霸賽</h1>
        <p>八位高手兩兩對決，三輪過後誕生武林盟主</p>
      </header>

      <p class="error" *ngIf="errorMsg">{{ errorMsg }}</p>
      <div class="spinner" *ngIf="!content && !errorMsg"></div>

      <section class="panel" *ngIf="content">
        <h2>① 棋種</h2>
        <div class="diff-row">
          <button type="button" *ngFor="let v of variants" class="diff variant"
                  [class.on]="variant === v.id" (click)="variant = v.id">{{ v.label }}</button>
        </div>
        <p class="hint" *ngIf="variant === 'Xiangqi'">全盤象棋：和局重賽一次（換色），仍和比終局子力；真人下場超過 10 分鐘沒下棋即淘汰。</p>

        <h2>② 參賽方式</h2>
        <div class="mode-row">
          <button type="button" class="mode" [class.on]="mode === 'Human'" (click)="mode = 'Human'">
            <strong>親自下場</strong>
            <span>自己連下三場，對手皆為 AI</span>
          </button>
          <button type="button" class="mode" [class.on]="mode === 'Ai'" (click)="mode = 'Ai'">
            <strong>AI 代打</strong>
            <span>選好人物與強度，你在場邊觀戰</span>
          </button>
        </div>

        <ng-container *ngIf="mode === 'Ai'">
          <h2>AI 強度</h2>
          <div class="diff-row">
            <button type="button" *ngFor="let d of difficulties" class="diff"
                    [class.on]="difficulty === d.id" (click)="difficulty = d.id">{{ d.label }}</button>
          </div>
        </ng-container>

        <h2>③ 選擇你的人物</h2>
        <div class="grid">
          <button type="button" class="char" *ngFor="let c of content.characters"
                  [class.on]="characterId === c.id" (click)="pickCharacter(c.id)">
            <app-avatar [character]="c" [size]="56"></app-avatar>
            <span class="name">{{ c.name }}</span>
            <span class="sect">{{ c.title }}</span>
          </button>
        </div>
        <p class="hint">其餘七位對手會從剩下的人物中隨機抽出；對手強度依輪次遞增（入門弟子 → 大師兄 → 一代宗師）。</p>

        <div class="actions">
          <button type="button" class="btn" (click)="back()">{{ ownTab ? '關閉分頁' : '返回大廳' }}</button>
          <button type="button" class="btn primary" #startBtn [disabled]="!characterId || submitting" (click)="start()">
            {{ submitting ? '建立中…' : '開始賽事' }}
          </button>
        </div>
      </section>
    </div>
  `,
  styles: [`
    .page { min-height: 100vh; background: #1a0a00; color: #f5deb3; padding: 1.5rem 1rem 2.5rem;
            display: flex; flex-direction: column; align-items: center; gap: 1rem; }
    header { text-align: center; }
    h1 { margin: 0; color: #d4a017; font-size: clamp(1.5rem, 6vw, 2.3rem); text-shadow: 0 0 10px rgba(212,160,23,.55); }
    header p { margin: .3rem 0 0; opacity: .7; }
    h2 { margin: 1.1rem 0 .6rem; font-size: 1.05rem; color: #d4a017; }
    .panel { width: 100%; max-width: 760px; background: rgba(60,30,5,.55); border: 1px solid #5c3a10;
             border-radius: 12px; padding: .5rem 1.1rem 1.2rem; }
    .error { color: #ff8a80; }
    .mode-row { display: grid; grid-template-columns: 1fr 1fr; gap: .6rem; }
    .mode { display: flex; flex-direction: column; gap: .25rem; padding: .8rem; border-radius: 10px; text-align: left;
            background: #2a1505; border: 2px solid #5c3a10; color: inherit; cursor: pointer; font: inherit; }
    .mode span { font-size: .8rem; opacity: .7; }
    .mode.on { border-color: #d4a017; background: #3d2208; }
    .diff-row { display: flex; flex-wrap: wrap; gap: .5rem; }
    .diff { padding: .45rem .9rem; border-radius: 999px; border: 2px solid #5c3a10; background: #2a1505;
            color: inherit; cursor: pointer; font: inherit; }
    .diff.on { border-color: #d4a017; background: #4a2a0a; }
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(92px, 1fr)); gap: .5rem; }
    .char { display: flex; flex-direction: column; align-items: center; gap: .2rem; padding: .55rem .3rem;
            border-radius: 10px; border: 2px solid #5c3a10; background: #2a1505; color: inherit; cursor: pointer; font: inherit; }
    .char.on { border-color: #d4a017; background: #4a2a0a; box-shadow: 0 0 10px rgba(212,160,23,.4); }
    .name { font-weight: 700; font-size: .9rem; }
    .sect { font-size: .7rem; opacity: .6; }
    .hint { font-size: .8rem; opacity: .65; margin: .9rem 0 0; }
    .actions { display: flex; justify-content: space-between; gap: .6rem; margin-top: 1.2rem; }
    .btn { padding: .65rem 1.4rem; border-radius: 8px; border: 1px solid #8b5e1a; background: #3d2208;
           color: inherit; font: inherit; font-weight: 700; cursor: pointer; }
    .btn.primary { background: #b8860b; border-color: #d4a017; color: #1a0a00; }
    .btn:disabled { opacity: .45; cursor: not-allowed; }
    .btn:focus-visible, .btn.primary:focus { outline: 3px solid #ffd27a; outline-offset: 2px; }
    .spinner { width: 36px; height: 36px; border: 4px solid #5c3a10; border-top-color: #d4a017; border-radius: 50%;
               animation: spin 1s linear infinite; }
    @keyframes spin { to { transform: rotate(360deg); } }
  `],
})
export class TournamentSetupComponent implements OnInit, OnDestroy {
  readonly ownTab = isTournamentTab();
  readonly difficulties = DIFFICULTIES.map(id => ({ id, label: DIFFICULTY_LABEL[id] }));
  content: WuxiaContent | null = null;
  mode: 'Human' | 'Ai' = 'Human';
  variant: GameVariant = 'Dark';
  readonly variants = (['Dark', 'Xiangqi'] as GameVariant[]).map(id => ({ id, label: VARIANT_LABEL[id] }));
  difficulty: Difficulty = 'Advanced';
  characterId = '';
  errorMsg = '';
  submitting = false;
  private subs = new Subscription();
  @ViewChild('startBtn') startBtn?: ElementRef<HTMLButtonElement>;

  constructor(private signalr: SignalrService, private contentService: ContentService, private router: Router) {}

  /** 選定人物後自動捲到底，並把焦點移到「開始賽事」，直接按 Enter／空白鍵即可開賽。 */
  pickCharacter(id: string): void {
    this.characterId = id;
    setTimeout(() => {
      const btn = this.startBtn?.nativeElement;
      if (!btn) return;
      btn.focus({ preventScroll: true });
      window.scrollTo({ top: document.documentElement.scrollHeight, behavior: 'smooth' });   // 捲到頁面最底（含下方留白）
    });
  }

  ngOnInit(): void {
    document.title = '武林盟主爭霸賽｜棋盤論劍闖江湖';
    this.subs.add(this.contentService.content$.subscribe({
      next: c => { this.content = c; this.characterId ||= c.characters[0]?.id ?? ''; },
      error: () => this.errorMsg = '無法載入人物資料',
    }));
    this.subs.add(this.signalr.onError$.subscribe(({ message }) => { this.errorMsg = message; this.submitting = false; }));
  }

  ngOnDestroy(): void { this.subs.unsubscribe(); }

  character(id: string): CharacterInfo | null { return ContentService.findCharacter(this.content, id); }

  back(): void {
    if (this.ownTab) closeTabOrGoLobby(this.router);
    else this.router.navigate(['/lobby']);
  }

  async start(): Promise<void> {
    if (!this.characterId || this.submitting) return;
    this.errorMsg = '';
    this.submitting = true;
    try {
      await this.signalr.ready;
      const t = await this.signalr.createTournament(
        this.mode, this.characterId, this.mode === 'Ai' ? this.difficulty : null, this.variant);
      if (t) this.router.navigate(['/tournament', t.id]);
      else this.submitting = false;   // 錯誤訊息由 onError$ 顯示
    } catch {
      this.errorMsg = '連線失敗，請稍後再試';
      this.submitting = false;
    }
  }
}
