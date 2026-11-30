using Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.Errors;

/// <summary>
/// Додаткове завдання 3: порушене бізнес-правило (DomainException) → 409 Conflict.
/// Текст доменного винятку написано для користувача, тому його можна віддати в detail.
/// Решту винятків обробник не чіпає (false) — для них UseExceptionHandler поверне 500 без подробиць.
/// </summary>
public sealed class DomainExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is not DomainException domain)
            return false;

        context.Response.StatusCode = StatusCodes.Status409Conflict;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Порушено бізнес-правило.",
                Detail = domain.Message
            }
        });
    }
}
