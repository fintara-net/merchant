using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Lending;
using PermissionApp.Infrastructure.Lending;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Lending;

public sealed class LoanRequestTests
{
    private static readonly LoanRequest Request = new(
        Guid.Parse("8d6f1a52-6a0e-4b8e-9d55-6a1b2f0f4c11"), "BANK001", "00115161234", "Ram Bahadur Thapa",
        "9841234521", "Samsung Galaxy A56 5G", 6, 69_999m, 14_000m, 55_999m);

    // --- The call to LOS ---

    [Fact]
    public async Task Sends_the_spec_fields_and_returns_the_reference()
    {
        var handler = new FakeLos(HttpStatusCode.Accepted, """{"status":"00","referenceNumber":"LR-1001"}""");

        var result = await Client(handler).RequestLoanAsync(Request, "SIDDNPKA");

        Assert.Equal("LR-1001", result.ReferenceNumber);
        Assert.Equal(HttpMethod.Post, handler.LastMethod);
        Assert.Equal("http://los.test/api/v1/loan/request", handler.LastUri?.ToString());
        using var sent = JsonDocument.Parse(handler.LastBody!);
        var body = sent.RootElement;
        Assert.Equal("00115161234", body.GetProperty("accountNumber").GetString());
        Assert.Equal("SIDDNPKA", body.GetProperty("bank").GetString());
        Assert.Equal(69_999m, body.GetProperty("MRP").GetDecimal());
        Assert.Equal(14_000m, body.GetProperty("downPayment").GetDecimal());
        Assert.Equal(55_999m, body.GetProperty("loanAmount").GetDecimal());
        Assert.Equal("Samsung Galaxy A56 5G", body.GetProperty("product").GetString());
        Assert.Equal("Ram Bahadur Thapa", body.GetProperty("customerName").GetString());
        Assert.Equal("+9779841234521", body.GetProperty("phoneNumber").GetString());
        Assert.Equal(6, body.GetProperty("tenure").GetInt32());
    }

    [Fact]
    public async Task A_refusal_carries_the_LOS_message()
    {
        var handler = new FakeLos(HttpStatusCode.BadRequest,
            """{"status":false,"code":"INVALID_REQUEST","message":"A valid mobile number is required","data":null}""");

        var error = await Assert.ThrowsAsync<LosRejectedException>(() => Client(handler).RequestLoanAsync(Request, "SIDDNPKA"));

        Assert.Equal(400, error.StatusCode);
        Assert.Equal("A valid mobile number is required", error.Message);
    }

