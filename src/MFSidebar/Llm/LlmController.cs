using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MFSidebar.Core.Llm;
using MFSidebar.Documents;
using MFSidebar.Windows;

namespace MFSidebar.Llm;

/// <summary>
/// Phase 3 LLM 编排（宿主层）：把 SessionController 的当前页上下文送进三条管线，
/// 并把「语义→标注」的结果注入 Layer=1 生成层。通用 AskAsync 供 Phase 4 P1 复用。
/// 会话/配置未就绪时给出中文提示，绝不抛裸异常到 UI。
/// </summary>
public sealed class LlmController
{
    private readonly SessionController _session;
    private readonly OverlayWindow _overlay;

    public LlmController(SessionController session, OverlayWindow overlay)
    {
        _session = session;
        _overlay = overlay;
    }

    public LlmConfig Config() => LlmConfigStore.Load();
    public void SaveConfig(LlmConfig cfg) => LlmConfigStore.Save(cfg);
    public string? ConfigStorageError => LlmConfigStore.ProbeWritable();
    public bool SessionActive => _session.Active;

    /// <summary>通用问答通道：Phase 4「标注生成讲解要点」也走这里。</summary>
    public async Task<string> AskAsync(string system, string user, CancellationToken ct = default)
    {
        var cfg = LlmConfigStore.Load();
        if (!cfg.IsConfigured)
            throw new LlmException(LlmErrorKind.NotConfigured,
                "LLM 尚未配置：请在 AI 面板填写服务地址(BaseUrl)与模型(Model)，" +
                "或设置环境变量 MF_LLM_BASE_URL / MF_LLM_MODEL / MF_LLM_API_KEY。");
        var client = new LlmClient(cfg);
        var req = new LlmRequest { System = system, User = user };
        if (cfg.IncludeSnapshot) req.SnapshotPng = CaptureSnapshotPng();
        return await client.ChatAsync(req, ct);
    }

    /// <summary>管线 A：标注 → 语义摘要。</summary>
    public Task<string> GenerateSemanticAsync(CancellationToken ct = default)
    {
        EnsureSession();
        var (annos, notes, _, _) = _session.CurrentPageContext();
        var (sys, usr) = PromptBuilder.BuildSemantic(annos, notes);
        return AskAsync(sys, usr, ct);
    }

    /// <summary>管线 C-问答：基于本页标注与备注回答用户问题。</summary>
    public Task<string> GenerateQaAsync(string question, CancellationToken ct = default)
    {
        EnsureSession();
        if (string.IsNullOrWhiteSpace(question))
            throw new LlmException(LlmErrorKind.NotConfigured, "请输入要提问的内容。");
        var (annos, notes, _, _) = _session.CurrentPageContext();
        var (sys, usr) = PromptBuilder.BuildQa(annos, notes, question);
        return AskAsync(sys, usr, ct);
    }

    /// <summary>管线 C-批改：依据对勾/叉/波浪线等给出批改反馈。</summary>
    public Task<string> GenerateGradingAsync(CancellationToken ct = default)
    {
        EnsureSession();
        var (annos, notes, _, _) = _session.CurrentPageContext();
        var (sys, usr) = PromptBuilder.BuildGrading(annos, notes);
        return AskAsync(sys, usr, ct);
    }

    /// <summary>管线 B：语义 → 标注。解析模型 JSON → 注入 Layer=1 生成层并落盘。</summary>
    public async Task<string> GenerateAnnotationsAsync(string instruction, CancellationToken ct = default)
    {
        EnsureSession();
        if (string.IsNullOrWhiteSpace(instruction))
            throw new LlmException(LlmErrorKind.NotConfigured,
                "请输入生成标注的指令，例如「在标题下画一条波浪线，右侧加一个对勾」。");
        var (_, _, w, h) = _session.CurrentPageContext();
        var (sys, usr) = PromptBuilder.BuildAnnotationGeneration(instruction, w, h);
        string raw = await AskAsync(sys, usr, ct);
        var dtos = LlmResultParser.ParseAnnotations(raw, w, h);
        int added = _session.AddLlmAnnotations(dtos);
        return $"模型返回 {dtos.Count} 条可解析标注，已加入 {added} 条 AI 层标注（紫色，Layer=1）。" +
               (dtos.Count == 0 ? "\n模型未返回合法 JSON 标注数组；可换更强模型或改写指令。" : "");
    }

    /// <summary>只清除 AI 生成层，用户标注保持不变。</summary>
    public string ClearGenerated()
        => !_session.Active
            ? "当前无进行中的会话，无需清除。"
            : $"已清除 {_session.ClearLlmAnnotations()} 条 AI 层标注；用户标注保持不变。";

    public void AppendAnswerToNotes(string text) => _session.AppendToNotes(text);

    private void EnsureSession()
    {
        if (!_session.Active)
            throw new LlmException(LlmErrorKind.NotConfigured,
                "请先开始文档会话（右键悬浮球 →「文档会话」→「开始文档会话…」或「临时会话」），再使用 AI 功能。");
    }

    private byte[]? CaptureSnapshotPng()
    {
        try
        {
            var bounds = _overlay.PresenterBounds;
            using var bmp = SessionExportRenderer.CaptureScreen(bounds);
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }
        catch { return null; } // 含图是可选增强，取图失败降级为纯文字，不阻断
    }
}
