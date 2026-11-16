using Core;
using Core.Abstractions;
using Core.Domain;
using Core.Reports;
using Core.Services;
using Core.Storage;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;


// ═════════════ Composition root: єдине місце з конкретними класами сховищ ═════════════
bool useFile = args.Contains("--file");
bool empty = args.Contains("--empty"); // порожнє джерело: перевірка, що звіти не падають
string dataPath = Path.Combine(AppContext.BaseDirectory, "data", "catalog.json");

ICatalogStore store;
if (args.Contains("--factory"))
{
    store = StoreFactory.Create(args, dataPath); // той самий вибір, але через фабрику
}
else
{
    store = useFile
        ? new FileCatalogStore(dataPath)
        : new InMemoryCatalogStore(empty ? Array.Empty<Product>() : SampleData.Products());
    if (args.Contains("--cache"))
        store = new CachingCatalogStore(store); // декоратор обгортає вибране сховище
}

var service = new CatalogService(store);
// ═══════════════════════════════════════════════════════════════════════════════════════

// Перший аргумент без "--" — назва підкоманди; прапорці --file/--cache/--empty назвою звіту не стають.
string command = args.FirstOrDefault(a => !a.StartsWith("--")) ?? "report-top";

// ═════════════ Лабораторна 8: асинхронний імпорт прайсу, Ctrl+C, тайм-аут, обробка винятків ═════════════
// Запускається підкомандою import або з --file (файлове сховище спершу наповнюється з data/price.json).
if (command == "import" || useFile)
{
    // Хто створює токен: точка входу. Хто перевіряє: ImportAsync і LoadAsync (кооперативне скасування).
    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;  // не вбивати процес — дати імпорту завершитися через OperationCanceledException
        cts.Cancel();
    }; // звичайна синхронна лямбда-обробник події, не async void

    int? cancelAfterMs = IntOption("--cancel-after");
    if (cancelAfterMs is int ms)
        cts.CancelAfter(TimeSpan.FromMilliseconds(ms)); // демонстрація тайм-ауту прямо на токені точки входу

    // import [файл.json]: явний шлях — другий аргумент без "--"; інакше data/price.json (17 записів прайсу).
    string importPath = command == "import"
        ? args.Where(a => !a.StartsWith("--")).Skip(1).FirstOrDefault() ?? DefaultImportPath()
        : DefaultImportPath();
    ICatalogImporter importer = new JsonCatalogImporter();
    if (IntOption("--delay") is int delayMs)
        importer = new SlowCatalogImporter(importer, TimeSpan.FromMilliseconds(delayMs)); // імітація повільного джерела

    int addedEvents = 0;
    service.Changed += (_, e) => { if (e.Kind == Core.Events.CatalogChangeKind.Added) addedEvents++; };

    bool stream = args.Contains("--stream");
    var progress = new ConsoleProgress(stream ? "Оброблено записів" : "Імпорт", percent: !stream);
    int? timeoutMs = IntOption("--timeout");

    // Порядок catch важливий: OperationCanceledException — до будь-яких загальніших обробників,
    // інакше очікуване скасування виглядало б як збій. catch (Exception) тут свідомо немає.
    try
    {
        if (IntOption("--big") is int bigCount) // великий файл для демонстрації скасування / прогресу
            importPath = await WriteBigFileAsync(bigCount, cts.Token);
        Console.WriteLine($"Імпорт: {importPath}" + (stream ? " (потоково, IAsyncEnumerable)" : "") +
                          (timeoutMs is null ? "" : $", тайм-аут {timeoutMs} мс") + ". Ctrl+C — скасувати.");

        int added = stream
            ? await service.ImportStreamAsync(importer, importPath, progress, cts.Token)
            : timeoutMs is int t
                ? await service.ImportWithTimeoutAsync(importer, importPath, TimeSpan.FromMilliseconds(t), progress, cts.Token)
                : await service.ImportAsync(importer, importPath, progress, cts.Token);
        progress.Finish();
        Console.WriteLine($"Імпортовано записів: {added}");
        Console.WriteLine($"Подій Added під час імпорту: {addedEvents}; усього в сховищі: {service.All().Count}");
    }
    catch (OperationCanceledException)
    {
        progress.Finish();
        Console.WriteLine($"Імпорт скасовано. Встигли додати: {addedEvents} (повторний запуск додасть решту — імпорт ідемпотентний).");
        return 130;
    }
    catch (TimeoutException ex) // зв'язані токени: спрацював саме тайм-аут, а не Ctrl+C
    {
        progress.Finish();
        Console.WriteLine($"Імпорт скасовано за тайм-аутом: {ex.Message}");
        return 124;
    }
    catch (DomainException ex)
    {
        progress.Finish();
        Console.WriteLine($"Дані відхилено: {ex.Message}");
        return 2;
    }
    catch (StorageException ex)
    {
        progress.Finish();
        Console.WriteLine($"Файл пошкоджено: {ex.Message} ({ex.InnerException?.GetType().Name})");
        return 3;
    }
    catch (FileNotFoundException)
    {
        Console.WriteLine($"Файл не знайдено: {importPath}");
        return 4;
    }
    catch (DirectoryNotFoundException)
    {
        Console.WriteLine($"Файл не знайдено (немає каталогу): {importPath}");
        return 4;
    }

    if (command == "import")
        return 0;
    Console.WriteLine();
}

