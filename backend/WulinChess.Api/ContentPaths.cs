namespace WulinChess.Api;

/// <summary>內容檔（人物、台詞、開局庫等 JSON）所在資料夾，由啟動外殼決定。</summary>
public sealed record ContentPaths(string Directory)
{
    /// <summary>桌機版：執行檔旁的 Content 資料夾。</summary>
    public static ContentPaths Default { get; } = new(Path.Combine(AppContext.BaseDirectory, "Content"));

    public string File(string name) => Path.Combine(Directory, name);
}
