using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using MFSidebar.Core.Documents;
using MFSidebar.Drawing;
using MFSidebar.Windows;

namespace MFSidebar.Documents;

/// <summary>
/// 文档会话编排（宿主层）：把覆盖层画布标注 ↔ Core 的 sidecar 会话串起来。
/// 采用「整主讲屏截图算 dHash 指纹」识别翻页：屏摄走 GDI+ CopyFromScreen，
/// 不碰已验证的 OCR / 手写感绘制链路；页指纹、绑定、保存、导出全部委托 Core。
/// </summary>
public sealed class SessionController
{
    private readonly DocumentSessionService _service = new();
    private readonly OverlayWindow _overlay;
    private readonly DispatcherTimer _timer;
    private bool _active;
    private readonly string? _storageError;

    public SessionController(OverlayWindow overlay)
    {
        _overlay = overlay;
        // 便携优先：sessions 就在 exe 同目录。若 U 盘写保护，明确报错，绝不静默改回 C 盘。
        _storageError = SessionStore.ProbeWritable(_service.Store.Root);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => { try { Flush(renderOverlay: false); } catch { /* 自动保存不打断用户 */ } };
    }

    public DocumentSessionService Service => _service;
    public bool Active => _active && _service.Active;
    public string? LoadWarning => _service.LoadWarning;

    /// <summary>存储目录不可写（U 盘写保护等）时的明确错误；null 表示可正常保存。</summary>
    public string? StorageError => _storageError;

    /// <summary>会话信息面板文字。</summary>
    public string InfoText()
    {
        var s = _service.Session;
        if (s == null || !Active)
            return "没有进行中的会话。\n\n右键悬浮球 →「文档会话」→「开始文档会话…」或「临时会话（不选文件）」。\n" +
                   "本工具不解析文档内容：请用系统自带阅读器打开 PDF/Word/图片，\n" +
                   "工具只在其上方盖一层透明标注层，把你的笔迹、文字和备注保存到 U 盘。";
        string pageId = _service.CurrentPageId ?? "（未登记）";
        var page = _service.CurrentPageId == null ? null : _service.GetPage(_service.CurrentPageId);
        int pageAnnos = page?.Annotations?.Count ?? 0;
        int total = s.Pages.Sum(p => p.Annotations?.Count ?? 0);
        int notesLen = page?.Notes?.Length ?? 0;
        string storage = _storageError is null
            ? $"存储目录：{_service.Store.Root}（随 U 盘带走）"
            : $"⚠ 存储目录不可写，标注无法保存：{_service.Store.Root}\n  原因：{_storageError}\n  请换可写 U 盘或设置 MF_SESSION_DIR。";
        return $"文档：{s.DisplayName}\n" +
               $"会话 ID：{s.DocId}\n" +
               $"源文件：{s.SourcePath ?? "（临时会话，无源文件）"}\n" +
               $"页数：{s.Pages.Count}　总标注：{total}\n" +
               $"当前页：{pageId}　本页标注：{pageAnnos}　本页备注：{notesLen} 字\n" +
               storage + "\n" +
               "提示：不解析 PDF；在下方可直接编写本页备注，按 Alt+Z / 点击悬浮球展开标注层后可用 T 工具写字。";
    }

    /// <summary>开始会话：全新会话自动登记第 1 页；重开同名文档则续写最后一页。</summary>
    public void Start(string? path)
    {
        if (Active) End();
        var s = _service.Start(path);
        _active = true;
        EnsureTimer();
        if (s.Pages.Count == 0)
            RegisterPage(forceNew: true);
        else
            LoadCurrentPageIntoCanvas();
    }

    /// <summary>按 DocId 恢复最近会话，载入最后一页标注。</summary>
    public void Resume(string docId)
    {
        if (Active) End();
        _service.Resume(docId);
        _active = true;
        LoadCurrentPageIntoCanvas();
        EnsureTimer();
    }

