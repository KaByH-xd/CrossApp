using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.Errors;

/// <summary>
/// Запит не вдалося розібрати ще до валідації: порожнє тіло, кривий JSON, "quantity":"abc" (400)
/// або немає Content-Type: application/json (415). Без цього обробника такий виняток став би 500.
/// Власний текст винятку клієнту не віддаємо: там імена внутрішніх типів і параметрів.
/// </summary>
public sealed class BadRequestHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is not BadHttpRequestException bad)
            return false;

        context.Response.StatusCode = bad.StatusCode;
        ProblemDetails details = bad.StatusCode == StatusCodes.Status400BadRequest
            ? new HttpValidationProblemDetails(Describe(bad))
            : new ProblemDetails();
        details.Status = bad.StatusCode;

        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = details
        });
    }

    private static Dictionary<string, string[]> Describe(BadHttpRequestException bad)
    {
        // JsonException.Path має вигляд "$.quantity" — за ним видно, яке поле має не той тип.
        if (bad.InnerException is JsonException { Path: { Length: > 2 } path }
            && path.StartsWith("$.", StringComparison.Ordinal))
        {
            string field = char.ToUpperInvariant(path[2]) + path[3..]; // ключі як у валідатора: Sku, Quantity
            return new() { [field] = ["Значення має неправильний тип або формат."] };
        }
        return new() { ["Request"] = ["Тіло або параметри запиту відсутні чи мають неправильний формат."] };
    }
}
