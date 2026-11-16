/// <summary>Пошук файлів даних репозиторію (data/...) і при запуску з кореня, і з IDE / каталогу збірки.</summary>
internal static class DataFiles
{
    // Шукає відносний шлях у поточному каталозі та вище від каталогу збірки.
    public static string? FindUp(string relativePath)
    {
        if (File.Exists(relativePath))
            return Path.GetFullPath(relativePath);

        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }
}
