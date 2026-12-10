using PermissionApp.Domain.Common;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Domain.Entities;

// Details a merchant gives during onboarding. Each belongs to the merchant (a Tenant).

/// <summary>An owner of the company and their share.</summary>
public sealed class MerchantShareholder : BaseEntity
{
    private MerchantShareholder() { }

    public MerchantShareholder(Guid tenantId, int position, string name, decimal sharePercent, string phoneNumber, string email)
    {
        TenantId = tenantId;
        Position = position;
        Name = name;
        SharePercent = sharePercent;
        PhoneNumber = phoneNumber;
        Email = email;
    }

    public Guid TenantId { get; private set; }

    /// <summary>Order the shareholders were entered in.</summary>
    public int Position { get; private set; }

    public string Name { get; private set; } = null!;
    public decimal SharePercent { get; private set; }
    public string PhoneNumber { get; private set; } = null!;
    public string Email { get; private set; } = null!;
}

/// <summary>The merchant's sales, operations or finance contact.</summary>
public sealed class MerchantContact : BaseEntity
{
    private MerchantContact() { }

    public MerchantContact(Guid tenantId, MerchantContactRole role, string name, string phoneNumber, string email)
    {
        TenantId = tenantId;
        Role = role;
        Name = name;
        PhoneNumber = phoneNumber;
        Email = email;
    }

    public Guid TenantId { get; private set; }
    public MerchantContactRole Role { get; private set; }
    public string Name { get; private set; } = null!;
    public string PhoneNumber { get; private set; } = null!;
    public string Email { get; private set; } = null!;
}

/// <summary>
/// A company paper: its file is in private storage under <see cref="StorageKey"/>, read only
/// through the API. Rows saved before files were stored have no key, and count as missing.
/// </summary>
public sealed class MerchantDocument : BaseEntity
{
    private MerchantDocument() { }

    public MerchantDocument(Guid tenantId, MerchantDocumentKind kind, string fileName, string contentType, long sizeBytes, string storageKey)
    {
        TenantId = tenantId;
        Kind = kind;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        StorageKey = storageKey;
    }

    public Guid TenantId { get; private set; }
    public MerchantDocumentKind Kind { get; private set; }
    public string FileName { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public long SizeBytes { get; private set; }

    /// <summary>Where the file is stored; empty only on rows saved before files were stored.</summary>
    public string? StorageKey { get; private set; }
}

/// <summary>A card or QR terminal at an outlet. Its TID is what transactions carry.</summary>
public sealed class Terminal : BaseEntity
{
    private Terminal() { }

    public Terminal(Guid outletId, string tid)
    {
        OutletId = outletId;
        Tid = tid;
    }

    /// <summary>The outlet (a Branch with a parent) the terminal is at.</summary>
    public Guid OutletId { get; private set; }

    public string Tid { get; private set; } = null!;
}

/// <summary>
/// A bank account settlements are paid into: the company's own (no outlet), or one for an outlet.
/// The cheque copy's file is in private storage under <see cref="ChequeStorageKey"/>.
/// </summary>
public sealed class SettlementAccount : BaseEntity
{
    private SettlementAccount() { }

    public SettlementAccount(
        Guid tenantId, Guid? outletId, string bankName, string accountName, string accountNumber, string bankBranch,
        string chequeFileName, string chequeContentType, long chequeSizeBytes, string chequeStorageKey)
    {
        TenantId = tenantId;
        OutletId = outletId;
        BankName = bankName;
        AccountName = accountName;
        AccountNumber = accountNumber;
        BankBranch = bankBranch;
        ChequeFileName = chequeFileName;
        ChequeContentType = chequeContentType;
        ChequeSizeBytes = chequeSizeBytes;
        ChequeStorageKey = chequeStorageKey;
    }

    public Guid TenantId { get; private set; }

    /// <summary>Null for the company account.</summary>
    public Guid? OutletId { get; private set; }

    public string BankName { get; private set; } = null!;
    public string AccountName { get; private set; } = null!;
    public string AccountNumber { get; private set; } = null!;
    public string BankBranch { get; private set; } = null!;
    public string ChequeFileName { get; private set; } = null!;
    public string ChequeContentType { get; private set; } = null!;
    public long ChequeSizeBytes { get; private set; }

    /// <summary>Where the cheque copy is stored; empty only on rows saved before files were stored.</summary>
    public string? ChequeStorageKey { get; private set; }
}

/// <summary>
/// A file picked in an onboarding step, uploaded straight away and waiting for the step to be
/// saved. Saving the step turns it into a document or cheque and removes this row; one that is
/// never used is cleared away (file and row) after a day.
/// </summary>
public sealed class MerchantUpload : BaseEntity
{
    private MerchantUpload() { }

    public MerchantUpload(
        Guid tenantId, MerchantFileKind kind, string storageKey, string fileName, string contentType, long sizeBytes,
        Guid uploadedBy, DateTime uploadedAt)
    {
        TenantId = tenantId;
        Kind = kind;
        StorageKey = storageKey;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        UploadedBy = uploadedBy;
        UploadedAt = uploadedAt;
    }

    public Guid TenantId { get; private set; }
    public MerchantFileKind Kind { get; private set; }
    public string StorageKey { get; private set; } = null!;
    public string FileName { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public long SizeBytes { get; private set; }
    public Guid UploadedBy { get; private set; }
    public DateTime UploadedAt { get; private set; }
}
