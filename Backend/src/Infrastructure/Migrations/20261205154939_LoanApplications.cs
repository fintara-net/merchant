using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PermissionApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LoanApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LoanApplications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    MerchantId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Sku = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Brand = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CategorySlug = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CategoryName = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    DeviceLabel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DeviceLockEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    MrpPaisa = table.Column<long>(type: "bigint", nullable: false),
                    DiscountPaisa = table.Column<long>(type: "bigint", nullable: false),
                    Tenure = table.Column<int>(type: "integer", nullable: false),
                    FinanceBps = table.Column<int>(type: "integer", nullable: false),
                    LoanPaisa = table.Column<long>(type: "bigint", nullable: false),
                    DownPaymentPaisa = table.Column<long>(type: "bigint", nullable: false),
                    EmiPaisa = table.Column<long>(type: "bigint", nullable: false),
                    LastEmiPaisa = table.Column<long>(type: "bigint", nullable: false),
                    RequestedLoanPaisa = table.Column<long>(type: "bigint", nullable: false),
                    BankId = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BankCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BankName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    AccountName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    AccountNumberEnc = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AccountNumberMasked = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    MobileEnc = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    MobileMasked = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ConsentText = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ConsentGivenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Stage = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CloseReason = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    CloseMessage = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    OtpDemoCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    OtpExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    BankReviewStartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EligibilityNo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    PreApprovalNo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    LoanOfferRef = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OfferExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EligibleLoanPaisa = table.Column<long>(type: "bigint", nullable: true),
                    RevisedAcceptedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PaymentMode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CashPaisa = table.Column<long>(type: "bigint", nullable: false),
                    QrPaisa = table.Column<long>(type: "bigint", nullable: false),
                    QrRef = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    QrString = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    QrExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    QrPaidAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CashReceiptNo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    CashConfirmedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeviceIdentifier = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    WaiverAgreedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    WaiverAgreedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WaiverText = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    LoanAccountNo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    BookedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeliveryInvoiceNo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoanApplications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LoanApplications_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoanApplications_Tenants_MerchantId",
                        column: x => x.MerchantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoanApplications_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoanNumberCounters",
                columns: table => new
                {
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoanNumberCounters", x => x.Name);
                });

            migrationBuilder.CreateTable(
                name: "LoanInstalments",
                columns: table => new
                {
                    ApplicationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AmountPaisa = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoanInstalments", x => new { x.ApplicationId, x.Seq });
                    table.ForeignKey(
                        name: "FK_LoanInstalments_LoanApplications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalTable: "LoanApplications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "LoanNumberCounters",
                columns: new[] { "Name", "Value" },
                values: new object[,]
                {
                    { "application", 0L },
                    { "delivery_invoice", 2100L },
                    { "eligibility", 240599L },
                    { "pre_approval", 4169L }
                });

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_BankId",
                table: "LoanApplications",
                column: "BankId");

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_BookedAt",
                table: "LoanApplications",
                column: "BookedAt");

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_CreatedByUserId",
                table: "LoanApplications",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_MerchantId_CreatedAt",
                table: "LoanApplications",
                columns: new[] { "MerchantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_ProductId",
                table: "LoanApplications",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_Reference",
                table: "LoanApplications",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_Stage",
                table: "LoanApplications",
                column: "Stage");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LoanInstalments");

            migrationBuilder.DropTable(
                name: "LoanNumberCounters");

            migrationBuilder.DropTable(
                name: "LoanApplications");
        }
    }
}
