import { Component, Input, OnChanges, OnDestroy, SimpleChanges } from '@angular/core';
import { CharacterInfo } from '../../../../models/content.model';

/** 對局中的人物面板：頭像、名號、陣營、輪到誰，以及台詞氣泡。 */
@Component({
  selector: 'app-player-panel',
  standalone: false,
  templateUrl: './player-panel.component.html',
  styleUrls: ['./player-panel.component.scss'],
})
export class PlayerPanelComponent implements OnChanges, OnDestroy {
  /** 台詞逐字出現的速度（毫秒／字）。 */
  static readonly TYPE_MS = 60;

  @Input() character: CharacterInfo | null = null;
  @Input() label = '';
  @Input() colorText = '';
  @Input() active = false;
  @Input() bubble = '';
  /** 上方面板的氣泡往下顯示，下方面板往上顯示，避免超出畫面。 */
  @Input() bubbleBelow = false;
  /** 大絕招台詞（吃將帥）：泡泡改為金色發光樣式。 */
  @Input() bubbleUltimate = false;
  /** 開局抽籤動畫的「先攻／後攻」大標籤；空字串表示不顯示。 */
  @Input() order: '' | '先攻' | '後攻' = '';
  /** 動畫已停下：先攻方放光，後攻方變暗。 */
  @Input() orderFinal = false;
  /** 這一步剩餘秒數（輪到真人且有限時才有值）。 */
  @Input() countdown: number | null = null;

  /** 已打出的字數；尚未打出的部分以透明字佔位，泡泡大小一開始就固定，不會邊打邊跳動。 */
  typed = 0;
  private typeTimer?: ReturnType<typeof setInterval>;

  get shownText(): string { return [...this.bubble].slice(0, this.typed).join(''); }
  get restText(): string { return [...this.bubble].slice(this.typed).join(''); }

  ngOnChanges(changes: SimpleChanges): void {
    if (!changes['bubble']) return;
    clearInterval(this.typeTimer);
    this.typed = 0;
    const total = [...this.bubble].length;
    if (total === 0) return;
    this.typeTimer = setInterval(() => {
      if (++this.typed >= total) clearInterval(this.typeTimer);
    }, PlayerPanelComponent.TYPE_MS);
  }

  ngOnDestroy(): void { clearInterval(this.typeTimer); }
}
