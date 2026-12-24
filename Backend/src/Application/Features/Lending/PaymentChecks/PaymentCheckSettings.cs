namespace PermissionApp.Application.Features.Lending.PaymentChecks;

/// <summary>Settings section "PaymentChecks": how the server looks for paid QRs with nobody watching.</summary>
public sealed class PaymentCheckSettings
{
    public const string SectionName = "PaymentChecks";

    private const int MaxKeepCheckingHours = 366 * 24;

    /// <summary>How often the worker looks for sales to check; also how often a QR that can still be paid is checked</summary>
    public int PollSeconds { get; set; } = 10;

    /// <summary>How long after its QR expired a sale is still checked. 0: only until it expires.</summary>
    public int KeepCheckingHours { get; set; } = 24;

    public TimeSpan KeepChecking => TimeSpan.FromHours(Math.Clamp(KeepCheckingHours, 0, MaxKeepCheckingHours));

    /// <summary>
    /// The wait between two checks of a sale: none while the QR can be paid (every pass), then longer
    /// as a payment gets less likely.
    /// </summary>
    public static TimeSpan IntervalFor(TimeSpan sinceQrExpired) => sinceQrExpired switch
    {
        { Ticks: <= 0 } => TimeSpan.Zero,
        { TotalMinutes: <= 15 } => TimeSpan.FromMinutes(1),
        { TotalHours: <= 2 } => TimeSpan.FromMinutes(5),
        _ => TimeSpan.FromMinutes(30)
    };
}
