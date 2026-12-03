import { Component, Input } from '@angular/core';
import { BoardCell } from '../../../../models/board-cell.model';
import { PIECE_LABELS } from '../../../../models/piece-labels';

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

  get label(): string {
    if (!this.cell || this.cell.isEmpty) return '';
    //if (this.cell.isFaceDown) return '？';
    if (this.cell.isFaceDown) return ' ';
    const colorKey = this.cell.pieceColor ?? '';
    const typeKey  = this.cell.pieceType ?? '';
    return PIECE_LABELS[colorKey]?.[typeKey] ?? typeKey;
  }
}
