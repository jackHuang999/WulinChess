using System.Collections.Concurrent;
using WulinChess.Api.Models;
using WulinChess.Api.Services.Interfaces;

namespace WulinChess.Api.Services;

public class GameRoomService : IGameRoomService
{
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new();

    public GameRoom CreateRoom(string roomId, IGameLogicService rules)
    {
        var room = new GameRoom { RoomId = roomId, VenueId = roomId, Variant = rules.Variant, Board = rules.CreateBoard() };
        _rooms[roomId] = room;
        return room;
    }

    public GameRoom? GetRoom(string roomId) =>
        _rooms.TryGetValue(roomId, out var room) ? room : null;

    public GameRoom? GetRoomByConnectionId(string connectionId) =>
        _rooms.Values
            .OrderBy(r => r.Status == Models.Enums.GameStatus.Finished ? 1 : 0)
            .FirstOrDefault(r => r.Players.Any(p => p.ConnectionId == connectionId));

    public List<GameRoom> GetRoomsByConnectionId(string connectionId) =>
        _rooms.Values
            .Where(r => r.Players.Any(p => p.ConnectionId == connectionId) || r.Spectators.Contains(connectionId))
            .ToList();

    public bool TryReconnect(string roomId, string newConnectionId, string oldConnectionId)
    {
        if (!_rooms.TryGetValue(roomId, out var room)) return false;

        // 觀戰者重連：換成新的連線 ID 即可
        if (room.Spectators.Remove(oldConnectionId))
        {
            room.DisconnectedSpectators.Remove(oldConnectionId);
            room.Spectators.Add(newConnectionId);
            return true;
        }

        var player = room.Players.FirstOrDefault(p => p.ConnectionId == oldConnectionId && p.IsHuman);
        if (player == null) return false;

        player.ConnectionId = newConnectionId;
        player.IsConnected = true;
        player.LastSeen = DateTime.UtcNow;

        // 若這局是此玩家的回合，更新 CurrentTurnConnectionId
        if (room.CurrentTurnConnectionId == oldConnectionId)
            room.CurrentTurnConnectionId = newConnectionId;

        return true;
    }

    public void RemoveRoom(string roomId) => _rooms.TryRemove(roomId, out _);

    public IEnumerable<GameRoom> GetExpiredRooms(TimeSpan timeout)
    {
        var cutoff = DateTime.UtcNow - timeout;
        return _rooms.Values.Where(r => r.LastActivityAt < cutoff).ToList();
    }
}
