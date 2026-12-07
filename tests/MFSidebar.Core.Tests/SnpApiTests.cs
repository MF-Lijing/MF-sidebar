using System.Runtime.InteropServices;
using System.Text;
using MFSidebar.Core.Native;
using Xunit;

namespace MFSidebar.Core.Tests;

public class SnpApiTests
{
    [Fact]
    public void Abi_struct_sizes_match_dll_header()
    {
        Assert.Equal(16, Marshal.SizeOf<SnpRect>());
        Assert.Equal(32, Marshal.SizeOf<SnpBitmap>());
        Assert.Equal(32, Marshal.SizeOf<SnpOcrLine>());
        Assert.Equal(48, Marshal.SizeOf<SnpOcrOut>());
    }

    [Theory]
    [InlineData(0, "成功")]
    [InlineData(1, "原生模块操作失败")]
    [InlineData(2, "参数错误")]
    [InlineData(3, "原生模块未初始化")]
    [InlineData(4, "没有可贴图的内容")]
    [InlineData(5, "热键已被占用")]
    [InlineData(6, "操作已取消")]
    [InlineData(99, "未知错误（99）")]
    public void Exit_codes_map_to_chinese_messages(int code, string expected)
        => Assert.Equal(expected, NativeErrorMapper.Map(code));

    [Fact]
    public void snp_version_returns_abi_version()
    {
        var buf = new StringBuilder(64);
        int rc = SnpApi.snp_version(buf, buf.Capacity);
        Assert.Equal(0, rc);
        Assert.Equal("1.7.1-abi1", buf.ToString());
    }
}
