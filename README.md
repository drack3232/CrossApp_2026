# CrossApp_2026

This project models a delivery service where a Customer can create an Order consisting of various Products.

The system uses OrderLine entries to manage order items, process orders, and calculate the total amount.

**Domain:** Order Management  
**Entities:** Customer, Product, Order, OrderLine  
**Purpose:** Processing delivery orders and calculating total amounts.

## Environment

- .NET SDK 10.0
- Arch Linux x64
- C#

## Архітектура

Залежності спрямовані всередину: зовнішні шари знають про внутрішні, але не навпаки.

```text
Core            нічого з наших проєктів і жодного NuGet-пакета не використовує
Infrastructure  -> Core                 (EF Core + SQLite, файли JSON/CSV, імпортери)
Api             -> Core, Infrastructure (Minimal API, DTO, мапінг, ProblemDetails, DI)
Cli             -> Core, Infrastructure (читає ту саму БД і ті самі файли)
Web             -> лише HTTP-контракт Api (/api/v1/orders), жодного ProjectReference

Core.Tests           -> Core
Infrastructure.Tests -> Infrastructure (-> Core)
Api.Tests            -> Api
Web.Tests            -> Web
```

```text
            Web ──HTTP──> Api ──┐
                                ├──> Infrastructure ──> Core
                          Cli ──┘                        ^
                           └─────────────────────────────┘
```

| Шар | Що тут лежить | Чого тут бути не може |
|---|---|---|
| `src/Core` | `Order`, `OrderLine`, інваріанти, `DomainException`, інтерфейси сховищ та імпорту (`IAsyncOrderStore`, `IOrderDataFormat`, `IStreamingOrderLineImporter`), `OrderService`, звіти | EF Core, ASP.NET, SQLite, файли JSON/CSV, DTO для HTTP |
| `src/Infrastructure` | `AppDbContext`, міграції, `EfOrderStore`, `FileOrderStore`, `Json/CsvOrderDataFormat`, імпортери, `AddInfrastructure(...)` | HTTP, Blazor, бізнес-правила |
| `src/Api` | ендпоінти, `OrderResponse` / `SaveOrderRequest`, `OrderMapping`, `ApiExceptionHandler`, `ApiProblems`, валідатори | SQL, `DbContext`, бізнес-правила |
| `src/Cli` | консольні режими лаб 1–9 | власне налаштування EF Core |
| `src/Web` | Blazor-клієнт, `OrdersApiClient` | будь-які `ProjectReference` |

**Інверсія залежностей.** Інтерфейс `IAsyncOrderStore` оголошено в `Core`, реалізація `EfOrderStore` лежить в `Infrastructure`, а склеює їх `AddInfrastructure(...)` (виклик у `src/Api/Program.cs`):

```csharp
services.AddScoped<IAsyncOrderStore, EfOrderStore>();
```

`Core` працює з інтерфейсом і не знає, що за ним SQLite. Заміна бази змінює лише `Infrastructure` і рядок підключення.

**Перевірка фактичних посилань** (а не назв папок):

```bash
dotnet list src/Core/Core.csproj reference   # There are no Project to Project references
dotnet list src/Core/Core.csproj package     # No packages were found
```

Це перевіряє й тест `tests/Core.Tests/ArchitectureTests.cs`: він падає, якщо збірка `Core` почне посилатися на EF Core, ASP.NET, Infrastructure, Api, Web або Cli.

### Domain Invariants (Business Rules)

1. **Order ID and Customer name cannot be empty or whitespace.**
   - Method: `Order.Create`
   - Throws: `ArgumentException`

2. **Product price cannot be negative.**
   - Method: `OrderLine.Create`
   - Throws: `ArgumentOutOfRangeException`

3. **Product quantity must be greater than zero.**
   - Method: `OrderLine.Create`
   - Throws: `ArgumentOutOfRangeException`

4. **Cannot confirm an empty order.**
   - Method: `Order.Confirm`
   - Throws: `DomainException`

5. **Cannot add new lines to a confirmed order.**
   - Method: `Order.AddLine`
   - Throws: `DomainException`

The order total is calculated in `Order.Total` (Core). Api returns the ready sum, Web does not recalculate it.

### Implemented Components

- **IAsyncOrderStore** (Core) - storage interface with List, GetById, Add, Update, and Remove methods.
- **InMemoryOrderStore** - stores orders in memory using Dictionary.
- **FileOrderStore** (`src/Infrastructure/Files`) - stores orders in a JSON file.
- **EfOrderStore** (`src/Infrastructure`) - stores orders in SQLite through EF Core.
- **OrderService** - provides CreateOrder, AddLine, and Confirm operations.

