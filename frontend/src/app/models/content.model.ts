import { GameVariant } from './enums';
import { BoardCellDto } from './game-state.model';

/** 人物的個人絕技（絕技暗棋）。 */
export interface CharacterSkill {
  id: string;
  name: string;
  description: string;
}

export interface CharacterInfo {
  id: string;
  name: string;
  title: string;
  sect: string;
  color: string;
  avatar: string | null;
  /** 尚未開放絕技的人物為 null。 */
  skill?: CharacterSkill | null;
}

export interface VenueTheme {
  primary: string;
  background: string;
  boardFrame: string;
}

export interface VenueInfo {
  id: string;
  name: string;
  description: string;
  openingLine: string;
  theme: VenueTheme;
  background: string | null;
  /** 對局頁的背景音樂。 */
  music?: string | null;
}

export interface WuxiaContent {
  characters: CharacterInfo[];
  venues: VenueInfo[];
  /** 對戰中可送出的罐頭訊息（所有人物共用）。 */
  quickChats?: string[];
}

export type VenueState = 'Empty' | 'Waiting' | 'Playing';

/** AI 難度代碼（由弱到強）。 */
export type Difficulty = 'Easy' | 'Normal' | 'Advanced' | 'Hard' | 'Master';

export const DIFFICULTIES: Difficulty[] = ['Easy', 'Normal', 'Advanced', 'Hard', 'Master'];

/** 難度以武林身份呈現。 */
export const DIFFICULTY_LABEL: Record<Difficulty, string> = {
  Easy: '工讀生', Normal: '入門弟子', Advanced: '大師兄', Hard: '掌門人', Master: '一代宗師',
};
export type SeatType = 'Human' | 'Ai';

/** 場地上的座位概況（依序為玩家 A、B）。isPending = 等待線上玩家加入的真人空位。 */
export interface SeatInfo {
  characterId: string;
  isAi: boolean;
  difficulty: Difficulty | null;
  isPending: boolean;
}

export interface VenueStatus {
  venueId: string;
  state: VenueState;
  seats: SeatInfo[];
  variant: GameVariant;
}

/** 建立對局時送給伺服器的座位設定；第二個真人座位由加入者自選角色（characterId 為 null）。 */
export interface MatchSeat {
  type: SeatType;
  characterId: string | null;
  difficulty: Difficulty | null;
}

export interface DialogueDto {
  roomId: string;
  connectionId: string;
  characterId: string;
  event: 'Opening' | 'CaptureBig' | 'LostBig' | 'HitByCannon' | 'Win' | 'Lose' | 'FlipGeneral' | 'NearDefeat' | 'Check' | 'CaptureGeneral' | 'QuickChat';
  text: string;
}

export interface OverviewPlayer {
  characterId: string;
  color: string | null;
  isTurn: boolean;
  isConnected: boolean;
  isWinner: boolean;
  isAi: boolean;
  difficulty: Difficulty | null;
  isPending: boolean;
}

export interface VenueOverview {
  venueId: string;
  state: VenueState | 'Finished';
  board: BoardCellDto[] | null;
  players: OverviewPlayer[];
  isDraw: boolean;
  spectators: number;
  variant: GameVariant;
}
