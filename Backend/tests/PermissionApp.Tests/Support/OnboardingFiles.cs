using System.Text;
using PermissionApp.Application.Features.Organisations;

namespace PermissionApp.Tests.Support;

/// <summary>Real uploads for onboarding tests: a tiny PDF, uploaded the way the dashboard does.</summary>
internal static class OnboardingFiles
{
    public static byte[] PdfBytes(string text = "test") => Encoding.ASCII.GetBytes($"%PDF-1.4\n% {text}\n%%EOF\n");

    public static IncomingFile Pdf(string name = "document.pdf", string text = "test")
    {
        var bytes = PdfBytes(text);
        return new IncomingFile(new MemoryStream(bytes), bytes.Length, name);
    }

    /// <summary>Uploads a PDF of this kind (registration, pan-vat or cheque) and returns the slot that attaches it.</summary>
    public static async Task<DocumentInput> UploadAsync(
        this MerchantOnboardingService service, Guid actorId, Guid merchantId, string kind, string name = "document.pdf")
    {
        var upload = await service.UploadAsync(actorId, merchantId, kind, Pdf(name), TestContext.Current.CancellationToken);
        return new DocumentInput(upload.Id);
    }

    /// <summary>The slot that keeps the file saved before</summary>
    public static readonly DocumentInput Keep = new(UploadId: null);
}
