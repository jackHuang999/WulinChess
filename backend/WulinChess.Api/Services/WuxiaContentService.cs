using System.Text.Json;
using WulinChess.Api.Dtos;
using WulinChess.Api.Models;
using WulinChess.Api.Models.Enums;

namespace WulinChess.Api.Services;

/// <summary>啟動時載入 Content/wuxia.json（位置見 <see cref="ContentPaths"/>），提供人物、場地與台詞。</summary>
public sealed class WuxiaContentService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly Dictionary<string, WuxiaCharacter> _characters = new();
    private readonly Dictionary<string, WuxiaVenue> _venues = new();

    public WuxiaContentService(ContentPaths? paths = null)
    {
        var path = (paths ?? ContentPaths.Default).File("wuxia.json");
        var content = JsonSerializer.Deserialize<WuxiaContent>(File.ReadAllText(path), JsonOptions)
                      ?? throw new InvalidOperationException($"{path} 內容為空");

        foreach (var c in content.Characters)
        {
            if (string.IsNullOrWhiteSpace(c.Id) || !_characters.TryAdd(c.Id, c))
                throw new InvalidOperationException($"{path}：人物 id「{c.Id}」空白或重複");
            c.Lines = new Dictionary<string, List<string>>(c.Lines, StringComparer.OrdinalIgnoreCase);
            c.XiangqiLines = new Dictionary<string, List<string>>(c.XiangqiLines, StringComparer.OrdinalIgnoreCase);
        }
        foreach (var v in content.Venues)
        {
            if (string.IsNullOrWhiteSpace(v.Id) || !_venues.TryAdd(v.Id, v))
                throw new InvalidOperationException($"{path}：場地 id「{v.Id}」空白或重複");
        }
        if (_characters.Count == 0 || _venues.Count == 0)
            throw new InvalidOperationException($"{path}：至少需要一位人物與一個場地");

        Venues = content.Venues;
        Public = new PublicContentDto(
            content.Characters.Select(c => new CharacterDto(c.Id, c.Name, c.Title, c.Sect, c.Color, c.Avatar, SkillInfo(c.Id))).ToList(),
            content.Venues,
            content.QuickChats);
        QuickChats = content.QuickChats;
        SkillCounter = content.SkillCounter;
    }

    /// <summary>絕技被識破時的對白。</summary>
    public SkillCounterLines SkillCounter { get; }

    private static CharacterSkillDto? SkillInfo(string characterId) =>
        Skills.SkillCatalog.For(characterId) is { } s ? new CharacterSkillDto(s.Id, s.Name, s.Description) : null;

    /// <summary>罐頭訊息（依索引取用，客戶端只送索引，不能送任意文字）。</summary>
    public IReadOnlyList<string> QuickChats { get; }

    public PublicContentDto Public { get; }
    public IReadOnlyList<WuxiaVenue> Venues { get; }

    public bool HasCharacter(string? id) => id != null && _characters.ContainsKey(id);

    public WuxiaVenue? GetVenue(string? id) => id != null && _venues.TryGetValue(id, out var v) ? v : null;

    /// <summary>隨機取一句該人物在此事件的台詞；{opponent} 會換成對手的名字。沒有台詞時回傳 null。</summary>
    public string? PickLine(string characterId, DialogueEvent ev, string? opponentCharacterId,
        GameVariant variant = GameVariant.Dark)
    {
        if (!_characters.TryGetValue(characterId, out var character)) return null;
        var key = JsonNamingPolicy.CamelCase.ConvertName(ev.ToString());
        List<string>? lines = null;
        if (variant == GameVariant.Xiangqi) character.XiangqiLines.TryGetValue(key, out lines);
        if (lines is not { Count: > 0 }) character.Lines.TryGetValue(key, out lines);
        if (lines is not { Count: > 0 }) return null;

        // 絕技暗棋：有些人物的吃將台詞喊的正是自己的絕技名，改用沒撞名的那句，免得像是又放了一次絕技
        if (variant == GameVariant.DarkSkill && ev == DialogueEvent.CaptureGeneral &&
            Skills.SkillCatalog.For(characterId) is { } skill)
        {
            var others = lines.Where(l => !l.Contains(skill.Name)).ToList();
            if (others.Count > 0) lines = others;
        }

        var opponentName = opponentCharacterId != null && _characters.TryGetValue(opponentCharacterId, out var o)
            ? o.Name
            : "閣下";
        return lines[Random.Shared.Next(lines.Count)].Replace("{opponent}", opponentName);
    }
}
