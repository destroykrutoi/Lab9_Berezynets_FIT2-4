# RailwayErp — модуль «Склад запасних частин»

Лабораторна робота № 9 (комплексне завдання), варіант 8. .NET MAUI 8, патерн MVVM, Windows і Android.

## Опис модуля

Облік запасних частин локомотивного депо: довідник позицій (інвентарний номер, категорія, комірка,
мінімальний залишок, ціна закупівлі, фото), надходження за прибутковими накладними, видача в депо,
журнал руху та швидка інвентаризація. Дані зберігаються локально в SQLite і синхронізуються з сервером
через чергу офлайн-змін.

| Сутність | Таблиця | Зв'язок |
|---|---|---|
| Запчастина | `SparePart` | — |
| Надходження | `StockReceipt` | `SparePartId` → `SparePart.Id` (1 : N) |
| Видача | `StockIssue` | `SparePartId` → `SparePart.Id` (1 : N) |
| Черга змін | `SyncQueue` | службова |

## Ролі та матриця доступу

| Екран / дія | Комірник | Адміністратор |
|---|---|---|
| Список запчастин, пошук, фільтри | так | так |
| Картка запчастини, історія руху | так | так |
| Ціна закупівлі (зашифроване поле) | ні | так |
| Надходження, видача | так | так |
| Фото позиції (камера / галерея) | так | так |
| Швидка інвентаризація (струшування) | так | так |
| Створення, редагування, видалення позиції | ні | так |
| Керування користувачами | ні | так |
| Журнал руху, логи, налаштування | так | так |

Тестові облікові записи (задані в `RailwayErp.StubApi/Program.cs`):

| Логін | Пароль | Роль |
|---|---|---|
| `berezynets.admin` | `Admin#2026` | Адміністратор |
| `berezynets.storekeeper` | `Store#2026` | Комірник |

## Структура рішення

```
RailwayErp.sln
├── RailwayErp.Core/         net8.0: Models, ViewModels, інтерфейси сервісів, репозиторії, міграції схеми
├── RailwayErp.App/          MAUI: Views, Platforms (Windows, Android), реалізації сервісів, Converters, MauiProgram.cs
├── RailwayErp.Core.Tests/   xUnit + Moq + FluentAssertions: модульні та інтеграційні тести
├── RailwayErp.StubApi/      заглушковий HTTPS API: JWT, ролі, /api/parts, /api/receipts, /api/issues
└── .github/workflows/ci.yml тести + покриття + збирання Android APK
```

## Запуск

```
dotnet run --project RailwayErp.StubApi                       # https://localhost:7085
dotnet build RailwayErp.App -f net8.0-windows10.0.19041.0
dotnet build RailwayErp.App -f net8.0-android -c Release       # APK: RailwayErp.App/bin/Release/net8.0-android/
```

Android-телефон звертається до сервера на ПК через `adb reverse tcp:7085 tcp:7085`.
Deep link на картку запчастини: `railwayerp://part/{id}` (Windows: `start railwayerp://part/2`,
Android: `adb shell am start -a android.intent.action.VIEW -d railwayerp://part/2`).

## Тести

```
dotnet tool restore
dotnet test RailwayErp.Core.Tests --collect:"XPlat Code Coverage" --results-directory ./TestResults
dotnet tool run reportgenerator -reports:"./TestResults/**/coverage.cobertura.xml" -targetdir:"./CoverageReport" -reporttypes:Html
```

## Конвеєр CI

Опис конвеєра GitHub Actions — `ci/ci.yml` (у робочій копії він лежить у `.github/workflows/ci.yml`). Щоб увімкнути запуск на GitHub, файл треба розмістити в `.github/workflows/`: для публікації файлів workflow токену потрібен дозвіл `workflow`.

