using System.Text;
using Core;
using Core.Domain;
using Core.Abstractions;
using Core.Storage;
using Core.Services;
using Core.Events;
using Cli.Notifications;
using Core.Reports;
using Core.Import;
using Microsoft.EntityFrameworkCore;

Console.OutputEncoding = Encoding.UTF8;

Cli.Configuration.RuntimeConfiguration runtime;

try
{
    runtime = Cli.Configuration.RuntimeConfiguration.Load(args);
}
catch (Exception ex) when (
    ex is ArgumentException or
    IOException or
    System.Text.Json.JsonException)
{
    Console.Error.WriteLine(
        $"Некоректна конфігурація: {ex.Message}"
    );

    Environment.ExitCode = 2;
    return;
}

Console.WriteLine($"Профіль: {runtime.Options.EnvironmentName}");
Console.WriteLine($"Логування: {runtime.Options.Logging.MinimumLevel}");
Console.WriteLine($"Валюта: {runtime.Options.Orders.Currency}");
Console.WriteLine($"Файл даних: {runtime.DataFilePath}");

Console.WriteLine(
    runtime.ApiKey is null
        ? "ApiKey: не заданий"
        : $"ApiKey: присутній, довжина {runtime.ApiKey.Length}"
);

if (await Cli.Lab09Commands.TryHandleAsync(args, runtime))
    return;

string? reportCommand = args.FirstOrDefault(
    a => !a.StartsWith("--", StringComparison.Ordinal)
);

//++3
if (args.Length > 0 && args[0] == "import-json")
{
    var jsonPath = args.Length > 1
        ? args[1]
        : Path.Combine(AppContext.BaseDirectory, "data", "orders.json");

    var dbPath = args.Length > 2
        ? args[2]
        : Path.GetFullPath(Path.Combine("src", "Api", "data", "app.db"));

    if (!File.Exists(jsonPath))
    {
        Console.WriteLine($"JSON-файл не знайдено: {jsonPath}");
        return;
    }

    Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
    var options = new DbContextOptionsBuilder<Infrastructure.Persistence.AppDbContext>()
        .UseSqlite($"Data Source={dbPath}")
        .Options;

    await using var db = new Infrastructure.Persistence.AppDbContext(options);
    await db.Database.MigrateAsync();

    var jsonStore = new FileOrderStore(jsonPath);
    var efStore = new Infrastructure.EfOrderStore(db);

    var imported = 0;
    var skipped = 0;
    foreach (var item in await jsonStore.ListAsync())
    {
        if (await efStore.GetByIdAsync(item.Id) is not null)
        {
            skipped++;
            continue;
        }

        await efStore.AddAsync(item);
        imported++;
    }

    Console.WriteLine($"Імпорт завершено. Додано: {imported}, пропущено дублікатів: {skipped}.");
    return;
}

