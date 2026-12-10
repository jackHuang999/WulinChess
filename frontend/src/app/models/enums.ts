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

/** 棋種：標準暗棋（4×8）、標準象棋（10×9）、絕技暗棋（4×8，真人可發動人物絕技）。 */
export type GameVariant = 'Dark' | 'Xiangqi' | 'DarkSkill';

export const VARIANT_LABEL: Record<GameVariant, string> = { Dark: '標準暗棋', Xiangqi: '標準象棋', DarkSkill: '絕技暗棋' };

export enum GameStatus {
  Waiting    = 'Waiting',
  InProgress = 'InProgress',
  Finished   = 'Finished',
}
