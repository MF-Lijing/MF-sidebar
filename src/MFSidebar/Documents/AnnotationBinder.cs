using MFSidebar.Core.Documents;
using MFSidebar.Drawing;

namespace MFSidebar.Documents;

/// <summary>
/// 持久化前的批量绑定：把画布上现存的标注打上 docId/pageId/layer=0，并转成 DTO 列表。
/// 采用「提交时统一绑定」而非挂钩每次 Add —— 不触碰 AnnotationCanvas 的绘制/提交逻辑，
/// v0.0.2 的手写感形状、思源字体、可拖动输入框零回归。
/// </summary>
public static class AnnotationBinder
{
    public static List<AnnotationDto> BindAll(IEnumerable<Annotation> annotations,
                                              string docId, string pageId)
    {
        var list = new List<AnnotationDto>();
        foreach (var a in annotations)
        {
            a.DocId = docId;
            a.PageId = pageId;
            a.Layer = 0; // Phase 2 只写用户层；1=llm / 2=ocr 为 Phase 3 预留
            list.Add(AnnotationMapper.ToDto(a));
        }
        return list;
    }
}
