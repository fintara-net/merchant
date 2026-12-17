namespace PermissionApp.Application.Features.Lending.Applications;

/// <summary>Settings "Vcc": sales paid by VCC. Can change later without touching data.</summary>
public sealed class VccSettings
{
    public const string SectionName = "Vcc";

    /// <summary>Whether paid VCC sales show in settlements and can be settled. Off hides them; nothing is deleted.</summary>
    public bool InSettlements { get; set; } = true;
}
