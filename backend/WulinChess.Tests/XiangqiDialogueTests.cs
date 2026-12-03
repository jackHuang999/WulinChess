using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using WulinChess.Api.Dtos;
using WulinChess.Api.Hubs;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;
using WulinChess.Api.Services;
using WulinChess.Api.Services.Xiangqi;

namespace WulinChess.Tests;

public class XiangqiDialogueTests
{
    private const string RedId = "red", BlackId = "black";

    private readonly FakeHub _hub = new();
    private readonly XiangqiLogicService _logic = new();
    private readonly WuxiaContentService _content = new();
    private readonly GameEventService _events;

    public XiangqiDialogueTests() =>
        _events = new GameEventService(_hub, new GameRoomService(), _content, NullLogger<GameEventService>.Instance);

    private static GameRoom Room(string fen)
    {
        var position = XiangqiPosition.FromFen(fen);
        var room = new GameRoom
        {
            RoomId = "test", Variant = GameVariant.Xiangqi, Status = GameStatus.InProgress,
            Board = position.ToBoard(),
            CurrentTurnConnectionId = position.SideToMove == XiangqiPosition.Red ? RedId : BlackId,
        };
        room.Players.Add(new Player { ConnectionId = RedId, Color = PieceColor.Red, CharacterId = "guojing" });
        room.Players.Add(new Player { ConnectionId = BlackId, Color = PieceColor.Black, CharacterId = "saodiseng" });
        return room;
    }

    /// <summary>走一步並廣播；回傳這一步送出的事件：棋步、台詞（說話者:事件）與結算。</summary>
    private async Task<List<string>> Move(GameRoom room, int fr, int fc, int tr, int tc)
    {
        var mover = room.CurrentTurnConnectionId!;
        Assert.True(_logic.ValidateMove(room, mover, fr, fc, tr, tc).IsValid);
        var result = _logic.ExecuteMove(room, fr, fc, tr, tc);
        _hub.Sent.Clear();
        await _events.BroadcastMoveAsync(room, mover, room.Board[tr, tc]!.Type, result);
        return _hub.Sent
            .Where(s => s.Method is "PieceMoved" or "Dialogue" or "GameOver")
            .Select(s => s.Argument is DialogueDto d ? $"{d.ConnectionId}:{d.Event}" : s.Method)
            .ToList();
    }

    [Fact]
    public async Task Checkmate_ShowsTheMoveThenTheUltimateThenTheResult()
    {
        var room = Room("4k4/R8/8R/9/9/9/9/9/9/3K5 w");

        var events = await Move(room, 2, 8, 0, 8);

        Assert.Equal(new[] { "PieceMoved", "red:CaptureGeneral", "GameOver", "red:Win", "black:Lose" }, events);
        Assert.Equal(GameStatus.Finished, room.Status);
    }

    [Fact]
    public async Task Stalemate_AlsoPlaysTheUltimate()
    {
        var events = await Move(Room("3k5/9/8R/9/9/9/9/9/9/4K4 w"), 2, 8, 1, 8);

        Assert.Contains("red:CaptureGeneral", events);
    }

    [Fact]
    public async Task Draw_HasNoUltimate()
    {
        var events = await Move(Room("3k5/9/9/9/9/9/9/9/4p4/4K4 w"), 9, 4, 8, 4);

        Assert.Equal(new[] { "PieceMoved", "GameOver" }, events);
    }

    [Fact]
    public async Task Check_IsAnnouncedAtMostOnceEverySixPlies()
    {
        // 紅車來回將軍
        var room = Room("4k4/9/9/9/9/R8/9/9/9/3K5 w");
        (int, int, int, int)[] line = { (5, 0, 5, 4), (0, 4, 0, 5), (5, 4, 5, 5), (0, 5, 0, 4), (5, 5, 5, 4), (0, 4, 0, 5), (5, 4, 5, 5) };
        var spoke = new List<bool>();
        for (int i = 0; i < line.Length; i++)
        {
            var (a, b, c, d) = line[i];
            var events = await Move(room, a, b, c, d);
            if (i % 2 == 0) spoke.Add(events.Contains("red:Check"));
        }

        Assert.Equal(new[] { true, false, false, true }, spoke);   // 第 1、7 步

        _logic.StartGame(room);
        Assert.Empty(room.CheckLineAt);
    }

    [Fact]
    public async Task CapturingAChariot_BothSidesSpeak()
    {
        // 雙方子力相當：紅車吃黑車
        var events = await Move(Room("3k4r/9/9/9/8r/9/9/9/8R/5K2R w"), 8, 8, 4, 8);

        Assert.Equal(new[] { "PieceMoved", "red:CaptureBig", "black:LostBig" }, events);
    }

    [Fact]
    public async Task CannonTakingAHorse_IsHitByCannon_ButAdvisorCaptureIsSilent()
    {
        var horse = await Move(Room("3k4r/9/9/9/8n/8p/9/9/8C/R4K3 w"), 8, 8, 4, 8);
        Assert.Equal(new[] { "PieceMoved", "black:HitByCannon" }, horse);

        var advisor = await Move(Room("3k4r/9/9/9/8a/9/9/9/8R/5K3 w"), 8, 8, 4, 8);
        Assert.Equal(new[] { "PieceMoved" }, advisor);
    }

    [Fact]
    public async Task FallingFarBehind_IsSaidOnlyOnce()
    {
        // 黑方原本落後一車（900），再丟一馬就超過一車半
        var room = Room("3k5/9/9/9/8n/n8/9/9/8R/R4K3 w");

        var first = await Move(room, 8, 8, 4, 8);
        Assert.Contains("black:NearDefeat", first);

        await Move(room, 0, 3, 1, 3);
        var second = await Move(room, 9, 0, 5, 0);
        Assert.DoesNotContain("black:NearDefeat", second);
    }

    [Fact]
    public void EveryCharacter_HasCheckLines_AndDarkLinesAreUnaffected()
    {
        foreach (var c in _content.Public.Characters)
        {
            Assert.NotNull(_content.PickLine(c.Id, DialogueEvent.Check, null, GameVariant.Xiangqi));
            Assert.Null(_content.PickLine(c.Id, DialogueEvent.Check, null));            // 暗棋沒有將軍台詞
            Assert.NotNull(_content.PickLine(c.Id, DialogueEvent.NearDefeat, null, GameVariant.Xiangqi));
            Assert.NotNull(_content.PickLine(c.Id, DialogueEvent.Win, null, GameVariant.Xiangqi));   // 沿用通用台詞
        }
    }
}
