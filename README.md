# CrossApp
Наскрізний проєкт з крос-платформного програмування.

## Предметна область
**Склад.** Сутності: Product (товар), StockBatch (партія), Warehouse (склад), Movement (переміщення)[cite: 1, 3].
Призначення: облік залишків товарів по партіях[cite: 1, 3].

## Структура solution
Основні частини[cite: 2]:
* `Cli` — консольна точка входу.
* `Core` — бібліотека класів спільної логіки[cite: 2]. 
* `tests/Core.Tests` — модульні тести xUnit (лабораторна 8); посилається лише на `Core`, не на `Cli`.
* `src/Api` — HTTP API (лабораторна 10), друга точка входу над тим самим `Core`.
* `src/Infrastructure` — сховище на EF Core + SQLite і міграції (лабораторна 11); залежить від `Core`, а `Api` — від обох.
* `tests/Api.Tests` — інтеграційні тести API.
* `tests/Infrastructure.Tests` — тести сховища, міграцій і рядка підключення на справжньому файлі SQLite.
* `src/Contracts` — спільні DTO запитів і відповідей Api (лабораторна 12); без посилань на інші проєкти.
* `src/Web` — Blazor Web App, клієнт Api в режимі Interactive Server (лабораторна 12); посилається лише на `Contracts`.
* `tests/Web.Tests` — тести клієнта Api, сторінок (bUnit), контрактів зі справжнім Api та архітектури Web.
Згідно з домовленістю на семестр, у `Core` будуть розміщені наступні каталоги: `Core/Dto` (формати даних), `Core/Domain` (сутності з поведінкою) та `Core/Storage` (реалізації сховищ)[cite: 2].

## Команди
* Збірка: `dotnet build`[cite: 1, 3]
* Запуск за замовчуванням: `dotnet run --project src/Cli -f net10.0` (звіт `report-top`; інші підкоманди — розділ «лабораторна 7»)[cite: 1, 3]
* Базова публікація: `dotnet publish src/Cli -c Release -r win-x64`[cite: 1, 3]
* HTTP API: `dotnet run --project src/Api` → http://localhost:5080/scalar/v1 (розділ «лабораторна 10»)
* База даних API: `dotnet ef database update --project src/Infrastructure --startup-project src/Api` (розділ «лабораторна 11»)
* Blazor-клієнт: `dotnet run --project src/Api` і в другому терміналі `dotnet run --project src/Web` → http://localhost:5090/products (розділ «лабораторна 12»)
* Тести: `dotnet test` (Core, Infrastructure, Api і Web; деталі й перевірка скасування — розділ «лабораторна 8»)
* Асинхронний імпорт прайсу: `dotnet run --project src/Cli -f net10.0 -- import` або `-- --file`
* Експорт усієї колекції в JSON: `dotnet run --project src/Cli -f net10.0 -- export` (шлях — з конфігурації, розділ «лабораторна 9»)

## Доменна модель (лабораторна 4)
Каталог `src/Core/Domain` містить сутності з поведінкою; records із `Core/Dto` лишаються форматом даних (DTO).
Домен не залежить від `Console`, `File` та проєкту `Cli`.

* `Product` — товар із залишком: `Create`, `RegisterArrival`, `Issue`, `ChangePrice`, `ChangeStatus`, `ToDto` / `FromDto`.
* `Warehouse` — склад: `Create`, `Relocate`, `ToDto` / `FromDto`.
* `ProductStatus` — `Active`, `Suspended`, `Discontinued` (допустимі переходи перевіряє `switch`-вираз).
* `WarehousePlacementService` — правило на дві сутності (склад + товар); у тижні 5 його викличе `CatalogService`.
* `DomainConverter` (`Core/Import`) — перетворює результат імпорту на сутності й повертає перелік відхилених рядків.

### Інваріанти
Конструктори приватні, публічних `set` немає; створення — лише через фабричні методи, `FromDto` проходить ті самі перевірки.

**Product**
1. Id не порожній (`ArgumentException`, `Create`); зберігається у верхньому регістрі без пробілів по краях.
2. Назва не порожня (`ArgumentException`, `Create`).
3. Ціна не від'ємна (`ArgumentOutOfRangeException`, `Create`, `ChangePrice`).
4. Початковий залишок не від'ємний (`ArgumentOutOfRangeException`, `Create`).
5. Кількість приходу/видачі не від'ємна (`ArgumentOutOfRangeException`) і не дорівнює нулю — правило складу «кількість не може бути 0» (`DomainException`, лабораторна 8; `RegisterArrival`, `Issue`).
6. Не видати більше, ніж є на складі (`DomainException`, `Issue`).
7. Залишок не переповнює `int` (`DomainException`, `RegisterArrival`).
8. Операції (прихід, видача, зміна ціни) лише для статусу `Active` (`DomainException`).
9. Допустимі переходи статусів: `Active ↔ Suspended`, будь-який → `Discontinued`; зі `Discontinued` виходу немає (`DomainException`, `ChangeStatus`).
10. Статус `FromDto` має бути відомим значенням (`ArgumentException`).
15. Одиниця виміру (`Unit`, лабораторна 7) не порожня (`ArgumentException`, `Create`); за замовчуванням `шт`, для старих файлів без одиниці `FromDto` теж підставляє `шт`.

**Warehouse**
11. Id, назва й розташування не порожні (`ArgumentException`, `Create`, `Relocate`).
12. Не переносити склад на ту саму адресу (`DomainException`, `Relocate`).

**WarehousePlacementService**
13. На складі не більше N різних товарів (`DomainException`, `Place`).
14. Один товар зберігається лише на одному складі (`DomainException`, `Place`).

Чому правила 13–14 винесені в сервіс: жодна сутність не знає про інші екземпляри, а перевірка потребує списку всіх розміщень.
Якби `Warehouse` тримав посилання на всі товари, виник би зв'язок «усі з усіма» й дублювання стану.

Запуск демонстрації: `dotnet run --project src/Cli` (файл за замовчуванням `data/lab04.json`; можна передати шлях до `.csv` або `.json`).

## Сервісний шар (лабораторна 5)
Бізнес-логіка не залежить від способу зберігання: сервіс працює з інтерфейсом, а конкретну реалізацію вибирає точка входу.