### Dependency Injection

Manual Dependency Injection is implemented in `src/Cli/Program.cs`.

The storage implementation is selected using the `--file` argument and passed to `OrderService` through its constructor.

```text
Cli
 └── OrderService
      └── IAsyncOrderStore
           ├── InMemoryOrderStore
           └── FileOrderStore
```

No DI container is used in Cli. Api uses the built-in ASP.NET Core container (`AddInfrastructure`).

### Storage Behavior

- **InMemory:** Changes are lost after the application exits.
- **File:** Orders are saved to `data/orders.json` in the CLI output directory and restored on subsequent runs.
- Each order is stored together with its lines and confirmation status.

### Lab 7 — Optional Tasks

1. GroupJoin combines customers and orders into CustomerOrdersSummary.
   Customers without orders are included with zero totals.

2. Custom TopBy<T> LINQ extension sorts data by a decimal
   value and a secondary string key.
   It is used in TopCustomers and TopOrders.

3. Query syntax uses from, group, into and select.
   ByStatusQuerySyntax produces the same results as ByStatus.
   Method syntax is convenient for combining many operators,
   while query syntax makes grouping easier to read.

4. Stopwatch compares LINQ processing of 100,000 generated
   orders with and without an intermediate ToList().
   Both queries calculate the same sum.
   Intermediate materialization creates an additional list
   and may increase memory usage and execution time.

Commands:
- report-join
- report-top-orders
- report-query
- report-bench

### Lab 7 — LINQ Query Syntax

Implemented two versions of the order status grouping report in `ReportService.cs`:

- **Method Syntax (`ByStatus`)** — uses `GroupBy()`, `Select()`, `OrderBy()` and `ToList()`.
- **Query Syntax (`ByStatusQuerySyntax`)** — uses `from`, `group`, `into` and `select`.

Both methods group orders by confirmation status and calculate the number of orders and their total amount for each group.

**Readability comparison:**

Method Syntax is more convenient for building chains of LINQ operations and is generally more compact.

Query Syntax resembles SQL and makes grouping operations easier to understand, especially when using `group ... into`.

Both approaches produce the same results.

**Verification command:**

`dotnet run --project src/Cli -- report-query`

**Expected result:**

`Результати збігаються: True`

The comparison is performed using `SequenceEqual()`, which checks whether both reports contain equal elements in the same order.

## Run

### Build

```bash
dotnet build
```

### In-Memory Storage

```bash
dotnet run --project src/Cli
```

### File Storage (JSON)

```bash
dotnet run --project src/Cli -- --file
```

The `orders.json` file is created automatically when running in file mode.

## Error Handling

Invalid operations are handled using exceptions.

The CLI demonstrates error handling for domain invariant violations and operations involving non-existent orders.

## Lab 10 — Minimal API

```bash
dotnet run --project src/Api --urls http://localhost:5080
```

Scalar UI: http://localhost:5080/scalar/v1

OpenAPI Spec: http://localhost:5080/openapi/v1.json

### Example curl verification

```bash
# Create an order (201 Created + Location header)
curl -i -X POST http://localhost:5080/api/v1/orders \
  -H "Content-Type: application/json" \
  -d '{"customer":"Геральт з Рівії","address":"Каер Морхен","isConfirmed":true,"lines":[{"productId":"P-01","name":"Срібний меч","price":1500,"quantity":1}]}'

# Paginated search (200 OK)
curl -i -G http://localhost:5080/api/v1/orders \
  --data-urlencode "page=1" \
  --data-urlencode "pageSize=10" \
  --data-urlencode "search=Геральт"

# Validation error (400 Bad Request)
curl -i -X POST http://localhost:5080/api/v1/orders \
  -H "Content-Type: application/json" \
  -d '{"customer":"","address":"","lines":[]}'

# Domain rule violation on confirmed order (409 Conflict)
curl -i -X POST http://localhost:5080/api/v1/orders/<ORDER_ID>/lines \
  -H "Content-Type: application/json" \
  -d '{"productId":"P-02","name":"Зілля Ластівка","price":200,"quantity":1}'
```

## Lab 12 — Blazor client (`src/Web`)

`src/Web` is the second client of the same Api (after `curl`/Scalar). It shows and changes orders **only through the HTTP contract** `/api/v1/orders`.
Web has no reference to `Infrastructure` (no project references at all) and no connection string; SQLite and business rules stay in Api + Core.

### Render mode: Interactive Server

Created with:

```bash
dotnet new blazor -n Web -o src/Web -f net10.0 --interactivity Server --all-interactive
dotnet sln add src/Web/Web.csproj
```

