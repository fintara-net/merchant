using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Transactions;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Organisations;

/// <summary>
/// Company papers and cheque copies: uploaded when picked, to private storage, attached when the
/// step is saved, replaced files deleted, never-used uploads cleared after a day.
/// </summary>
public sealed class MerchantDocumentTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly MemoryFileStorage _files = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
    private readonly MerchantOnboardingService _service;
    private readonly User _fintara;
    private readonly User _otherMerchantUser;
    private readonly Guid _merchant;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public MerchantDocumentTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var other = Tenant.CreateMerchant("Himal Traders", "MER-001", "123456789", "9800000000", "owner@himal.test");
        _db.Tenants.Add(other);
        _fintara = new User("root", "root@example.test", "hash", "Test", "User", "9800000001", UserType.SuperAdmin, null);
        _otherMerchantUser = new User("himal", "himal@example.test", "hash", "Test", "User", "9800000003", UserType.Merchant, other.Id);
        _db.Users.AddRange(_fintara, _otherMerchantUser);
        _db.SaveChanges();

        var tenants = new EfTenantRepository(_db);
        _service = new MerchantOnboardingService(
            tenants, new EfMerchantOnboardingStore(_db), new NotConfiguredTransactionSource(), new EfAuditLog(_db),
            new EfUserRepository(_db), new MerchantScope(tenants), _files, _time, NullLogger<MerchantOnboardingService>.Instance);

        _merchant = _service.StartAsync(_fintara.Id, new MerchantCompanyRequest(
            "Everest Mart Pvt Ltd", "MER-002", "987654321", "REG-2071/72", new DateOnly(2015, 4, 14), "9800000002", "a@everest.test"),
            CancellationToken.None).GetAwaiter().GetResult().Id;
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private Task<DocumentInput> Upload(string kind, string name = "document.pdf") =>
        _service.UploadAsync(_fintara.Id, _merchant, kind, name);

    private static ShareholdersRequest Shareholders(DocumentInput registration, DocumentInput panVat) =>
        new([new ShareholderInput("Owner", 100, "9800000010", "owner@everest.test")], registration, panVat);

    private static AccountInput Account(DocumentInput cheque, Guid? outletId = null) =>
        new(outletId, "Nabil Bank", "Everest Mart Pvt Ltd", "0123456789012", "Kathmandu", cheque);

    private async Task<byte[]> DownloadAsync(string document, Guid? outletId = null)
    {
        var file = await _service.DownloadAsync(_fintara.Id, _merchant, document, outletId, Token);
        using var copy = new MemoryStream();
        await file.Content.CopyToAsync(copy, Token);
        return copy.ToArray();
    }

    private async Task<(Guid NewRoad, Guid Thamel)> TwoOutletsAsync()
    {
        var saved = await _service.SaveOutletsAsync(_fintara.Id, _merchant, new OutletsRequest(
        [
            new BranchInput(null, "Kathmandu", "01-4412345",
                [new OutletInput(null, "New Road", "9800000030", []), new OutletInput(null, "Thamel", "9800000031", [])])
        ]), Token);
        var outlets = saved.Branches.Single().Outlets;
        return (outlets[0].Id, outlets[1].Id);
    }

    // ── Uploading ──────────────────────────────────────────────

    [Fact]
    public async Task An_upload_is_stored_privately_and_waits_for_its_step()
    {
        var upload = await _service.UploadAsync(_fintara.Id, _merchant, "registration", OnboardingFiles.Pdf("Company Reg.pdf"), Token);

        Assert.Equal(("Company Reg.pdf", "application/pdf"), (upload.FileName, upload.ContentType));
        var row = await _db.MerchantUploads.SingleAsync(Token);
        Assert.Equal((upload.Id, _merchant, MerchantFileKind.CompanyRegistration), (row.Id, row.TenantId, row.Kind));
        // Outside the public products folder, under this merchant
        Assert.StartsWith($"merchant-documents/{_merchant:N}/", row.StorageKey);
        Assert.Equal([row.StorageKey], _files.Keys);
        Assert.Equal(1, await _db.AuditLogs.CountAsync(a => a.Action == "merchant.file_uploaded", Token));
    }

    public static TheoryData<string, byte[]> RefusedFiles => new()
    {
        { "empty.pdf", [] },
        { "program.pdf", Encoding.ASCII.GetBytes("MZ\u0090\0 this is an exe renamed to .pdf") },
        { "notes.txt", Encoding.ASCII.GetBytes("just some text") },
        { "big.pdf", [.. "%PDF-1.4\n"u8, .. new byte[5 * 1024 * 1024]] }
    };

    [Theory]
    [MemberData(nameof(RefusedFiles))]
    public async Task Only_a_PDF_JPG_or_PNG_up_to_5_MB_is_accepted_judged_by_its_bytes(string name, byte[] bytes)
    {
        var error = await Assert.ThrowsAsync<FieldErrorsException>(() => _service.UploadAsync(
            _fintara.Id, _merchant, "registration", new IncomingFile(new MemoryStream(bytes), bytes.Length, name), Token));

        Assert.Contains("file", error.FieldErrors.Keys);
        Assert.Empty(_files.Keys);
        Assert.Empty(await _db.MerchantUploads.ToListAsync(Token));
    }

    [Fact]
    public async Task An_upload_must_say_which_document_it_is()
    {
        var error = await Assert.ThrowsAsync<FieldErrorsException>(() =>
            _service.UploadAsync(_fintara.Id, _merchant, "passport", OnboardingFiles.Pdf(), Token));
        Assert.Contains("kind", error.FieldErrors.Keys);
    }

    [Fact]
    public async Task Another_merchants_user_can_neither_upload_nor_download()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.UploadAsync(_otherMerchantUser.Id, _merchant, "registration", OnboardingFiles.Pdf(), Token));

        await _service.SaveShareholdersAsync(_fintara.Id, _merchant, Shareholders(await Upload("registration"), await Upload("pan-vat")), Token);
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.DownloadAsync(_otherMerchantUser.Id, _merchant, "registration", null, Token));
    }

    // ── Attaching on save ──────────────────────────────────────

    [Fact]
    public async Task Saving_the_step_attaches_the_uploads_and_the_files_can_be_downloaded()
    {
        var saved = await _service.SaveShareholdersAsync(_fintara.Id, _merchant,
            Shareholders(await Upload("registration", "reg.pdf"), await Upload("pan-vat", "pan.pdf")), Token);

        Assert.Contains("shareholders", saved.CompletedSteps);
        Assert.Equal(("reg.pdf", true), (saved.Shareholders.RegistrationCertificate!.FileName, saved.Shareholders.RegistrationCertificate.Stored));
        Assert.True(saved.Shareholders.PanVatCertificate!.Stored);
        // The uploads became documents
        Assert.Empty(await _db.MerchantUploads.ToListAsync(Token));
        Assert.All(await _db.MerchantDocuments.ToListAsync(Token), d => Assert.NotNull(d.StorageKey));

        Assert.Equal(OnboardingFiles.PdfBytes(), await DownloadAsync("registration"));
        var file = await _service.DownloadAsync(_fintara.Id, _merchant, "pan-vat", null, Token);
        Assert.Equal(("pan.pdf", "application/pdf"), (file.FileName, file.ContentType));
    }

    [Fact]
    public async Task Saving_again_without_new_files_keeps_the_stored_ones()
    {
        await _service.SaveShareholdersAsync(_fintara.Id, _merchant, Shareholders(await Upload("registration"), await Upload("pan-vat")), Token);
        var keys = _files.Keys.Order().ToList();

        var again = await _service.SaveShareholdersAsync(_fintara.Id, _merchant, Shareholders(OnboardingFiles.Keep, OnboardingFiles.Keep), Token);

        Assert.Contains("shareholders", again.CompletedSteps);
        Assert.Equal(keys, _files.Keys.Order().ToList());
        Assert.Equal(keys, (await _db.MerchantDocuments.Select(d => d.StorageKey!).ToListAsync(Token)).Order().ToList());
    }

    [Fact]
    public async Task Replacing_a_file_deletes_the_old_one_once_saved()
    {
        await _service.SaveShareholdersAsync(_fintara.Id, _merchant, Shareholders(await Upload("registration"), await Upload("pan-vat")), Token);
        var oldRegistration = (await _db.MerchantDocuments.SingleAsync(d => d.Kind == MerchantDocumentKind.CompanyRegistration, Token)).StorageKey!;

        var replacement = await _service.UploadAsync(_fintara.Id, _merchant, "registration", OnboardingFiles.Pdf("new.pdf", "new"), Token);
        // Picked, not saved yet: the old file is still the document
        Assert.Contains(oldRegistration, _files.Keys);

        await _service.SaveShareholdersAsync(_fintara.Id, _merchant, Shareholders(new DocumentInput(replacement.Id), OnboardingFiles.Keep), Token);

        Assert.DoesNotContain(oldRegistration, _files.Keys);
        Assert.Equal(2, _files.Keys.Count);
        Assert.Equal(OnboardingFiles.PdfBytes("new"), await DownloadAsync("registration"));
    }

    [Fact]
    public async Task A_document_without_a_file_is_refused_on_the_field()
    {
        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.SaveShareholdersAsync(
            _fintara.Id, _merchant, Shareholders(OnboardingFiles.Keep, OnboardingFiles.Keep), Token));

        Assert.Equal(OnboardingRules.AttachRegistration, error.FieldErrors["registrationCertificate"]);
        Assert.Equal(OnboardingRules.AttachPanVat, error.FieldErrors["panVatCertificate"]);
    }

    [Fact]
    public async Task An_upload_is_used_only_for_its_own_merchant_and_kind()
    {
        // A cheque upload in the registration slot
        var cheque = await Upload("cheque");
        var panVat = await Upload("pan-vat");
        var wrongKind = await Assert.ThrowsAsync<ConflictException>(() => _service.SaveShareholdersAsync(
            _fintara.Id, _merchant, Shareholders(cheque, panVat), Token));
        Assert.Contains("registrationCertificate", wrongKind.FieldErrors.Keys);

        // Another merchant's upload (or one already used) isn't found
        var otherMerchant = (await _service.StartAsync(_fintara.Id, new MerchantCompanyRequest(
            "Lakeside Pvt Ltd", "MER-003", "111222333", "REG-1", new DateOnly(2015, 4, 14), "9800000004", "l@lake.test"), Token)).Id;
        var theirs = await _service.UploadAsync(_fintara.Id, otherMerchant, "registration", "theirs.pdf");
        var foreign = await Assert.ThrowsAsync<ConflictException>(() => _service.SaveShareholdersAsync(
            _fintara.Id, _merchant, Shareholders(theirs, panVat), Token));
        Assert.Contains("registrationCertificate", foreign.FieldErrors.Keys);
        Assert.Empty(await _db.MerchantDocuments.Where(d => d.TenantId == _merchant).ToListAsync(Token));
    }

    [Fact]
    public async Task One_upload_cannot_be_the_cheque_of_two_accounts()
    {
        var (newRoad, _) = await TwoOutletsAsync();
        var cheque = await Upload("cheque");

        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.SaveSettlementAsync(
            _fintara.Id, _merchant, new SettlementRequest(Account(cheque), [Account(cheque, newRoad)]), Token));

        Assert.Contains("outletAccounts.0.cheque", error.FieldErrors.Keys);
    }

    // ── Cheque copies ──────────────────────────────────────────

    [Fact]
    public async Task Each_account_keeps_its_own_cheque_and_a_removed_account_takes_its_file_with_it()
    {
        var (newRoad, thamel) = await TwoOutletsAsync();
        await _service.SaveSettlementAsync(_fintara.Id, _merchant, new SettlementRequest(
            Account(await Upload("cheque", "company.pdf")),
            [Account(await Upload("cheque", "new-road.pdf"), newRoad), Account(await Upload("cheque", "thamel.pdf"), thamel)]), Token);
        Assert.Equal(3, _files.Keys.Count);

        var newRoadFile = await _service.DownloadAsync(_fintara.Id, _merchant, "cheque", newRoad, Token);
        Assert.Equal("new-road.pdf", newRoadFile.FileName);
        Assert.Equal("company.pdf", (await _service.DownloadAsync(_fintara.Id, _merchant, "cheque", null, Token)).FileName);

        // Thamel's account is removed; the others keep their files
        var thamelKey = (await _db.SettlementAccounts.SingleAsync(a => a.OutletId == thamel, Token)).ChequeStorageKey!;
        var saved = await _service.SaveSettlementAsync(_fintara.Id, _merchant, new SettlementRequest(
            Account(OnboardingFiles.Keep), [Account(OnboardingFiles.Keep, newRoad)]), Token);

        Assert.Contains("settlement", saved.CompletedSteps);
        Assert.DoesNotContain(thamelKey, _files.Keys);
        Assert.Equal(2, _files.Keys.Count);
        await Assert.ThrowsAsync<NotFoundException>(() => _service.DownloadAsync(_fintara.Id, _merchant, "cheque", thamel, Token));
    }

    [Fact]
    public async Task An_account_moved_to_another_outlet_needs_its_own_cheque()
    {
        var (newRoad, thamel) = await TwoOutletsAsync();
        await _service.SaveSettlementAsync(_fintara.Id, _merchant, new SettlementRequest(
            Account(await Upload("cheque")), [Account(await Upload("cheque"), newRoad)]), Token);

        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.SaveSettlementAsync(
            _fintara.Id, _merchant, new SettlementRequest(Account(OnboardingFiles.Keep), [Account(OnboardingFiles.Keep, thamel)]), Token));

        Assert.Equal(OnboardingRules.AttachCheque, error.FieldErrors["outletAccounts.0.cheque"]);
    }

    [Fact]
    public async Task Removing_an_outlet_deletes_its_accounts_cheque()
    {
        var (newRoad, _) = await TwoOutletsAsync();
        await _service.SaveSettlementAsync(_fintara.Id, _merchant, new SettlementRequest(
            Account(await Upload("cheque")), [Account(await Upload("cheque"), newRoad)]), Token);
        var newRoadKey = (await _db.SettlementAccounts.SingleAsync(a => a.OutletId == newRoad, Token)).ChequeStorageKey!;

        // Step 4 again, without New Road
        var outlets = (await _service.GetAsync(_fintara.Id, _merchant, Token)).Branches.Single();
        await _service.SaveOutletsAsync(_fintara.Id, _merchant, new OutletsRequest(
        [
            new BranchInput(outlets.Id, outlets.Name, outlets.ContactNumber,
                [new OutletInput(outlets.Outlets[1].Id, outlets.Outlets[1].Name, outlets.Outlets[1].ContactNumber, [])])
        ]), Token);

        Assert.DoesNotContain(newRoadKey, _files.Keys);
        Assert.Single(_files.Keys);
    }

    // ── Documents saved before files were stored ───────────────

    [Fact]
    public async Task A_document_saved_without_its_file_counts_as_missing()
    {
        // As saved before this change: details only, no file
        _db.MerchantDocuments.AddRange(
            new MerchantDocument(_merchant, MerchantDocumentKind.CompanyRegistration, "old.pdf", "application/pdf", 1000, null!),
            new MerchantDocument(_merchant, MerchantDocumentKind.PanVat, "old-pan.pdf", "application/pdf", 1000, null!));
        _db.MerchantShareholders.Add(new MerchantShareholder(_merchant, 0, "Owner", 100, "9800000010", "o@everest.test"));
        await _db.SaveChangesAsync(Token);

        var onboarding = await _service.GetAsync(_fintara.Id, _merchant, Token);
        Assert.False(onboarding.Shareholders.RegistrationCertificate!.Stored);
        Assert.DoesNotContain("shareholders", onboarding.CompletedSteps);
        await Assert.ThrowsAsync<NotFoundException>(() => _service.DownloadAsync(_fintara.Id, _merchant, "registration", null, Token));

        // Keeping it isn't enough: the file must be uploaded
        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.SaveShareholdersAsync(
            _fintara.Id, _merchant, Shareholders(OnboardingFiles.Keep, OnboardingFiles.Keep), Token));
        Assert.Contains("registrationCertificate", error.FieldErrors.Keys);
    }

    // ── Clearing never-used uploads ────────────────────────────

    [Fact]
    public async Task Uploads_never_attached_are_cleared_after_a_day_with_their_files()
    {
        var sweeper = new MerchantUploadSweeper(new EfMerchantOnboardingStore(_db), _files, _time);
        await Upload("registration", "abandoned.pdf");
        _time.Advance(TimeSpan.FromHours(20));
        var recent = await Upload("pan-vat", "recent.pdf");

        Assert.Equal(0, await sweeper.SweepAsync(Token));

        _time.Advance(TimeSpan.FromHours(5));
        Assert.Equal(1, await sweeper.SweepAsync(Token));

        var left = await _db.MerchantUploads.SingleAsync(Token);
        Assert.Equal(recent.UploadId, left.Id);
        Assert.Equal([left.StorageKey], _files.Keys);
    }

    [Fact]
    public async Task An_attached_file_is_never_swept()
    {
        var sweeper = new MerchantUploadSweeper(new EfMerchantOnboardingStore(_db), _files, _time);
        await _service.SaveShareholdersAsync(_fintara.Id, _merchant, Shareholders(await Upload("registration"), await Upload("pan-vat")), Token);

        _time.Advance(TimeSpan.FromDays(3));

        Assert.Equal(0, await sweeper.SweepAsync(Token));
        Assert.Equal(2, _files.Keys.Count);
    }
}
