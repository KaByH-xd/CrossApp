namespace Web.Contracts;

/// <summary>
/// Результат запису через Api (створення, зміна, видалення). Ok=false — повідомлення для користувача,
/// для 400 ще й помилки полів (ключ — назва поля, як у ValidationProblem). Status — HTTP-код, якщо відповідь була.
/// </summary>
public sealed record ApiResult(bool Ok, string? Message = null, Dictionary<string, string[]>? Errors = null,
    int? Status = null)
{
    public static ApiResult Success(int status) => new(true, Status: status);
}

/// <summary>Тіло ProblemDetails / ValidationProblemDetails від Api (лише потрібні клієнту поля).</summary>
public sealed record ValidationProblemResponse(string? Title, string? Detail, Dictionary<string, string[]>? Errors);