if (reportCommand is not null &&
    reportCommand.StartsWith("report-", StringComparison.Ordinal))
{
    bool reportUseFile = args.Contains("--file");

    string reportDataPath = runtime.JsonStorePath;

    IAsyncOrderStore reportStore = reportUseFile
        ? new FileOrderStore(reportDataPath)
        : new InMemoryOrderStore(SampleData.Orders());

    var items = await reportStore.ListAsync();

    Console.WriteLine($"Сховище: {reportStore.GetType().Name}");
    Console.WriteLine($"Замовлень: {items.Count}");
    Console.WriteLine();

    switch (reportCommand)
    {
        case "report-top":
            {
                Console.WriteLine("ТОП-5 клієнтів за сумою:");

                var result = ReportService.TopCustomers(items, 5);

                foreach (var row in result)
                {
                    Console.WriteLine(
                        $"{row.Customer,-22} " +
                        $"замовлень: {row.OrdersCount,2} | " +
                        $"сума: {row.TotalAmount,10:F2}"
                    );
                }

                break;
            }

        case "report-high":
            {
                const decimal threshold = 2000m;

                Console.WriteLine(
                    $"Замовлення дорожче {threshold:F2}:"
                );

                var result = ReportService.ExpensiveOrders(
                    items,
                    threshold
                );

                foreach (var row in result)
                {
                    Console.WriteLine(
                        $"{row.Id,-12} " +
                        $"{row.Customer,-22} " +
                        $"{row.Total,10:F2} | " +
                        $"Підтверджено: {row.IsConfirmed}"
                    );
                }

                Console.WriteLine(
                    $"Знайдено: {result.Count}"
                );

                Console.WriteLine(
                    "Порожнє джерело: " +
                    ReportService.ExpensiveOrders(
                        Array.Empty<Order>(),
                        threshold
                    ).Count
                );

                break;
            }

        case "report-groups":
            {
                Console.WriteLine("Групування за статусом:");

                var result = ReportService.ByStatus(items);

                foreach (var group in result)
                {
                    Console.WriteLine(
                        $"{group.Status,-20} " +
                        $"замовлень: {group.OrdersCount,3} | " +
                        $"сума: {group.TotalAmount,10:F2}"
                    );
                }

                break;
            }

        case "report-sum":
            {
                var totals = ReportService.Totals(items);

                Console.WriteLine("Загальна статистика:");
                Console.WriteLine($"Замовлень: {totals.OrdersCount}");
                Console.WriteLine($"Загальна сума: {totals.TotalAmount:F2}");
                Console.WriteLine($"Середній чек: {totals.AverageAmount:F2}");
                Console.WriteLine($"Максимальне замовлення: {totals.MaxAmount:F2}");

                var empty = ReportService.Totals(
                    Array.Empty<Order>()
                );

                Console.WriteLine(
                    $"Порожнє джерело: " +
                    $"кількість={empty.OrdersCount}, " +
                    $"середнє={empty.AverageAmount:F2}, " +
                    $"максимум={empty.MaxAmount:F2}"
                );

                break;
            }

        case "report-deferred":
            {
                var demo = ReportService.DeferredDemo(items);

                Console.WriteLine("Демонстрація відкладеного виконання:");
                Console.WriteLine($"До додавання: {demo.Before}");
                Console.WriteLine($"Після додавання: {demo.After}");
                Console.WriteLine(
                    $"Знімок після Clear: {demo.SnapshotAfterClear}"
                );
                Console.WriteLine(
                    $"Запит після Clear: {demo.QueryAfterClear}"
                );

                break;
            }

        case "report-join":
            {
                Console.WriteLine("GroupJoin: клієнти та їхні замовлення");

                var customers = new[]
                {
                "Геральт з Рівії",
                "Лютик",
                "Йеннефер",
                "Клієнт 4",
                "Клієнт без замовлень"
            };

                var result = ReportService.CustomersWithOrders(
                    customers,
                    items
                );

                foreach (var row in result)
                {
                    Console.WriteLine(
                        $"{row.Customer,-24} | " +
                        $"замовлень: {row.OrdersCount,3} | " +
                        $"сума: {row.TotalAmount,10:F2}"
                    );
                }

                break;
            }

        case "report-top-orders":
            {
                Console.WriteLine("ТОП-5 замовлень за сумою:");

                var result = ReportService.TopOrders(items, 5);

                foreach (var row in result)
                {
                    Console.WriteLine(
                        $"{row.Id,-12} | " +
                        $"{row.Customer,-22} | " +
                        $"{row.Total,10:F2}"
                    );
                }

                break;
            }

        case "report-query":
            {
                Console.WriteLine("LINQ Query Syntax:");

                var result = ReportService.ByStatusQuerySyntax(items);

                foreach (var row in result)
                {
                    Console.WriteLine(
                        $"{row.Status,-20} | " +
                        $"замовлень: {row.OrdersCount,3} | " +
                        $"сума: {row.TotalAmount,10:F2}"
                    );
                }

                var methodResult = ReportService.ByStatus(items);

                Console.WriteLine(
                    "Результати збігаються: " +
                    result.SequenceEqual(methodResult)
                );

                break;
            }

        case "report-bench":
            {
                Console.WriteLine("Порівняння LINQ на 100 000 записів:");

                var result = ReportBenchmarks.Compare(100_000);

                Console.WriteLine($"Кількість: {result.Records}");
                Console.WriteLine($"Контрольна сума: {result.Sum:F2}");

                Console.WriteLine(
                    $"Без проміжного ToList: " +
                    $"{result.WithoutListMs:F3} мс"
                );

                Console.WriteLine(
                    $"Із проміжним ToList: " +
                    $"{result.WithListMs:F3} мс"
                );

                break;
            }

        default:
            Console.WriteLine(
                "Доступні команди: report-top | report-high | " +
                "report-groups | report-sum | report-deferred"
            );
            break;
    }

    return;
}

