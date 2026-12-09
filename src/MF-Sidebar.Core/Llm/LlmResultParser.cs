using System.Text.Json;
using System.Text.RegularExpressions;
using MFSidebar.Core.Documents;

namespace MFSidebar.Core.Llm;

/// <summary>
/// 解析 LLM 返回：响应信封取正文；「语义→标注」把模型输出的 JSON 数组容错解析为
/// Layer=1 的 AnnotationDto（容忍 ```json 围栏、夹带文字、裸数组、大小写、扁平坐标）。
/// </summary>
public static class LlmResultParser
{
    /// <summary>从 OpenAI 兼容响应体里取 choices[0].message.content；缺失即 Parse 错误。</summary>
    public static string ExtractContent(string? responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
            throw new LlmException(LlmErrorKind.Parse, "LLM 返回为空。");
        try
        {
            using var doc = JsonDocument.Parse(responseBody!);
            var root = doc.RootElement;
            if (root.TryGetProperty("choices", out var choices) &&
                choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0)
            {
                var first = choices[0];
                if (first.TryGetProperty("message", out var message) &&
                    message.TryGetProperty("content", out var content) &&
                    content.ValueKind == JsonValueKind.String)
                    return content.GetString() ?? "";
                if (first.TryGetProperty("text", out var text) &&
                    text.ValueKind == JsonValueKind.String)
                    return text.GetString() ?? "";
            }
            if (root.TryGetProperty("content", out var top) &&
                top.ValueKind == JsonValueKind.String)
                return top.GetString() ?? "";
        }
        catch (JsonException ex)
        {
            throw new LlmException(LlmErrorKind.Parse,
                "LLM 响应不是合法 JSON：" + ex.Message);
        }
        throw new LlmException(LlmErrorKind.Parse,
            "LLM 响应缺少 choices[0].message.content。");
    }

    /// <summary>
    /// 把模型输出的标注数组解析为 DTO。强制 Layer=1、赋予新 Id、坐标夹取到画布内、
    /// 未知 Kind 静默丢弃；任何解析异常都返回已成功解析的部分而不抛出。
    /// </summary>
    public static List<AnnotationDto> ParseAnnotations(string? content, int width, int height)
    {
        var result = new List<AnnotationDto>();
        string? json = ExtractJsonArray(content);
        if (json is null) return result;

        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return result; }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object) continue;
                var dto = ParseOne(el, width, height);
                if (dto is not null) result.Add(dto);
            }
        }
        return result;
    }

    /// <summary>把「每行一条」的讲解要点正文切成字符串列表，剥掉 -/*/•/数字序号前缀。</summary>
    public static List<string> ParseKeyPoints(string? content)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(content)) return list;
        foreach (string raw in content!.Split('\n'))
        {
            string t = raw.Trim();
            t = Regex.Replace(t, "^[-*•]\\s+", "");
            t = Regex.Replace(t, "^\\d+[.)、]\\s*", "");
            if (!string.IsNullOrWhiteSpace(t)) list.Add(t);
        }
        return list;
    }

    // ---------- 内部 ----------

    private static AnnotationDto? ParseOne(JsonElement el, int w, int h)
    {
        string kindStr = GetString(el, "kind") ?? GetString(el, "type") ?? "";
        if (!Enum.TryParse<AnnoKind>(kindStr, ignoreCase: true, out var kind))
            return null; // 未知类型丢弃，不让模型臆造的类型污染画布

        static double Clamp(double v, double max) => Math.Min(Math.Max(v, 0), max);

        var dto = new AnnotationDto
        {
            Id = Guid.NewGuid().ToString("N"),
            Layer = 1,
            Kind = kind,
            ColorArgb = unchecked((int)0xFFA855F7), // 生成层统一紫色
            Size = GetDouble(el, "size") ?? 3,
            FontSize = GetDouble(el, "fontSize") ?? 48,
            Text = GetString(el, "text"),
            CreatedAt = DateTimeOffset.UtcNow.ToString("O"),
        };

        switch (kind)
        {
            case AnnoKind.Stroke:
            {
                var pts = new List<PointDto>();
                if (GetProp(el, "points") is { ValueKind: JsonValueKind.Array } arr)
                    foreach (var p in arr.EnumerateArray())
                        if (ToPoint(p) is { } pt)
                            pts.Add(new PointDto(Clamp(pt.X, w), Clamp(pt.Y, h)));
                dto.Points = pts;
                break;
            }
            case AnnoKind.Text:
            {
                var p = GetPointProp(el, "pos") ?? new PointDto(0, 0);
                dto.Pos = new PointDto(Clamp(p.X, w), Clamp(p.Y, h));
                break;
            }
            default:
            {
                var s = GetPointProp(el, "start") ?? FlatPoint(el, "x1", "y1");
                var e = GetPointProp(el, "end") ?? FlatPoint(el, "x2", "y2");
                dto.Start = s is null ? null : new PointDto(Clamp(s.X, w), Clamp(s.Y, h));
                dto.End = e is null ? null : new PointDto(Clamp(e.X, w), Clamp(e.Y, h));
                break;
            }
        }
        return dto;
    }

    /// <summary>去掉 markdown 代码围栏，取第一个 '[' 到最后一个 ']' 之间的数组文本。</summary>
    private static string? ExtractJsonArray(string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;
        string s = Regex.Replace(content!, "```(?:json)?", "", RegexOptions.IgnoreCase).Trim();
        int start = s.IndexOf('[');
        int end = s.LastIndexOf(']');
        if (start < 0 || end <= start) return null;
        return s.Substring(start, end - start + 1);
    }

    // 大小写不敏感的属性访问（容忍模型输出 Kind/Start/X 等任意大小写）
    private static JsonElement GetProp(JsonElement el, string name)
    {
        foreach (var p in el.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                return p.Value;
        return default;
    }

    private static string? GetString(JsonElement el, string name)
        => GetProp(el, name) is { ValueKind: JsonValueKind.String } p ? p.GetString() : null;

    private static double? GetDouble(JsonElement el, string name)
    {
        var p = GetProp(el, name);
        return p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out double d) ? d : null;
    }

    private static PointDto? ToPoint(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        double? x = GetDouble(el, "x"), y = GetDouble(el, "y");
        return x is null || y is null ? null : new PointDto(x.Value, y.Value);
    }

    private static PointDto? GetPointProp(JsonElement el, string name) => ToPoint(GetProp(el, name));

    private static PointDto? FlatPoint(JsonElement el, string xName, string yName)
    {
        double? x = GetDouble(el, xName), y = GetDouble(el, yName);
        return x is null || y is null ? null : new PointDto(x.Value, y.Value);
    }
}
