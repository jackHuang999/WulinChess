import { Component, OnDestroy, OnInit } from '@angular/core';
import { Subscription } from 'rxjs';
import { SignalrService } from '../../core/services/signalr.service';
import { ContentService } from '../../core/services/content.service';
import {
  CharacterInfo, DIFFICULTY_LABEL, Difficulty, OverviewPlayer, VenueOverview, WuxiaContent
} from '../../models/content.model';
import { BoardCellDto } from '../../models/game-state.model';
import { PIECE_LABELS } from '../../models/piece-labels';
import { VARIANT_LABEL } from '../../models/enums';

/** 後台總覽：同時顯示所有場地的即時棋盤。 */
@Component({
  selector: 'app-admin-overview',
  standalone: false,
  templateUrl: './admin-overview.component.html',
  styleUrls: ['./admin-overview.component.scss'],
})
export class AdminOverviewComponent implements OnInit, OnDestroy {
  content: WuxiaContent | null = null;
  /** 象棋縮圖的格線座標（以格距為單位）。 */
  readonly ranks = Array.from({ length: 10 }, (_, i) => i + 0.5);
  readonly innerFiles = Array.from({ length: 7 }, (_, i) => i + 1.5);
  overview: Record<string, VenueOverview> = {};
  connected = false;
  errorMsg = '';

  private subs = new Subscription();

  constructor(private signalr: SignalrService, private contentService: ContentService) {}

  ngOnInit(): void {
    this.subs.add(this.contentService.content$.subscribe({
      next: c => this.content = c,
      error: () => this.errorMsg = '無法載入場地資料',
    }));
    this.subs.add(this.signalr.onOverviewUpdated$.subscribe(list => this.setAll(list)));
    this.subs.add(this.signalr.onVenueBoardUpdated$.subscribe(v =>
      this.overview = { ...this.overview, [v.venueId]: v }));

    this.signalr.ready
      .then(() => this.signalr.watchOverview())
      .then(list => {
        this.setAll(list);
        this.connected = true;
      })
      .catch(() => this.errorMsg = '無法連線到伺服器');
  }

  ngOnDestroy(): void { this.subs.unsubscribe(); }

  get counts(): { playing: number; waiting: number; idle: number } {
    const states = (this.content?.venues ?? []).map(v => this.overview[v.id]?.state ?? 'Empty');
    return {
      playing: states.filter(s => s === 'Playing').length,
      waiting: states.filter(s => s === 'Waiting').length,
      idle: states.filter(s => s === 'Empty' || s === 'Finished').length,
    };
  }

  get wideColumns(): number {
    return Math.max(1, Math.ceil((this.content?.venues.length ?? 0) / 2));
  }

  character(id: string): CharacterInfo | null {
    return ContentService.findCharacter(this.content, id);
  }

  nameOf(p: OverviewPlayer | undefined): string {
    if (!p) return '';
    if (p.isPending) return '等待加入';
    return this.character(p.characterId)?.name ?? '無名氏';
  }

  difficultyLabel(d: Difficulty | null): string {
    return d ? `AI·${DIFFICULTY_LABEL[d]}` : '';
  }

  variantText(o: VenueOverview | undefined): string {
    return o && o.state !== 'Empty' ? VARIANT_LABEL[o.variant] : '';
  }

  stateText(o: VenueOverview | undefined): string {
    switch (o?.state) {
      case 'Waiting':  return '等待對手';
      case 'Playing':  return '對戰中';
      case 'Finished': return '已結束';
      default:         return '空戰場';
    }
  }

  footerText(o: VenueOverview | undefined): string {
    if (!o) return '';
    switch (o.state) {
      case 'Waiting':  return `${this.nameOf(o.players.find(p => !p.isPending && !p.isAi))} 等候挑戰`;
      case 'Playing': {
        const turn = o.players.find(p => p.isTurn);
        const watching = o.spectators > 0 ? `・觀戰 ${o.spectators} 人` : '';
        return turn ? `輪到 ${this.nameOf(turn)}${watching}` : watching;
      }
      case 'Finished': {
        const winner = o.players.find(p => p.isWinner);
        return o.isDraw ? '和局' : winner ? `${this.nameOf(winner)} 獲勝` : '對局結束';
      }
      default: return '';
    }
  }

  label(cell: BoardCellDto): string {
    return PIECE_LABELS[cell.pieceColor ?? '']?.[cell.pieceType ?? ''] ?? '';
  }

  private setAll(list: VenueOverview[]): void {
    this.overview = Object.fromEntries(list.map(v => [v.venueId, v]));
  }
}