    [Fact]
    public async Task Too_many_requests_says_how_long_to_wait()
    {
        var handler = new FakeLos(HttpStatusCode.TooManyRequests,
            """{"status":false,"code":"OTP_RATE_LIMIT_EXCEEDED","message":"Please wait before requesting another OTP","data":{"retryAfterSeconds":60}}""");

        var error = await Assert.ThrowsAsync<LosRejectedException>(() => Client(handler).RequestLoanAsync(Request, "SIDDNPKA"));

        Assert.Equal(429, error.StatusCode);
        Assert.Equal(60, error.RetryAfterSeconds);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, """{"status":false,"code":"OTP_DELIVERY_FAILED","message":"Unable to process OTP delivery at this time"}""")]
    [InlineData(HttpStatusCode.InternalServerError, "<html>nginx</html>")]
    [InlineData(HttpStatusCode.Accepted, """{"status":"05","message":"Declined"}""")]
    [InlineData(HttpStatusCode.Accepted, """{"status":"00","referenceNumber":""}""")]
    [InlineData(HttpStatusCode.Unauthorized, "")]
    public async Task Other_answers_are_reported_as_unavailable(HttpStatusCode status, string body)
    {
        await Assert.ThrowsAsync<LosUnavailableException>(() => Client(new FakeLos(status, body)).RequestLoanAsync(Request, "SIDDNPKA"));
    }

    [Fact]
    public async Task No_answer_warns_that_the_code_may_still_arrive()
    {
        var handler = new FakeLos(HttpStatusCode.OK, "") { Fail = new TaskCanceledException("timeout") };

        var error = await Assert.ThrowsAsync<LosUnavailableException>(() => Client(handler).RequestLoanAsync(Request, "SIDDNPKA"));

        Assert.Contains("may still reach the customer", error.Message);
    }

    // --- Sending once ---

    [Fact]
    public async Task The_same_attempt_reaches_LOS_once()
    {
        var los = new CountingLos();
        var service = new LendingService(los, new LoanRequestGuard(new FakeTimeProvider(DateTimeOffset.UtcNow)));
        var caller = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;

        var first = await service.RequestLoanAsync(caller, Request, ct);
        var again = await service.RequestLoanAsync(caller, Request, ct);
        var changed = await service.RequestLoanAsync(caller, Request with { Tenure = 9 }, ct);

        Assert.Equal(first, again);
        Assert.NotEqual(first, changed);
        Assert.Equal(2, los.Requests);
        Assert.Equal("SIDDNPKA", los.LastBankCode); // LOS gets the bank's code, not its id
    }

    [Fact]
    public async Task After_ten_minutes_or_a_failure_it_can_be_sent_again()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var los = new CountingLos { FailNext = true };
        var service = new LendingService(los, new LoanRequestGuard(clock));
        var caller = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<LosUnavailableException>(() => service.RequestLoanAsync(caller, Request, ct));
        await service.RequestLoanAsync(caller, Request, ct);
        clock.Advance(LoanRequestGuard.Window + TimeSpan.FromSeconds(1));
        await service.RequestLoanAsync(caller, Request, ct);

        Assert.Equal(3, los.Requests);
    }

    [Fact]
    public async Task A_bank_LOS_does_not_list_is_refused_before_sending()
    {
        var los = new CountingLos();
        var service = new LendingService(los, new LoanRequestGuard(TimeProvider.System));

        var error = await Assert.ThrowsAsync<FieldErrorsException>(() =>
            service.RequestLoanAsync(Guid.NewGuid(), Request with { BankId = "BANK999" }, TestContext.Current.CancellationToken));

        Assert.True(error.FieldErrors.ContainsKey("bankId"));
        Assert.Equal(0, los.Requests);
    }

    // --- Checks ---

    [Fact]
    public void A_complete_request_passes()
    {
        Assert.True(new LoanRequestValidator().Validate(Request).IsValid);
    }

    [Fact]
    public void Each_wrong_field_is_named()
    {
        var bad = Request with
        {
            RequestKey = Guid.Empty, BankId = "", AccountNumber = "12", AccountName = "R", Mobile = "12345",
            ProductName = "", Tenure = 0, DownPayment = 1m,
        };

        var fields = new LoanRequestValidator().Validate(bad).Errors.Select(e => e.PropertyName).Distinct().Order();

        Assert.Equal(["AccountName", "AccountNumber", "BankId", "LoanAmount", "Mobile", "ProductName", "RequestKey", "Tenure"], fields);
    }

    private static LosClient Client(FakeLos handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://los.test/") }, NullLogger<LosClient>.Instance);

    private sealed class FakeLos(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Exception? Fail { get; init; }
        public HttpMethod? LastMethod { get; private set; }
        public Uri? LastUri { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastMethod = request.Method;
            LastUri = request.RequestUri;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            if (Fail is not null) throw Fail;
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class CountingLos : ILosClient
    {
        public int Requests { get; private set; }
        public bool FailNext { get; set; }

        public Task<IReadOnlyList<LendingBank>> GetBanksAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<LendingBank>>([new LendingBank("BANK001", "SIDDNPKA", "Siddhartha Bank")]);

        public string? LastBankCode { get; private set; }

        public Task<LoanRequestResult> RequestLoanAsync(LoanRequest request, string bankCode)
        {
            Requests++;
            LastBankCode = bankCode;
            if (FailNext)
            {
                FailNext = false;
                throw new LosUnavailableException("down");
            }
            return Task.FromResult(new LoanRequestResult($"LR-{Requests}"));
        }
    }
}
