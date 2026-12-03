import { GameVariant } from './enums';

export interface TournamentEntrant {
  characterId: string;
  isMain: boolean;
  difficulty: string | null;
}

export interface TournamentMatch {
  round: number;
  index: number;
  venueId: string;
  /** 選手編號（0~7）；尚未決定為 -1。 */
  a: number;
  b: number;
  winner: number;
  byLottery: boolean;
  /** 象棋：重賽仍和，以終局子力判定。 */
  byMaterial: boolean;
  redos: number;
  isMine: boolean;
  difficulty: string | null;
}

export interface Tournament {
  id: string;
  mode: 'Human' | 'Ai';
  phase: 'Bracket' | 'Playing' | 'Finished';
  round: number;
  roundNames: string[];
  entrants: TournamentEntrant[];
  rounds: TournamentMatch[][];
  result: 'Champion' | 'Eliminated' | 'Closed' | null;
  notice: string | null;
  roomId: string | null;
  /** 對戰表正在等主玩家按「開戰」。 */
  waitingStart: boolean;
  variant: GameVariant;
}

/** 內心小劇場的時機：開場、八強勝出、四強勝出、決賽勝出、落敗淘汰。 */
export type StoryKey = 'opening' | 'quarterfinal' | 'semifinal' | 'champion' | 'eliminated';
/** 人物 id → 各時機的文本（字串或段落陣列；空白則不顯示）。 */
export type TournamentStories = Record<string, Partial<Record<StoryKey, string | string[]>>>;
