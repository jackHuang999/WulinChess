import { Component, ElementRef, EventEmitter, Input, OnChanges, Output, SimpleChanges } from '@angular/core';
import { BoardCell } from '../../../../models/board-cell.model';
import { PieceColor, PieceType } from '../../../../models/enums';
import { BoardMove } from '../../../../models/game-state.model';

interface Point { row: number; col: number; }

/** 指標移動超過這個距離（px）才視為拖曳，否則是點選。 */
const DRAG_THRESHOLD = 8;

/**
 * 象棋棋盤：SVG 畫格線，棋子放在交叉點上。只負責顯示與選子；
 * 合法著法由伺服器下發（legalMoves），這裡不判斷規則。
 */
@Component({
  selector: 'app-xiangqi-board',
  standalone: false,
  templateUrl: './xiangqi-board.component.html',
  styleUrls: ['./xiangqi-board.component.scss'],
})
export class XiangqiBoardComponent implements OnChanges {
  @Input() board!: BoardCell[][];                 // [10][9]
  /** 執黑時旋轉 180 度，自己永遠在下方。 */
  @Input() flipped = false;
  /** 目前是否接受我的操作。 */
  @Input() canMove = false;
  @Input() myColor: PieceColor | null = null;
  @Input() legalMoves: BoardMove[] = [];
  @Input() lastMove: BoardMove | null = null;
  /** 正被將軍的一方（無將軍時為 null）。 */
  @Input() checkedColor: PieceColor | null = null;
  /** 輪到對手時加上遮罩。 */
  @Input() dimmed = false;
  /** 剛走完的一步（播放滑入動畫用）與被吃的位置。 */
  @Input() moveAnim: BoardMove | null = null;
  @Input() captureAnim: Point | null = null;
  @Output() move = new EventEmitter<BoardMove>();

  selected: Point | null = null;

  // 拖曳走子（滑鼠與觸控共用指標事件）
  private press: { point: Point; pointerId: number; x: number; y: number } | null = null;
  /** 正在拖曳的棋子起點。 */
  dragFrom: Point | null = null;
  dragOver: Point | null = null;
  ghost = { x: 0, y: 0 };
  /** 拖曳放開後瀏覽器可能再送一次 click，需忽略。 */
  private suppressClick = false;

  /** 畫面上由左到右、由上到下的 90 個交叉點（座標為棋盤座標）。 */
  points: Point[] = [];

  /** SVG 以格距為單位；交叉點位於 (欄 + 0.5, 列 + 0.5)。 */
  readonly horizontals = Array.from({ length: 10 }, (_, i) => i + 0.5);
  readonly innerFiles = Array.from({ length: 7 }, (_, i) => i + 1.5);

