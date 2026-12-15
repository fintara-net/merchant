namespace PermissionApp.Infrastructure.PlusGateway.Wire;

/// <summary>The gateway counts rupees (2 decimals); we count paisa. The only place they meet.</summary>
internal static class Money
{
    private const decimal MaxRupees = 1_000_000_000m;

    public static decimal ToRupees(long paisa) => decimal.Round(paisa / 100m, 2);

    /// <summary>Null for an amount we can't trust: negative, too large, or finer than a paisa.</summary>
    public static long? ToPaisa(decimal rupees)
    {
        if (rupees < 0 || rupees >= MaxRupees) return null;
        var paisa = rupees * 100m;
        return paisa == decimal.Truncate(paisa) ? (long)paisa : null;
    }
}
