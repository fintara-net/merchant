namespace PermissionApp.Application.Common.Storage;

/// <summary>A JPG, PNG or WebP image, recognised from its first bytes; the file name is never trusted.</summary>
public sealed record ImageFormat(string ContentType, string Extension)
{
    public static ImageFormat? Detect(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
        {
            return new("image/jpeg", "jpg");
        }
        if (head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return new("image/png", "png");
        }
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8))
        {
            return new("image/webp", "webp");
        }
        return null;
    }
}
