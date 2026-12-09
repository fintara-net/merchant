namespace PermissionApp.Application.Features.Lending.Applications;

/// <summary>
/// Products seeded in demo environments only, whose SKU decides the simulated bank's answer. Every
/// other product is approved in full, whatever its brand or the customer's account number.
/// </summary>
public static class DemoProducts
{
    /// <summary>"Demo Product - Failed": the bank always rejects it.</summary>
    public const string FailedSku = "DEMO-FAILED";

    /// <summary>"Demo Product - Partial": the bank always approves half the requested loan.</summary>
    public const string PartialSku = "DEMO-PARTIAL";
}
