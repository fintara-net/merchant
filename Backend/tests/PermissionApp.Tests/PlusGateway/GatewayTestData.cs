using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Tests.PlusGateway;

internal static class GatewayTestData
{
    public static readonly GatewayMerchant Merchant = new("MER-001", "BR-0A1B2C3D", "Kingsway Mobiles", "TID-0001");

    /// <summary>Samsung at Rs 69,999 over 6 months: loan Rs 55,999, down payment Rs 14,000.</summary>
    public static LoanApplication Application(string? gatewayReference = "LR1A2B3C4D5E6F", string? qrRef = null)
    {
        var application = new LoanApplication(
            "AP-261214-0001", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Samsung Galaxy A56", "SM-A56", "Samsung",
            "mobiles", "Mobile phones", "IMEI Number", false, LoanRules.PlanFor(6_999_900, 0, 6),
            "3f2a6c1e-8b7d-4e5f-9a0b-1c2d3e4f5a6b", "MOCK_BANK_A", "Mock Bank A",
            "Ram Bahadur Thapa", "•••• 1234", "98XXXXX521", LoanRules.Consent);
        if (gatewayReference is not null) application.SetOtp(gatewayReference, "98XXXXX4521", DateTime.UtcNow.AddMinutes(5));
        if (qrRef is not null)
        {
            application.VerifyOtp("LA-1", DateTime.UtcNow);
            application.Approve("PA-1", "LO-1", null, DateTime.UtcNow, DateTime.UtcNow.AddDays(1));
            application.ChooseDownPayment(LoanPaymentMode.Qr, 0, "352099012345678", null, qrRef, "qr", DateTime.UtcNow.AddMinutes(5));
        }
        return application;
    }
}
