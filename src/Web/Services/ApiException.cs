namespace Web.Services;

/// <summary>
/// Невдале читання з Api: сервер недоступний, не відповів вчасно або повернув помилку.
/// Message уже зрозумілий користувачу — сторінка показує його як є.
/// </summary>
public sealed class ApiException(string message, int? status = null, Exception? inner = null)
    : Exception(message, inner)
{
    public int? Status { get; } = status;
}