    /// <summary>
    /// 登记/切换页：先落盘当前页（含叠加图），再屏摄算指纹换页，最后把目标页标注放回画布。
    /// forceNew=true 跳过指纹匹配强制开新页。
    /// 返回可见的状态文字（解决「点了没反应」：屏幕未变化时也要明确告诉用户结果）。
    /// </summary>
    public string RegisterPage(bool forceNew)
    {
        if (!Active)
            return "尚未开始文档会话。请先右键悬浮球 →「文档会话」→「开始文档会话…」或「临时会话」。";

        try
        {
            Flush(renderOverlay: true); // 先保存当前页标注、备注与叠加图

            int before = _service.Session!.Pages.Count;
            var bounds = _overlay.PresenterBounds;
            using var screen = SessionExportRenderer.CaptureScreen(bounds);
            var (fp, valid) = SessionExportRenderer.ComputeFingerprint(screen);

            string sessionDir = _service.Store.SessionDir(_service.Session.DocId);
            string pagesDir = Path.Combine(sessionDir, "pages");
            Directory.CreateDirectory(pagesDir);

            var page = _service.RegisterPage(fp, valid, bounds.Width, bounds.Height, forceNew);
            string snapRel = Path.Combine("pages", page.PageId + "-snapshot.png");
            string snapFull = Path.Combine(sessionDir, snapRel);
            screen.Save(snapFull, System.Drawing.Imaging.ImageFormat.Png);
            page.SnapshotFile = snapRel;

            LoadCurrentPageIntoCanvas();
            _service.Save();

            bool reused = _service.Session.Pages.Count == before;
            if (forceNew)
                return $"已强制新建 {page.PageId}（共 {_service.Session.Pages.Count} 页）。" +
                       "本页备注已清空，可在下方直接编写；要回到旧页请用「最近会话」或重新登记。";
            if (reused)
                return $"屏幕内容未变化，仍停在 {page.PageId}（共 {_service.Session.Pages.Count} 页）。" +
                       "本页标注与备注已保存。若想另开一页请点「强制新页」。";
            return $"已登记新页 {page.PageId}（共 {_service.Session.Pages.Count} 页）。" +
                   "本页标注与备注已保存。";
        }
        catch (Exception ex)
        {
            return $"登记页面失败：{ex.Message}";
        }
    }

    /// <summary>读取当前页备注（供会话面板的可编辑文本框加载）。</summary>
    public string CurrentNotes()
    {
        string? pageId = _service.CurrentPageId;
        return pageId == null ? "" : _service.GetPage(pageId)?.Notes ?? "";
    }

    /// <summary>写入当前页备注；1 秒自动保存 / 切页 / 结束会话时随 sidecar 落盘。</summary>
    public void SetNotes(string text)
    {
        string? pageId = _service.CurrentPageId;
        if (pageId == null) return;
        var page = _service.GetPage(pageId);
        if (page != null) page.Notes = text ?? "";
    }

    /// <summary>把当前画布标注全量绑定到当前页并落盘；renderOverlay 时额外渲染叠加 PNG。</summary>
    public void Flush(bool renderOverlay)
    {
        if (!Active) return;
        var s = _service.Session;
        string? pageId = _service.CurrentPageId;
        if (s == null || pageId == null) return;

        var dtos = AnnotationBinder.BindAll(_overlay.Canvas.Annotations, s.DocId, pageId);
        _service.BindAndStore(pageId, dtos);

        if (renderOverlay)
        {
            try
            {
                var bounds = _overlay.PresenterBounds;
                string sessionDir = _service.Store.SessionDir(s.DocId);
                string rel = Path.Combine("pages", pageId + "-overlay.png");
                string full = Path.Combine(sessionDir, rel);
                SessionExportRenderer.RenderOverlay(full, bounds, _overlay.PresenterDpi, _overlay.Canvas);
                var page = _service.GetPage(pageId);
                if (page != null) page.OverlayFile = rel;
            }
            catch { /* 叠加图渲染失败不阻断 JSON 保存 */ }
        }
        _service.Save();
    }

    /// <summary>把当前页已保存的标注还原到画布（切页/恢复时调用）。</summary>
    private void LoadCurrentPageIntoCanvas()
    {
        var items = new List<Annotation>();
        string? pageId = _service.CurrentPageId;
        if (pageId != null)
        {
            var page = _service.GetPage(pageId);
            if (page?.Annotations != null)
                foreach (var dto in page.Annotations)
                {
                    var a = AnnotationMapper.FromDto(dto);
                    if (a != null) items.Add(a);
                }
        }
        _overlay.LoadAnnotations(items);
    }

    /// <summary>结束会话：强制落盘并停自动保存。</summary>
    public void End()
    {
        if (!Active) return;
        try { Flush(renderOverlay: true); } catch { }
        _timer.Stop();
        _active = false;
    }

    /// <summary>退出程序时的静默落盘（不弹窗）。</summary>
    public void Shutdown()
    {
        try { Flush(renderOverlay: false); } catch { }
        _timer.Stop();
        _active = false;
    }

    /// <summary>导出批注副本到指定目录（md 清单 + json + 逐页叠加 PNG，不改原件）。</summary>
    public List<string> Export(string exportDir)
    {
        if (!Active)
        {
            MessageBox.Show("请先开始文档会话。", "MF-sidebar 文档会话",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return new List<string>();
        }
        Flush(renderOverlay: true);
        return _service.Export(exportDir);
    }

    /// <summary>最近会话列表（悬浮球菜单用）。</summary>
    public List<SessionSummary> Recent() => _service.Store.ListRecent(8);

    private void EnsureTimer()
    {
        if (!_timer.IsEnabled) _timer.Start();
    }
}
