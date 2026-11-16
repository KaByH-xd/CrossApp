/// <summary>
/// Додаткове завдання 3: підписник IProgress&lt;int&gt;, що малює хід імпорту в консолі.
///
/// Чому не стандартний Progress&lt;T&gt;: у консолі немає SynchronizationContext, тож Progress&lt;T&gt;
/// викликав би обробник у потоці з пулу АСИНХРОННО — відсотки могли б з'явитися вже після рядка
/// «Імпортовано записів». Тут Report виконується одразу, у потоці імпорту, тому порядок виводу гарантований.
/// </summary>
internal sealed class ConsoleProgress(string label, bool percent) : IProgress<int>
{
    private readonly bool _interactive = !Console.IsOutputRedirected;
    private bool _started;

    public void Report(int value)
    {
        string text = percent ? $"{label}: {value,3}%" : $"{label}: {value}";
        if (_interactive)
        {
            Console.Write($"\r{text}"); // перемальовуємо той самий рядок
            _started = true;
        }
        else if (percent && value % 25 == 0)
        {
            Console.WriteLine(text); // у файл / конвеєр — лише 0, 25, 50, 75, 100 %
        }
    }

    /// <summary>Завершує рядок прогресу, щоб наступне повідомлення почалося з нового рядка.</summary>
    public void Finish()
    {
        if (_started)
            Console.WriteLine();
        _started = false;
    }
}