  constructor(private host: ElementRef<HTMLElement>) { this.buildPoints(); }

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['flipped']) this.buildPoints();
    // 盤面更新或輪次結束後，先前的選子不再有效
    if (changes['board'] || !this.canMove) {
      this.selected = null;
      this.cancelDrag();
    }
  }

  private buildPoints(): void {
    this.points = Array.from({ length: 90 }, (_, i) => {
      const row = Math.floor(i / 9), col = i % 9;
      return this.flipped ? { row: 9 - row, col: 8 - col } : { row, col };
    });
  }

  trackPoint(_: number, p: Point): number { return p.row * 9 + p.col; }

  cell(p: Point): BoardCell { return this.board[p.row][p.col]; }

  isSelected(p: Point): boolean { return this.selected?.row === p.row && this.selected?.col === p.col; }

  /** 選取中棋子可以走到這一點。 */
  isTarget(p: Point): boolean {
    const s = this.selected;
    return !!s && this.legalMoves.some(m => m.fromRow === s.row && m.fromCol === s.col && m.toRow === p.row && m.toCol === p.col);
  }

  isLastFrom(p: Point): boolean { return this.lastMove?.fromRow === p.row && this.lastMove?.fromCol === p.col; }
  isLastTo(p: Point): boolean { return this.lastMove?.toRow === p.row && this.lastMove?.toCol === p.col; }

  isCheckedGeneral(p: Point): boolean {
    const c = this.cell(p);
    return !!this.checkedColor && c.pieceType === PieceType.General && c.pieceColor === this.checkedColor;
  }

  isArriving(p: Point): boolean { return this.moveAnim?.toRow === p.row && this.moveAnim?.toCol === p.col; }

  isCaptured(p: Point): boolean { return this.captureAnim?.row === p.row && this.captureAnim?.col === p.col; }

  /** 滑入動畫的起點偏移（以格距為單位換算成 CSS）。 */
  offset(axis: 'x' | 'y'): string {
    const m = this.moveAnim;
    if (!m) return '0px';
    const d = (axis === 'x' ? m.fromCol - m.toCol : m.fromRow - m.toRow) * (this.flipped ? -1 : 1);
    return `calc(var(--cell-size) * ${d})`;
  }

  /** 這一點上是目前可以操作的己方棋子。 */
  isMovable(p: Point): boolean {
    const c = this.cell(p);
    return this.canMove && !c.isEmpty && c.pieceColor === this.myColor;
  }

  isDragSource(p: Point): boolean { return this.dragFrom?.row === p.row && this.dragFrom?.col === p.col; }

  isDragOver(p: Point): boolean { return this.dragOver?.row === p.row && this.dragOver?.col === p.col; }

  onPoint(p: Point): void {
    if (!this.canMove || this.suppressClick) return;
    if (this.isMovable(p)) {
      this.selected = this.isSelected(p) ? null : p;
      return;
    }
    if (this.selected) this.tryMove(p);
  }

  /** 把選取中的棋子走到 p。 */
  private tryMove(p: Point): void {
    const s = this.selected!;
    // 不合法的目標也送出，由伺服器回覆原因（例如「必須先應將」）；選子保留以便重選落點
    const legal = this.isTarget(p);
    this.move.emit({ fromRow: s.row, fromCol: s.col, toRow: p.row, toCol: p.col });
    if (legal) this.selected = null;
  }

  // ── 拖曳 ─────────────────────────────────────────────────

  onPointerDown(e: PointerEvent, p: Point): void {
    if (e.button !== 0 || !e.isPrimary || !this.isMovable(p)) return;
    this.press = { point: p, pointerId: e.pointerId, x: e.clientX, y: e.clientY };
    // 指標移出起點後，後續事件仍送到這個按鈕
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
  }

  onPointerMove(e: PointerEvent): void {
    if (this.press?.pointerId !== e.pointerId) return;
    if (!this.dragFrom) {
      if (Math.hypot(e.clientX - this.press.x, e.clientY - this.press.y) < DRAG_THRESHOLD) return;
      this.dragFrom = this.press.point;
      this.selected = this.press.point;   // 拖起時同樣標出可走的點
    }
    this.ghost = { x: e.clientX, y: e.clientY };
    this.dragOver = this.pointAt(e.clientX, e.clientY);
  }

  onPointerUp(e: PointerEvent): void {
    if (this.press?.pointerId !== e.pointerId) return;
    const from = this.dragFrom;
    this.cancelDrag();
    if (!from) return;                    // 沒有拖動：交給 click 處理

    this.suppressClick = true;
    setTimeout(() => this.suppressClick = false);
    const target = this.pointAt(e.clientX, e.clientY);
    if (target && (target.row !== from.row || target.col !== from.col)) this.tryMove(target);
    else this.selected = null;            // 放回原處或棋盤外：取消
  }

  cancelDrag(): void {
    this.press = null;
    this.dragFrom = null;
    this.dragOver = null;
  }

  /** 畫面座標下的交叉點（不在本棋盤上則為 null）。 */
  private pointAt(x: number, y: number): Point | null {
    const el = document.elementFromPoint(x, y)?.closest<HTMLElement>('.point');
    if (!el || !this.host.nativeElement.contains(el)) return null;
    return { row: Number(el.dataset['row']), col: Number(el.dataset['col']) };
  }
}
