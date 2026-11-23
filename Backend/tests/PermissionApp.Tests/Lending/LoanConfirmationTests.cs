using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Lending;
using PermissionApp.Infrastructure.Lending;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Lending;

public sealed class LoanConfirmationTests
{
    private static readonly LoanRequest Request = new(
        Guid.NewGuid(), "BANK001", "00115161234", "Ram Bahadur Thapa", "9841234521",
        "Samsung Galaxy A56 5G", 6, 69_999m, 14_000m, 55_999m);

    // --- The call to LOS ---

    [Fact]
    public async Task Sends_the_reference_and_code_and_returns_the_QR()
    {
        var handler = new FakeHttp(HttpStatusCode.Accepted,
            """{"status":"00","referenceNumber":"","amount":14000,"QRString":"000201010212qr-payload"}""");
        var logs = new ListLogger();

        var result = await Client(handler, logs).ConfirmLoanAsync("LR-1001", "123456");

        Assert.Equal(new LoanConfirmation("LR-1001", 14_000m, "000201010212qr-payload"), result);
        Assert.Equal("http://los.test/api/v1/loan/confirmation", handler.LastUri?.ToString());
        using var sent = JsonDocument.Parse(handler.LastBody!);
        Assert.Equal("LR-1001", sent.RootElement.GetProperty("referenceNumber").GetString());
        Assert.Equal("123456", sent.RootElement.GetProperty("confirmationCode").GetString());
        // The code and the QR never reach the log
        Assert.DoesNotContain(logs.Lines, l => l.Contains("123456") || l.Contains("qr-payload"));
    }

    [Fact]
    public async Task A_wrong_code_carries_the_LOS_message()
    {
        var handler = new FakeHttp(HttpStatusCode.BadRequest,
            """{"status":false,"code":"INVALID_REQUEST","message":"Invalid confirmation code","data":null}""");

        var error = await Assert.ThrowsAsync<LosRejectedException>(() => Client(handler).ConfirmLoanAsync("LR-1", "000000"));

        Assert.Equal(400, error.StatusCode);
        Assert.Equal("Invalid confirmation code", error.Message);
    }

    [Fact]
    public async Task Too_many_tries_says_how_long_to_wait()
    {
        var handler = new FakeHttp(HttpStatusCode.TooManyRequests,
            """{"status":false,"code":"OTP_RATE_LIMIT_EXCEEDED","message":"Please wait","data":{"retryAfterSeconds":30}}""");

        var error = await Assert.ThrowsAsync<LosRejectedException>(() => Client(handler).ConfirmLoanAsync("LR-1", "000000"));

        Assert.Equal(429, error.StatusCode);
        Assert.Equal(30, error.RetryAfterSeconds);
    }

    [Theory]
    [InlineData(HttpStatusCode.Accepted, """{"status":"00","amount":14000,"QRString":""}""")]
    [InlineData(HttpStatusCode.Accepted, """{"status":"00","amount":0,"QRString":"x"}""")]
    [InlineData(HttpStatusCode.Accepted, """{"status":"01","message":"Declined"}""")]
    [InlineData(HttpStatusCode.BadGateway, "<html>nginx</html>")]
    public async Task Answers_without_a_usable_QR_are_reported_as_unavailable(HttpStatusCode status, string body)
    {
        await Assert.ThrowsAsync<LosUnavailableException>(() => Client(new FakeHttp(status, body)).ConfirmLoanAsync("LR-1", "123456"));
    }

    [Fact]
    public async Task No_answer_says_to_try_the_same_code_again()
    {
        var handler = new FakeHttp(HttpStatusCode.OK, "") { Fail = new TaskCanceledException("timeout") };

        var error = await Assert.ThrowsAsync<LosUnavailableException>(() => Client(handler).ConfirmLoanAsync("LR-1", "123456"));

        Assert.Contains("same code", error.Message);
    }

    // --- Only our own requests, once ---

