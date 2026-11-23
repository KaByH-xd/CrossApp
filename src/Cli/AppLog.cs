using Core.Configuration;

/// <summary>
/// Лабораторна 9: найпростіший консольний журнал із мінімальним рівнем із конфігурації (Logging:MinimumLevel).
/// Development (Debug) показує джерела конфігурації й каталоги, Production (Warning) — лише попередження.
/// Результати команд (звіти, «Експортовано N записів») друкуються напряму, а не через журнал: це вивід програми.
/// </summary>
internal sealed class AppLog(AppLogLevel minimumLevel)
{
    public AppLogLevel MinimumLevel { get; } = minimumLevel;

    public bool IsEnabled(AppLogLevel level) => level >= MinimumLevel;

    public void Debug(string message) => Write(AppLogLevel.Debug, message);
    public void Info(string message) => Write(AppLogLevel.Information, message);
    public void Warn(string message) => Write(AppLogLevel.Warning, message);

    private void Write(AppLogLevel level, string message)
    {
        if (!IsEnabled(level))
            return;
        Console.WriteLine(level switch
        {
            AppLogLevel.Debug => $"[debug] {message}",
            AppLogLevel.Warning => $"[warn] {message}",
            AppLogLevel.Error => $"[error] {message}",
            _ => message
        });
    }
}
