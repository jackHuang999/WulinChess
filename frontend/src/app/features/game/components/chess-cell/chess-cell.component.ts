import { Component, Input } from '@angular/core';
import { BoardCell } from '../../../../models/board-cell.model';
import { PIECE_LABELS } from '../../../../models/piece-labels';
import { PeekedPieceDto, SkillEffectDto } from '../../../../models/game-state.model';

const EFFECT_LABEL: Record<string, string> = { Protect: '盾', NoCapture: '封', Detonate: '爆', Freeze: '定', Poison: '毒', Truce: '封', Rise: '升', Slant: '斜', Gap: '隔', Flying: '飛', Leap: '躍' };
const EFFECT_TITLE: Record<string, string> = {
  Protect: '死守襄陽：對手的將／帥以外吃不到它',
  NoCapture: '生死符：它不能吃子',
  Detonate: '玉石俱焚：誰吃它誰自爆（將／帥除外）',
  Freeze: '以靜制動：它不能移動，也不能吃子',
  Poison: '蛇毒：倒數歸零時它會自己消失',
  Truce: '佛門止戈：全場都不能吃子',
  Rise: '黯然銷魂：這一手它可以吃大一級的棋子',
  Slant: '醉劍斜斬：這一手它可以斜走或斜吃',
  Gap: '獨孤劍意：這一手它可以隔一個空格吃子',
  Flying: '金輪飛擊：這一手它可以像砲一樣隔一子吃子',
  Leap: '凌波微步：這一手它可以走兩步',
};

@Component({
  selector: 'app-chess-cell',
  standalone: false,
  templateUrl: './chess-cell.component.html',
  styleUrls: ['./chess-cell.component.scss'],
})
export class ChessCellComponent {
  @Input() cell!: BoardCell;
  @Input() isSelected = false;
  @Input() isHighlighted = false;  // 可移動目標高亮
  @Input() isDragging = false;     // 拖曳中（降低不透明度）
  @Input() skillCandidate = false; // 絕技可選的目標
  @Input() skillPicked = false;    // 絕技已選的目標
  @Input() effect: SkillEffectDto | null = null;   // 這枚棋子身上生效中的絕技效果
  @Input() peek: PeekedPieceDto | null = null;     // 偷看到的暗子（只有自己看得到）

  get effectLabel(): string { return this.effect ? EFFECT_LABEL[this.effect.kind] ?? '' : ''; }
  get effectTitle(): string { return this.effect ? EFFECT_TITLE[this.effect.kind] ?? '' : ''; }
  get peekLabel(): string {
    return this.peek ? PIECE_LABELS[this.peek.pieceColor]?.[this.peek.pieceType] ?? '' : '';
  }

  get label(): string {
    if (!this.cell || this.cell.isEmpty) return '';
    //if (this.cell.isFaceDown) return '？';
    if (this.cell.isFaceDown) return ' ';
    const colorKey = this.cell.pieceColor ?? '';
    const typeKey  = this.cell.pieceType ?? '';
    return PIECE_LABELS[colorKey]?.[typeKey] ?? typeKey;
  }
}
