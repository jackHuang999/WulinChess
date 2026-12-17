import { Component, HostListener, OnDestroy, OnInit } from '@angular/core';
import { appPathname } from './core/base-path';
import { SignalrService } from './core/services/signalr.service';
import { GameStateService } from './core/services/game-state.service';
import { SoundService } from './core/services/sound.service';
import { MusicService } from './core/services/music.service';
import { IntroMusic } from './core/intro-music';

/** 本次瀏覽（分頁）是否已顯示過開場封面；重新整理不會再出現，關掉分頁後重開才會 */
const SPLASH_SEEN_KEY = 'wulinchess_splash_seen';
/** 沒有開場音樂時（音樂已關閉或載入失敗），封面圖載入完成後的停留時間（毫秒） */
const SPLASH_HOLD_MS = 2000;
/** 淡出時間（毫秒），需與 scss 的 transition 一致 */
const SPLASH_FADE_MS = 1500;
/** 圖片或音樂一直載不進來時的保底時間（毫秒），避免卡在封面 */
const SPLASH_FALLBACK_MS = 4000;

@Component({
  selector: 'app-root',
  standalone: false,
  template: `
    <router-outlet></router-outlet>
    <app-confirm-dialog></app-confirm-dialog>

    <!-- 首次進入首頁的開場封面：大張封面圖搭配開場音樂，播完淡出進入首頁；點一下可提早進入 -->
    <div class="splash" *ngIf="showSplash" [class.leaving]="splashLeaving" (click)="onSplashTap()">
      <img class="splash-cover" src="assets/wuxia/cover.webp" alt="" (load)="onCoverReady()" (error)="onCoverReady()" />
      <h1 class="splash-title">棋盤論劍闖江湖</h1>
      <p class="splash-subtitle">武林群俠，棋局論英雄</p>
      <button type="button" class="splash-enter" *ngIf="needTap">點一下進入江湖</button>
      <p class="splash-skip" *ngIf="introPlaying">點一下跳過</p>
    </div>
  `,
  styles: [`
    .splash {
      position: fixed;
      inset: 0;
      z-index: 10000;
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      gap: 0.6rem;
      padding: 1rem;
      background: #1a0a00;
      color: #f5deb3;
      opacity: 1;
      transition: opacity 1.5s ease;
      cursor: pointer;
    }
    .splash.leaving { opacity: 0; pointer-events: none; }
    .splash-cover {
      width: min(78vw, 46vh, 420px);
      height: auto;
      filter: drop-shadow(0 6px 18px rgba(0, 0, 0, 0.7));
    }
    .splash-title {
      margin: 0.4rem 0 0;
      font-size: clamp(1.8rem, 10vw, 3.2rem);
      white-space: nowrap;
      color: #d4a017;
      text-shadow: 0 0 12px rgba(212, 160, 23, 0.65);
    }
    .splash-subtitle {
      margin: 0;
      opacity: 0.65;
      letter-spacing: 0.3em;
      white-space: nowrap;
    }
    .splash-enter {
      margin-top: 1.2rem;
      padding: 0.7rem 1.8rem;
      border: 1px solid #d4a017;
      border-radius: 999px;
      background: rgba(212, 160, 23, 0.15);
      color: #ffe08a;
      font: inherit;
      font-size: 1.1rem;
      letter-spacing: 0.2em;
      cursor: pointer;
      animation: splash-pulse 1.6s ease-in-out infinite alternate;
    }
    .splash-skip {
      position: absolute;
      bottom: 1.2rem;
      margin: 0;
      font-size: 0.85rem;
      opacity: 0.45;
    }
    @keyframes splash-pulse {
      from { box-shadow: 0 0 0 rgba(212, 160, 23, 0); }
      to   { box-shadow: 0 0 18px rgba(212, 160, 23, 0.8); }
    }
  `],
})
export class AppComponent implements OnInit, OnDestroy {
  showSplash = this.shouldShowSplash();
  splashLeaving = false;
  /** 瀏覽器不允許自動播放：等使用者點一下才開始開場。 */
  needTap = false;
  introPlaying = false;