- `--all-interactive` sets the mode globally in `Components/App.razor`: `<Routes @rendermode="InteractiveServer" />`, so every routed page is interactive without a per-page directive.
- **Where the C# code runs:** on the Web server process (port 5090). The browser downloads only `blazor.web.js` and keeps a SignalR (WebSocket) connection; clicks go to the server, UI diffs come back.
- `OrdersApiClient` (typed `HttpClient`) therefore calls Api **server-to-server** (5090 → 5080). The browser never talks to Api directly.

### Configuration keys

| Project | Key | Default | Meaning |
|---|---|---|---|
| Web | `Api:BaseUrl` | `http://localhost:5080` | Api base address for `AddHttpClient<OrdersApiClient>` (env: `Api__BaseUrl`) |
| Api | `Cors:WebOrigin` | `http://localhost:5090` | The only browser origin allowed by the `web` CORS policy (env: `Cors__WebOrigin`) |
| Api | `ConnectionStrings:AppDb` | `Data Source=data/app.db` | SQLite database (only Api knows it) |

There are no `localhost` literals in `.razor`/`.cs` files of Web.

### CORS

Api registers `AddCors(... WithOrigins(Cors:WebOrigin) ...)` and calls `app.UseCors("web")` **before** `MapOrders()`.
In Interactive Server mode CORS is not involved (the request is made by the Web server, CORS is a browser mechanism). The policy is needed when the same Api is called from a browser with another origin — Blazor WebAssembly or a JS front end; without it the browser blocks reading the response ("blocked by CORS policy"). Scalar works without CORS because it is served by Api itself (same origin). CORS is not a security layer: it does not replace authentication, authorization or input validation.

### Run (two terminals)

```bash
# Terminal 1 — Api (SQLite, Scalar: http://localhost:5080/scalar/v1)
dotnet run --project src/Api --urls http://localhost:5080

# Terminal 2 — Web
dotnet run --project src/Web --urls http://localhost:5090

# Check the contract before the UI
curl -s http://localhost:5080/api/v1/orders
```

Open http://localhost:5090/orders.

### Pages

| Page | UI route | Api call | Response codes |
|---|---|---|---|
| Order list (+ search, paging) | `/orders` | `GET /api/v1/orders?page=&pageSize=&search=` | 200 |
| New order | `/orders/new` | `POST /api/v1/orders` | 201, 400 |
| Edit order | `/orders/{id}` | `GET /api/v1/orders/{id}`, `PUT /api/v1/orders/{id}` | 200, 404, 400 |
| Delete (with confirmation) | `/orders` | `DELETE /api/v1/orders/{id}` | 204, 404 |

- List: loading state, "Записів ще немає." for an empty collection, sum and creation date of each order, confirmed/draft badge; search and paging are done by Api (query parameters), not filtered in the UI.
- Form: `EditForm` + `DataAnnotationsValidator` with nested validation of order lines (.NET 10 `AddValidation()` + `[ValidatableType]`); lines can be added/removed dynamically.
- Server errors: 400 `ProblemDetails` with `errors` → messages next to the fields (including `Lines[i].Name`) + summary; 409 `DomainException` → general message from `detail`; 404 → "not found" with `detail`; Api stopped → "Api недоступний. Перевірте, чи запущено src/Api."
- The "Клієнтська валідація" switch on the form turns client validation off to demonstrate that Api validates independently.

## Lab 13 — Рефакторинг за шарами, контракти API, .editorconfig

Нової функціональності немає: змінилися структура, формат помилок і стиль коду. Схема шарів — у розділі «Архітектура» вище.

### Що перенесено

| Було | Стало | Чому |
|---|---|---|
| `Core/Storage/FileOrderStore`, `Json/CsvOrderDataFormat` | `Infrastructure/Files` | робота з файлами — це технологія, а не домен |
| `Core/Import/*` (JSON-імпортери, CSV-парсер) | `Infrastructure/Import` | читають файли, `System.Text.Json` |
| `Core/Dto/OrderDto`, `Order.ToDto/FromDto` | `Api/Contracts/OrderResponse` + `OrderMapping` | DTO — контракт для клієнтів, а не частина домену |
| `OrderDto` у файловому сховищі й CSV-імпортері | `internal` записи `FileOrderRecord`, `OrderCsvRecord` | формат файлу — деталь адаптера |
| `Api/Infrastructure/DomainExceptionHandler` | `Api/Errors/ApiExceptionHandler` | один обробник для 400/409 у форматі ProblemDetails |
| EF-код у `Cli/Program.cs` | `InfrastructureSetup.OpenSqlite` | Cli більше не налаштовує EF Core сам |
| `EfOrderStoreTests`, `FileStorageTests`, `JsonStreamingOrderLineImporterTests` | `tests/Infrastructure.Tests` | тести інфраструктури не лежать у тестах домену |