if (args.Contains("--import-stream"))
{
    int streamIndex = Array.IndexOf(args, "--import-stream");

    string streamPath =
        streamIndex + 1 < args.Length &&
        !args[streamIndex + 1].StartsWith("--")
            ? args[streamIndex + 1]
            : Path.Combine(
                Directory.GetCurrentDirectory(),
                "data",
                "order-lines-lab08.json"
            );

    string streamStorePath = runtime.JsonStorePath;

    int ReadNumber(string option, int fallback)
    {
        int index = Array.IndexOf(args, option);

        if (index < 0)
            return fallback;

        if (index + 1 >= args.Length ||
            !int.TryParse(args[index + 1], out int value) ||
            value < 0)
        {
            throw new ArgumentException(
                $"Некоректне значення {option}."
            );
        }

        return value;
    }

    int expectedCount = ReadNumber("--expected", 2);
    int timeoutMs = ReadNumber("--timeout-ms", 0);
    int delayMs = ReadNumber("--delay-ms", 0);

    if (expectedCount == 0)
    {
        Console.WriteLine("Кількість записів має бути більшою за 0.");
        return;
    }

    IAsyncOrderStore streamStore = args.Contains("--file")
        ? new FileOrderStore(streamStorePath)
        : new InMemoryOrderStore(SampleData.Orders());

    var streamService = new OrderService(streamStore);
    var streamImporter = new JsonStreamingOrderLineImporter(delayMs);
    var streamProgress = new ConsoleImportProgress();

    using var userCts = new CancellationTokenSource();
    using var timeoutCts = new CancellationTokenSource();

    using var linkedCts =
        CancellationTokenSource.CreateLinkedTokenSource(
            userCts.Token,
            timeoutCts.Token
        );

    ConsoleCancelEventHandler streamCancelHandler = (_, e) =>
    {
        e.Cancel = true;
        userCts.Cancel();
    };

    Console.CancelKeyPress += streamCancelHandler;

    try
    {
        if (timeoutMs > 0)
            timeoutCts.CancelAfter(timeoutMs);

        int added = await streamService.ImportStreamingAsync(
            streamImporter,
            streamPath,
            expectedCount,
            streamProgress,
            linkedCts.Token
        );

        Console.WriteLine($"Імпортовано записів: {added}");
    }
    catch (OperationCanceledException)
        when (timeoutCts.IsCancellationRequested &&
              !userCts.IsCancellationRequested)
    {
        Console.WriteLine("Імпорт скасовано через тайм-аут.");
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine("Імпорт скасовано.");
    }
    catch (Core.DomainException ex)
    {
        Console.WriteLine($"Дані відхилено: {ex.Message}");
    }
    catch (FileNotFoundException)
    {
        Console.WriteLine($"Файл не знайдено: {streamPath}");
    }
    catch (System.Text.Json.JsonException ex)
    {
        Console.WriteLine($"Помилка JSON: {ex.Message}");
    }
    catch (IOException ex)
    {
        Console.WriteLine($"Помилка читання: {ex.Message}");
    }
    finally
    {
        Console.CancelKeyPress -= streamCancelHandler;
    }

    return;
}

