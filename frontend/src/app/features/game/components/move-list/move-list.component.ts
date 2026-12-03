import { Component, ElementRef, EventEmitter, Input, OnChanges, Output, SimpleChanges, ViewChild } from '@angular/core';

/** 象棋棋譜：一回合一列（紅、黑各一步）。寬螢幕固定在右側，窄螢幕由按鈕開合。 */
@Component({
  selector: 'app-move-list',
  standalone: false,
  templateUrl: './move-list.component.html',
  styleUrls: ['./move-list.component.scss'],
})
export class MoveListComponent implements OnChanges {
  /** 一步一筆，第一筆是紅方。 */
  @Input() moves: string[] = [];
  /** 窄螢幕是否展開。 */
  @Input() open = false;
  @Output() closed = new EventEmitter<void>();

  @ViewChild('scroller') scroller?: ElementRef<HTMLElement>;

  rounds: { no: number; red: string; black: string }[] = [];

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['moves'])
      this.rounds = Array.from({ length: Math.ceil(this.moves.length / 2) }, (_, i) =>
        ({ no: i + 1, red: this.moves[2 * i], black: this.moves[2 * i + 1] ?? '' }));
    // 有新著法或剛展開時捲到最後
    setTimeout(() => {
      const el = this.scroller?.nativeElement;
      if (el) el.scrollTop = el.scrollHeight;
    });
  }
}
