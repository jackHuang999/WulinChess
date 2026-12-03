export enum PieceType {
  General  = 'General',
  Advisor  = 'Advisor',
  Elephant = 'Elephant',
  Chariot  = 'Chariot',
  Horse    = 'Horse',
  Cannon   = 'Cannon',
  Soldier  = 'Soldier',
}

export enum PieceColor {
  Red   = 'Red',
  Black = 'Black',
}

/** 棋種：暗棋（4×8）或全盤象棋（10×9）。 */
export type GameVariant = 'Dark' | 'Xiangqi';

export const VARIANT_LABEL: Record<GameVariant, string> = { Dark: '暗棋', Xiangqi: '象棋' };

export enum GameStatus {
  Waiting    = 'Waiting',
  InProgress = 'InProgress',
  Finished   = 'Finished',
}
