using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence.Configurations;

// EMI loan applications. Rows are never deleted: links to products, merchants and users restrict.

public sealed class LoanApplicationConfiguration : IEntityTypeConfiguration<LoanApplication>
{
    public void Configure(EntityTypeBuilder<LoanApplication> builder)
    {
        builder.ToTable("LoanApplications");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Reference).IsRequired().HasMaxLength(30);
        builder.HasIndex(a => a.Reference).IsUnique();

        builder.Property(a => a.ProductName).IsRequired().HasMaxLength(120);
        builder.Property(a => a.Sku).IsRequired().HasMaxLength(20);
        builder.Property(a => a.Brand).IsRequired().HasMaxLength(60);
        builder.Property(a => a.CategorySlug).IsRequired().HasMaxLength(60);
        builder.Property(a => a.CategoryName).IsRequired().HasMaxLength(60);
        builder.Property(a => a.DeviceLabel).IsRequired().HasMaxLength(20);

        builder.Property(a => a.BankId).IsRequired().HasMaxLength(64);
        builder.Property(a => a.BankCode).IsRequired().HasMaxLength(32);
        builder.Property(a => a.BankName).IsRequired().HasMaxLength(120);

        builder.Property(a => a.AccountName).IsRequired().HasMaxLength(100);
        builder.Property(a => a.AccountNumberEnc).IsRequired().HasMaxLength(200);
        builder.Property(a => a.AccountNumberMasked).IsRequired().HasMaxLength(30);
        builder.Property(a => a.MobileEnc).IsRequired().HasMaxLength(200);
        builder.Property(a => a.MobileMasked).IsRequired().HasMaxLength(20);
        builder.Property(a => a.ConsentText).IsRequired().HasMaxLength(500);

        builder.Property(a => a.Stage).IsRequired().HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.PaymentMethod).IsRequired().HasConversion<string>().HasMaxLength(10);
        builder.Property(a => a.CloseReason).HasConversion<string>().HasMaxLength(30);
        builder.Property(a => a.CloseMessage).HasMaxLength(300);
        builder.Property(a => a.GatewayReference).HasMaxLength(64);
        builder.Property(a => a.GatewayMaskedMobile).HasMaxLength(20);
        builder.Property(a => a.OtpDemoCode).HasMaxLength(10);

        builder.Property(a => a.EligibilityNo).HasMaxLength(30);
        builder.Property(a => a.PreApprovalNo).HasMaxLength(30);
        builder.Property(a => a.LoanOfferRef).HasMaxLength(60);

        builder.Property(a => a.PaymentMode).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.QrRef).HasMaxLength(128);
        builder.Property(a => a.QrString).HasMaxLength(1000);
        builder.Property(a => a.CashReceiptNo).HasMaxLength(60);

        builder.Property(a => a.DeviceIdentifier).HasMaxLength(30);
        builder.Property(a => a.WaiverAgreedBy).HasMaxLength(200);
        builder.Property(a => a.WaiverText).HasMaxLength(1000);

        builder.Property(a => a.LoanAccountNo).HasMaxLength(60);
        builder.Property(a => a.DeliveryInvoiceNo).HasMaxLength(30);
        builder.Property(a => a.SettledBy).HasMaxLength(200);
        builder.Property(a => a.DoiFileKey).HasMaxLength(300);
        builder.Property(a => a.DoiFileName).HasMaxLength(255);
        builder.Property(a => a.VatBillFileKey).HasMaxLength(300);
        builder.Property(a => a.VatBillFileName).HasMaxLength(255);

        builder.Property(a => a.Version).IsConcurrencyToken();
        builder.Ignore(a => a.Plan);
        builder.Ignore(a => a.IsVcc);
        builder.Ignore(a => a.PartialApproval);
        builder.Ignore(a => a.HasPendingRevisedOffer);

        builder.HasOne<Product>().WithMany().HasForeignKey(a => a.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.MerchantId).OnDelete(DeleteBehavior.Restrict);
        // The outlet it was sold at: a Branch row (merchant → branch → outlet)
        builder.HasOne<Branch>().WithMany().HasForeignKey(a => a.OutletId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.OutletId, a.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.SettledByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Instalments).WithOne().HasForeignKey(i => i.ApplicationId);
        builder.Navigation(a => a.Instalments).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Reports list each merchant's newest first; settlements go by booking date and bank
        builder.HasIndex(a => new { a.MerchantId, a.CreatedAt });
        builder.HasIndex(a => a.Stage);
        builder.HasIndex(a => a.PaymentMethod);
        builder.HasIndex(a => a.BookedAt);
        builder.HasIndex(a => a.BankId);
    }
}

public sealed class LoanInstalmentConfiguration : IEntityTypeConfiguration<LoanInstalment>
{
    public void Configure(EntityTypeBuilder<LoanInstalment> builder)
    {
        builder.ToTable("LoanInstalments");
        builder.HasKey(i => new { i.ApplicationId, i.Seq });
    }
}

public sealed class LoanNumberCounterConfiguration : IEntityTypeConfiguration<LoanNumberCounter>
{
    /// <summary>Where each running number starts, as in the demo (the next one given out is one more)</summary>
    public static readonly (string Name, long Start)[] Counters =
    [
        ("application", 0),
        ("eligibility", 240_599),
        ("pre_approval", 4_169),
        ("delivery_invoice", 2_100),
        ("loan_account", 0)
    ];

    public void Configure(EntityTypeBuilder<LoanNumberCounter> builder)
    {
        builder.ToTable("LoanNumberCounters");
        builder.HasKey(c => c.Name);
        builder.Property(c => c.Name).HasMaxLength(40);
        builder.HasData(Counters.Select(c => new LoanNumberCounter(c.Name, c.Start)));
    }
}