Видалено як мертвий код: `Core/EnvironmentInfo.cs`, `Core/Dto/OrderDto.cs`, `Core/Dto/CustomerDto.cs`, закоментовані рядки й маркери `//+` у `Cli`.

### Контракти API

- Маршрути версіоновані: `/api/v1/orders` (несумісні зміни JSON підуть у `/api/v2/...`, v1 лишається для старих клієнтів).
- JSON — camelCase, заданий явно: `ConfigureHttpJsonOptions(... PropertyNamingPolicy = CamelCase)`.
- DTO не є копією сутності: `SaveOrderRequest` не містить `id`, суми й дати (їх задає сервер), `OrderResponse` віддає готову суму.
- Усі помилки — `application/problem+json` (RFC 9457), поля `type`, `title`, `status`, `detail`, `instance`, `traceId`; для 400 від валідації додається `errors`.

| Ситуація | Код | Хто формує |
|---|---|---|
| Невалідне тіло (порожнє ім'я, немає рядків) | 400 + `errors` | `ValidationFilter` → `ValidationProblem` |
| Тіло не є JSON | 400 | `ApiExceptionHandler` (`BadHttpRequestException`) |
| Порушено інваріант значення (`ArgumentException` з `Order.Create`) | 400 | `ApiExceptionHandler` |
| Немає замовлення | 404 | `ApiProblems.OrderNotFound` |
| Порушено бізнес-правило (`DomainException`) | 409 | `ApiExceptionHandler` |
| Необроблений виняток | 500 без подробиць | стандартний `UseExceptionHandler` |

**400 чи 409.** 400 — запит некоректний сам по собі (формат, обов'язкові поля). 409 — запит коректний, але конфліктує зі станом (додати рядок до підтвердженого замовлення).

Stack trace у тіло відповіді не потрапляє (ані в Production, ані в Development): винятки пишуться лише в лог сервера.

Приклад 404:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Замовлення не знайдено",
  "status": 404,
  "detail": "Замовлення з id 'no-such-id' не існує.",
  "instance": "/api/v1/orders/no-such-id",
  "traceId": "00-471a5fbf089ab2050be47afe67800da8-c454a32342e2cf86-00"
}
```

Приклад 400:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "instance": "/api/v1/orders",
  "errors": {
    "Customer": ["Ім'я клієнта обов'язкове."],
    "Address": ["Адреса доставки обов'язкова."],
    "Lines": ["Замовлення повинно містити хоча б одну позицію."]
  },
  "traceId": "00-896d21cd20a45bed5b1681d7a161e1fc-99a9fd560deaee42-00"
}
```

Перевірка:

```bash
curl -i http://localhost:5080/api/v1/orders/no-such-id            # 404 problem+json
curl -i -X POST http://localhost:5080/api/v1/orders \
  -H "Content-Type: application/json" -d '{"customer":"","address":"","lines":[]}'   # 400 problem+json
```

### Стиль коду

- `.editorconfig` у корені: utf-8, LF, 4 пробіли (2 для json/csproj/props), file-scoped namespace (suggestion), `IDE0005` і `CA1001` як warning; у тестах вимкнено `CA1707` і `CA1861`; міграції EF не аналізуються.
- `Directory.Build.props`: `Nullable`, `ImplicitUsings`, `EnableNETAnalyzers`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`, `TreatWarningsAsErrors` для всіх проєктів.

```bash
dotnet format CrossApp.slnx --verify-no-changes   # перевірка (код повернення != 0 при порушеннях)
dotnet format CrossApp.slnx                       # виправлення
dotnet restore && dotnet build -warnaserror && dotnet test
```

### Тести

```bash
dotnet test
```

42 тести: `Core.Tests`, `Infrastructure.Tests`, `Api.Tests` (включно з `ProblemDetailsTests`), `Web.Tests`. `ArchitectureTests` перевіряє, що `Core` не посилається на інфраструктуру й веб.

### Міграції після винесення DbContext

```bash
dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Api
dotnet ef database update      --project src/Infrastructure --startup-project src/Api
```

### Технічний борг

1. У контракті сума замовлення називається `price` (історична назва з лаби 10); перейменування в `total` — зміна контракту, тобто `/api/v2`.
2. `Cli/Program.cs` лишається довгим набором режимів із лаб 5–9; наступний крок — винести команди в окремі класи, як `Lab09Commands`.
3. `InfrastructureSetup.InitializeDatabase` синхронний і викликає `DbSeeder.SeedAsync` через `GetAwaiter().GetResult()`; правильніше зробити його асинхронним.