  private splashTimer?: ReturnType<typeof setTimeout>;
  private splashFallback?: ReturnType<typeof setTimeout>;
  private splashStarted = false;
  private intro: IntroMusic | null = null;
  private coverReady!: () => void;
  private readonly cover = new Promise<void>(resolve => this.coverReady = resolve);

  // GameStateService 須在開局前就訂閱 GameStart，否則對局頁載入時已錯過開局狀態
  // SoundService 也在此建立：在大廳的第一次點擊就能啟用音訊
  constructor(private signalr: SignalrService, _gameState: GameStateService, _sound: SoundService, private music: MusicService) {
    if (this.showSplash) {
      sessionStorage.setItem(SPLASH_SEEN_KEY, '1');
      this.splashFallback = setTimeout(() => this.startSilentSplash(), SPLASH_FALLBACK_MS);
      this.prepareIntro();
    }
  }

  async ngOnInit(): Promise<void> {
    await this.signalr.startConnection();
  }

  ngOnDestroy(): void {
    clearTimeout(this.splashTimer);
    clearTimeout(this.splashFallback);
    this.intro?.stop();
  }

  onCoverReady(): void { this.coverReady(); }

  /** 點封面：等待點擊時開始開場，已在播放時提早進入首頁。 */
  async onSplashTap(): Promise<void> {
    if (this.needTap) {
      this.needTap = false;
      if (await this.intro!.unlock()) this.startIntro();
      else this.startSilentSplash();
    } else if (this.splashStarted) {
      this.intro?.stop();
      this.leaveSplash();
    }
  }

  @HostListener('document:keydown', ['$event'])
  onSplashKey(e: KeyboardEvent): void {
    if (!this.showSplash || this.splashLeaving || !['Enter', ' ', 'Escape'].includes(e.key)) return;
    e.preventDefault();
    this.onSplashTap();
  }

  /** 封面圖與音樂都就緒後開場；音樂已關閉或無法載入時維持短暫停留的無聲封面。 */
  private async prepareIntro(): Promise<void> {
    const [intro] = await Promise.all([this.music.enabled ? IntroMusic.load() : null, this.cover]);
    if (this.splashStarted) { intro?.stop(); return; }   // 保底時間已到
    if (!intro) { this.startSilentSplash(); return; }
    this.intro = intro;
    clearTimeout(this.splashFallback);
    if (await intro.unlock()) this.startIntro();
    else this.needTap = true;
  }

  private startIntro(): void {
    if (this.splashStarted) return;
    this.splashStarted = true;
    this.introPlaying = true;
    this.intro!.play();
    // 畫面淡出與音樂結束同時完成
    this.splashTimer = setTimeout(() => this.leaveSplash(), Math.max(0, this.intro!.durationMs - SPLASH_FADE_MS));
  }

  /** 封面圖載入完成才開始計時，確保使用者實際看到滿 2 秒 */
  private startSilentSplash(): void {
    if (this.splashStarted) return;
    this.splashStarted = true;
    clearTimeout(this.splashFallback);
    this.splashTimer = setTimeout(() => this.leaveSplash(), SPLASH_HOLD_MS);
  }

  private leaveSplash(): void {
    if (this.splashLeaving) return;
    clearTimeout(this.splashTimer);
    this.splashLeaving = true;
    this.introPlaying = false;
    this.splashTimer = setTimeout(() => (this.showSplash = false), SPLASH_FADE_MS);
  }

  /** 只在以「首頁」網址（/ 或 /lobby，不含查詢參數）進入、且本次瀏覽尚未顯示過時顯示。
   *  邀請連結、對局頁、後台、舊的 /lobby?venue= 都直接進入，不插播封面。 */
  private shouldShowSplash(): boolean {
    try {
      if (sessionStorage.getItem(SPLASH_SEEN_KEY)) return false;
    } catch {
      return false;
    }
    const pathname = appPathname();
    const { search } = window.location;
    return !search && (pathname === '/' || pathname === '/lobby' || pathname === '/lobby/');
  }
}
