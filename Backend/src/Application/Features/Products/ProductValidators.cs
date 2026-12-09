using FluentValidation;

namespace PermissionApp.Application.Features.Products;

// Same rules as the dashboard's product and category forms.

public sealed class ProductRequestValidator : AbstractValidator<ProductRequest>
{
    public const long MaxMrpPaisa = 999_999_999_00;

    public ProductRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the product name.").MaximumLength(120).WithMessage("The name is too long.");
        RuleFor(x => x.Brand).NotEmpty().WithMessage("Enter the brand.").MaximumLength(60).WithMessage("The brand is too long.");
        RuleFor(x => x.CategorySlug).NotEmpty().WithMessage("Choose a category.");
        RuleFor(x => x.MrpPaisa)
            .NotNull().WithMessage("Enter the MRP in whole rupees.")
            .Must(m => m is > 0 and <= MaxMrpPaisa && m % 100 == 0).WithMessage("Enter the MRP in whole rupees.");
        RuleFor(x => x.Model).MaximumLength(60).WithMessage("The model is too long.");
        RuleFor(x => x.Specs).Must(s => s is null || s.Count <= 20).WithMessage("Keep it to 20 specs.");
        RuleForEach(x => x.Specs).MaximumLength(120).WithMessage("Keep each spec under 120 characters.");
    }
}

public sealed class BrandRequestValidator : AbstractValidator<BrandRequest>
{
    public BrandRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the brand name.").MaximumLength(60).WithMessage("The name is too long.");
    }
}

public sealed class CategoryRequestValidator : AbstractValidator<CategoryRequest>
{
    public CategoryRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the category name.").MaximumLength(60).WithMessage("The name is too long.");
        RuleFor(x => x.NeedsImei).NotNull().WithMessage("Choose how units are identified.");
    }
}
