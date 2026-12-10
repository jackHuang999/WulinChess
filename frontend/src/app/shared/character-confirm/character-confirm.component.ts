import { Component, ElementRef, EventEmitter, HostListener, Input, Output, ViewChild } from '@angular/core';
import { CharacterInfo } from '../../models/content.model';

/**
 * 絕技暗棋選角確認視窗：先看人物簡介與絕技說明，按「確認選取」才真的選定。
 * 「取消」、點視窗外、按 Esc 都只關閉視窗，原本的選擇不變。
 */
@Component({
  selector: 'app-character-confirm',
  standalone: false,
  template: `
    <div class="backdrop" *ngIf="character as c" (click)="cancelled.emit()">
      <div class="dialog" role="dialog" aria-modal="true" [attr.aria-label]="c.name"
           [style.--role-color]="c.color" (click)="$event.stopPropagation()">
        <div class="head">
          <app-avatar [character]="c" [size]="72"></app-avatar>
          <div class="who">
            <div class="name">{{ c.name }}</div>
            <div class="meta">{{ c.title }}</div>
            <div class="meta sect">{{ c.sect }}</div>
          </div>
        </div>
        <div class="skill" *ngIf="c.skill as s; else none">
          <div class="skill-tag">個人絕技</div>
          <div class="skill-name">{{ s.name }}</div>
          <p class="skill-desc">{{ s.description }}</p>
          <p class="skill-rule">每局限用一次，雙方各自前 3 手不能用；發動不佔手，發動後仍要照常翻牌或走子。發動時可能被對手識破而失效（一般對戰 25%）。</p>
        </div>
        <ng-template #none>
          <div class="skill none"><div class="skill-tag">個人絕技</div><p class="skill-desc">這位俠士的絕技尚未修練成熟。</p></div>
        </ng-template>
        <div class="actions">
          <button type="button" class="btn cancel" (click)="cancelled.emit()">取消</button>
          <button #okBtn type="button" class="btn ok" (click)="confirmed.emit()">確認選取</button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .backdrop {
      position: fixed; inset: 0; z-index: 1000;
      display: flex; align-items: center; justify-content: center;
      padding: 1rem; overflow-y: auto;
      background: rgba(10, 4, 0, 0.72); backdrop-filter: blur(2px);
      animation: fade .15s ease-out;
    }
    .dialog {
      width: min(400px, 100%); max-height: 100%; overflow-y: auto;
      margin: auto; padding: 1.3rem 1.2rem 1.1rem; border-radius: 14px;
      background: #2d1a00; border: 2px solid var(--role-color, #d4a017);
      box-shadow: 0 0 24px rgba(212, 160, 23, 0.3), 0 16px 40px rgba(0, 0, 0, 0.8);
      color: #f5deb3; animation: pop .18s cubic-bezier(0.175, 0.885, 0.32, 1.275);
    }
    .head { display: flex; align-items: center; gap: .9rem; margin-bottom: 1rem; }
    .name { font-size: 1.4rem; font-weight: 900; color: #ffe08a; letter-spacing: .08em; }
    .meta { font-size: .9rem; opacity: .85; }
    .sect { opacity: .6; }
    .skill {
      padding: .8rem .9rem; border-radius: 10px; margin-bottom: 1rem;
      background: rgba(0, 0, 0, .3); border-left: 4px solid var(--role-color, #d4a017);
    }
    .skill-tag { font-size: .75rem; letter-spacing: .15em; opacity: .7; }
    .skill-name { font-size: 1.2rem; font-weight: 900; margin: .15rem 0 .35rem; color: #fff3c9; }
    .skill-desc { margin: 0 0 .5rem; line-height: 1.6; }
    .skill-rule { margin: 0; font-size: .8rem; opacity: .65; line-height: 1.5; }
    .skill.none .skill-desc { margin: .3rem 0 0; opacity: .7; }
    .actions { display: flex; gap: .7rem; }
    .btn {
      flex: 1; padding: .7rem .5rem; border-radius: 8px; border: none;
      font: inherit; font-size: 1rem; font-weight: bold; cursor: pointer; transition: filter .15s;
    }
    .btn:hover { filter: brightness(1.15); }
    .btn:focus-visible { outline: 2px solid #ffe08a; outline-offset: 2px; }
    .cancel { background: #5a3e14; color: #f5deb3; }
    .ok { background: #d4a017; color: #1a0a00; }
    @keyframes fade { from { opacity: 0; } }
    @keyframes pop { from { opacity: 0; transform: scale(.9); } }
  `],
})
export class CharacterConfirmComponent {
  /** 要確認的人物；null＝不顯示視窗。 */
  @Input() character: CharacterInfo | null = null;
  @Output() confirmed = new EventEmitter<void>();
  @Output() cancelled = new EventEmitter<void>();

  @ViewChild('okBtn') set okBtn(el: ElementRef<HTMLButtonElement> | undefined) { el?.nativeElement.focus(); }

  @HostListener('document:keydown.escape')
  onEscape(): void { if (this.character) this.cancelled.emit(); }
}
