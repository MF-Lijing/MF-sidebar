using System.Runtime.InteropServices;
using MFSidebar.Core.Native;

namespace MFSidebar.Core.Capture;

public sealed record OcrLineBox(
    int Left, int Top, int Right, int Bottom,
    float Score, int TextOffset, int TextLength, int Row);

public sealed record OcrResult(
    string Text,
    IReadOnlyList<OcrLineBox> Lines,
    double FindMilliseconds,
    double ReadMilliseconds);

public sealed class OcrService
{
    public OcrResult Recognize(NativeBitmap bitmap)
    {
        var bmp = bitmap.NativeRef;
        int rc = SnpApi.snp_ocr(ref bmp, out var raw);
        NativeErrorMapper.ThrowIfFailed(rc, "OCR 识别");

        try
        {
            var text = raw.Text == IntPtr.Zero
                ? string.Empty
                : Marshal.PtrToStringUni(raw.Text, raw.TextLen) ?? string.Empty;

            var lines = new List<OcrLineBox>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                var p = IntPtr.Add(raw.Lines, i * Marshal.SizeOf<SnpOcrLine>());
                var line = Marshal.PtrToStructure<SnpOcrLine>(p);
                lines.Add(new OcrLineBox(
                    line.Left, line.Top, line.Right, line.Bottom,
                    line.Score, line.Text, line.Len, line.Row));
            }

            return new OcrResult(text, lines, raw.MsFind, raw.MsRead);
        }
        finally
        {
            SnpApi.snp_free_ocr(ref raw);
        }
    }
}
