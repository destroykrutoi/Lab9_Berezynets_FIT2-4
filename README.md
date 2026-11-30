# Лаб8 — Тестування мобільного застосунку та безперервна інтеграція (CI)

RailwayErp.MvvmDemo, реорганізований у рішення з платформонезалежним ядром.

```
RailwayErp.sln
├── RailwayErp.Core/        (net8.0)  Models, ViewModels, інтерфейси сервісів, сервіси та репозиторії
├── RailwayErp.App/         (MAUI)    Views, Platforms (Windows, Android), реалізації сервісів над API MAUI, MauiProgram.cs
├── RailwayErp.Core.Tests/  (net8.0)  xUnit + Moq + FluentAssertions: модульні тести ViewModel/сервісів, інтеграційні тести SQLite
├── RailwayErp.UiTests/     (net8.0)  Appium (UiAutomator2): сценарії «вхід у систему» і «створення нового запису» на Android
├── RailwayErp.StubApi/     (net8.0)  заглушковий HTTPS-сервер: автентифікація (JWT), маршрути, акти огляду
└── .github/workflows/ci.yml          тести + покриття (ReportGenerator) + збирання Android APK
```

## Тести і покриття

```
dotnet tool restore
dotnet test RailwayErp.Core.Tests --collect:"XPlat Code Coverage" --results-directory ./TestResults
dotnet tool run reportgenerator -reports:"./TestResults/**/coverage.cobertura.xml" -targetdir:"./CoverageReport" -reporttypes:Html
python .github/scripts/check_vm_coverage.py TestResults 60
```

## Застосунок

```
dotnet run --project RailwayErp.StubApi
dotnet build RailwayErp.App -f net8.0-windows10.0.19041.0
dotnet build RailwayErp.App -f net8.0-android -c Release
```

Тестові облікові записи (RailwayErp.StubApi/Program.cs): `berezynets.admin` / `Admin#2026` (адміністратор),
`berezynets.dispatcher` / `Disp#2026` (диспетчер).

## UI-тести (Android)

```
appium                                   # сервер Appium 2 з драйвером uiautomator2
adb reverse tcp:7085 tcp:7085            # телефон звертається до RailwayErp.StubApi на ПК
$env:RAILWAYERP_APK = "RailwayErp.App\bin\Release\net8.0-android\ua.knteu.railwayerp.lab8-Signed.apk"
dotnet test RailwayErp.UiTests
```
Без запущеного Appium UI-тести пропускаються (Skip), тому не заважають CI.
