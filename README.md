# Lighthouse

Інтелектуальний планувальник завдань і звичок для Android. Курсова робота.

Застосунок допомагає планувати день: завдання з дедлайнами й підзавданнями, трекер звичок із серіями, аналітика виконання,
адаптивні рекомендації (алгоритм LinUCB, що вчиться на діях користувача), нагадування, звіти PDF/CSV, резервні копії,
синхронізація з Google Calendar. Працює офлайн, дані синхронізуються із сервером.

## Склад рішення

| Проєкт | Призначення |
|---|---|
| `src/Lighthouse.Mobile` | клієнт .NET MAUI (Android), MVVM, SQLite, черга синхронізації (Outbox) |
| `src/Lighthouse.Api` | ASP.NET Core Web API, EF Core, SQL Server, фонові завдання |
| `src/Lighthouse.Core` | доменні сутності й алгоритм пріоритизації (LinUCB) |
| `src/Lighthouse.Shared` | контракти API та спільна логіка клієнта й сервера (серії звичок, аналітика, офлайн-ранжування) |
| `tools/Lighthouse.Simulation` | імітаційний експеримент для оцінки ефективності алгоритму |
| `tests/` | модульні та інтеграційні тести |

## Стек

C# / .NET 10, .NET MAUI (Android, мінімум API 26), ASP.NET Core Web API, EF Core + SQL Server 2022 (Docker), FluentValidation,
Serilog, JWT, QuestPDF, CsvHelper, MailKit (Mailpit у розробці), Firebase Cloud Messaging, Google OAuth / Calendar API.

## Вимоги

macOS (або Linux/Windows), .NET SDK 10, Docker Desktop, Android SDK з емулятором (образ із Google Play Services),
Rider або Visual Studio. Для Apple Silicon образ SQL Server запускається як `linux/amd64` (вказано в `docker-compose.yml`).

## Швидкий старт

1. **Налаштування середовища.**
   ```bash
   cp .env.example .env          # заповніть значення; .env не потрапляє в git
   docker compose up -d db mailpit
   ```
2. **Секрети API** (зберігаються в user-secrets, не в репозиторії):
   ```bash
   cd src/Lighthouse.Api
   dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=Lighthouse;User Id=sa;Password=ВАШ_ПАРОЛЬ;TrustServerCertificate=True"
   dotnet user-secrets set "Jwt:Secret" "ДОВГИЙ_ВИПАДКОВИЙ_РЯДОК_ВІД_32_СИМВОЛІВ"
   dotnet user-secrets set "Google:WebClientSecret" "..."                    # для Google Calendar
   dotnet user-secrets set "Firebase:ServiceAccountPath" "$HOME/lighthouse-secrets/firebase-service-account.json"
   cd ../..
   ```
3. **Запуск API** (міграції застосовуються автоматично):
   ```bash
   dotnet run --project src/Lighthouse.Api --launch-profile http     # http://localhost:5080
   ```
   Листи (підтвердження e-mail, відновлення пароля) перехоплює Mailpit: http://localhost:8025.
4. **Запуск застосунку на емуляторі:**
   ```bash
   ./scripts/run-mobile.sh
   ```
   Емулятор звертається до API за адресою `10.0.2.2`. Для підключення Google Calendar браузер емулятора має бачити API на
   `localhost`: `./scripts/adb-reverse.sh` (виконується після кожного запуску емулятора).

## Розгортання через Docker

```bash
docker compose up -d --build        # SQL Server, Mailpit і API (http://localhost:8080)
```
Змінні (`MSSQL_SA_PASSWORD`, `JWT_SECRET`, `GOOGLE_WEB_CLIENT_SECRET`, `FIREBASE_SERVICE_ACCOUNT`) береться з `.env`.
Ключі захисту даних зберігаються в томі `dp-keys`, дані БД у томі `mssql-data`.

## Google Calendar, вхід через Google, push (FCM)

Потрібні проєкти Google Cloud (OAuth-клієнти Android і Web, Calendar API) і Firebase (файл `google-services.json` у
`src/Lighthouse.Mobile/Platforms/Android/`, ключ service account для сервера). Файли з ключами не комітяться.
Без цих налаштувань решта функцій працює: календар, вхід через Google і серверні push просто недоступні.

## Тести

```bash
dotnet test tests/Lighthouse.Core.Tests          # модульні тести (алгоритм, аналітика, планувальники, локалізація)
./scripts/test-api.sh                            # інтеграційні тести API (потрібен SQL Server із docker compose)
./scripts/check-secrets.sh                       # пошук секретів у коді й історії
```

## Корисні скрипти

| Скрипт | Призначення |
|---|---|
| `scripts/run-mobile.sh` | збірка й запуск застосунку на емуляторі |
| `scripts/adb-reverse.sh` | доступ емулятора до API через `localhost` |
| `scripts/test-api.sh` | запуск інтеграційних тестів з рядком підключення з user-secrets |
| `scripts/check-secrets.sh` | перевірка на витік секретів |
| `scripts/perf-seed.sh`, `scripts/perf-run.sh` | наповнення бази й вимірювання швидкості запитів |
| `scripts/diag.sh` | порівняння даних сервера й пристрою (діагностика синхронізації) |

## Безпека

Паролі зберігаються як bcrypt-хеші; JWT із короткоживучим access-токеном і refresh-токенами, що відкликаються; обмеження
частоти запитів (HTTP 429); блокування акаунта після невдалих входів; токени календаря шифруються Data Protection;
одноразові токени листів зберігаються лише як хеші; секрети поза репозиторієм; клієнтський трафік у виробничій збірці
лише по HTTPS; резервне копіювання Android вимкнено.

## Обмеження

- Клієнт лише для Android.
- Google Calendar: односторонньо (Lighthouse → Google), основний календар; у режимі Testing екрана згоди OAuth refresh-токен
  діє 7 діб.
- Результати імітаційного експерименту (папка `tools/Lighthouse.Simulation`) характеризують алгоритм на змодельованих
  користувачах, а не на реальних.