namespace PermissionApp.Application.Common.Storage;

/// <summary>A PDF, JPG or PNG document, recognised from its first bytes; the file name is never trusted.</summary>
public static class DocumentFormat
{
    public static ImageFormat? Detect(ReadOnlySpan<byte> head) =>
        head.Length >= 5 && head[..5].SequenceEqual("%PDF-"u8)
            ? new ImageFormat("application/pdf", "pdf")
            : ImageFormat.Detect(head) is { Extension: "jpg" or "png" } image ? image : null;
}
