using FluentValidation;
using FluentValidation.Results;

namespace Api.Validation;

/// <summary>
/// Endpoint-фільтр (додаткове завдання 2): виконується ПЕРЕД обробником маршруту. Якщо тіло запиту
/// не проходить валідацію, обробник не викликається — клієнт одразу отримує 400 ValidationProblemDetails.
/// </summary>
public sealed class ValidationFilter<T>(IValidator<T> validator) : IEndpointFilter where T : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        T request = context.Arguments.OfType<T>().Single();
        ValidationResult result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        return result.IsValid
            ? await next(context)
            : TypedResults.ValidationProblem(result.ToDictionary());
    }
}
