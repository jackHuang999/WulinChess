using WulinChess.Api.Models;

namespace WulinChess.Api.Services.Interfaces;

public interface IGameRoomService
{
    /// <summary>建立房間，棋種與起始盤面由 rules 決定。</summary>
    GameRoom CreateRoom(string roomId, IGameLogicService rules);
    GameRoom? GetRoom(string roomId);
    GameRoom? GetRoomByConnectionId(string connectionId);
    /// <summary>此連線參與（玩家或觀戰）的所有房間。</summary>
    List<GameRoom> GetRoomsByConnectionId(string connectionId);
    bool TryReconnect(string roomId, string newConnectionId, string oldConnectionId);
    void RemoveRoom(string roomId);
    IEnumerable<GameRoom> GetExpiredRooms(TimeSpan timeout);
}
