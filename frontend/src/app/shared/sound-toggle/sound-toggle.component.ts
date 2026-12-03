import { Component } from '@angular/core';
import { SoundService } from '../../core/services/sound.service';

/** 音效開關按鈕；設定存在 localStorage，所有分頁共用。 */
@Component({
  selector: 'app-sound-toggle',
  standalone: false,
  template: `
    <button type="button" (click)="sound.toggleMuted()" [class.muted]="sound.muted"
            [attr.aria-pressed]="sound.muted"
            [title]="sound.muted ? '開啟音效' : '關閉音效'"
            [attr.aria-label]="sound.muted ? '開啟音效' : '關閉音效'">
      <svg viewBox="0 0 24 24" width="18" height="18" aria-hidden="true">
        <path fill="currentColor" d="M4 9h4l5-4.5v15L8 15H4z"/>
        <path *ngIf="!sound.muted" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"
              d="M16 9a4 4 0 0 1 0 6M18.5 6.5a7.5 7.5 0 0 1 0 11"/>
        <path *ngIf="sound.muted" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"
              d="M16 9l5 6M21 9l-5 6"/>
      </svg>
    </button>
  `,
  styles: [`
    :host { display: inline-flex; vertical-align: middle; }
    button {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 32px;
      height: 32px;
      padding: 0;
      border-radius: 6px;
      border: 1px solid #8b5e1a;
      background: rgba(0, 0, 0, 0.35);
      color: #f5deb3;
      cursor: pointer;
    }
    button:hover { background: rgba(139, 94, 26, 0.5); }
    button.muted { opacity: 0.6; }
  `],
})
export class SoundToggleComponent {
  constructor(public sound: SoundService) {}
}
