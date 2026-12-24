using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.WebApi.Controllers;

namespace PermissionApp.Tests.Transactions;

/// <summary>The columns of the Excel export.</summary>
public sealed class TransactionExportTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly User _user = new("root", "root@example.test", "hash", "Test", "User", "9800000001", UserType.SuperAdmin, null);

    public TransactionExportTests()
    {
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.Users.Add(_user);
        _db.SaveChanges();
    }

    private async Task<Sheet> ExportAsync(params TransactionRecord[] records)
    {
        var service = new TransactionService(
            new EfUserRepository(_db), new EfTenantRepository(_db), new FixedSource(records), new EfTerminalDirectory(_db),
            new EfAuditLog(_db), TimeProvider.System, new OrgScopeService(new EfOrgPlaceStore(_db)));
        var identity = new ClaimsIdentity([new Claim("userid", _user.Id.ToString())]);
        var controller = new TransactionsController(service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } }
        };
        var sheet = new Sheet();
        await controller.Export(new TransactionFilters(), sheet, TestContext.Current.CancellationToken);
        return sheet;
    }

    private static readonly TransactionRecord Card =
        new(Guid.NewGuid().ToString(), "MER-001", null, "TID-01", "RRN1", null, null, null, DateTime.UtcNow, 10m, "NPR", "Card", "success");

    private static readonly TransactionRecord Online =
        new("gateway-7", "MER-001", null, null, "RRN2", null, null, null, DateTime.UtcNow, 20m, "NPR", TransactionRecord.OnlineChannel, "failed",
            "Other Bank", 6, "ORD-1", "GTX-1");

    [Fact]
    public async Task Without_online_payments_the_columns_are_the_same_as_before()
    {
        var sheet = await ExportAsync(Card, Card with { Channel = "Fonepay" });

        Assert.Equal(14, sheet.Headers.Count);
        Assert.Equal("Status", sheet.Headers[^1]);
        Assert.All(sheet.Rows, row => Assert.Equal(14, row.Count));
        Assert.Equal(["Card", "QR"], sheet.Rows.Select(r => r[12]));
    }

    [Fact]
    public async Task Online_payments_add_their_references_and_emi_months_at_the_end()
    {
        var sheet = await ExportAsync(Online, Card);

        Assert.Equal(["Payment Mode", "Status", "Order ID", "Gateway Transaction ID", "EMI Months"], sheet.Headers.Skip(12));
        Assert.Equal(["Online", "Failed", "ORD-1", "GTX-1", 6], sheet.Rows[0].Skip(12));
        Assert.Equal("Other Bank", sheet.Rows[0][6]);
        Assert.Equal(["Card", "Success", null, null, null], sheet.Rows[1].Skip(12));
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private sealed class Sheet : ISpreadsheetWriter
    {
        public IReadOnlyList<string> Headers { get; private set; } = [];
        public List<IReadOnlyList<object?>> Rows { get; private set; } = [];

        public byte[] Write(string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows)
        {
            Headers = headers;
            Rows = rows.ToList();
            return [];
        }
    }

    private sealed class FixedSource(TransactionRecord[] records) : ITransactionSource
    {
        public Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TransactionRecordPage(records, records.Length));

        public Task<SettlementRecordPage> SearchSettlementsAsync(SettlementSearch search, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<OverviewSummary> SummariseAsync(TransactionSearch search, string bucket, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
