import { BoardCell } from './board-cell.model';
import { GameStatus, PieceColor } from './enums';

export interface PlayerInfo {
  connectionId: string;
  color: PieceColor | null;
  characterId: string;
  isAi: boolean;
  aiDifficulty: string | null;
  isMain?: boolean;
}

export interface GameState {
  roomId: string;
  venueId: string;
  /** 爭霸賽的對局：所屬賽事 ID（一般場地對局為 null）。 */
  tournamentId: string | null;
  /** 我不是這局的玩家（AI 對 AI 的觀戰者）。players[0] 為玩家 A、[1] 為玩家 B。 */
  isSpectator: boolean;
  status: GameStatus;
  currentTurnConnectionId: string | null;
  board: BoardCell[][];   // [4][8]
  players: PlayerInfo[];
  myConnectionId: string;
  myColor: PieceColor | null;
  isMyTurn: boolean;
}

// DTOs 從後端接收（camelCase）
export interface GameStateDto {
  roomId: string;
  status: string;
  currentTurnConnectionId: string | null;
  board: BoardCellDto[];
  players: PlayerInfoDto[];
  venueId: string;
  tournamentId?: string | null;
}

export interface BoardCellDto {
  row: number;
  col: number;
  isEmpty: boolean;
  isFaceDown: boolean;
  pieceType: string | null;
  pieceColor: string | null;
}

export interface PlayerInfoDto {
  connectionId: string;
  color: string | null;
  characterId: string;
  isAi: boolean;
  aiDifficulty: string | null;
  isMain?: boolean;
}

export interface FlipResultDto {
  row: number;
  col: number;
  pieceType: string;
  pieceColor: string;
  nextTurnConnectionId: string;
  winnerId: string | null;
  idleMoveWarning: boolean;
}

export interface MoveResultDto {
  fromRow: number;
  fromCol: number;
  toRow: number;
  toCol: number;
  isCapture: boolean;
  capturedPieceType: string | null;
  nextTurnConnectionId: string;
  winnerId: string | null;
  perpetualChaseWarning: boolean;
  idleMoveWarning: boolean;
}

/** reason：null＝正常分出勝負；Forfeit＝認輸／中途離開；Disconnect＝斷線未歸；Timeout＝閒置逾時。 */
export type GameOverReason = 'Forfeit' | 'Disconnect' | 'Timeout' | null;

export interface GameOverDto {
  winnerId: string;
  winnerColor: string;
  reason: GameOverReason;
}