    [Fact]
    public async Task Confirms_a_request_this_user_sent_and_gives_the_planned_down_payment()
    {
        var (service, los, caller, ct) = Setup();
        var sent = await service.RequestLoanAsync(caller, Request, ct);

        var result = await service.ConfirmLoanAsync(caller, sent.ReferenceNumber, "123456", ct);

        Assert.Equal(14_000m, result.Amount);
        Assert.Equal(14_000m, result.PlannedDownPayment);
        Assert.Equal(1, los.Confirmations);
    }

    [Fact]
    public async Task Refuses_an_unknown_reference_or_another_users()
    {
        var (service, los, caller, ct) = Setup();
        var sent = await service.RequestLoanAsync(caller, Request, ct);

        await Assert.ThrowsAsync<NotFoundException>(() => service.ConfirmLoanAsync(caller, "LR-999", "123456", ct));
        await Assert.ThrowsAsync<NotFoundException>(() => service.ConfirmLoanAsync(Guid.NewGuid(), sent.ReferenceNumber, "123456", ct));
        Assert.Equal(0, los.Confirmations);
    }

    [Fact]
    public async Task A_retry_with_the_same_code_gets_the_same_QR_without_asking_LOS()
    {
        var (service, los, caller, ct) = Setup();
        var sent = await service.RequestLoanAsync(caller, Request, ct);

        var first = await service.ConfirmLoanAsync(caller, sent.ReferenceNumber, "123456", ct);
        var again = await service.ConfirmLoanAsync(caller, sent.ReferenceNumber, "123456", ct);

        Assert.Equal(first, again);
        Assert.Equal(1, los.Confirmations);
        await Assert.ThrowsAsync<FieldErrorsException>(() => service.ConfirmLoanAsync(caller, sent.ReferenceNumber, "654321", ct));
    }

    [Fact]
    public async Task A_wrong_code_can_be_corrected()
    {
        var (service, los, caller, ct) = Setup();
        var sent = await service.RequestLoanAsync(caller, Request, ct);
        los.FailNextConfirmation = new LosRejectedException(400, "Invalid confirmation code");

        await Assert.ThrowsAsync<LosRejectedException>(() => service.ConfirmLoanAsync(caller, sent.ReferenceNumber, "000000", ct));
        var result = await service.ConfirmLoanAsync(caller, sent.ReferenceNumber, "123456", ct);

        Assert.Equal("QR-" + sent.ReferenceNumber, result.QrString);
        Assert.Equal(2, los.Confirmations);
    }

    [Fact]
    public async Task A_request_expires_after_thirty_minutes()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var los = new FakeLosClient();
        var service = new LendingService(los, new LoanRequestGuard(clock), new LoanSessions(clock));
        var caller = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;
        var sent = await service.RequestLoanAsync(caller, Request, ct);

        clock.Advance(LoanSessions.Lifetime + TimeSpan.FromSeconds(1));

        await Assert.ThrowsAsync<NotFoundException>(() => service.ConfirmLoanAsync(caller, sent.ReferenceNumber, "123456", ct));
    }

    [Theory]
    [InlineData("123456", true)]
    [InlineData("12345", false)]
    [InlineData("12a456", false)]
    [InlineData("", false)]
    public void The_code_is_six_digits(string code, bool valid)
    {
        Assert.Equal(valid, new LoanConfirmationValidator().Validate(new LoanConfirmationRequest(code)).IsValid);
    }

    private static (LendingService, FakeLosClient, Guid, CancellationToken) Setup()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var los = new FakeLosClient();
        return (new LendingService(los, new LoanRequestGuard(clock), new LoanSessions(clock)), los, Guid.NewGuid(),
            TestContext.Current.CancellationToken);
    }

    private static LosClient Client(FakeHttp handler, ILogger<LosClient>? logger = null) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://los.test/") },
            logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<LosClient>.Instance);

    private sealed class FakeHttp(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Exception? Fail { get; init; }
        public Uri? LastUri { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            if (Fail is not null) throw Fail;
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    /// <summary>Keeps every formatted log line, to check what reaches the log</summary>
    private sealed class ListLogger : ILogger<LosClient>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }
}
