import { BoardCell } from './board-cell.model';
import { GameStatus, GameVariant, PieceColor } from './enums';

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
  variant: GameVariant;
  /** 以下三項只有象棋使用：下一手方是否被將軍、其合法著法、上一步。 */
  inCheck: boolean;
  legalMoves: BoardMove[];
  lastMove: BoardMove | null;
  /** 象棋中文記譜，一步一筆。 */
  moveList: string[];
  /** 爭霸賽的對局：所屬賽事 ID（一般場地對局為 null）。 */
  tournamentId: string | null;
  /** 我不是這局的玩家（AI 對 AI 的觀戰者）。players[0] 為玩家 A、[1] 為玩家 B。 */
  isSpectator: boolean;
  status: GameStatus;
  currentTurnConnectionId: string | null;
  board: BoardCell[][];   // 暗棋 [4][8]、象棋 [10][9]
  players: PlayerInfo[];
  myConnectionId: string;
  myColor: PieceColor | null;
  isMyTurn: boolean;
  /** 每步限時秒數；null＝不限時（AI 對 AI）。 */
  turnLimitSeconds: number | null;
}

/** 象棋一步著法的起訖點。 */
export interface BoardMove {
  fromRow: number;
  fromCol: number;
  toRow: number;
  toCol: number;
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
  variant: GameVariant;
  inCheck: boolean;
  legalMoves: BoardMove[] | null;
  lastMove: BoardMove | null;
  moveList: string[] | null;
  turnLimitSeconds?: number | null;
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
  inCheck: boolean;
  legalMoves: BoardMove[] | null;
  notation: string | null;
  /** 走子方正在長將／長捉，再重複將判負。 */
  repetitionWarning: 'Check' | 'Chase' | null;
}

/** reason：null＝正常分出勝負；Forfeit＝認輸／中途離開；Disconnect＝斷線未歸；Timeout＝閒置逾時；其餘為象棋規則判定的原因。 */
export type GameOverReason =
  'Forfeit' | 'Disconnect' | 'Timeout' | 'Checkmate' | 'Stalemate' | 'PerpetualCheck' | 'PerpetualChase' | 'Repetition' | 'NaturalLimit'
  | 'Insufficient' | 'MoveLimit' | null;

export interface GameOverDto {
  winnerId: string;
  winnerColor: string;
  reason: GameOverReason;
}
