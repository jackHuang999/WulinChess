import { Component, Input, Output, EventEmitter } from '@angular/core';
import { GameState } from '../../../../models/game-state.model';
import { GameStatus } from '../../../../models/enums';
import { isVenueTab } from '../../../../core/venue-tab';

@Component({
  selector: 'app-game-info',
  standalone: false,
  templateUrl: './game-info.component.html',
  styleUrls: ['./game-info.component.scss'],
})
export class GameInfoComponent {
  /** 從場地總覽另開的分頁：結束後按鈕為「關閉分頁」。 */
  readonly venueTab = isVenueTab();

  @Input() state: GameState | null = null;
  /** 觀戰者（AI 對 AI）：隨時可離開，狀態文字由外部提供。 */
  @Input() spectating = false;
  @Input() statusOverride = '';
  /** 對局結束後的狀態文字，與結算畫面相同（依 GameOver 的勝方；尚未收到前為空）。 */
  @Input() resultText = '';
  @Input() errorMsg = '';
  @Input() opponentDisconnected = false;
  @Input() reconnectSeconds = 0;
  @Input() canProposeDraw = false;
  @Input() drawPending    = false;
  @Input() drawProposed   = false;
  /** 爭霸賽：可手動提出的和局（lottery＝重打次數用完，改為抽籤）。 */
  @Input() tournamentDraw: { lottery: boolean } | null = null;
  @Input() isTournament = false;
  /** 象棋：顯示「棋譜」按鈕（寬螢幕棋譜固定顯示，按鈕隱藏）。 */
  @Input() showMoveListToggle = false;
  @Output() toggleMoveList = new EventEmitter<void>();
  @Output() tournamentDrawClick = new EventEmitter<void>();
  @Output() backToLobby  = new EventEmitter<void>();
  @Output() proposeDraw  = new EventEmitter<void>();
  @Output() acceptDraw   = new EventEmitter<void>();
  @Output() declineDraw  = new EventEmitter<void>();
  @Output() resign       = new EventEmitter<void>();

  GameStatus = GameStatus;

  /** 爭霸賽提和按鈕：重打次數用完時，暗棋抽籤、象棋比子力判定。 */
  get drawButtonText(): string {
    if (!this.tournamentDraw?.lottery) return '和局重新再戰';
    return this.state?.variant === 'Xiangqi' ? '和局判定勝負' : '和局抽籤';
  }

  get statusText(): string {
    if (this.statusOverride) return this.statusOverride;
    if (!this.state) return '';
    if (this.state.status === GameStatus.Finished) return this.resultText;
    if (this.spectating) return '';
    return this.state.isMyTurn ? '輪到您行動' : '等待對手…';
  }
}
