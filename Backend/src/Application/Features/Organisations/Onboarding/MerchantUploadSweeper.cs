using PermissionApp.Application.Common.Storage;

namespace PermissionApp.Application.Features.Organisations;

/// <summary>
/// Clears away onboarding uploads nobody attached: a file picked and then abandoned (the step
/// never saved, or another file picked instead). After a day, the file and its row go.
/// </summary>
public sealed class MerchantUploadSweeper(IMerchantOnboardingStore store, IFileStorage files, TimeProvider time)
{
    /// <summary>How long an upload waits for its step to be saved</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(1);

    private const int Batch = 200;

    /// <returns>How many uploads were removed.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        var removed = 0;
        while (true)
        {
            var old = await store.GetUploadsOlderThanAsync(time.GetUtcNow().UtcDateTime - KeepFor, Batch, cancellationToken);
            foreach (var upload in old)
            {
                // The row first: a file left without a row harms nothing, a row without its file
                // could still be attached
                await store.RemoveUploadAsync(upload, cancellationToken);
                await files.DeleteAsync(upload.StorageKey, cancellationToken);
                removed++;
            }
            if (old.Count < Batch) return removed;
        }
    }
}