* Інтерфейс: **`ICatalogStore`** (`Core/Abstractions`) — `List`, `GetById`, `Add`, `Update`, `Remove`.
* Реалізації (`Core/Storage`): **`InMemoryCatalogStore`** (словник у пам'яті), **`FileCatalogStore`** (JSON-файл зі списком `ProductDto`), **`CachingCatalogStore`** (декоратор над будь-яким іншим сховищем).
* Сервіс: **`CatalogService`** (`Core/Services`) — `Add`, `Receive` (прихід), `Issue` (видача), `ChangePrice`, `Remove`, `All`, `Find`, `Search(Func<Product, bool>)`.
* `Core/SampleData.cs` — демонстраційні товари для сховища в пам'яті (з лабораторної 7 — 20 записів, 4 одиниці виміру).

Схема залежностей: `Cli (Program.cs) → CatalogService → ICatalogStore → InMemoryCatalogStore | FileCatalogStore (| CachingCatalogStore → будь-яке з них)`.
Composition root — `src/Cli/Program.cs`: лише там з'являється `new FileCatalogStore(...)` / `new InMemoryCatalogStore(...)`. Контейнер DI не підключено.

Правила розподілу перевірок: інваріанти товару — у `Product`, у сховищі лише унікальність id (`Add`) та наявність запису (`Update`).

### Запуск
* `dotnet run --project src/Cli` — `InMemoryCatalogStore`, дані зникають після виходу.
* `dotnet run --project src/Cli -- --file` — `FileCatalogStore`, файл даних створюється поруч зі збіркою (з лабораторної 9 — `<каталог збірки>/data/items.json` за налаштуваннями `Storage:*`, повний шлях виводиться в консоль); повторні запуски накопичують записи.
* `-- --cache` додає декоратор `CachingCatalogStore` (у кінці друкується статистика кешу); `-- --factory` вибирає сховище через `StoreFactory`; `-- --lab4` запускає демонстрацію лабораторної 4.

### Фабрика чи все в Program.cs
Усе в `Program.cs` — вибір видно в одному місці, нуль додаткових типів; для двох реалізацій цього досить.
`StoreFactory` прибирає логіку вибору з `Program.cs` і дає одне місце для зміни, якщо прапорців побільшає, але конкретні класи тепер розкидані по двох файлах, а для трьох аргументів це зайвий шар.

## Доменні події, делегати Action/Func, лямбди (лабораторна 6)
Сервіс повідомляє зовнішній код про зміни стану, але не знає, хто і як оброблятиме ці сповіщення.
У `src/Core` немає ні `Console`, ні запису журналу у файл: усе це робить `Cli` в обробниках.

Нові/змінені файли:
* `src/Core/Events/CatalogChangeKind.cs` — `enum`: `Added`, `Received`, `Issued`, `Removed`, `Repriced`.
* `src/Core/Events/CatalogChangedEventArgs.cs` — дані події (`: EventArgs`): `Id`, `Kind`, `Delta`, `QuantityAfter`, `PriceAfter`, `At`.
* `src/Core/Services/CatalogService.cs` — `event EventHandler<CatalogChangedEventArgs>? Changed`, приватний `OnChanged`, `FindAll(Func<Product, bool>)`.
* `src/Cli/Program.cs` — підписка (`+=`), другий підписник-лямбда, відписка (`-=`), журнал `logs/app.log`.
* `src/Cli/Notifications/ChangeLine.cs` — спільний формат рядка журналу для консолі й файлу.

### 1. Які зміни стану є подіями і чому
Подією вважається кожна **успішна** операція, що змінює каталог: додавання товару (`Added`), прихід (`Received`),
видача (`Issued`), видалення (`Removed`) і зміна ціни (`Repriced`). Саме ці операції змінюють те, що побачить
користувач у таблиці залишків (тиждень 12) і що має потрапити в журнал (тиждень 10). Читання (`All`, `Find`, `FindAll`)
стану не змінює, тому подій не дає. `Delta` — зміна кількості: `+` для приходу/додавання, `−` для видачі, `0` для
видалення та зміни ціни (для `Repriced` нова ціна передається в `PriceAfter`).

Подія піднімається лише **після** зміни стану й запису у сховище: якщо інваріант `Product` (тиждень 4) кинув виняток,
рядок з `OnChanged` не виконується — повідомлення про зміну, якої не було, не виникає.

### 2. Оголошення події та `OnChanged`
```csharp
public event EventHandler<CatalogChangedEventArgs>? Changed;

private void OnChanged(Product p, CatalogChangeKind kind, int delta)
{
    var args = new CatalogChangedEventArgs(p.Id, kind, delta, p.Quantity, p.Price);
    Changed?.Invoke(this, args);          // ?. — підписників може не бути
    foreach (INotificationSink sink in _sinks)
        sink.Notify(args);                // додаткове завдання 1
}
```
`OnChanged` викликається останнім рядком кожного з методів `Add`, `Receive`, `Issue`, `ChangePrice`, `Remove`.

### 3. Підписники зараз і надалі
* Зараз (`Cli`): локальний метод `OnCatalogChanged` — друкує рядок у консоль і дописує його в `logs/app.log`;
  лямбда-лічильник `(_, _) => changes++` — замикання над локальною змінною `changes`.
* Тиждень 10: логер проєкту `Api` (`ILogger`) — підпишеться на ту саму подію, `Core` не зміниться.
* Тиждень 12: компонент Blazor — у обробнику оновлюватиме таблицю (`StateHasChanged`).
* Тиждень 8: тест підпишеться на `Changed` і перевірить, що операція дала рівно одне сповіщення.

### 4. Сценарій у `Cli`
1. Підписка `OnCatalogChanged` і лямбди-лічильника.
2. Успішні операції (`Add`, `Receive`, `Issue`, `ChangePrice`, `Add` + `Remove`) — по одному рядку події на кожну, потім `Подій отримано: N`.
3. Тимчасовий третій обробник (лямбда, збережена у змінній `orderProbe`) показує порядок: рядок уже надруковано (1-й обробник), лічильник уже збільшено (2-й); потім знімається через `-=`.
4. Відмови в `try/catch` (`ConsoleScenario.TryDo`): від'ємна кількість, неіснуючий id, видача понад залишок тощо — є текст помилки, рядка події немає, `Подій під час відмов: 0`.
5. `service.Changed -= OnCatalogChanged;` → `Receive` виконується (залишок змінився), але рядка в консолі й у `app.log` немає; лічильник +1 (лямбда досі підписана).
6. `service.Changed -= (_, _) => changes++;` нічого не знімає: це новий екземпляр делегата — лічильник і далі зростає.
7. `service.FindAll(p => p.Quantity < 10)` — потрібне значення у відповідь, тому `Func`, а не подія.

Формат рядка: `$"{e.At:HH:mm:ss} {e.Kind,-8} {e.Id} {e.Delta,4:+0;-0} → залишок {e.QuantityAfter}"`. Очікуваний вигляд:
```
14:20:31 Added    9F2C1AB4  +50 → залишок 50
14:20:31 Received 9F2C1AB4  +25 → залишок 75
14:20:31 Issued   9F2C1AB4  -10 → залишок 65
14:20:31 Repriced 9F2C1AB4   +0 → залишок 65, нова ціна 31.00
...
Подій отримано: 6
```
Журнал: `<каталог збірки>/logs/app.log` (шлях через `Path.Combine(AppContext.BaseDirectory, "logs", "app.log")`,
каталог створює `Directory.CreateDirectory`; повний шлях друкується на старті). Кожен запуск дописує рядок-заголовок
`# запуск ...`, далі — лише рядки подій до відписки. Файли `*.log` ігноруються git.

### 5. Подія чи прямий виклик логера
Якби `CatalogService` сам викликав `Console.WriteLine` чи `File.AppendAllText`, (1) `Core` отримав би залежність від
конкретного способу виведення: для логера `Api` (тиждень 10) і для Blazor (тиждень 12) довелося б змінювати й перекомпільовувати
доменну бібліотеку, а консольні рядки з'явилися б і у веб-застосунку; (2) тест не зміг би перевірити факт зміни інакше, ніж
читаючи консоль або файл, і кожен запуск тесту засмічував би журнал. З подією `Core` лише каже «що сталося», а кількість і поведінка
одержувачів визначаються ззовні: їх можна додавати (`+=`) і прибирати (`-=`) під час роботи без змін у сервісі.

Обмеження події: обробники викликаються синхронно і по черзі; виняток у першому обробнику не дасть виконатися наступним і
повернеться у викликача бізнес-операції (хоча стан уже змінено). Тому ризикований запис у файл обгорнуто `try/catch` усередині обробника.
Підписник, якого забули відписати, тримається сервісом у пам'яті (витік) — у консольній програмі, що завершується разом із сервісом, це некритично.

### Додаткове 1: `INotificationSink` (ручний DI)
* Контракт `Core/Abstractions/INotificationSink.cs` (`void Notify(CatalogChangedEventArgs change)`); реалізації — у `Cli/Notifications`:
  `ConsoleSink` (екран, префікс `[ConsoleSink]`) і `FileSink` (файл `logs/sink.log`, помилку запису перехоплює сам).
* `CatalogService(ICatalogStore store, params INotificationSink[] sinks)` — одержувачі передаються в конструктор у `Program.cs`:
  `new CatalogService(store, new ConsoleSink(), new FileSink(sinkLogPath))`.

| | Подія `Changed` | `INotificationSink` у конструкторі |
|---|---|---|
| Хто визначає одержувачів | підписники самі, під час роботи (`+=` / `-=`) | composition root, один раз при створенні сервісу |
| Залежність видно з сигнатури | ні — сервіс можна створити без підписників | так — одержувачі є параметрами конструктора |
| Відписка | `-=` тим самим делегатом | неможлива без створення нового сервісу |
| Зручність для DI-контейнера (тиждень 10) | обробник треба підписати вручну | реєструються як звичайні сервіси |
| Підходить для | UI, тести, тимчасові спостерігачі | постійна інфраструктура (журнал, аудит) |

### Додаткове 2: `Action<string>` у методі імпорту
`ProductCsvImporter.Load(path, Action<string>? onSkipped = null)`, `ProductJsonImporter.Load(path, onSkipped)` і
`DomainConverter.ToDomain(source, Action<string>? onRejected = null)` повідомляють про кожен пропущений рядок через делегат;
список `Errors` у результаті лишається, як і раніше. У `Cli` передається лямбда, яка друкує причину й рахує пропуски (замикання над `skipped`).
Файл для імпорту — перший аргумент `*.csv`/`*.json`, інакше `data/sample.csv` (шукається в поточному каталозі та вище від каталогу збірки).

### Запуск
З лабораторної 7 сценарій подій винесено з `Program.cs` у `src/Cli/EventsDemo.cs` і запускається підкомандою `lab6`
(за замовчуванням `Program.cs` тепер виконує звіт `report-top`):
* `dotnet run --project src/Cli -f net10.0 -- lab6` — сценарій лабораторної 6 на `InMemoryCatalogStore`.
* `dotnet run --project src/Cli -f net10.0 -- lab6 --file` / `--cache` / `--factory` — те саме з іншим сховищем (як у лабораторній 5).
* `dotnet run --project src/Cli -f net10.0 -- lab6 data/sample.json` — імпорт іншого файлу в додатковому завданні 2.

Самоперевірка: пошук у `src/Core` за `Console` і за `logs` нічого не знаходить.

## Звіти через LINQ: фільтри, проєкції, групування, топ-N, агрегати (лабораторна 7)
Аналітика над колекцією товарів — лише LINQ to Objects (без PLINQ і без LINQ to SQL). Усі запити — у `Core/Reports/ReportService`,
результати — record-DTO, а не `Product`. У `Program.cs` немає жодного `Where`/`GroupBy`: лише вибір підкоманди та вивід (`ReportPrinter`).

Нові/змінені файли:
* `src/Core/Reports/StockLine.cs`, `GroupSummary.cs`, `StockValueLine.cs`, `StockMovement.cs` — DTO звітів (record).
* `src/Core/Reports/ReportService.cs` — усі запити; `EnumerableExtensions.cs` — розширення `TopBy`; `ReportVariants.cs` — варіанти для вимірювань.
* `src/Core/Domain/Product.cs`, `Dto/ProductDto.cs` — нова властивість `Unit` (одиниця виміру, інваріант 15); CSV-імпорт приймає шосту колонку `unit`.
* `src/Core/SampleData.cs` — 20 записів, 4 одиниці (`шт` ×9, `м` ×4, `уп` ×4, `компл` ×3), 6 позицій із залишком < 10; `Generate(n)` — великий набір.
* `src/Cli/Program.cs` — підкоманди `report-*`; `ReportPrinter.cs` — вивід; `DeferredExecutionDemo.cs`, `MovementsDemo.cs`, `BenchmarkDemo.cs`;
  сценарій лабораторної 6 перенесено в `EventsDemo.cs` (підкоманда `lab6`).

### 1. Перелік запитів
| Метод | Питання | Оператори |
|---|---|---|
| `LowStock(source, threshold)` | Яких товарів менше за поріг (дефіцит)? | `Where` → `OrderBy` + `ThenBy` → `Select` у `StockLine` → `ToList` |
| `TopByQuantity(source, n)` | Яких товарів на складі найбільше? | `TopBy` (`OrderByDescending` + `ThenBy` за `Id` + `Take`) → `Select` → `ToList` |
| `ByUnit(source)` | Як залишки розподіляються за одиницями виміру? | `GroupBy` (з `OrdinalIgnoreCase`) → `Select` (`Key`, `Count`, `Sum`) → `OrderByDescending` + `ThenBy` |
| `Totals(source)` | Скільки позицій, сумарний, середній і максимальний залишок? | `ToList`, `Count`, `Sum`, `Average`, `Max`; іменований кортеж |
| `TopByValue(source, n)` | Де «заморожено» найбільше грошей (ціна × кількість)? | `TopBy` → `Select` у `StockValueLine` |
| `ByUnitQuerySyntax(source)` | Те саме, що `ByUnit`, у синтаксисі запитів (дод. 3) | `from … group … by … into g`, `let`, `orderby … descending`, `select` |
| `MovementJournal(products, movements)` | Які були рухи і по яких товарах (дод. 1)? | `Join` → `MovementLine` |
| `MovementsByProduct(products, movements)` | Скільки рухів, приходу й видачі по кожному товару (дод. 1)? | `GroupJoin`, `Count`, `Where` + `Sum` |

Порожнє джерело: `LowStock`/`TopBy…`/`ByUnit` повертають порожній список (на порожній послідовності `Where`, `OrderBy`, `GroupBy` винятків не дають),
`Totals` перевіряє `list.Count == 0` і повертає `(0, 0, 0d, 0)` — без виклику `Average`/`Max`, які кинули б `InvalidOperationException`.

### 2. GroupBy з проєкцією
```csharp
public static IReadOnlyList<GroupSummary> ByUnit(IEnumerable<Product> source) =>
    source.GroupBy(p => p.Unit, StringComparer.OrdinalIgnoreCase)              // ключ — одиниця; "уп" і "УП" — одна група
        .Select(g => new GroupSummary(g.Key, g.Count(), g.Sum(p => p.Quantity))) // g.Key — ключ, g.Count() — позицій у групі
        .OrderByDescending(s => s.TotalQuantity).ThenBy(s => s.Key, StringComparer.Ordinal)
        .ToList();
```
У `SampleData` товар `P-016` навмисно має одиницю `УП` (великими): завдяки `OrdinalIgnoreCase` він потрапляє в групу `уп`, а не в окрему.

### 3. Вивід підкоманд
Запуск: `dotnet run --project src/Cli -f net10.0 -- <підкоманда>` (без підкоманди — `report-top`). Очікуваний вивід на `SampleData`
(розраховано за даними; десятковий роздільник залежить від регіональних налаштувань Windows):
```
> dotnet run --project src/Cli -f net10.0 -- report-top
=== Топ-5 за залишком ===
  Id        Назва                                 Залишок  Од.
  P-010     Кабель UTP cat6                          1000  м
  P-005     Кабель HDMI 2 м                           300  шт
  P-011     Кабель живлення ПВС 3×1.5                 250  м
  P-012     Гофротруба 20 мм                          150  м
  P-002     Мишка бездротова                          120  шт

> dotnet run --project src/Cli -f net10.0 -- report-low
=== Дефіцит: залишок < 10 ===
  Id        Назва                                 Залишок  Од.
  P-015     Картридж чорний (уп. 2 шт)                  0  уп
  P-007     Планшет попередньої моделі                  3  шт
  P-009     Принтер лазерний                            5  шт
  P-019     Набір інструментів монтажника               7  компл
  P-001     Ноутбук Dell Latitude                       8  шт
  P-013     Кабель-канал 25×16                          9  м

> dotnet run --project src/Cli -f net10.0 -- report-groups
=== Групування за одиницею виміру ===
  м      позицій:   4   сумарно:   1409
  шт     позицій:   9   сумарно:    586
  уп     позицій:   4   сумарно:    134
  компл  позицій:   3   сумарно:     44

> dotnet run --project src/Cli -f net10.0 -- report-sum
=== Підсумки ===
  позицій 20, всього 2173, середнє 108,65, макс 1000

> dotnet run --project src/Cli -f net10.0 -- report-value
=== Топ-5 за вартістю залишку (ціна × кількість) ===
  Id        Назва                                 Залишок Од.         Ціна     Вартість
  P-001     Ноутбук Dell Latitude                       8 шт       1250,50     10004,00
  P-020     Кріплення для монітора VESA                25 компл     380,00      9500,00
  P-003     Клавіатура механічна                       45 шт        140,00      6300,00
  P-006     Навушники                                  60 шт         85,99      5159,40
  P-019     Набір інструментів монтажника               7 компл     650,00      4550,00
```
Інші підкоманди: `report-all` (п'ять звітів поспіль), `report-groups-query`, `report-deferred`, `report-moves`, `report-bench`, `lab6`.
Прапорці: `--file`, `--cache`, `--factory`, `--empty` (порожнє джерело: `report-low` друкує «(немає записів)», `report-sum` — нулі).
Невідома підкоманда — довідка і код повернення 1.

### 4. Відкладене виконання (`report-deferred`)
```
Запит побудовано; умову перевірено разів: 0 (запит ще не виконувався)
Дефіцитних до змін: 6   (перевірок: 20)
Дефіцитних після змін: 7   (перевірок: 41) — запит виконано ще раз, новий елемент потрапив у результат
Запит після source.Clear(): 0
У знімку лишилось: 7   — список після ToList від джерела не залежить
```
Рядок `source.Where(...)` лише будує опис запиту: лямбда-умова не викликалась жодного разу (лічильник перевірок 0).
Запит виконується щоразу, коли його перебирають, — тут кожним викликом `Count()`. Перший `Count()` пройшов 20 товарів і знайшов 6 дефіцитних;
після `source.Add(...)` другий `Count()` виконав той самий запит заново вже над 21 елементом (ще 21 перевірка, разом 41) і знайшов 7.
`ToList()` матеріалізує результат: знімок (`snapshot.Count` — властивість, а не повторний запит) лишається 7 і після `source.Clear()`.
Звіти в `ReportService` завершуються `ToList()`, тому кожен звіт читає джерело рівно один раз — у момент виклику методу, а не під час виводу в `Cli`.

### Додаткове 1: Join і GroupJoin (`report-moves`)
Друга колекція — `StockMovement` (рух товару): `MovementsDemo` підписується на `CatalogService.Changed` (лабораторна 6) і з кожної події робить запис руху.
Виконується кілька операцій (одна з них — прихід на призупинений принтер — відхиляється інваріантом і руху не дає), а також додається й видаляється тимчасовий товар.
* `Join` (внутрішнє з'єднання) — журнал руху з назвами: 2 записи руху видаленого товару не мають пари в каталозі й у звіт не потрапляють.
* `GroupJoin` — рядок для **кожного** товару, навіть без руху (`Рухів = 0`), з сумами приходу й видачі.

### Додаткове 2: метод-розширення `TopBy`
`TopBy<T, TKey>(this IEnumerable<T> source, Func<T, TKey> key, int n, Func<T, string> tieBreaker)` — `OrderByDescending(key).ThenBy(tieBreaker, Ordinal).Take(n)`.
Використовується у двох звітах: `TopByQuantity` (ключ `int`) і `TopByValue` (ключ `decimal`). Другий ключ сортування обов'язковий параметр,
тож «забути ThenBy» неможливо; аргументи перевіряються одразу (метод не ітератор), а сам запит лишається відкладеним до `ToList` у звіті.

### Додаткове 3: синтаксис методів чи синтаксис запитів (`report-groups-query`)
```csharp
from product in source
group product by product.Unit.ToLowerInvariant() into g
let total = g.Sum(p => p.Quantity)
orderby total descending, g.Key
select new GroupSummary(g.Key, g.Count(), total)
```
Обидва варіанти дають однаковий результат (Cli друкує `Результати однакові: True` — record порівнюються за значенням).
Синтаксис запитів для групування читається як речення і дає `let` — ім'я проміжному значенню, тому сума рахується один раз.
Мінуси: у `group … by` не можна передати `StringComparer`, тож ключ доводиться нормалізувати вручну (`ToLowerInvariant`), а в `orderby` —
неможливо задати `Ordinal`; `Take`, `ToList` і власний `TopBy` у синтаксисі запитів немає — все одно потрібні дужки й виклик методу.
Для ланцюжків «фільтр → сортування → топ-N» синтаксис методів коротший і читається зліва направо; для групування з проміжними значеннями — синтаксис запитів наочніший.

### Додаткове 4: Stopwatch на 100 000 записів (`report-bench`)
`SampleData.Generate(100_000)` (фіксований seed → однакові дані). Для кожного варіанта — прогрівальний виклик (JIT) і 10 вимірів, друкуються середнє і мінімум.
Порівнюються три варіанти одного звіту `LowStock` (`ReportVariants`):
* А — один ланцюжок, `ToList` лише в кінці;
* Б — `ToList` після кожного кроку (ті самі операції + проміжні списки);
* В — `OrderBy` → `ToList` → `Where`: сортуються всі 100 000 записів, а потім ~99 % відкидається.

Очікування: А і Б близькі (фільтр відкидає ~99 %, тому проміжні списки маленькі; Б трохи повільніший через зайві копіювання),
В — у рази повільніший, бо `OrderBy` — буферизувальний оператор і сортує всю послідовність (O(n log n) над 100 000 замість ~1 000).
Отже, у ланцюжку важливіше **порядок** операторів (фільтр — перед сортуванням), ніж наявність проміжного `ToList`.
Результати вимірювання (заповнити після запуску `dotnet run --project src/Cli -c Release -f net10.0 -- report-bench`):

| Варіант | Рядків | Середнє, мс | Мін, мс |
|---|---|---|---|
| А. один ланцюжок | | | |
| Б. ToList після кожного кроку | | | |
| В. OrderBy → ToList → Where | | | |

### Самоперевірка
1. У `Program.cs` немає `Where`/`GroupBy`/`OrderBy` — лише виклики `ReportService` і `ReportPrinter`.
2. Два запуски `report-top` дають однаковий порядок (другий ключ — унікальний `Id`).
3. `-- report-low --empty` і `-- report-sum --empty` не падають.
4. Кожен звіт повертає DTO (`StockLine`, `GroupSummary`, `StockValueLine`, `MovementLine`, `MovementSummary`) або кортеж, а не `Product`.
5. `AsParallel` у проєкті немає.

## async/await, скасування, доменні винятки, unit-тести Core (лабораторна 8)
Варіант «Склад»: асинхронний імпорт прайсу/постачання (`data/price.json`, 17 записів) і `DomainException` «кількість не може бути 0».

Нові/змінені файли:
* `src/Core/DomainException.cs` (нове) — порушення бізнес-правила; `src/Core/Storage/StorageException.cs` (нове) — технічна помилка сховища/формату з `InnerException`.
* `src/Core/Abstractions/ICatalogImporter.cs` (нове) — асинхронний контракт: `LoadAsync(path, ct)` і потоковий `StreamAsync(path, ct)`.
* `src/Core/Storage/JsonCatalogImporter.cs` (нове) — `FileStream(useAsync: true)` + `JsonSerializer.DeserializeAsync` / `DeserializeAsyncEnumerable`; перевантаження з `Stream` (для тестів без диска).
* `src/Core/Services/CatalogService.cs` (змінено) — `ImportAsync` (з `IProgress<int>` і без), `ImportStreamAsync`, `ImportWithTimeoutAsync`, `Add(id, name, unit, quantity, price)` із заданим артикулом.
* `src/Core/Domain/Product.cs`, `Warehouse.cs`, `WarehousePlacementService.cs`, `CatalogService.cs` (змінено) — бізнес-правила кидають `DomainException` замість `InvalidOperationException`; нульова кількість приходу/видачі → `DomainException`.
* `src/Core/Storage/FileCatalogStore.cs` (змінено) — пошкоджений JSON → `StorageException` (було `InvalidOperationException`); `src/Core/Import/DomainConverter.cs`, `src/Cli/MovementsDemo.cs` перехоплюють `DomainException`.
* `src/Cli/Program.cs` (змінено) — top-level `await`, `Console.CancelKeyPress`, `--cancel-after`, `--timeout`, `--stream`, `--delay`, `--big`, окремі `catch` для скасування, тайм-ауту, доменної і технічної помилок.
* `src/Cli/Import/ConsoleProgress.cs`, `src/Cli/Import/SlowCatalogImporter.cs`, `src/Cli/DataFiles.cs` (нові) — відсотки в консолі, імітація повільного джерела для демонстрації, спільний пошук файлів `data/`.
* `data/price.json` (17 записів прайсу), `data/price-broken.json` (запис 3 з від'ємною ціною) — нові.
* `tests/Core.Tests/` (нове) — `CatalogServiceTests.cs`, `ReportServiceTests.cs`, `ImportTests.cs`, `TestData.cs`, `Fakes/FakeImporters.cs`.

### Як запустити тести
```
dotnet test
```
Проєкт `tests/Core.Tests` (xUnit, `net10.0`) є в `CrossApp.slnx` і посилається лише на `src/Core/Core.csproj`.
Покриття (додаткове 4): `dotnet test --collect:"XPlat Code Coverage"` → `tests/Core.Tests/TestResults/<guid>/coverage.cobertura.xml` (каталог ігнорується git).

### Як перевірити скасування та помилки
| Команда (`dotnet run --project src/Cli -f net10.0 -- …`) | Очікуваний результат |
|---|---|
| `--file` | `Імпортовано записів: 17` (повторний запуск — `0`, імпорт ідемпотентний), далі звіт `report-top` по файловому сховищу |
| `import` | імпорт `data/price.json` у сховище в пам'яті, відсотки прогресу, `Імпортовано записів: 17` |
| `import --delay=200` і натиснути **Ctrl+C** | `Імпорт скасовано. …` (без stack trace), код виходу 130 |
| `import --delay=200 --cancel-after=1000` | `cts.CancelAfter(1 с)` на токені точки входу → `Імпорт скасовано. …` |
| `import --delay=200 --timeout=1000` | зв'язані токени (Ctrl+C + тайм-аут) → `Імпорт скасовано за тайм-аутом: …`, код 124 |
| `import --big=300000 --cancel-after=2000` | великий згенерований файл → `Імпорт скасовано. …` |
| `import --stream --delay=100` | потоковий імпорт (`IAsyncEnumerable`), лічильник оброблених записів; Ctrl+C зупиняє посередині |
| `import data/price-broken.json` | `Дані відхилено: Запис 3: Ціна товару B-003 не може бути від'ємною`, код 2 |
| `import nope.json` | `Файл не знайдено: nope.json`, код 4 |

`--delay=мс` обгортає імпортер декоратором `SlowCatalogImporter` (лише в `Cli`): `Task.Delay(…, ct)` на кожному записі імітує повільну мережу тижня 13,
щоб на 17 записах було що скасовувати. Затримка теж отримує токен, тому скасування не чекає наступного запису.

### 1. Які операції стали асинхронними і чому
* **Асинхронні:** читання файлу імпорту (`JsonCatalogImporter.LoadAsync` / `StreamAsync`), імпорт у сервісі (`ImportAsync`, `ImportStreamAsync`, `ImportWithTimeoutAsync`),
  генерація великого файлу в Cli (`JsonSerializer.SerializeAsync` у `FileStream(useAsync: true)`) і точка входу (top-level `await`).
  Це тривале введення-виведення, тривалість якого залежить від розміру файлу (а на тижні 13 — від мережі): саме тут потрібні неблокувальне очікування, скасування й тайм-аут.
* **Синхронні (свідомо):** `ICatalogStore` і його реалізації, `Product`, `ReportService`. Звіти — чисті обчислення в пам'яті (await нічого б не дав);
  сховище в пам'яті не робить I/O, а `FileCatalogStore` — навчальний локальний кеш; асинхронним сховище стане разом з EF Core (`ToListAsync`, `SaveChangesAsync`, тиждень 11).
  Синхронний імпорт лабораторних 4/6 (`ProductCsvImporter`, `ProductJsonImporter`) не змінено — його використовує сценарій `lab6`.

Ланцюжок токена: `Cli (cts.Token)` → `CatalogService.ImportAsync(…, ct)` → `importer.LoadAsync(path, ct)` → `DeserializeAsync(…, ct)`;
перевірка `ct.ThrowIfCancellationRequested()` — на початку `LoadAsync` і на кожному записі в циклах `LoadAsync` та `ImportAsync`.

### 2. Фрагменти
`LoadAsync` (`src/Core/Storage/JsonCatalogImporter.cs`):
```csharp
ct.ThrowIfCancellationRequested(); // уже скасований токен — навіть не відкриваємо файл
await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
dtos = await JsonSerializer.DeserializeAsync<List<ProductDto?>>(stream, Options, ct)
       ?? throw new DomainException($"Файл {sourceName} не містить списку.");
for (var i = 0; i < dtos.Count; i++)
{
    ct.ThrowIfCancellationRequested();
    result.Add(ToProduct(dtos[i], i + 1)); // ArgumentException → DomainException($"Запис {i + 1}: …", ex)
}
```
Обробка скасування (`src/Cli/Program.cs`):
```csharp
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
try { int added = await service.ImportAsync(importer, importPath, progress, cts.Token); … }
catch (OperationCanceledException) { Console.WriteLine("Імпорт скасовано. …"); return 130; } // першим!
catch (TimeoutException ex)        { Console.WriteLine($"Імпорт скасовано за тайм-аутом: {ex.Message}"); }
catch (DomainException ex)         { Console.WriteLine($"Дані відхилено: {ex.Message}"); }
catch (StorageException ex)        { Console.WriteLine($"Файл пошкоджено: {ex.Message}"); }
catch (FileNotFoundException)      { Console.WriteLine($"Файл не знайдено: {importPath}"); }
```

### 3. Таблиця тестів (28 запусків: 25 методів — 23 `[Fact]` і два `[Theory]` на 3 і 2 набори)
Сховище — `InMemoryCatalogStore`, нове в кожному тесті; дані — `TestData.Items()` (5 записів, оголошені в проєкті тестів, не `SampleData`).

| Тест | Що перевіряє | Очікуваний результат |
|---|---|---|
| `CatalogServiceTests.Receive_WithNegativeQuantity_Throws_AndKeepsState` | інваріант: від'ємний прихід | `ArgumentOutOfRangeException`, залишок 10 не змінився |
| `…ZeroQuantity_ThrowsDomainException_KeepsState_AndRaisesNoEvent` (`[Theory]`: прихід / видача) | правило варіанта «кількість не може бути 0» | `DomainException`, стан і лічильник подій незмінні |
| `…Issue_MoreThanStock_ThrowsDomainException_AndKeepsState` | видача понад залишок | `DomainException`, залишок 4 |
| `…Add_RaisesChangedExactlyOnce` | подія тижня 6 | рівно одна подія `Added`, `Delta = 7` |
| `…Add_WithExistingSku_ThrowsDomainException_AndRaisesNoSecondEvent` | зайнятий артикул (з нормалізацією регістру) | `DomainException`, 0 подій, 1 запис |
| `…Receive_UnknownId_ThrowsDomainException` | неіснуючий id | `DomainException` |
| `…Remove_WithStock_ThrowsDomainException_AndKeepsRecord` | видалення товару із залишком | `DomainException`, запис лишився |
| `…ImportAsync_AddsOnlyNewItems_AndRaisesEventPerAddedItem` | ідемпотентність + подія на кожен доданий | `4`, події для 4 нових id, наявний запис не перезаписано |
| `…ImportAsync_Twice_SecondRunAddsNothing` | повторний імпорт | `5`, потім `0` |
| `…ImportAsync_PassesTokenToImporter` | токен передається далі, а не лише є в сигнатурі | імпортер отримав той самий `cts.Token` |
| `…ImportAsync_ReportsIncreasingProgress_EndingAt100` | `IProgress<int>` (дод. 3) | `[20, 40, 60, 80, 100]` |
| `ReportServiceTests.LowStock_CountsOnlyBelowThreshold` (`[Theory]`: 10→2, 1→0, 51→4) | звіт на кількох наборах | кількість рядків дефіциту |
| `…TopByQuantity_IsDeterministic` | топ-N з однаковими залишками (50/50) | `SKU-BIG`, `SKU-MID` |
| `…TopByQuantity_DoesNotDependOnSourceOrder` | стабільність за оберненого джерела | однакові списки `StockLine` |
| `…ByUnit_GroupsUnitsIgnoringCase` | `уп` і `УП` — одна група | `шт(2,103)`, `уп(2,55)`, `м(1,50)` |
| `…Totals_OnEmptySource_ReturnsZeros` | агрегати на порожньому джерелі | `(0, 0, 0, 0)` без винятку |
| `ImportTests.ImportAsync_WhenAlreadyCancelled_Throws` | заздалегідь скасований токен | `OperationCanceledException`, файл `any.json` не відкривається |
| `…LoadAsync_FileWithInvalidRecord_ThrowsDomainException_WithRecordNumber` | **єдиний тест із диском**: тимчасовий файл у `Path.GetTempPath()`, видаляється у `finally` | `DomainException` «Запис 2: …», `InnerException` — `ArgumentOutOfRangeException` |
| `…LoadAsync_FromStream_ReturnsValidatedProducts` | розбір JSON із `MemoryStream` | 3 товари, одиниця за замовчуванням `шт`, статус `Suspended` |
| `…LoadAsync_NullDocument_ThrowsDomainException` | JSON `null` замість списку | `DomainException` «не містить списку» |
| `…LoadAsync_MalformedJson_ThrowsStorageException_WithInnerJsonException` | зламаний синтаксис — технічна помилка | `StorageException`, `InnerException` — `JsonException` |
| `…StreamAsync_CancelledViaWithCancellation_StopsEnumeration` | `[EnumeratorCancellation]` (дод. 1) | після першого запису — `OperationCanceledException`, отримано лише `I-1` |
| `…ImportStreamAsync_CancelledMidway_KeepsOnlyProcessedItems` | скасування посередині потокового імпорту | `OperationCanceledException`, у сховищі 2 записи |
| `…ImportWithTimeoutAsync_WhenTimeoutElapses_ThrowsTimeoutException` | зв'язані токени: спрацював саме тайм-аут (дод. 2) | `TimeoutException`, токен користувача не скасовано, `InnerException` — `OperationCanceledException` |
| `…ImportWithTimeoutAsync_WhenUserCancels_ThrowsOperationCanceled` | скасування користувачем ≠ тайм-аут | `OperationCanceledException` (не `TimeoutException`) |

### 4. Вивід
```
> dotnet test
Passed!  - Failed:     0, Passed:    28, Skipped:     0, Total:    28, Duration: 280 ms - Core.Tests.dll (net10.0)

> dotnet run --project src/Cli -f net10.0 -- --file
Імпорт: …\CrossApp\data\price.json. Ctrl+C — скасувати.
Імпорт: 100%
Імпортовано записів: 17
Подій Added під час імпорту: 17; усього в сховищі: 17

> dotnet run --project src/Cli -f net10.0 -- import --delay=200 --cancel-after=1000
Імпорт: …\CrossApp\data\price.json. Ctrl+C — скасувати.
Імпорт скасовано. Встигли додати: 0 (повторний запуск додасть решту — імпорт ідемпотентний).

> dotnet run --project src/Cli -f net10.0 -- import --delay=200 --timeout=1000
Імпорт скасовано за тайм-аутом: Імпорт price.json не завершився за 1000 мс.

> dotnet run --project src/Cli -f net10.0 -- import --stream --delay=100 --cancel-after=700
Імпорт скасовано. Встигли додати: 5 (повторний запуск додасть решту — імпорт ідемпотентний).

> dotnet run --project src/Cli -f net10.0 -- import data/price-broken.json
Дані відхилено: Запис 3: Ціна товару B-003 не може бути від'ємною
```

### 5. `DomainException` чи `ArgumentException`
`ArgumentException` (і похідний `ArgumentOutOfRangeException`) означає, що метод викликали з некоректним аргументом — помилка в коді чи вводі викликача,
яку видно без знання стану складу: `Product.Create` з порожньою назвою, від'ємною ціною чи від'ємним залишком, `Receive(id, -5)`.
`DomainException` означає, що аргумент сам по собі допустимий, але операція порушує правило складу з урахуванням поточного стану:
`Receive(id, 0)` / `Issue(id, 0)` — «кількість не може бути 0» (варіант), `Issue(id, 1000)` при залишку 70, прихід на призупинений товар,
видалення товару з ненульовим залишком, повторний артикул у `Add`, заповнений склад у `WarehousePlacementService`, а також запис імпорту,
що не пройшов інваріанти (`Запис 3: …` — `ArgumentException` з `Product.FromDto` загортається в `DomainException` з номером запису, оригінал — в `InnerException`).
Технічні збої — `FileNotFoundException`, `JsonException` (загорнутий у `StorageException`), `OperationCanceledException` — доменними не маскуються;
скасування проходить наскрізь і в Cli обробляється першим окремим `catch`.

### Додаткові завдання
1. **Потоковий імпорт:** `JsonCatalogImporter.StreamAsync` — `async IAsyncEnumerable<Product>` з `[EnumeratorCancellation]`, читає масив поелементно через
   `JsonSerializer.DeserializeAsyncEnumerable`; `CatalogService.ImportStreamAsync` — `await foreach (… in importer.StreamAsync(path).WithCancellation(ct))`.
   Токен передається лише через `WithCancellation`, до параметра ітератора його доставляє атрибут (перевірено тестом).
2. **Зв'язані токени:** `ImportWithTimeoutAsync` — `CreateLinkedTokenSource(userToken, timeoutCts.Token)`; якщо скасовано тайм-аутом, а не користувачем,
   кидається `TimeoutException` з `OperationCanceledException` усередині. Два тести розрізняють обидва джерела сигналу.
3. **`IProgress<int>`:** `ImportAsync(importer, path, progress, ct)` повідомляє відсотки; у Cli підписник `ConsoleProgress` перемальовує рядок `Імпорт:  45%`
   (при перенаправленому виводі — лише 0/25/50/75/100 %). Власна реалізація замість `Progress<T>`: у консолі немає `SynchronizationContext`,
   і `Progress<T>` викликав би обробник у пулі асинхронно — відсотки могли б надрукуватися вже після підсумкового рядка.
4. **Покриття:** `dotnet test --collect:"XPlat Code Coverage"` — Core: **31 % рядків / 23 % гілок**. Нові частини лабораторної 8 покриті добре:
   `ImportAsync` 95 %, `ImportWithTimeoutAsync` 91 %, `ImportStreamAsync` 85 %, `JsonCatalogImporter`: `LoadAsync` 83–100 %, `StreamAsync(Stream)` 74 %, `StreamAsync(path)` 0 % (тести читають потік із пам'яті, шлях перевірено лише запуском Cli), `DomainException` 100 %, `Product` 64 %.
   Не покриті: синхронні імпортери лабораторних 4/6 (`ProductCsvImporter`, `ProductJsonImporter`, `DomainConverter`), `FileCatalogStore`, `CachingCatalogStore`,
   `Warehouse`/`WarehousePlacementService`, `SampleData`, `ReportVariants`, `EnvironmentInfo`. Це прийнятно: вони або працюють з реальною файловою системою
   (тест став би інтеграційним), або є демонстраційним кодом/даними для Cli, або не змінювались у цій лабораторній; ключова логіка — інваріанти, подія, звіти, імпорт і скасування — покрита.

### Самоперевірка
1. Пошук по solution за `.Result`, `.Wait()`, `async void`, `Task.Run` — лише згадки в коментарях; обробник `CancelKeyPress` — звичайна синхронна лямбда.
2. `dotnet test` двічі поспіль — 28/28 обидва рази: у кожному тесті нові сховище, сервіс і дані, статичного стану немає.
3. Жоден тест не читає `data/` репозиторію; тимчасовий файл видаляється у `finally`.
4. Кожен тест має щонайменше один `Assert` з конкретним типом винятку (`Assert.Throws<ArgumentOutOfRangeException>`, а не `<Exception>`; `Assert.Throws` перевіряє тип точно,
   тому для `Receive(-5)` вказано саме `ArgumentOutOfRangeException`, а не базовий `ArgumentException` із прикладу методички).
5. `CancellationToken` передається в кожен `await` (`DeserializeAsync`, `LoadAsync`, `Task.Delay`, `SerializeAsync`), а `ImportAsync_PassesTokenToImporter` це перевіряє.

## Шляхи, JSON, конфігурація, Secrets (лабораторна 9)
Варіант «Склад»: товари `id, sku, name, unit, quantity` + ключ `Warehouse:DefaultUnit`.

Нові/змінені файли:
* `src/Core/Configuration/AppOptions.cs` (нове) — `AppOptions` → `StorageOptions` (`Root`, `DataPath`, `FileName`, `ResolveBaseDirectory`, `ResolveFullPath`), `LoggingOptions` (`MinimumLevel`), `WarehouseOptions` (`DefaultUnit`). Звичайні класи: Core не посилається на пакети конфігурації.
* `src/Core/Storage/CatalogJson.cs` (нове) — єдиний формат файлу каталогу (camelCase, кирилиця як є, `WriteIndented`), атомарний запис `WriteAtomic` / `ExportAsync` (`.tmp` + `File.Move`), читання `Read` зі `StorageException` для пошкодженого файлу.
* `src/Core/Storage/FileCatalogStore.cs` (змінено) — шлях приходить ззовні (з конфігурації), читання/запис через `CatalogJson`, запис атомарний; контракт `ICatalogStore` лишився синхронним.
* `src/Core/Domain/Product.cs`, `src/Core/Dto/ProductDto.cs` (змінено) — артикул `Sku` (за замовчуванням = `Id`, порожній → `ArgumentException`); `FromDto(dto, defaultUnit)`; порядок полів у JSON `id, sku, name, unit, quantity, price, status, note`.
* `src/Core/Storage/JsonCatalogImporter.cs` (змінено) — той самий формат, що й файл сховища, і `Warehouse:DefaultUnit`; файл після `export` імпортується без змін.
* `src/Cli/appsettings.json`, `appsettings.Development.json`, `appsettings.Production.json` (нові, у git, **без секретів**); `src/Cli/Cli.csproj` — 6 пакетів `Microsoft.Extensions.Configuration.*` 10.x, `<UserSecretsId>`, копіювання `appsettings*.json` у вихідний каталог і в publish.
* `src/Cli/Program.cs` (змінено) — збирання конфігурації, `config.Get<AppOptions>()`, `CROSSAPP_DATA_PATH`, секрет `Integration:ApiKey` (друкується лише «присутній, довжина N»), команда `export`; `src/Cli/AppLog.cs` (нове) — консольний журнал з `Logging:MinimumLevel`; `StoreFactory.cs` — шлях і одиниця з конфігурації.
* `tests/Core.Tests/StorageTests.cs` (нове) — 10 методів (11 запусків): шляхи, формат, атомарність, пошкоджений файл, export → import.
* `.gitignore` — `data/items.json`, `*.json.tmp`, `secrets.json`.

### Порядок джерел конфігурації (пізніше перекриває раніше)
```
appsettings.json
 → appsettings.{CROSSAPP_ENVIRONMENT}.json      (Development за замовчуванням)
 → user-secrets                                   (лише в Development)
 → змінні середовища з префіксом CROSSAPP_       (CROSSAPP_Storage__DataPath, …)
 → проста змінна CROSSAPP_DATA_PATH               (→ Storage:DataPath)
 → аргументи командного рядка --Розділ:Ключ=значення
```
Профіль вибирає змінна `CROSSAPP_ENVIRONMENT` (на Linux регістр назви файлу важливий: `Production`, а не `production`).
User-secrets підключаються лише в Development, як в ASP.NET Core: це інструмент розробника, а не механізм продакшену.
`CROSSAPP_DATA_PATH` додано окремим джерелом у пам'яті між змінними `CROSSAPP_*` і командним рядком: вона перекриває
і файл, і `CROSSAPP_Storage__DataPath`, а явний аргумент `--Storage:DataPath=…` все одно має останнє слово.
У провайдер командного рядка передаються лише аргументи з двокрапкою в ключі. Власні прапорці Cli (`--file`, `--delay=200`) конфігурацією не є.

### Таблиця ключів
| Ключ | Тип | За замовчуванням (`appsettings.json`) | Development | Production | Змінна середовища |
|---|---|---|---|---|---|
| `EnvironmentName` | рядок | `Development` | `Development` | `Production` | `CROSSAPP_EnvironmentName` |
| `Logging:MinimumLevel` | `Debug` / `Information` / `Warning` / `Error` | `Information` | `Debug` | `Warning` | `CROSSAPP_Logging__MinimumLevel` |
| `Storage:Root` | `AppBase` / `LocalApplicationData` | `AppBase` | — | `LocalApplicationData` | `CROSSAPP_Storage__Root` |
| `Storage:DataPath` | відносний або абсолютний каталог | `data` | — | `CrossApp` | `CROSSAPP_Storage__DataPath` або `CROSSAPP_DATA_PATH` |
| `Storage:FileName` | ім'я файлу без каталогів | `items.json` | — | — | `CROSSAPP_Storage__FileName` |
| `Warehouse:DefaultUnit` | рядок | `шт` | — | — | `CROSSAPP_Warehouse__DefaultUnit` |
| `Integration:ApiKey` | **секрет** — у файлах його немає | — | user-secrets | лише змінна середовища | `CROSSAPP_Integration__ApiKey` |

Невідоме значення (`CROSSAPP_Logging__MinimumLevel=Loud`), відсутній `appsettings.json` або порожній `FileName` дають
повідомлення `Помилка конфігурації: …` / `Помилка налаштування Storage: …` і код виходу 5, а не stack trace.

### 1. Профілі Development і Production
| | Development (за замовчуванням) | Production (`CROSSAPP_ENVIRONMENT=Production`) |
|---|---|---|
| Журнал | `Debug`: профіль, файл даних, ApiKey, `CurrentDirectory`, `BaseDirectory`, список джерел конфігурації | `Warning`: службові рядки не друкуються, лише результати команд |
| Розташування даних | `AppContext.BaseDirectory/data/items.json` — поруч зі збіркою (`src/Cli/bin/Debug/net10.0/data/items.json`) | `LocalApplicationData/CrossApp/items.json` (Windows: `%LOCALAPPDATA%\CrossApp\items.json`, Linux: `~/.local/share/CrossApp/items.json`) — каталог встановлення може бути лише для читання |
| Секрет | user-secrets (`secrets.json` у профілі) або змінна | лише змінна середовища / сховище секретів |

### 2. Path.Combine замість конкатенації
```csharp
public string ResolveFullPath(string baseDir)
{
    string root = Path.IsPathRooted(DataPath) ? DataPath : Path.Combine(baseDir, DataPath);
    Directory.CreateDirectory(root);                              // видалений data/ створюється заново
    return Path.GetFullPath(Path.Combine(root, FileName));
}
// Program.cs: базовий каталог — AppContext.BaseDirectory, а не Environment.CurrentDirectory
dataFile = options.Storage.ResolveFullPath(options.Storage.ResolveBaseDirectory(AppContext.BaseDirectory));
```
Конкатенація `baseDir + "\\" + "data"` зашила б роздільник Windows: на Linux вийшов би файл з іменем `bin\data`.
Також вона давала б подвійний роздільник, якщо `baseDir` уже закінчується на `\` (а `AppContext.BaseDirectory` закінчується саме так), і не розпізнавала б абсолютний `DataPath`.
`Path.Combine` підставляє роздільник поточної ОС, не дублює його і повертає другий аргумент як є, якщо той абсолютний.
`Path.GetFullPath` нормалізує `..` і `.`. Базовий каталог — `AppContext.BaseDirectory`: робочий каталог (`Environment.CurrentDirectory`)
залежить від того, звідки запущено `dotnet run`, а файл даних має бути тим самим.

Перевірка переносимості (виконано):
```
> dotnet run --project src/Cli -f net10.0 -- export          (з кореня solution)
Файл даних : C:\Users\…\CrossApp\src\Cli\bin\Debug\net10.0\data\items.json
> cd src/Cli; dotnet run -f net10.0 -- export                (з src/Cli)
Файл даних : C:\Users\…\CrossApp\src\Cli\bin\Debug\net10.0\data\items.json
> cd $HOME; dotnet "$HOME\CrossApp\src\Cli\bin\Debug\net10.0\Cli.dll" report-top   (з довільного каталогу)
Файл даних : C:\Users\…\CrossApp\src\Cli\bin\Debug\net10.0\data\items.json
```
Пошук літералів шляхів по `src`: `C:\` і `/home/` не знайдено. Зворотна коса риска трапляється лише в escape-послідовностях `\r`/`\n`, а не в шляхах
(посилання на проєкт у `Cli.csproj` переписано як `../Core/Core.csproj`).

### 3. Вивід до і після зміни CROSSAPP_DATA_PATH
```
> dotnet run --project src/Cli -f net10.0 -- export
Профіль    : Development
Файл даних : C:\Users\…\CrossApp\src\Cli\bin\Debug\net10.0\data\items.json
ApiKey: присутній, довжина 13
Сховище: InMemoryCatalogStore, записів: 20
Експортовано 20 записів.
items.json (…\data\items.json):
  [
    {
      "id": "P-001",
      "sku": "P-001",
      "name": "Ноутбук Dell Latitude",
      "unit": "шт",
      "quantity": 8,
      "price": 1250.50,
      "status": "Active",
      "note": "Акція"
    },
…
> $env:CROSSAPP_DATA_PATH = "$env:TEMP\crossapp-lab9"; dotnet run --project src/Cli -f net10.0 -- export
Файл даних : C:\Users\…\AppData\Local\Temp\crossapp-lab9\items.json
Експортовано 20 записів.
```
Приклади змінних:

| | PowerShell | bash |
|---|---|---|
| Простий шлях | `$env:CROSSAPP_DATA_PATH = "D:\crossapp-data"` | `CROSSAPP_DATA_PATH=/tmp/data dotnet run --project src/Cli -- export` |
| Вкладений ключ | `$env:CROSSAPP_Storage__FileName = "stock.json"` | `CROSSAPP_Storage__FileName=stock.json dotnet run --project src/Cli -- export` |
| Профіль | `$env:CROSSAPP_ENVIRONMENT = "Production"` | `CROSSAPP_ENVIRONMENT=Production dotnet run --project src/Cli -- export` |
| Секрет зі змінної | `$env:CROSSAPP_Integration__ApiKey = "from-env"` | `CROSSAPP_Integration__ApiKey=from-env dotnet run --project src/Cli` |
| Прибрати змінну | `Remove-Item Env:CROSSAPP_DATA_PATH` | (у bash змінна-префікс діє лише на одну команду) |
| Командний рядок | `dotnet run --project src/Cli -- export --Storage:FileName=cli.json` | те саме |

У PowerShell `$env:…` діє до закриття вікна терміналу. Змінна, задана в іншому вікні, на цей запуск не впливає.

### Де лежать user-secrets
* У репозиторії є лише ідентифікатор: `src/Cli/Cli.csproj` → `<UserSecretsId>3f38b840-0083-4bad-8abb-ef2888214a4a</UserSecretsId>`.
* Значення записується командою `dotnet user-secrets set "Integration:ApiKey" "<ваш-ключ>" --project src/Cli` у файл поза репозиторієм
  (саме значення в репозиторії не згадується ніде, навіть у README):
  * Windows: `%APPDATA%\Microsoft\UserSecrets\3f38b840-0083-4bad-8abb-ef2888214a4a\secrets.json`;
  * Linux / macOS: `~/.microsoft/usersecrets/3f38b840-0083-4bad-8abb-ef2888214a4a/secrets.json`.
* Перевірка: `dotnet user-secrets list --project src/Cli` показує `Integration:ApiKey = <ваш-ключ>`; `git status` після `set` — без змін;
  `git grep "<ваш-ключ>"` — порожньо. У консолі програма друкує лише `ApiKey: присутній, довжина N`
  (для навчального ключа з 13 символів — `довжина 13`).
* Змінна середовища перекриває user-secrets: з `CROSSAPP_Integration__ApiKey=from-env` → `ApiKey: присутній, довжина 8`.
* На новому комп'ютері (або після клонування) секрет треба задати знову: `dotnet user-secrets set …` або змінною. Без нього програма друкує `ApiKey: не заданий` і працює далі.

### Атомарний запис і формат файлу
```csharp
string tmp = full + ".tmp";
File.WriteAllText(tmp, Serialize(products));   // повний вміст — у тимчасовий файл
File.Move(tmp, full, overwrite: true);         // заміна однією операцією ФС
```
Якщо процес упаде посеред запису, зіпсованим буде лише `items.json.tmp`, а попередній `items.json` лишиться цілим.
Прямий `File.WriteAllText(items.json)` спершу обрізає файл, тож збій посередині лишив би половину JSON.
Опції: `WriteIndented`, `PropertyNamingPolicy = CamelCase` (і запис, і читання за ключами `id`, `sku`…; `PropertyNameCaseInsensitive` приймає
й старі файли з `Id`), `Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping` («Цемент», а не `\u0426…`; файл не вбудовується в HTML,
тому послаблене екранування безпечне), `WhenWritingNull` (без `"note": null`).

Експорт і імпорт колекції (DoD 1):
```
dotnet run --project src/Cli -f net10.0 -- export                               # уся колекція → items.json
dotnet run --project src/Cli -f net10.0 -- import src/Cli/bin/Debug/net10.0/data/items.json --empty
… Імпортовано записів: 20                                                      # той самий файл — назад у порожнє сховище
dotnet run --project src/Cli -f net10.0 -- --file report-low                    # FileCatalogStore читає items.json
```

### Самоперевірка
1. Пошук `C:\` і `/home/` у `src` — порожньо (зворотна коса риска лише в `\r`/`\n`).
2. Запуск з кореня solution, з `src/Cli` і з домашнього каталогу (`$HOME`) — той самий `…\bin\Debug\net10.0\data\items.json`.
   (`cd $env:TEMP` у PowerShell може не спрацювати, якщо ім'я користувача не латиницею: `TEMP` тоді зберігається
   у короткій формі 8.3 на кшталт `C:\Users\0112~1\…`, і `Set-Location` її не відкриває.)
3. Видалили `bin/.../data/` → `export` створив каталог і файл заново, без винятку (тест `FileStore_MissingDirectory_IsCreatedOnWrite`).
4. Зіпсований `items.json` → `Файл пошкоджено: Файл …items.json має неправильний формат (рядок 2); виправте або видаліть його. (JsonException)`.
5. `git status` після `user-secrets set` чистий; кирилиця у файлі читабельна (тест `FileStore_Add_WritesCamelCaseJsonWithReadableCyrillic_AndNoTmpFile`).
6. `dotnet build` і `dotnet test` зелені: 39 запусків (28 з лабораторної 8 + 11 нових).

## Minimal API: CRUD над Core, валідація, OpenAPI/Scalar (лабораторна 10)
Варіант «Склад»: `/api/products` (`id, sku, name, unit, quantity`) + `GET /api/products/low-stock?threshold=5`.
Друга точка входу — `src/Api` (ASP.NET Core, `net10.0`). `Cli` лишається робочим, обидва посилаються на той самий `Core`, який про HTTP не знає.

### Запуск
```
dotnet run --project src/Api
```
Порт зафіксовано в `src/Api/Properties/launchSettings.json`: **http://localhost:5080**, середовище Development.
Явно: `dotnet run --project src/Api --urls http://localhost:5080`. Якщо `Address already in use` — порт зайнятий іншим процесом, вкажіть інший у `--urls`.

| Адреса | Що це |
|---|---|
| `/scalar/v1` | Scalar UI (лише Development) |
| `/openapi/v1.json` | документ OpenAPI (лише Development) |
| `/health` | `{"status":"ok"}` |

Дані зберігаються в пам'яті й зникають після зупинки. У Development сховище заповнене 20 товарами з `SampleData` (`Catalog:SeedSampleData`), у Production — порожнє.
*З лабораторної 11 дані лежать у SQLite і переживають перезапуск — розділ «лабораторна 11».*

### 1. Таблиця маршрутів
| Метод | Шлях | Тіло | Коди |
|---|---|---|---|
| GET | `/api/products?page=1&pageSize=20&search=` | — | 200 `{ items, total }`, 400 |
| GET | `/api/products/{id}` | — | 200, 404 |
| POST | `/api/products` | `SaveProductRequest` | 201 + `Location`, 400, 409, 415 |
| PUT | `/api/products/{id}` | `SaveProductRequest` | 200, 400, 404, 409, 415 |
| DELETE | `/api/products/{id}` | — | 204, 404 |
| GET | `/api/products/low-stock?threshold=5` | — | 200, 400 |

`SaveProductRequest`: `sku` (обов'язковий, до 50), `name` (до 200), `unit` (до 20), `quantity` (обов'язкова, ≥ 0). `pageSize` — до 100.
Неочікувана помилка — 500 `ProblemDetails` без деталей.

### 2. Чому DTO окремо від доменної сутності
`Product` має інваріанти, ціну, статус і примітку, яких клієнту не передаємо; його внутрішні зміни не повинні міняти JSON, на який спиратиметься Blazor.
`Api.Contracts.ProductDto` окремий і від `Core.Dto.ProductDto`: той описує формат файлу. Вхідний DTO не має `id` — його призначає сервер.
*З лабораторної 12 DTO лежать у спільному проєкті `src/Contracts` (простір імен `Contracts`), а мапінг `Product → ProductDto` — у `Api/Endpoints/ContractMappings.cs`.*

### 3. Приклади curl
bash:
```bash
curl -i -X POST http://localhost:5080/api/products -H "Content-Type: application/json" \
  -d '{"sku":"A-100","name":"Цемент М400","unit":"мішок","quantity":40}'
curl -i http://localhost:5080/api/products/<id>
curl -i -X PUT http://localhost:5080/api/products/<id> -H "Content-Type: application/json" \
  -d '{"sku":"A-100","name":"Цемент М500","unit":"мішок","quantity":35}'
curl -i -X DELETE http://localhost:5080/api/products/<id>
curl -i "http://localhost:5080/api/products?page=1&pageSize=5&search=SSD"
curl -i "http://localhost:5080/api/products/low-stock?threshold=5"
```
У Windows PowerShell `curl` — псевдонім `Invoke-WebRequest`, а лапки й кирилиця в аргументах `curl.exe` псуються. Тому тіло передаємо байтами UTF-8:
```powershell
$json = '{"sku":"A-100","name":"Цемент М400","unit":"мішок","quantity":40}'
$p = Invoke-RestMethod http://localhost:5080/api/products -Method Post -ContentType "application/json" -Body ([Text.Encoding]::UTF8.GetBytes($json))
Invoke-RestMethod "http://localhost:5080/api/products/$($p.id)"
Invoke-RestMethod "http://localhost:5080/api/products/$($p.id)" -Method Delete
curl.exe -i "http://localhost:5080/api/products/$($p.id)"     # 404
```
Фактичний вивід (POST, 400, 409):
```
HTTP/1.1 201 Created
Location: /api/products/20EB7D99
{"id":"20EB7D99","sku":"A-100","name":"Цемент М400","unit":"мішок","quantity":40}

400 application/problem+json
{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,
 "errors":{"Sku":["Артикул обов'язковий."],"Unit":["Одиниця виміру обов'язкова, до 20 символів."],"Quantity":["Кількість не може бути від'ємною."]},"traceId":"…"}

409 application/problem+json
{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.10","title":"Порушено бізнес-правило.","status":409,"detail":"Артикул A-100 уже використовує інший товар.","traceId":"…"}
```
Готовий цикл create-read-update-delete — `src/Api/Api.http`. Id у відповідях великими літерами: так його нормалізує `Product`; пошук за id регістру не враховує.

### 4. Час життя сервісів у DI
`ICatalogStore` (`InMemoryCatalogStore`) — **Singleton**: дані живуть у самому об'єкті, зі Scoped чи Transient кожен запит бачив би новий порожній каталог.
До Singleton звертаються паралельні запити, тому сховище захищене `lock`. `CatalogService` — теж Singleton: його `lock` робить «перевірити артикул і записати» однією дією
і має бути спільним для всіх запитів. На тижні 11 `DbContext` вимагатиме Scoped — зміниться реєстрація й перевірка унікальності, а маршрути та DTO лишаться.
*Так і сталося в лабораторній 11: сховище й сервіс тепер Scoped, унікальність артикула гарантує індекс у базі.*

### 5. Рішення, які варто знати
* **Сховище синхронне.** Теорія лабораторної 10 згадує асинхронний контракт, але лабораторна 9 вимагає синхронного `ICatalogStore`, і приклади лабораторної 10 теж синхронні. Обгортати пам'ять у `Task` немає сенсу.
* **PUT** створює нову сутність з тим самим id; ціна, примітка й статус не входять у контракт і зберігаються.
* **DELETE** вилучає товар і з ненульовим залишком (`CatalogService.Delete`), як в очікуваних прикладах. Правило лабораторної 5 «лише з нульовим залишком» лишилося в `Remove` для Cli.
* **Помилки розбору** (порожнє тіло, `"quantity":"abc"`) однаково дають 400 у Development і Production: `BadRequestHandler` + `ThrowOnBadRequest`.

### Додаткові завдання
1. Пагінація й пошук: `Core/Reports/ProductPage.cs`, відповідь `{ items, total }`.
2. FluentValidation: `SaveProductRequestValidator`, викликається через `AddEndpointFilter<ValidationFilter<…>>`.
3. `DomainException` → 409: `Errors/DomainExceptionHandler.cs` (`IExceptionHandler`).
4. Інтеграційні тести `tests/Api.Tests` на `WebApplicationFactory`: 38 запусків. У `Core.Tests` додано `CatalogCrudTests` (11 запусків, разом 50).

## EF Core + SQLite: міграції, зв'язок 1:N, заміна сховища (лабораторна 11)
Api зберігає дані у файлі SQLite замість пам'яті. Маршрути, DTO і JSON тижня 10 не змінилися: змінилася реєстрація в DI.
Сервер БД ставити не треба: рушій SQLite приходить пакетом `Microsoft.EntityFrameworkCore.Sqlite`.

```
Core  ←  Infrastructure  ←  Api          (Cli → Core)
домен,    EF Core, SQLite,     реєстрація
контракти міграції             в Program.cs
```
* `Core` — без жодного пакета: `ICatalogStore` і `Product` не змінювалися. Перевіряє `tests/Core.Tests/ArchitectureTests.cs`.
* `src/Infrastructure` — `Persistence/` (`ProductRow`, `BatchRow`, `AppDbContext`), `EfCatalogStore.cs`, `SqliteDatabase.cs`, `Migrations/` (у git).
* `src/Api/Program.cs` — `AddDbContext` + `AddScoped`.

### Підготовка (один раз на машину)
```
dotnet tool install --global dotnet-ef --version "10.*"
dotnet ef --version
```
Якщо `dotnet ef` не знайдено — додайте `%USERPROFILE%\.dotnet\tools` у PATH і перевідкрийте термінал.
Переглядач бази: DB Browser for SQLite, розширення VS Code «SQLite Viewer» або консоль `sqlite3` (`winget install SQLite.SQLite`).

### Рядок підключення: `ConnectionStrings:AppDb`
```json
"ConnectionStrings": { "AppDb": "Data Source=data/app.db" }
```
* Ключ — у `src/Api/appsettings.json`; перекривається змінною `ConnectionStrings__AppDb` або `--ConnectionStrings:AppDb=...` (порядок джерел — як у лабораторній 9).
* Відносний шлях рахується **від ContentRootPath** (`src/Api`), а не від поточного каталогу, і будується через `Path.Combine`/`Path.GetFullPath`.
  Тому `dotnet run` і `dotnet ef`, запущені з кореня репозиторію, працюють з одним файлом: **`src/Api/data/app.db`**. Каталог `data` створюється, якщо його немає.
* Код — `Infrastructure/SqliteDatabase.cs` (`ResolveConnectionString`); абсолютний шлях і `:memory:` лишаються як є.

### Команди міграцій
| Команда | Що робить |
|---|---|
| `dotnet ef migrations add <Назва> --project src/Infrastructure --startup-project src/Api` | нова міграція з різниці між моделлю і знімком |
| `dotnet ef database update --project src/Infrastructure --startup-project src/Api` | застосувати всі нові міграції до `app.db` |
| `dotnet ef migrations list --project src/Infrastructure --startup-project src/Api` | список міграцій |
| `dotnet ef migrations script --project src/Infrastructure --startup-project src/Api` | SQL усіх міграцій (для Production) |
| `dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Api` | чи не забули `migrations add` після зміни моделі |
| `dotnet ef database drop --project src/Infrastructure --startup-project src/Api --force` | видалити базу |

`--project` — де лежать міграції й `AppDbContext`; `--startup-project` — звідки береться конфігурація (рядок підключення).
На свіжому клоні спершу `dotnet restore` (або `dotnet build`): `dotnet ef` сам пакети не відновлює.

Фактичний вивід:
```
> dotnet ef migrations add InitialCreate --project src/Infrastructure --startup-project src/Api
Build started...
Build succeeded.
Done. To undo this action, use 'ef migrations remove'

> dotnet ef database update --project src/Infrastructure --startup-project src/Api
Acquiring an exclusive lock for migration application. ...
Applying migration '20261207195935_InitialCreate'.
Done.
```
Таблиці в `app.db`: `Products`, `Batches`, `__EFMigrationsHistory` і `__EFMigrationsLock` (службова таблиця EF Core 9+, блокує одночасне застосування міграцій двома процесами).

### Як скинути базу
1. Зупинити Api (Ctrl+C).
2. Видалити `src/Api/data/app.db` (або `dotnet ef database drop ... --force`).
3. `dotnet ef database update --project src/Infrastructure --startup-project src/Api` — схема відтворюється з `Migrations/` без правок коду.

У Development Api застосовує міграції сам під час запуску (`Database.Migrate()`), тож крок 3 можна замінити запуском `dotnet run --project src/Api`;
у порожню базу Development також додає 20 демонстраційних товарів (`Catalog:SeedSampleData`). У Production міграції — лише командою, Api їх не застосовує.

### 1. Схема двох таблиць
**Products** (`ProductRow`)

| Поле | Тип SQLite | Обмеження |
|---|---|---|
| `Id` | TEXT(32) | **PK** |
| `Sku` | TEXT(50) | NOT NULL, **UNIQUE** (`IX_Products_Sku`) |
| `Name` | TEXT(200) | NOT NULL |
| `Unit` | TEXT(20) | NOT NULL |
| `Quantity` | INTEGER | NOT NULL — поточний залишок |
| `Price` | TEXT (decimal) | NOT NULL |
| `Note` | TEXT(500) | NULL |
| `Status` | TEXT(20) | NOT NULL, рядок `Active`/`Suspended`/`Discontinued` |

**Batches** (`BatchRow`) — незмінний журнал надходжень

| Поле | Тип SQLite | Обмеження |
|---|---|---|
| `Id` | INTEGER | **PK**, AUTOINCREMENT |
| `ProductId` | TEXT(32) | NOT NULL, **FK → Products.Id, ON DELETE CASCADE**, індекс `IX_Batches_ProductId` |
| `Amount` | INTEGER | NOT NULL, CHECK `Amount > 0` |
| `ReceivedAt` | TEXT (DateTimeOffset) | NOT NULL |

Зв'язок **1:N**: один товар — багато партій. У Fluent API (`AppDbContext.OnModelCreating`):
```csharp
product.HasMany(p => p.Batches).WithOne(b => b.Product)
    .HasForeignKey(b => b.ProductId).IsRequired().OnDelete(DeleteBehavior.Cascade);
```
Фрагмент міграції `InitialCreate` — дочірня таблиця:
```csharp
migrationBuilder.CreateTable(
    name: "Batches",
    columns: table => new
    {
        Id = table.Column<int>(type: "INTEGER", nullable: false)
            .Annotation("Sqlite:Autoincrement", true),
        ProductId = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
        Amount = table.Column<int>(type: "INTEGER", nullable: false),
        ReceivedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
    },
    constraints: table =>
    {
        table.PrimaryKey("PK_Batches", x => x.Id);
        table.CheckConstraint("CK_Batches_Amount_Positive", "\"Amount\" > 0");
        table.ForeignKey(
            name: "FK_Batches_Products_ProductId",
            column: x => x.ProductId,
            principalTable: "Products",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    });
```
SQLite не перевіряє довжину `TEXT(n)`: межі довжин гарантує валідатор Api, а в схемі вони документують контракт.

### 2. Доказ збереження між запусками
Порожня база, `dotnet run --project src/Api`, POST і надходження, зупинка процесу, повторний запуск:
```
POST /api/products {"sku":"A-100","name":"Cement M400","unit":"bag","quantity":40}
HTTP/1.1 201 Created
Location: /api/products/99EF6908

POST /api/products/99EF6908/receipts {"amount":10}
{"id":"99EF6908","sku":"A-100","name":"Cement M400","unit":"bag","quantity":50}

POST /api/products {"sku":"a-100",...}
HTTP/1.1 409 Conflict  "detail":"Артикул A-100 уже використовує інший товар."

── зупинка Api, повторний запуск ──
GET /api/products?search=A-100
{"items":[{"id":"99EF6908","sku":"A-100","name":"Cement M400","unit":"bag","quantity":50}],"total":1}
GET /api/products/99EF6908/receipts
[{"id":20,"amount":40,"receivedAt":"2026-12-07T20:05:20.1255418+00:00"},{"id":21,"amount":10,"receivedAt":"2026-12-07T20:05:20.3398101+00:00"}]
```
Те саме автоматично перевіряє тест `Data_SurvivesApiRestart` (`tests/Api.Tests`).

### 3. Чому міграції, а не EnsureCreated
`EnsureCreated` створює схему лише в порожній базі й нічого не знає про версії: після зміни моделі він або нічого не зробить, або базу доведеться видалити разом із даними.
Міграція — клас із `Up` (перехід до нової версії) і `Down` (повернення), збережений у git; `__EFMigrationsHistory` пам'ятає, які з них уже застосовано,
тож `database update` докочує лише нові кроки й не чіпає дані. Схему однаково відтворює кожен розробник і сервер, а зміни схеми проходять рев'ю як код.
Тому в проєкті немає `EnsureCreated`: схему від початку створюють міграції (і в тестах теж — `Database.Migrate()`).

### 4. Як влаштовано сховище
* `EfCatalogStore` реалізує **незмінений** `ICatalogStore`: читання — `AsNoTracking()`, запис — `SaveChanges()`.
* `ProductRow → Product` — лише через `Product.Create` (і `ChangeStatus` для статусу): рядок, що порушує інваріант, доменом не стане.
  `BatchRow` у `Product` не потрапляє: це журнал зберігання, його читає окремий запит `db.Batches.Where(...).Select(...)`.
* `List()`: `OrderBy` виконує SQLite (LINQ to Entities), після `AsEnumerable()` мапінг у домен іде в пам'яті (LINQ to Objects).
* Повторний артикул: сервіс перевіряє його заздалегідь, а якщо два запити перевірили одночасно — `UNIQUE constraint failed` перехоплюється
  (`DbUpdateException` → `DomainException`) і клієнт отримує **409**, а не 500.
* `DbContext` — **Scoped**: окремий екземпляр на HTTP-запит, бо він не потокобезпечний. Сховище й `AsyncCatalogService` теж Scoped.
  Опції контексту будуються один раз (`optionsLifetime: Singleton`) — вже з остаточною конфігурацією.

### 5. Варіант «Склад»: журнал надходжень
Нові маршрути (маршрути тижня 10 не змінювалися):

| Метод | Шлях | Тіло | Коди |
|---|---|---|---|
| POST | `/api/products/{id}/receipts` | `{"amount": 10}` | 200 (товар із новим залишком), 400, 404, 409 |
| GET | `/api/products/{id}/receipts` | — | 200 `[{ id, amount, receivedAt }]`, 404 |

* POST товару з ненульовим залишком записує першу партію; надходження — наступні; **PUT партій не створює** (це коригування залишку).
* Надходження: `Product.RegisterArrival` перевіряє правила домену (кількість > 0, товар активний), а сховище однією транзакцією
  виконує `UPDATE ... SET Quantity = Quantity + n` і додає рядок у `Batches` — одночасні надходження не губляться.
* DELETE товару видаляє і його журнал (`ON DELETE CASCADE`).

### Додаткове завдання: асинхронний контракт
Методичка винесла «повний async-контракт із наскрізною заміною всіх викликів» у додаткове завдання. Зроблено так:
* `Core/Abstractions/IAsyncCatalogStore.cs` і `IStockReceiptStore.cs` — асинхронні контракти з `CancellationToken`. Синхронний `ICatalogStore` лишився без змін (ним працюють Cli і тести тижнів 5–10).
* `EfCatalogStore` реалізує всі три контракти справжніми async-викликами EF (`ToListAsync`, `SingleOrDefaultAsync`, `SaveChangesAsync`, `ExecuteDeleteAsync`, `ExecuteUpdateAsync`).
* `Core/Services/AsyncCatalogService.cs` — операції Api (`RegisterAsync`, `ReplaceAsync`, `DeleteAsync`, `ReceiveAsync`).
* Усі обробники маршрутів — `async`, кожен виклик бази через `await` з `CancellationToken` запиту: розірване з'єднання скасовує SQL-команду.

### Тести
* `tests/Infrastructure.Tests` (28 запусків): міграція на чистому файлі (таблиці, історія), модель не розійшлася з міграціями (`HasPendingModelChanges`),
  1:N з каскадом у моделі й у самій базі, `ResolveConnectionString`, CRUD через `ICatalogStore`, мапінг через `Product.Create`, `AsNoTracking`,
  409 замість `UNIQUE`, журнал партій, паралельні надходження, скасування.
* `tests/Api.Tests` (48): усі тести тижня 10 тепер ідуть через SQLite у тимчасовому файлі + збереження між запусками, паралельні POST з одним артикулом
  (один 201, решта 409), журнал надходжень, демонстраційні дані лише в порожню базу, Production без міграцій — 500 без тексту SQLite.
* `tests/Core.Tests` (52): додано `ArchitectureTests` — у Core немає пакетів і посилань на EF Core, ASP.NET, Infrastructure, Api.

### Самоперевірка
1. У `src/Core/Core.csproj` жодного пакета — `ArchitectureTests`.
2. `git status`: `Migrations/` — у списку змін, `app.db` — ні (`.gitignore`: `*.db`, `*.db-shm`, `*.db-wal`, `*.db-journal`).
3. Видалити `src/Api/data/app.db` → `database update` → схема відтворилася (перевірено й на чистій копії репозиторію після `dotnet restore`).
4. Дані живуть після перезапуску; `Product` відновлюється через `Product.Create` (`EfCatalogStore.ToDomain`).
5. Повторний артикул — 409 із поясненням, а не 500 з `UNIQUE`.
6. Маршрути тижня 10 не змінилися (тест `OpenApi_DescribesAllRoutesAndStatusCodes`), змінилася реєстрація в DI.

## Blazor-клієнт до Api: список, створення, редагування (лабораторна 12)
`src/Web` — Blazor Web App (`net10.0`), окремий процес, який працює з даними **лише через HTTP** до `src/Api`.
На Core, Infrastructure чи EF Core Web не посилається (тільки на спільні DTO `src/Contracts`), рядка підключення в нього немає.

```
Браузер ──SignalR (WebSocket /_blazor)──► Web :5090 ──HTTP + JSON──► Api :5080 ──EF Core──► SQLite (src/Api/data/app.db)
          (лише DOM і події)              (компоненти Razor,            (валідація, бізнес-правила,
                                           ProductsApiClient)            пошук/сортування/сторінки)
```

### Де виконується код (вибраний режим Blazor)
Режим **Interactive Server** для всього застосунку: `@rendermode` задано один раз у `Components/App.razor` (на `Routes` і `HeadOutlet`), тому сторінки його не повторюють.

| Що | Де виконується |
|---|---|
| Компоненти `.razor`, їхній `@code`, `EditForm` і DataAnnotations | у процесі **Web** на сервері (окремий «circuit» на кожну вкладку) |
| `ProductsApiClient` і `HttpClient` | у процесі **Web**: запит до Api йде server-to-server |
| Браузер | лише показує HTML і надсилає події (клік, введення) через SignalR; C#-коду в браузері немає |
| Перевірка даних, правила (унікальний артикул), пошук, сортування, сторінки, «мало на складі» | у процесі **Api** (Core + FluentValidation) |

Попередній рендер вимкнено (`new InteractiveServerRenderMode(prerender: false)`): інакше `OnInitializedAsync`/`OnParametersSetAsync`
виконувалися б двічі (статичний HTML, потім інтерактивне з'єднання) і кожна сторінка двічі ходила б в Api.
Чому не WebAssembly: тоді C# виконувався б у браузері, `HttpClient` робив би запити з браузера на інший origin (5090 → 5080) — і без CORS їх заблокував би браузер; більший перший завантаж.

### Запуск: два процеси
```powershell
dotnet run --project src/Api      # термінал 1: Now listening on: http://localhost:5080
dotnet run --project src/Web      # термінал 2: Now listening on: http://localhost:5090
```
Відкрити http://localhost:5090/products. Порти зафіксовано в `Properties/launchSettings.json` обох проєктів; явно — `--urls http://localhost:5080` / `--urls http://localhost:5090`.
Порядок запуску неважливий: якщо Api ще не працює, сторінка покаже «Api недоступний…» і кнопку «Спробувати ще».

| Процес | Порт | Що там |
|---|---|---|
| `src/Api` | 5080 | `/api/products…`, `/health`, `/scalar/v1` (Development) |
| `src/Web` | 5090 | `/products`, `/products/new`, `/products/{id}` |

### Ключі конфігурації
| Проєкт | Ключ | Значення за замовчуванням | Навіщо |
|---|---|---|---|
| Web | `Api:BaseUrl` | `http://localhost:5080` | адреса Api для `AddHttpClient<ProductsApiClient>`; без неї Web не стартує з поясненням |
| Web | `Api:TimeoutSeconds` | `10` | `HttpClient.Timeout`: Api завис — повідомлення, а не вічне «Завантаження…» |
| Web | `Ui:LowStockThreshold` | `5` | поріг, з яким сторінка питає `GET /api/products/low-stock` для підсвітки |
| Web | `Ui:PageSize` | `10` | записів на сторінці таблиці |
| Api | `Cors:WebOrigin` | `http://localhost:5090` | origin, якому Api дозволяє CORS-запити |

Адреса Api є лише в `src/Web/appsettings.json` — у `.razor`/`.cs` її немає (перевіряє `Web.Tests/ArchitectureTests`).
Перевизначення без зміни файлів: змінні середовища `Api__BaseUrl`, `Cors__WebOrigin` або аргументи `--Api:BaseUrl=http://localhost:5081`.

### CORS
У `src/Api/Program.cs` — політика `web` з origin із `Cors:WebOrigin` (`AllowAnyHeader`, `AllowAnyMethod`) і `app.UseCors("web")` **перед** `MapProducts()`.
Origin читається під час побудови `CorsOptions`, тобто з остаточної конфігурації (змінні середовища, аргументи, налаштування тестів).
**Для Interactive Server CORS не обов'язковий:** запит робить сервер Web, а не браузер, і браузер такого запиту взагалі не бачить.
Політика потрібна, якщо клієнт стане WebAssembly або Api викликатиме JavaScript з іншого origin. Перевірка (`curl.exe` у PowerShell):
```powershell
curl.exe -i -X OPTIONS http://localhost:5080/api/products -H "Origin: http://localhost:5090" -H "Access-Control-Request-Method: POST"
```
```
HTTP/1.1 204 No Content
Access-Control-Allow-Methods: POST
Access-Control-Allow-Origin: http://localhost:5090
```
Для чужого origin (`-H "Origin: http://evil.test"`) заголовка `Access-Control-Allow-Origin` немає — браузер такий запит заблокує.

### Сторінки і запити до Api
| Адреса Web | Компонент | Запити до Api | Що показує |
|---|---|---|---|
| `/products?search=&sort=&page=` | `Pages/Products.razor` | `GET /api/products?page&pageSize&search&sort`, `GET /api/products/low-stock?threshold=5`, `DELETE /api/products/{id}` | таблиця, «Завантаження…», «Записів ще немає.», помилка з «Спробувати ще», підсвітка «мало», сторінки |
| `/products/new` | `Pages/ProductEdit.razor` | `POST /api/products` | форма; 201 → повернення до списку з «Товар … збережено.» |
| `/products/{id}` | `Pages/ProductEdit.razor` | `GET /api/products/{id}`, `PUT /api/products/{id}` | форма з даними; 404 → «Товар з id … не знайдено» |

Код клієнта: `src/Web/Services/ProductsApiClient.cs` (типізований `HttpClient`, `System.Net.Http.Json`), моделі — `src/Web/Contracts` (`ProductModel`, `ApiResult`, `ValidationProblemResponse`, `ProductQuery`).
`ProductModel` має ті самі обмеження, що й серверний валідатор (артикул до 50 — як у Api; у прикладі методички 32, але тоді форма відхиляла б артикули, які Api приймає).

### Обробка помилок
| Ситуація | Що бачить користувач |
|---|---|
| Api не запущено (відмова з'єднання) | «Api недоступний. Перевірте, чи запущено src/Api.» (у Windows — через ~4 с: `localhost` пробує IPv6 і IPv4) |
| Api не відповів за `Api:TimeoutSeconds` | «Api не відповів за 10 с. …» |
| 400 (`ValidationProblem`) | «Дані не пройшли перевірку.» + список `Sku: …`, а кожне повідомлення ще й під своїм полем (`ValidationMessageStore`) |
| 404 (`/products/{id}` або товар видалили, поки його редагували) | «Товар з id «…» не знайдено (404)…» / «Товар не знайдено: можливо, його вже видалили.» |
| 409 (зайнятий артикул) | текст бізнес-правила з `detail`: «Артикул A-100 уже використовує інший товар.» |
| 500 та інші | «Сервер повернув 500.» (подробиць Api не віддає) |

Форма перевіряється двічі: `DataAnnotationsValidator` до запиту і FluentValidation в Api після нього. Щоб показати серверні помилки, на формі є перемикач
«Перевіряти форму до відправки» — вимкніть його, залиште артикул і одиницю порожніми, кількість `-1` і натисніть «Зберегти».

![Список товарів: сортування за кількістю, підсвітка залишку менше 5](docs/lab12-products.jpg)

![Помилки перевірки від Api (400) біля полів форми](docs/lab12-validation.jpg)

Лог Api (Development, `Microsoft.AspNetCore.Hosting.Diagnostics: Information`) під час роботи з Web:
```
Request finished HTTP/1.1 GET http://localhost:5080/api/products?page=1&pageSize=10&sort=quantity - 200 - application/json
Request finished HTTP/1.1 POST http://localhost:5080/api/products - 400 - application/problem+json
Request finished HTTP/1.1 POST http://localhost:5080/api/products - 409 - application/problem+json
Request finished HTTP/1.1 POST http://localhost:5080/api/products - 201 - application/json
Request finished HTTP/1.1 PUT http://localhost:5080/api/products/C681CBC3 - 200 - application/json
Request finished HTTP/1.1 DELETE http://localhost:5080/api/products/C681CBC3 - 204 -
Request finished HTTP/1.1 GET http://localhost:5080/api/products/NOPE - 404 - application/problem+json
```

### Додаткові завдання
1. **Видалення з підтвердженням без перезавантаження.** «Видалити» в рядку замінює кнопки на «Видалити A-100? [Так, видалити] [Скасувати]».
   Після `DELETE` (204) компонент сам перечитує поточну сторінку з Api — документ не перезавантажується; якщо сторінка спорожніла, перехід на попередню.
2. **Пошук і сортування на боці Api.** `GET /api/products?search=…&sort=…`: `sort` — `sku`, `name` або `quantity`, префікс `-` — за спаданням (`-quantity`);
   невідоме значення — 400 з ключем `sort`. Сортує `Core/Reports/ProductPage.From(..., sortBy, descending)` (`ProductSortField`), розбирає параметр
   `Api/Endpoints/ProductSortParser.cs`. Web лише передає параметри: клік на заголовок «Артикул/Назва/Кількість» (повторний — у зворотному порядку),
   форма пошуку. Стан списку — у query-рядку `/products?search=кабель&sort=-quantity&page=2`, тому його можна скопіювати, а «Назад» працює.
3. **Спільний проєкт `src/Contracts`** (`ProductDto`, `SaveProductRequest`, `PagedResponse<T>`, `ReceiveStockRequest`, `StockReceiptDto`, `ProductSortKeys`).
   Api і Web посилаються на нього; сам він — без посилань і пакетів. Перетворення з домену — розширення `ToContract()` в `Api/Endpoints/ContractMappings.cs`
   (назва не `ToDto`, бо в `Product` уже є свій `ToDto()` для формату файлу).

   | Плюси | Мінуси |
   |---|---|
   | одне визначення JSON-контракту: перейменування поля ламає збірку обох сторін, а не роботу в рантаймі | Api і Web зв'язані на рівні збірки: змінити контракт — перезібрати й викласти обидва |
   | менше дублювання, ключі сортування (`ProductSortKeys`) спільні | спокуса покласти туди логіку або посилання на Core — тоді клієнт потягне домен (стримує тест `ContractsProject_HasNoReferences`) |
   | контрактні тести (`ApiContractTests`) використовують ті самі типи | клієнт на іншій мові чи сторонній клієнт усе одно читає OpenAPI, а не цей проєкт |

   Модель форми (`Web/Contracts/ProductModel`) лишилася у Web: вона змінювана (`EditForm`), має DataAnnotations і поле `Id`, яких у контракті запиту немає.
4. **Скасування через `CancellationTokenSource`.** `Products.razor`: кожне завантаження створює новий CTS і скасовує попередній (швидкі кліки по
   сортуванню/сторінках не дають застарілій відповіді перезаписати новішу), `Dispose` скасовує поточний при виході зі сторінки. `ProductEdit.razor`
   скасовує завантаження при зміні `Id` і при виході. Токен іде в `HttpClient.SendAsync`; `OperationCanceledException` від скасування сторінка
   мовчки пропускає, а таймаут `HttpClient` перетворюється на зрозуміле повідомлення.

### Тести (`tests/Web.Tests`, 46 запусків)
* `ProductsApiClientTests` — запити, які формує клієнт (метод, адреса, query, camelCase-тіло без `id`), і переклад 200/201/400/404/409/500,
  відмови з'єднання, таймауту та скасування (на підставному `HttpMessageHandler`).
* `ProductsPageTests`, `ProductEditPageTests` (bUnit) — стани списку, підсвітка, сортування й пошук через Api, видалення з підтвердженням,
  скасування попереднього запиту; форма: DataAnnotations блокує запит, помилки 400 біля полів, 409, 404, POST/PUT.
* `ApiContractTests` — `ProductsApiClient` проти справжнього Api (`WebApplicationFactory`) і SQLite: створення → список → зміна → видалення,
  ключі помилок 400 = властивості `ProductModel`, 409, пошук/сортування/сторінки.
* `ArchitectureTests` — Web посилається лише на `Contracts`, немає `localhost` у `.razor`/`.cs`, `Contracts` без залежностей.
* Api: сортування (`Get_Sorts`, 400 на `sort=price`) і CORS (дозволений origin, чужий origin, origin із конфігурації); Core: `ProductPage_Sorts`.

### Самоперевірка
1. У `.razor`/`.cs` Web немає `localhost` — адреса лише в `appsettings.json` (тест `WebSources_DoNotContainLocalhostAddresses`).
2. `src/Web/Web.csproj` посилається тільки на `Contracts` (тести `WebProject_ReferencesOnlySharedContracts`, `WebAssembly_DoesNotReferenceInfrastructureCoreOrEf`).
3. Товар, створений у UI, видно в Scalar (`GET /api/products?search=…`) — це та сама база Api; і навпаки.
4. Без Api: «Api недоступний. Перевірте, чи запущено src/Api.» замість таблиці.
5. Після перезапуску Api дані на місці (SQLite з лабораторної 11), сторінка показує їх після «Оновити».

## Мультитаргетинг (Multi-targeting)
Проєкт налаштовано для збірки під кілька цільових фреймворків (TFM)[cite: 2]. Завдяки умовній компіляції (`#if NET10_0_OR_GREATER`), програма виводить різні дані залежно від версії[cite: 2]. 
Для запуску конкретної версії використовуйте прапорець `-f`:
* `dotnet run --project src/Cli -f net10.0`
* `dotnet run --project src/Cli -f net8.0`
Мультитаргетинг не вдався (залишено лише net10.0), оскільки в системі встановлено лише .NET SDK 10, а targeting pack для net8.0 недоступний.

## Аналіз режимів публікації
Різниця між базовими режимами[cite: 2]:
* **Framework-dependent**: містить лише код застосунку, займає мінімум місця, але вимагає встановленого .NET Runtime[cite: 2].
* **Self-contained**: включає середовище виконання .NET, працює автономно на будь-якій машині з відповідною ОС, але має великий розмір[cite: 2].

| RID | Режим | Розмір | Примітки |
|---|---|---|---|
| win-x64 | framework-dependent | ~0.2 МБ | Потрібен runtime (.NET 10)[cite: 2] |
| win-x64 | self-contained | 76.7 МБ | Автономний, runtime не потрібен[cite: 2] |
| win-x64 | single-file | 70.1 МБ | Усі залежності об'єднані в один файл[cite: 2] |
| win-x64 | trimmed | 19.1 МБ | Видалено весь невикористаний системний код[cite: 2] |

**Небезпека Trimming:** Параметр `PublishTrimmed=true` суттєво зменшує розмір публікації, але він небезпечний для коду, який використовує рефлексію[cite: 2]. Компілятор не здатний передбачити, які саме типи чи методи викликатимуться динамічно, тому може видалити критично важливі компоненти[cite: 2].

## Середовище
.NET SDK 10.0, Windows 10 x64[cite: 1, 3]