IReadOnlyList<Product> items = service.All(); // один знімок для всіх звітів цього запуску

Console.WriteLine($"Сховище: {store.GetType().Name}, записів: {items.Count}");
if (useFile)
    Console.WriteLine($"Файл даних: {Path.GetFullPath(dataPath)}");

// У Program.cs лише вибір звіту і вивід; фільтри, групування й агрегати — у Core.Reports.ReportService.
switch (command)
{
    case "report-top":
        ReportPrinter.Title("Топ-5 за залишком");
        ReportPrinter.Print(ReportService.TopByQuantity(items, 5));
        break;
    case "report-low":
        ReportPrinter.Title("Дефіцит: залишок < 10");
        ReportPrinter.Print(ReportService.LowStock(items, 10));
        break;
    case "report-groups":
        ReportPrinter.Title("Групування за одиницею виміру");
        ReportPrinter.Print(ReportService.ByUnit(items));
        break;
    case "report-sum":
        ReportPrinter.Title("Підсумки");
        ReportPrinter.Print(ReportService.Totals(items));
        break;
    case "report-value":
        ReportPrinter.Title("Топ-5 за вартістю залишку (ціна × кількість)");
        ReportPrinter.Print(ReportService.TopByValue(items, 5));
        break;
    case "report-all":
        ReportPrinter.Title("Топ-5 за залишком");
        ReportPrinter.Print(ReportService.TopByQuantity(items, 5));
        ReportPrinter.Title("Дефіцит: залишок < 10");
        ReportPrinter.Print(ReportService.LowStock(items, 10));
        ReportPrinter.Title("Групування за одиницею виміру");
        ReportPrinter.Print(ReportService.ByUnit(items));
        ReportPrinter.Title("Підсумки");
        ReportPrinter.Print(ReportService.Totals(items));
        ReportPrinter.Title("Топ-5 за вартістю залишку (ціна × кількість)");
        ReportPrinter.Print(ReportService.TopByValue(items, 5));
        break;
    case "report-groups-query":
        IReadOnlyList<GroupSummary> methodSyntax = ReportService.ByUnit(items);
        IReadOnlyList<GroupSummary> querySyntax = ReportService.ByUnitQuerySyntax(items);
        ReportPrinter.Title("Групування: синтаксис методів (ланцюжок викликів)");
        ReportPrinter.Print(methodSyntax);
        ReportPrinter.Title("Групування: синтаксис запитів (from … group … into …)");
        ReportPrinter.Print(querySyntax);
        // record порівнюються за значенням, тож SequenceEqual перевіряє вміст, а не посилання
        Console.WriteLine($"  Результати однакові: {methodSyntax.SequenceEqual(querySyntax)}");
        break;
    case "report-deferred":
        ReportPrinter.Title("Відкладене виконання LINQ");
        DeferredExecutionDemo.Run(service);
        break;
    case "report-moves":
        ReportPrinter.Title("Рух товарів (з подій Changed)");
        MovementsDemo.Run(service);
        break;
    case "report-bench":
        ReportPrinter.Title("Вимірювання Stopwatch на 100 000 записів");
        BenchmarkDemo.Run();
        break;
    case "lab6":
        EventsDemo.Run(service, store, args);
        break;
    default:
        Console.WriteLine($"Невідома команда «{command}». Доступні:");
        Console.WriteLine("  report-top | report-low | report-groups | report-sum | report-value | report-all");
        Console.WriteLine("  report-groups-query | report-deferred | report-moves | report-bench | lab6 [файл]");
        Console.WriteLine("  прапорці: --file | --cache | --factory | --empty");
        return 1;
}

if (store is CachingCatalogStore cache && command != "lab6")
    Console.WriteLine($"Кеш: влучань {cache.Hits}, промахів {cache.Misses}");

return 0;

// ─────────── допоміжні локальні функції лабораторної 8 ───────────

// --name=число (додатне); інакше null.
int? IntOption(string name)
{
    string? arg = args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal));
    return arg is not null && int.TryParse(arg[(name.Length + 1)..], out int value) && value > 0 ? value : null;
}

static string DefaultImportPath() =>
    DataFiles.FindUp(Path.Combine("data", "price.json")) ?? Path.Combine("data", "price.json");

// Великий файл (SampleData.Generate) пишеться асинхронно поруч зі збіркою; токен передається в SerializeAsync.
static async Task<string> WriteBigFileAsync(int count, CancellationToken ct)
{
    string path = Path.Combine(AppContext.BaseDirectory, "data", $"big-{count}.json");
    if (File.Exists(path))
        return path;

    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    Console.WriteLine($"Генерую {count} записів у {path} ...");
    await using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
    {
        try
        {
            await JsonSerializer.SerializeAsync(stream, SampleData.Generate(count).Select(p => p.ToDto()).ToList(),
                cancellationToken: ct);
            return path;
        }
        catch (OperationCanceledException)
        {
            stream.Close();
            File.Delete(path); // недописаний файл не лишаємо — інакше наступний запуск узяв би його як готовий
            throw;
        }
    }
}
