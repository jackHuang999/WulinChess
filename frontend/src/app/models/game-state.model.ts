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

/** 棋盤上的一格。 */
export interface CellRef { row: number; col: number; }

/** 公開的絕技效果（kind：Protect 護盾、NoCapture 封印、Detonate 自爆陷阱）。 */
export interface SkillEffectDto {
  kind: 'Protect' | 'NoCapture' | 'Detonate' | 'Freeze' | 'Truce' | 'Poison' | 'Rise' | 'Slant' | 'Gap' | 'Flying' | 'Leap';
  row: number;
  col: number;
  remaining: number;
  ownerConnectionId: string;
}

export interface SkillSeatDto {
  connectionId: string;
  characterId: string;
  skillId: string | null;
  name: string | null;
  description: string | null;
  used: boolean;
}

export interface SkillPublicDto { seats: SkillSeatDto[]; effects: SkillEffectDto[]; }

/** 偷看到的暗子（只有發動者本人收到）。 */
export interface PeekedPieceDto { row: number; col: number; pieceType: string; pieceColor: string; }

export interface SkillUsedDto {
  roomId: string;
  connectionId: string;
  characterId: string;
  skillId: string;
  name: string;
  text: string;
  cells: CellRef[];
  board: BoardCellDto[];
  effects: SkillEffectDto[];
  /** 棋子互換了位置（張無忌、黃藥師）：等流星打到才換盤面。 */
  swapped?: boolean;
  /** 被對手識破：沒有任何效果，只演出橫幅與雙方對白。 */
  countered?: boolean;
}

/** 自己的絕技面板：Status＝Available｜NoSkill｜Used｜TooEarly｜TooFewPieces｜NoTarget｜NotHuman｜NotRunning。 */
export interface SkillViewDto {
  status: 'Available' | 'NoSkill' | 'Used' | 'TooEarly' | 'TooFewPieces' | 'NoTarget' | 'NotHuman' | 'NotRunning';
  skillId: string | null;
  name: string | null;
  description: string | null;
  targetCount: number;
  candidates: CellRef[];
  movesUntilAvailable: number;
  peeked: PeekedPieceDto[];
  /** Enhanced＝這一手有加強走法｜SecondFlip＝可再翻一枚（或略過）｜BonusMove＝可再走一步（或略過）；null＝一般。 */
  mode?: 'Enhanced' | 'SecondFlip' | 'BonusMove' | null;
  /** mode 有值時，這一手新增的可走位置。 */
  extraMoves?: BoardMove[] | null;
  /** 兩階段選目標（蕭峰）：選了第一個目標後，第二個目標可選的格子。 */
  next?: { from: CellRef; to: CellRef[] }[] | null;
}

/** 略過額外一步後換手。 */
export interface SkillStepSkippedDto {
  roomId: string;
  nextTurnConnectionId: string;
  winnerId: string | null;
  removed: CellRef[] | null;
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
  /** 絕技暗棋：各真人座位的絕技與生效中的效果；其他棋種為空。 */
  skillSeats: SkillSeatDto[];
  skillEffects: SkillEffectDto[];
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
  skill?: SkillPublicDto | null;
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
  /** 絕技暗棋：這手之後因絕技消失的棋子（蛇毒）。 */
  removed?: CellRef[] | null;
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
  /** 絕技暗棋：走子方吃了鰲拜保護的棋子而自爆，走到目標格的棋子已一併移出棋盤。 */
  detonated?: boolean;
  /** 絕技暗棋：這手之後因絕技消失的棋子（蛇毒）。 */
  removed?: CellRef[] | null;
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