if (args.Contains("--import"))
{
    int importIndex = Array.IndexOf(args, "--import");

    string importPath =
        importIndex + 1 < args.Length &&
        !args[importIndex + 1].StartsWith("--")
            ? args[importIndex + 1]
            : Path.Combine(
                Directory.GetCurrentDirectory(),
                "data",
                "order-lines-lab08.json"
            );

    bool importUseFile = args.Contains("--file");

    string storePath = Path.Combine(
        AppContext.BaseDirectory,
        "data",
        "orders.json"
    );

    IAsyncOrderStore importStore = importUseFile
        ? new FileOrderStore(storePath)
        : new InMemoryOrderStore(SampleData.Orders());

    var importService = new OrderService(importStore);

    using var cts = new CancellationTokenSource();

    ConsoleCancelEventHandler cancelHandler = (_, e) =>
    {
        e.Cancel = true;
        cts.Cancel();
    };

    Console.CancelKeyPress += cancelHandler;

    try
    {
        var importer = new JsonOrderLineImporter();

        int added = await importService.ImportAsync(
            importer,
            importPath,
            cts.Token
        );

        Console.WriteLine($"Імпортовано записів: {added}");

        int repeated = await importService.ImportAsync(
            importer,
            importPath,
            cts.Token
        );

        Console.WriteLine(
            $"Повторний імпорт: {repeated} нових записів"
        );
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine("Імпорт скасовано.");
    }
    catch (Core.DomainException ex)
    {
        Console.WriteLine($"Дані відхилено: {ex.Message}");
    }
    catch (FileNotFoundException)
    {
        Console.WriteLine($"Файл не знайдено: {importPath}");
    }
    catch (System.Text.Json.JsonException ex)
    {
        Console.WriteLine($"Помилка формату JSON: {ex.Message}");
    }
    finally
    {
        Console.CancelKeyPress -= cancelHandler;
    }

    return;
}

Console.WriteLine("Сценарій 1: успіх");

Order order = Order.Create("O-001", "Відьмак", "Каер Морген", "Терміново");
order.AddLine("P-01", "Срібний меч", 1500.00m, 1);
order.AddLine("P-02", "Еліксир Ластівка", 50.50m, 5);

Console.WriteLine(order);
order.Confirm();
Console.WriteLine(order);
Console.WriteLine();

Console.WriteLine("Сценарій 2: порушення інваріантів");

TryDo("Додавання до підтвердженого",
    () => order.AddLine("P-03", "Зілля", 20m, 1));

TryDo("Порожній ID замовлення",
    () => Order.Create("", "Лютік", "Оксенфурт"));

Order newOrder = Order.Create("O-002", "Геральт", "Новіград");

TryDo("Від'ємна ціна в рядку",
    () => newOrder.AddLine("P-04", "Обладунки", -100m, 1));

TryDo("Підтвердження порожнього замовлення",
    () => newOrder.Confirm());

Console.WriteLine(newOrder);

bool useFile = args.Contains("--file");

string dataPath = runtime.JsonStorePath;

// DI manuale
IAsyncOrderStore store = useFile
    ? new FileOrderStore(dataPath)
    : new InMemoryOrderStore(SampleData.Orders());

//+1
string notificationPath = Path.Combine(
    AppContext.BaseDirectory,
    "logs",
    "notifications.log"
);

INotificationSink? notificationSink = null;

if (args.Contains("--notify-console"))
{
    notificationSink = new ConsoleSink();
}
else if (args.Contains("--notify-file"))
{
    notificationSink = new FileSink(notificationPath);
}

var service = new OrderService(store, notificationSink);

Console.WriteLine($"Сховище: {store.GetType().Name}");
Console.WriteLine($"Початкова кількість: {(await service.AllAsync()).Count}");

var created = await service.CreateOrderAsync(
    Guid.NewGuid().ToString("N")[..8],
    "Arthas",
    "lviv"
);

await service.AddLineAsync(created.Id, "Tesla Model 3", 18000m, 1);

await service.ConfirmAsync(created.Id);

