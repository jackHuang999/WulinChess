using WulinChess.Api.Models;

namespace WulinChess.Api.Services.Interfaces;

public interface IAiPlayerService
{
    /// <summary>
    /// 在背景以 0.8 秒延遲觸發 AI 落子，並廣播結果給房間內的真人玩家。
    /// </summary>
    Task TriggerAiMoveAsync(GameRoom room);
}
