using System.Text.RegularExpressions;

namespace MFSidebar.Core.Lecture;

/// <summary>
/// 提示卡服务（Core 纯 BCL）：把讲义目录、讲稿 md、当前页备注汇聚成统一的提示卡列表。
/// 全部只读本地文件；不联网、不解析 PPTX/PDF 内容。
/// </summary>
public static class CueCardService
{
    private static readonly Regex HeadingRx = new(
        @"^\s*##\s+(?<title>.+?)\s*$", RegexOptions.Multiline | RegexOptions.Compiled);

    /// <summary>列举讲义目录下所有白名单文件，逐个解析并合并去重复卡片。</summary>
    public static List<CueCard> Build(string dir, string whitelist)
    {
        var all = new List<CueCard>();
        foreach (string f in LectureDeckIndex.ListFiles(dir, whitelist))
            all.AddRange(LectureDeckIndex.ParseDeck(f));
        return Merge(all);
    }

    /// <summary>
    /// 把讲稿 markdown 的「## 标题」二级标题切成提示卡（标题→Title，其下正文→Body）。
    /// 没有二级标题时，整份文档作为一张卡，保证不丢内容。
    /// </summary>
    public static List<CueCard> LoadMarkdown(string path)
    {
        var cards = new List<CueCard>();
        if (!File.Exists(path)) return cards;

        string text;
        try { text = File.ReadAllText(path).Replace("\r\n", "\n"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return cards; }

        string stem = Path.GetFileNameWithoutExtension(path);
        var heads = HeadingRx.Matches(text);

        if (heads.Count == 0)
        {
            if (!string.IsNullOrWhiteSpace(text))
                cards.Add(new CueCard { CardId = $"md-{stem}", Title = stem, Body = text.Trim() });
            return cards;
        }

        for (int i = 0; i < heads.Count; i++)
        {
            int start = heads[i].Index + heads[i].Length;
            int end = i + 1 < heads.Count ? heads[i + 1].Index : text.Length;
            string body = start <= end ? text[start..end].Trim() : "";
            string title = heads[i].Groups["title"].Value.Trim();
            cards.Add(new CueCard
            {
                CardId = $"md-{stem}-{i + 1:00}",
                Title = title,
                Body = body,
                FileName = stem
            });
        }
        return cards;
    }

    /// <summary>把当前页备注（Phase 2 sidecar Notes）转成一张可显示的提示卡。</summary>
    public static CueCard FromNotes(string pageId, string notes)
        => new CueCard
        {
            CardId = $"notes-{pageId}",
            Title = $"本页备注（{pageId}）",
            Body = notes ?? "",
            FileName = ""
        };

    /// <summary>按 CardId 去重（保留首次出现），维持稳定顺序；空 CardId 自动补号。</summary>
    public static List<CueCard> Merge(IEnumerable<CueCard> cards)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<CueCard>();
        int n = 0;
        foreach (var c in cards)
        {
            if (c is null) continue;
            n++;
            if (string.IsNullOrEmpty(c.CardId)) c.CardId = $"card-{n:000}";
            if (seen.Add(c.CardId)) list.Add(c);
        }
        return list;
    }
}
