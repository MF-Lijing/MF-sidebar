using MFSidebar.Core.Documents;
using MFSidebar.Drawing;

namespace MFSidebar.Documents;

/// <summary>
/// 持久化前的批量绑定：把画布上现存的标注按 Layer 拆成「用户层」与「LLM 生成层」两组 DTO，
/// 分别写入 PageRecord.Annotations / PageRecord.LlmAnnotations。
/// 采用「提交时统一绑定」而非挂钩每次 Add —— 不触碰 AnnotationCanvas 的绘制/提交逻辑，
/// v0.0.2 的手写感形状、思源字体、可拖动输入框零回归。
/// </summary>
public static class AnnotationBinder
{
    /// <summary>只绑定 Layer==0 的用户标注；生成层(Layer==1)绝不被误写进用户层。</summary>
    public static List<AnnotationDto> BindAll(IEnumerable<Annotation> annotations,
                                               string docId, string pageId)
    {
        var list = new List<AnnotationDto>();
        foreach (var a in annotations)
        {
            if (a.Layer != 0) continue; // 生成层交给 BindLlm
            a.DocId = docId;
            a.PageId = pageId;
            a.Layer = 0;
            list.Add(AnnotationMapper.ToDto(a));
        }
        return list;
    }

    /// <summary>只绑定 Layer==1 的 LLM 生成标注，颜色/几何保持生成时设定不变。</summary>
    public static List<AnnotationDto> BindLlm(IEnumerable<Annotation> annotations,
                                               string docId, string pageId)
    {
        var list = new List<AnnotationDto>();
        foreach (var a in annotations)
        {
            if (a.Layer != 1) continue;
            a.DocId = docId;
            a.PageId = pageId;
            a.Layer = 1;
            list.Add(AnnotationMapper.ToDto(a));
        }
        return list;
    }
}
