import { Component, Input } from '@angular/core';
import { CharacterInfo } from '../../models/content.model';

/** 人物頭像：有圖片用圖片，否則以名字首字與代表色顯示。 */
@Component({
  selector: 'app-avatar',
  standalone: false,
  template: `
    <div class="avatar"
         [style.width.px]="size" [style.height.px]="size"
         [style.border-color]="character?.color ?? '#8b5e1a'"
         [style.background]="character?.avatar ? '#1a0a00' : (character?.color ?? '#3a2410')">
      <img *ngIf="character?.avatar as src" [src]="src" [alt]="character?.name ?? ''" />
      <span *ngIf="!character?.avatar" [style.font-size.px]="size * 0.46">
        {{ character?.name?.charAt(0) ?? '？' }}
      </span>
    </div>
  `,
  styles: [`
    :host { display: inline-flex; flex-shrink: 0; }
    .avatar {
      border-radius: 50%;
      border: 2px solid;
      overflow: hidden;
      display: flex;
      align-items: center;
      justify-content: center;
      box-shadow: 0 2px 6px rgba(0, 0, 0, 0.5);
    }
    img { width: 100%; height: 100%; object-fit: cover; }
    span { color: #fff8e6; font-weight: 900; text-shadow: 0 1px 3px rgba(0, 0, 0, 0.6); line-height: 1; }
  `],
})
export class AvatarComponent {
  @Input() character: CharacterInfo | null = null;
  @Input() size = 48;
}
