using Api.Contracts;
using FluentValidation;

namespace Api.Validation;

/// <summary>Надходження: кількість обов'язкова і додатна (нульова партія — не надходження).</summary>
public sealed class ReceiveStockRequestValidator : AbstractValidator<ReceiveStockRequest>
{
    public ReceiveStockRequestValidator()
    {
        RuleFor(r => r.Amount).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Кількість обов'язкова.")
            .GreaterThan(0).WithMessage("Кількість має бути більшою за 0.");
    }
}