var found = await service.FindAsync(created.Id);

if (found != null)
{
    Console.WriteLine("\nЗнайдене замовлення:");
    Console.WriteLine(found);

    foreach (var line in found.Lines)
    {
        Console.WriteLine(
            $"{line.Name} | {line.Price} грн | {line.Quantity} шт."
        );
    }
}

Console.WriteLine("\nСписок усіх замовлень:");

foreach (var item in await service.AllAsync())
{
    Console.WriteLine(item);
}

await TryDoAsync("Неіснуючий ID",
    () => service.ConfirmAsync("UNKNOWN-ID"));

string logPath = Path.Combine(
    AppContext.BaseDirectory,
    "logs",
    "app.log"
);

Directory.CreateDirectory(
    Path.GetDirectoryName(logPath)!
);

void OnOrderChanged(object? sender, OrderChangedEventArgs e)
{
    string line =
        $"{e.At:HH:mm:ss} {e.Kind,-15} " +
        $"{e.OrderId} | Позицій: {e.LinesCount} | " +
        $"Сума: {e.Total:0.00}";

    Console.WriteLine(line);

    File.AppendAllText(
        logPath,
        line + Environment.NewLine
    );
}

service.Changed += OnOrderChanged;

int changes = 0;

service.Changed += (_, _) => changes++;

var created6 = await service.CreateOrderAsync(
    "L6-" + Guid.NewGuid().ToString("N")[..8],
    "Цірі",
    "Каер Морхен"
);

await service.AddLineAsync(
    created6.Id,
    "Срібний меч",
    1500m,
    1
);

//+
await service.ConfirmAsync(created6.Id);

Console.WriteLine($"Подій отримано: {changes}");

await TryDoAsync(
    "Неіснуючий ID",
    () => service.ConfirmAsync("UNKNOWN-ID")
);

Console.WriteLine($"Подій після помилки: {changes}");

service.Changed -= OnOrderChanged;

Console.WriteLine("\nПісля відписки:");

var afterUnsubscribe = await service.CreateOrderAsync(
    "L6-" + Guid.NewGuid().ToString("N")[..8],
    "Лютик",
    "Оксенфурт"
);

Console.WriteLine(
    $"Створено замовлення: {afterUnsubscribe.Id}"
);

Console.WriteLine($"Подій отримано: {changes}");

Console.WriteLine("\nЗамовлення із сумою менше 1000:");

var filteredOrders = await service.FindAllAsync(
    o => o.Total < 1000m
);

foreach (var item in filteredOrders)
{
    Console.WriteLine(item);
}

//+2
string csvPath = Path.Combine(
    AppContext.BaseDirectory,
    "data",
    "orders-lab06.csv"
);

Directory.CreateDirectory(
    Path.GetDirectoryName(csvPath)!
);

File.WriteAllLines(csvPath, new[]
{
    "id;customer;address;price;comment",
    "O-601;Цірі;Каер Морхен;1500.00;Терміново",
    "O-602;;Новіград;100.00;Без імені",
    "O-603;Лютик;Оксенфурт;-50.00;Некоректна ціна"
});

var importResult = Core.Import.OrderCsvImporter.Load(
    csvPath,
    message => Console.WriteLine($"Пропущено: {message}")
);

Console.WriteLine(
    $"Успішно імпортовано: {importResult.Items.Count}"
);

Console.WriteLine(
    $"Помилок імпорту: {importResult.Errors.Count}"
);

static void TryDo(string title, Action action)
{
    try
    {
        action();
        Console.WriteLine(
            $" {title}: виняток НЕ спрацював — інваріант відсутній!"
        );
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $" {title}: {ex.GetType().Name} - {ex.Message}"
        );
    }
}

static async Task TryDoAsync(string title, Func<Task> action)
{
    try
    {
        await action();
        Console.WriteLine(
            $" {title}: виняток НЕ спрацював — інваріант відсутній!"
        );
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $" {title}: {ex.GetType().Name} - {ex.Message}"
        );
    }
}
