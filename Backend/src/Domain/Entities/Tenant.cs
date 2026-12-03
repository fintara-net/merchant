using PermissionApp.Domain.Common;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Domain.Entities;
public sealed class Tenant: BaseEntity
{
    public Tenant(string name, string code, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name cannot be null or empty.", nameof(name));
        }
        Name = name;
        
        if(string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Code cannot be null or empty.", nameof(code));
        }
        Code = code;
        
        Description = description;
        Status = TenantStatus.Active;
    }

    /// <summary>Bank or merchant. Fixed once the organisation exists.</summary>
    public TenantType Type { get; private set; }

    /// <summary>Banks only: SWIFT/BIC code, also used as the tenant code.</summary>
    public string? SwiftCode { get; private set; }

    /// <summary>Merchants only: Nepal PAN/VAT number.</summary>
    public string? PanNumber { get; private set; }

    /// <summary>Merchants only.</summary>
    public string? PhoneNumber { get; private set; }

    /// <summary>Merchants only.</summary>
    public string? Email { get; private set; }

    /// <summary>Merchants only: where onboarding has got to. Null for banks.</summary>
    public MerchantOnboardingStatus? OnboardingStatus { get; private set; }

    /// <summary>Merchants only: the merchant that onboarded this one; null when Fintara added it.</summary>
    public Guid? ParentMerchantId { get; private set; }

    /// <summary>Merchants only: company registration number from the registrar.</summary>
    public string? RegistrationNumber { get; private set; }

    /// <summary>Merchants only: date the company was registered.</summary>
    public DateOnly? RegistrationDate { get; private set; }

    /// <summary>Merchants only: legal form, e.g. "private-limited".</summary>
    public string? BusinessType { get; private set; }

    /// <summary>Merchants only: what they sell, e.g. "retail".</summary>
    public string? BusinessNature { get; private set; }

    public void SetBusiness(string businessType, string businessNature)
    {
        EnsureType(TenantType.Merchant);
        BusinessType = businessType;
        BusinessNature = businessNature;
    }

    /// <summary>All steps are done: the merchant waits for approval.</summary>
    public void SubmitOnboarding()
    {
        EnsureType(TenantType.Merchant);
        if (OnboardingStatus != MerchantOnboardingStatus.Draft)
        {
            throw new InvalidOperationException("Only a draft can be submitted.");
        }
        OnboardingStatus = MerchantOnboardingStatus.Submitted;
    }

    /// <summary>Approved: the merchant becomes active and can have users.</summary>
    public void ApproveOnboarding()
    {
        EnsureType(TenantType.Merchant);
        if (OnboardingStatus != MerchantOnboardingStatus.Submitted)
        {
            throw new InvalidOperationException("Only a submitted merchant can be approved.");
        }
        OnboardingStatus = MerchantOnboardingStatus.Active;
        Activate();
    }

    public string Name { get; private set; } = null!;
    public string Code { get; private set; } = null!;
    public string? Description { get; private set; }
    public TenantStatus Status { get; private set; }

    public void UpdateDetails(string name, string code, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name cannot be null or empty.", nameof(name));
        }
        Name = name;

        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Code cannot be null or empty.", nameof(code));
        }
        Code = code;

        Description = description;
    }

    public static Tenant CreateBank(string name, string swiftCode)
    {
        var bank = new Tenant(name, swiftCode, description: null) { Type = TenantType.Bank };
        bank.SwiftCode = swiftCode;
        return bank;
    }

    public void UpdateBank(string name, string swiftCode)
    {
        EnsureType(TenantType.Bank);
        UpdateDetails(name, swiftCode, Description);
        SwiftCode = swiftCode;
    }

    /// <param name="merchantCode">Fintara's own merchant id, e.g. "MER00012"; used as the tenant code.</param>
    public static Tenant CreateMerchant(string name, string merchantCode, string panNumber, string phoneNumber, string email)
    {
        var merchant = new Tenant(name, merchantCode, description: null)
        {
            Type = TenantType.Merchant,
            OnboardingStatus = MerchantOnboardingStatus.Active
        };
        merchant.SetMerchantContact(panNumber, phoneNumber, email);
        return merchant;
    }

    /// <summary>
    /// Starts onboarding with the company details (step 1). The merchant stays inactive and
    /// can't have users until onboarding is finished.
    /// </summary>
    public static Tenant StartMerchantOnboarding(
        string name, string merchantCode, string panNumber, string registrationNumber, DateOnly registrationDate,
        string phoneNumber, string email, Guid? parentMerchantId = null)
    {
        var merchant = new Tenant(name, merchantCode, description: null)
        {
            Type = TenantType.Merchant,
            OnboardingStatus = MerchantOnboardingStatus.Draft,
            ParentMerchantId = parentMerchantId
        };
        merchant.SetMerchantContact(panNumber, phoneNumber, email);
        merchant.SetRegistration(registrationNumber, registrationDate);
        merchant.Deactivate();
        return merchant;
    }

    /// <summary>Changes a merchant's name, code and phone, keeping everything else (the demo merchant).</summary>
    public void UpdateNameCodeAndPhone(string name, string merchantCode, string phoneNumber)
    {
        EnsureType(TenantType.Merchant);
        if (string.IsNullOrWhiteSpace(phoneNumber)) throw new ArgumentException("Phone number is required.", nameof(phoneNumber));
        UpdateDetails(name, merchantCode, Description);
        PhoneNumber = phoneNumber;
    }

    /// <summary>Saves the company details (onboarding step 1).</summary>
    public void UpdateCompanyDetails(
        string name, string merchantCode, string panNumber, string registrationNumber, DateOnly registrationDate,
        string phoneNumber, string email)
    {
        EnsureType(TenantType.Merchant);
        UpdateDetails(name, merchantCode, Description);
        SetMerchantContact(panNumber, phoneNumber, email);
        SetRegistration(registrationNumber, registrationDate);
    }

    private void SetRegistration(string registrationNumber, DateOnly registrationDate)
    {
        if (string.IsNullOrWhiteSpace(registrationNumber))
        {
            throw new ArgumentException("Registration number is required.", nameof(registrationNumber));
        }
        RegistrationNumber = registrationNumber;
        RegistrationDate = registrationDate;
    }

    /// <summary>The dashboard only knows active and inactive.</summary>
    public void SetActive(bool active)
    {
        if (active) Activate(); else Deactivate();
    }

    private void SetMerchantContact(string panNumber, string phoneNumber, string email)
    {
        if (string.IsNullOrWhiteSpace(panNumber)) throw new ArgumentException("PAN number is required.", nameof(panNumber));
        if (string.IsNullOrWhiteSpace(phoneNumber)) throw new ArgumentException("Phone number is required.", nameof(phoneNumber));
        if (string.IsNullOrWhiteSpace(email)) throw new ArgumentException("Email is required.", nameof(email));
        PanNumber = panNumber;
        PhoneNumber = phoneNumber;
        Email = email;
    }

    private void EnsureType(TenantType expected)
    {
        if (Type != expected)
        {
            throw new InvalidOperationException($"This organisation is not a {expected}.");
        }
    }

    public void Suspend() => ChangeStatus(TenantStatus.Suspended);
    public void Activate() => ChangeStatus(TenantStatus.Active);
    public void Deactivate() => ChangeStatus(TenantStatus.Deactivated);

    private void ChangeStatus(TenantStatus newStatus)
    {
        // Idempotent on purpose: calling Activate()/Suspend()/Deactivate() when already in
        // that state is a no-op, not an error - a retried request after a network blip
        // shouldn't fail just because the first attempt actually succeeded.
        if (Status == newStatus)
        {
            return;
        }
        Status = newStatus;
    }
}