namespace MFSidebar.Core.Native;

public static class NativeErrorMapper
{
    public static string Map(int code) => code switch
    {
        0 => "成功",
        1 => "原生模块操作失败",
        2 => "参数错误",
        3 => "原生模块未初始化",
        4 => "没有可贴图的内容",
        5 => "热键已被占用",
        6 => "操作已取消",
        _ => $"未知错误（{code}）"
    };

    public static void ThrowIfFailed(int code, string action)
    {
        if (code == 0) return;
        var detail = new System.Text.StringBuilder(512);
        SnpApi.snp_last_error(detail, detail.Capacity);
        var msg = detail.Length > 0 ? detail.ToString() : Map(code);
        throw new InvalidOperationException($"{action}失败：{msg}（{Map(code)}）");
    }
}
