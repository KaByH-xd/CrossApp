using Api.Contracts;
using FluentValidation;

namespace Api.Validation;

/// <summary>Правила вхідного DTO. NotEmpty відхиляє null, порожній рядок і рядок із самих пробілів.</summary>
public sealed class SaveProductRequestValidator : AbstractValidator<SaveProductRequest>
{
    public SaveProductRequestValidator()
    {
        RuleFor(r => r.Sku).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Артикул обов'язковий.")
            .MaximumLength(50).WithMessage("Артикул — до 50 символів.");

        RuleFor(r => r.Name).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Назва обов'язкова, до 200 символів.")
            .MaximumLength(200).WithMessage("Назва обов'язкова, до 200 символів.");

        RuleFor(r => r.Unit).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Одиниця виміру обов'язкова, до 20 символів.")
            .MaximumLength(20).WithMessage("Одиниця виміру обов'язкова, до 20 символів.");

        RuleFor(r => r.Quantity).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Кількість обов'язкова.")
            .GreaterThanOrEqualTo(0).WithMessage("Кількість не може бути від'ємною.");
    }
}
