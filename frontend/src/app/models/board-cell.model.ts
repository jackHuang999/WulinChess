import { PieceColor, PieceType } from './enums';

export interface BoardCell {
  row: number;
  col: number;
  isEmpty: boolean;
  isFaceDown: boolean;
  pieceType: PieceType | null;
  pieceColor: PieceColor | null;
}
