/** 絕技演出的時間軸（毫秒，從收到 SkillUsed 起算）：橫幅出現 → 射出流星 → 流星打到棋子（標籤出現、換位發生）。 */
export const SKILL_METEOR_AT_MS = 2000;
export const SKILL_METEOR_FLIGHT_MS = 550;
/** 流星打到第一枚棋子的時刻。 */
export const SKILL_IMPACT_MS = SKILL_METEOR_AT_MS + SKILL_METEOR_FLIGHT_MS;
