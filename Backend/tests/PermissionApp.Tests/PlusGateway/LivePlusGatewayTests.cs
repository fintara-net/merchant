using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Infrastructure.PlusGateway.Live;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.PlusGateway;

/// <summary>The live client against canned gateway answers: what it sends, and what each answer becomes.</summary>
public sealed class LivePlusGatewayTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
    private readonly CapturingLoggerProvider _logs = new();
    private readonly Answers _answers = new();
    private readonly CircuitBreaker _breaker;
    private readonly LivePlusGateway _gateway;

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static DateTime Now => new(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);

    public LivePlusGatewayTests()
    {
        _breaker = new CircuitBreaker(_clock);
        var factory = _logs.Factory();
        var http = new HttpClient(_answers) { BaseAddress = new Uri("http://localhost:5080/") };
        _gateway = new LivePlusGateway(
            new GatewayHttp(http, _breaker, factory.CreateLogger<GatewayHttp>()),
            new BankListCache(_clock), factory.CreateLogger<LivePlusGateway>());
    }

    /// <summary>Answers in order; records each request with its body.</summary>
    private sealed class Answers : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _next = new();
        public List<(HttpMethod Method, string PathAndQuery, string Body)> Requests { get; } = [];

        public void Json(HttpStatusCode status, string json, TimeSpan? retryAfter = null) => _next.Enqueue(() =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            if (retryAfter is { } delay) response.Headers.RetryAfter = new(delay);
            return response;
        });

        public void Throw(Exception e) => _next.Enqueue(() => throw e);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri!.PathAndQuery, body));
            return _next.Dequeue()();
        }
    }

    private static string Ok(string data, string code = "SUCCESS") =>
        $$"""{"success":true,"code":"{{code}}","message":"ok","correlationId":"corr-1","data":{{data}}}""";

    private static string Fail(string code, string message = "refused") =>
        $$"""{"success":false,"code":"{{code}}","message":"{{message}}","correlationId":"corr-2"}""";

    private const string Banks = """{"status":"00","banks":[{"bankId":"b1","bankCode":"MOCK_BANK_A","bankName":"Mock Bank A","isActive":true}]}""";

    // ── Each step ──────────────────────────────────────────────

    [Fact]
    public async Task The_bank_list_is_asked_for_once_every_few_minutes()
    {
        _answers.Json(HttpStatusCode.OK, Ok(Banks));
        _answers.Json(HttpStatusCode.OK, Ok(Banks));

        var first = await _gateway.GetBanksAsync(Token);
        await _gateway.GetBanksAsync(Token);
        _clock.Advance(BankListCache.KeepFor);
        await _gateway.GetBanksAsync(Token);

        Assert.Equal("MOCK_BANK_A", Assert.Single(first).Code);
        Assert.Equal(2, _answers.Requests.Count);
        Assert.Equal((HttpMethod.Get, "/api/v1/banks"), (_answers.Requests[0].Method, _answers.Requests[0].PathAndQuery));
    }

    [Fact]
    public async Task Sending_the_code_returns_the_reference_and_masked_number()
    {
        _answers.Json(HttpStatusCode.Accepted, Ok("""{"status":"00","mobile_number":"98XXXXX4521","referenceNumber":"LR9","expiresInSeconds":300}"""));

        var sent = await _gateway.SendOtpAsync(GatewayTestData.Application(null), GatewayTestData.Merchant, "00115161234", "9841234521", Now, Token);

        Assert.Equal(new OtpSent("LR9", Now.AddMinutes(5), "98XXXXX4521"), sent);
        var request = Assert.Single(_answers.Requests);
        Assert.Equal((HttpMethod.Post, "/api/v1/loan/request"), (request.Method, request.PathAndQuery));
        Assert.Contains("\"accountNumber\":\"00115161234\"", request.Body);
    }

    [Theory]
    [InlineData("""{"status":"00","requested_amount":55999,"eligible_amount":55999}""", true, null)]
    [InlineData("""{"status":"03","requested_amount":55999,"eligible_amount":27999.5}""", true, 2_799_950L)]
    public async Task The_code_brings_the_banks_approval(string data, bool approved, long? eligible)
    {
        _answers.Json(HttpStatusCode.Accepted, Ok(data));

        var decision = await _gateway.VerifyOtpAsync(GatewayTestData.Application(), "123456", Token);

        Assert.Equal(new BankDecision(approved, eligible, null), decision);
        Assert.Equal("""{"referenceNumber":"LR1A2B3C4D5E6F","confirmationCode":"123456"}""", _answers.Requests[0].Body);
    }

    [Fact]
    public async Task Not_eligible_is_the_banks_decline_with_its_reason()
    {
        _answers.Json(HttpStatusCode.UnprocessableEntity, Fail("LOAN_NOT_ELIGIBLE", "Credit limit used up."));

        var decision = await _gateway.VerifyOtpAsync(GatewayTestData.Application(), "123456", Token);

        Assert.Equal(new BankDecision(false, null, "Credit limit used up."), decision);
    }

    [Fact]
    public async Task The_qr_and_its_payment()
    {
        _answers.Json(HttpStatusCode.OK, Ok("""{"status":"00","qr_data":"000201","paymentReference":"PAY1"}"""));
        _answers.Json(HttpStatusCode.OK, Ok("""{"status":"09"}"""));

        var qr = await _gateway.CreateQrAsync(GatewayTestData.Application(), GatewayTestData.Merchant, 1_400_000, Now, Token);
        var check = await _gateway.CheckPaymentAsync(GatewayTestData.Application(qrRef: "PAY1"), Token);

        Assert.Equal(("PAY1", "000201"), (qr.Ref, qr.Payload));
        Assert.Equal(PaymentState.Pending, check.State);
        Assert.Equal("/api/v1/payment", _answers.Requests[0].PathAndQuery);
        Assert.Equal("/api/v1/payment/status?referenceNumber=LR1A2B3C4D5E6F&paymentReference=PAY1", _answers.Requests[1].PathAndQuery);
    }

    // ── Refusals ───────────────────────────────────────────────

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "ACCOUNT_NOT_FOUND", GatewayRejection.AccountNotFound)]
    [InlineData(HttpStatusCode.UnprocessableEntity, "ACCOUNT_INACTIVE", GatewayRejection.AccountInactive)]
    [InlineData(HttpStatusCode.UnprocessableEntity, "MOBILE_NOT_REGISTERED", GatewayRejection.MobileNotRegistered)]
    [InlineData(HttpStatusCode.BadRequest, "INVALID_REQUEST", GatewayRejection.InvalidRequest)]
    [InlineData(HttpStatusCode.TooManyRequests, "OTP_RATE_LIMIT_EXCEEDED", GatewayRejection.SlowDown)]
    public async Task Refusals_about_the_customer_when_sending_the_code(HttpStatusCode status, string code, GatewayRejection reason)
    {
        _answers.Json(status, Fail(code), retryAfter: TimeSpan.FromSeconds(30));

        var error = await Assert.ThrowsAsync<PlusGatewayRejectedException>(() =>
            _gateway.SendOtpAsync(GatewayTestData.Application(null), GatewayTestData.Merchant, "00115161234", "9841234521", Now, Token));

        Assert.Equal(reason, error.Reason);
        if (reason == GatewayRejection.SlowDown) Assert.Equal(30, error.RetryAfterSeconds);
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, "OTP_INVALID", GatewayRejection.WrongCode)]
    [InlineData(HttpStatusCode.UnprocessableEntity, "OTP_EXPIRED", GatewayRejection.CodeExpired)]
    [InlineData(HttpStatusCode.NotFound, "OTP_NOT_FOUND", GatewayRejection.CodeExpired)]
    [InlineData(HttpStatusCode.Conflict, "OTP_ALREADY_VERIFIED", GatewayRejection.AlreadyVerified)]
    [InlineData(HttpStatusCode.TooManyRequests, "OTP_RATE_LIMIT_EXCEEDED", GatewayRejection.TooManyAttempts)]
    public async Task Refusals_when_checking_the_code(HttpStatusCode status, string code, GatewayRejection reason)
    {
        _answers.Json(status, Fail(code));

        var error = await Assert.ThrowsAsync<PlusGatewayRejectedException>(() =>
            _gateway.VerifyOtpAsync(GatewayTestData.Application(), "123456", Token));

        Assert.Equal(reason, error.Reason);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "AUTHENTICATION_FAILED")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "LOAN_NOT_CONFIRMED")]
    [InlineData(HttpStatusCode.BadGateway, "OTP_DELIVERY_FAILED")]
    public async Task Anything_else_is_unavailable_and_logged_without_customer_data(HttpStatusCode status, string code)
    {
        _answers.Json(status, Fail(code));

        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() =>
            _gateway.SendOtpAsync(GatewayTestData.Application(null), GatewayTestData.Merchant, "00115161234", "9841234521", Now, Token));

        Assert.Contains(_logs.Lines, l => l.Contains(code));
        Assert.DoesNotContain(_logs.Lines, l => l.Contains("00115161234") || l.Contains("9841234521"));
    }

    [Fact]
    public async Task No_answer_or_a_page_that_isnt_the_gateways_is_unavailable()
    {
        _answers.Throw(new HttpRequestException("Connection refused"));
        _answers.Throw(new TaskCanceledException("timeout", new TimeoutException()));
        _answers.Json(HttpStatusCode.BadGateway, "<html>502</html>");
        _answers.Json(HttpStatusCode.OK, Ok("""{"status":"00","banks":null}""").Replace("\"data\"", "\"other\"").Replace("\"code\":\"SUCCESS\",", ""));

        for (var i = 0; i < 4; i++)
        {
            await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => _gateway.CheckPaymentAsync(GatewayTestData.Application(qrRef: "PAY1"), Token));
        }
    }

    [Fact]
    public async Task A_success_that_lacks_what_the_step_needs_is_unavailable()
    {
        _answers.Json(HttpStatusCode.OK, Ok("""{"status":"42"}"""));

        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => _gateway.CheckPaymentAsync(GatewayTestData.Application(qrRef: "PAY1"), Token));
    }

    // ── The breaker ────────────────────────────────────────────

    [Fact]
    public async Task After_five_failures_calls_stop_for_30_seconds_then_one_is_tried()
    {
        for (var i = 0; i < CircuitBreaker.FailuresToOpen; i++) _answers.Throw(new HttpRequestException("down"));
        for (var i = 0; i < CircuitBreaker.FailuresToOpen; i++)
        {
            await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => _gateway.GetBanksAsync(Token));
        }

        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => _gateway.GetBanksAsync(Token));
        Assert.Equal(CircuitBreaker.FailuresToOpen, _answers.Requests.Count);
        Assert.False(_gateway.IsAvailable);

        _clock.Advance(CircuitBreaker.OpenFor);
        Assert.True(_gateway.IsAvailable);
        _answers.Json(HttpStatusCode.OK, Ok(Banks));
        Assert.Single(await _gateway.GetBanksAsync(Token));
        Assert.False(_breaker.IsOpen);
    }

    [Fact]
    public async Task Refusals_about_the_customer_dont_count_against_the_gateway()
    {
        for (var i = 0; i < CircuitBreaker.FailuresToOpen + 1; i++) _answers.Json(HttpStatusCode.UnprocessableEntity, Fail("OTP_INVALID"));

        for (var i = 0; i < CircuitBreaker.FailuresToOpen + 1; i++)
        {
            await Assert.ThrowsAsync<PlusGatewayRejectedException>(() => _gateway.VerifyOtpAsync(GatewayTestData.Application(), "000000", Token));
        }

        Assert.False(_breaker.IsOpen);
    }

    [Fact]
    public async Task Logs_name_the_step_and_code_never_a_body()
    {
        _answers.Json(HttpStatusCode.Accepted, Ok("""{"status":"00","mobile_number":"98XXXXX4521","referenceNumber":"LR9","expiresInSeconds":300}"""));

        await _gateway.SendOtpAsync(GatewayTestData.Application(null), GatewayTestData.Merchant, "00115161234", "9841234521", Now, Token);

        Assert.Equal(2, _logs.Lines.Count);
        Assert.Contains("LoanRequest", _logs.Lines[0]);
        Assert.Contains("corr-1", _logs.Lines[0]);
        Assert.Contains("gateway reference LR9", _logs.Lines[1]);
        foreach (var line in _logs.Lines)
        {
            Assert.DoesNotContain("00115161234", line);
            Assert.DoesNotContain("9841234521", line);
            Assert.DoesNotContain("98XXXXX4521", line);
        }
    }
}
