using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PermissionApp.Application.Features.Lending;
using PermissionApp.Infrastructure.Lending;

namespace PermissionApp.Tests.Lending;

public sealed class LosClientTests
{
    private const string Banks = """
        {"success":true,"code":"SUCCESS","message":"Bank list retrieved successfully","data":{"banks":[
          {"bankId":"BANK002","bankCode":"GBMLNPKA","bankName":"Global IME Bank Ltd","isActive":true},
          {"bankId":"BANK009","bankCode":"OLDBNPKA","bankName":"Closed Bank","isActive":false},
          {"bankId":"BANK001","bankCode":"SIDDNPKA","bankName":"Siddhartha Bank","isActive":true}
        ]}}
        """;

    [Fact]
    public async Task Lists_only_active_banks_by_name()
    {
        var (client, handler) = Client(HttpStatusCode.OK, Banks);

        var banks = await client.GetBanksAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Global IME Bank Ltd", "Siddhartha Bank"], banks.Select(b => b.Name));
        Assert.Equal(new LendingBank("BANK001", "SIDDNPKA", "Siddhartha Bank"), banks[1]);
        Assert.Equal("http://los.test/api/v1/banks", handler.LastUri?.ToString());
    }

    [Fact]
    public async Task An_empty_list_is_not_an_error()
    {
        var (client, _) = Client(HttpStatusCode.OK, """{"success":true,"code":"SUCCESS","data":{"banks":[]}}""");

        Assert.Empty(await client.GetBanksAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, """{"success":false,"code":"INTERNAL_ERROR","data":null}""")]
    [InlineData(HttpStatusCode.OK, """{"success":false,"code":"INTERNAL_ERROR","data":null}""")]
    [InlineData(HttpStatusCode.OK, "<html>not json</html>")]
    public async Task A_failed_answer_is_reported_as_unavailable(HttpStatusCode status, string body)
    {
        var (client, _) = Client(status, body);

        await Assert.ThrowsAsync<LosUnavailableException>(
            () => client.GetBanksAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Without_an_address_it_says_lending_is_not_set_up()
    {
        var client = new LosClient(new HttpClient(new FakeHandler(HttpStatusCode.OK, Banks)), NullLogger<LosClient>.Instance);

        var error = await Assert.ThrowsAsync<LosUnavailableException>(
            () => client.GetBanksAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Los:BaseUrl", error.Message);
    }

    private static (LosClient, FakeHandler) Client(HttpStatusCode status, string body)
    {
        var handler = new FakeHandler(status, body);
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://los.test/") };
        return (new LosClient(http, NullLogger<LosClient>.Instance), handler);
    }

    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }
}
