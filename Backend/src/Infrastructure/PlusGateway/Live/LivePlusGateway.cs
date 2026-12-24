using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Domain.Entities;
using PermissionApp.Infrastructure.PlusGateway.Wire;

namespace PermissionApp.Infrastructure.PlusGateway.Live;

/// <summary>The last good bank list, shared by every request for a few minutes.</summary>
internal sealed class BankListCache(TimeProvider time)
{
    public static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(5);

    private (IReadOnlyList<GatewayBank> Banks, DateTimeOffset At)? _last;

    public IReadOnlyList<GatewayBank>? Fresh() =>
        _last is { } last && time.GetUtcNow() - last.At < KeepFor ? last.Banks : null;

    public void Keep(IReadOnlyList<GatewayBank> banks) => _last = (banks, time.GetUtcNow());
}

/// <summary>
/// The real Plus Gateway. Speaks our types outward; the JSON is in Wire, the signing in Signing,
/// and failures come back as <see cref="PlusGatewayRejectedException"/> (the customer's details) or
/// <see cref="PlusGatewayUnavailableException"/> (anything else).
/// </summary>
internal sealed class LivePlusGateway(GatewayHttp http, BankListCache banks, ILogger<LivePlusGateway> logger) : IPlusGatewayClient
{
    public bool IsAvailable => !http.IsPaused;

    public async Task<IReadOnlyList<GatewayBank>> GetBanksAsync(CancellationToken cancellationToken)
    {
        if (banks.Fresh() is { } cached) return cached;
        var answer = await http.SendAsync<BanksWire.Data>(GatewayStep.Banks, HttpMethod.Get, BanksWire.Path, null, cancellationToken);
        if (!answer.Succeeded) throw Refused(GatewayStep.Banks, answer);
        var list = BanksWire.ToBanks(answer.Envelope.Data);
        banks.Keep(list);
        return list;
    }

    public async Task<OtpSent> SendOtpAsync(LoanApplication application, GatewayMerchant merchant, string accountNumber, string mobile,
        DateTime now, CancellationToken cancellationToken)
    {
        var answer = await http.SendAsync<LoanRequestWire.Data>(GatewayStep.LoanRequest, HttpMethod.Post, LoanRequestWire.Path,
            LoanRequestWire.From(application, merchant, accountNumber, mobile), cancellationToken);
        if (!answer.Succeeded) throw Refused(GatewayStep.LoanRequest, answer);
        var sent = LoanRequestWire.ToOtpSent(answer.Envelope.Data, now) ?? throw http.BadAnswer(GatewayStep.LoanRequest);
        logger.LogInformation("Plus Gateway code sent for {Reference}: gateway reference {GatewayReference}", application.Reference, sent.GatewayReference);
        return sent;
    }

    public async Task<BankDecision> VerifyOtpAsync(LoanApplication application, string code, CancellationToken cancellationToken)
    {
        var answer = await http.SendAsync<LoanConfirmationWire.Data>(GatewayStep.LoanConfirmation, HttpMethod.Post,
            LoanConfirmationWire.Path, new LoanConfirmationWire.Body(Reference(application), code), cancellationToken);
        if (!answer.Succeeded)
        {
            // Declined is the bank's answer, not a failure
            if (answer.Envelope.Code == LoanConfirmationWire.NotEligibleCode)
            {
                return new BankDecision(false, null, answer.Envelope.Message);
            }
            throw Refused(GatewayStep.LoanConfirmation, answer);
        }
        return LoanConfirmationWire.ToDecision(answer.Envelope.Data) ?? throw http.BadAnswer(GatewayStep.LoanConfirmation);
    }

    public async Task<QrCode> CreateQrAsync(LoanApplication application, GatewayMerchant merchant, long amountPaisa, DateTime now,
        CancellationToken cancellationToken)
    {
        Reference(application);
        var answer = await http.SendAsync<PaymentQrWire.Data>(GatewayStep.PaymentQr, HttpMethod.Post, PaymentQrWire.Path,
            PaymentQrWire.From(application, merchant, amountPaisa), cancellationToken);
        if (!answer.Succeeded) throw Refused(GatewayStep.PaymentQr, answer);
        return PaymentQrWire.ToQr(answer.Envelope.Data, now) ?? throw http.BadAnswer(GatewayStep.PaymentQr);
    }

    public async Task<PaymentCheck> CheckPaymentAsync(LoanApplication application, CancellationToken cancellationToken)
    {
        var paymentReference = application.QrRef
            ?? throw new PlusGatewayUnavailableException("This application has no QR to check.");
        var answer = await http.SendAsync<PaymentStatusWire.Data>(GatewayStep.PaymentStatus, HttpMethod.Get,
            PaymentStatusWire.PathFor(Reference(application), paymentReference), null, cancellationToken);
        if (!answer.Succeeded) throw Refused(GatewayStep.PaymentStatus, answer);
        return PaymentStatusWire.ToCheck(answer.Envelope.Data) ?? throw http.BadAnswer(GatewayStep.PaymentStatus);
    }

    private static string Reference(LoanApplication application) =>
        application.GatewayReference ?? throw new PlusGatewayUnavailableException("This application has no gateway reference.");

    private Exception Refused<T>(GatewayStep step, GatewayAnswer<T> answer)
    {
        var error = GatewayErrorMap.For(step, answer.Status, answer.Envelope.Code, answer.RetryAfterSeconds);
        if (error is PlusGatewayUnavailableException)
        {
            // Not about the customer: our setup, the gateway's or the bank's. Worth a look.
            logger.LogWarning("Plus Gateway refused {Step}: HTTP {Status} {Code} (correlation {CorrelationId})",
                step, answer.Status, answer.Envelope.Code, answer.Envelope.CorrelationId);
        }
        return error;
    }
}
