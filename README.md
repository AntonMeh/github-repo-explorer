# GitHub Repo Explorer (C# · .NET 10 · REST API · JSON · SQLite · Web GUI · xUnit · Docker)

Веб-застосунок на **C# (.NET 10)**, який виконує HTTP-запити до **GitHub REST API**, парсить JSON через `System.Text.Json`, зберігає дані у локальну базу даних **SQLite** (2 пов’язані таблиці з зовнішнім ключем без дублікатів), надає сучасний **Web GUI** у браузері, покритий 25 автоматизованими тестами **xUnit** та упакований у **Docker**.

---

## Обраний REST API та параметри

Використовується публічний **GitHub REST API (`https://api.github.com`)**:

1. `GET /users/{username}` — отримання профілю користувача (`id`, `login`, `name`, `bio`, `location`, `followers`, `public_repos`, `avatar_url`, `html_url`).
2. `GET /users/{username}/repos?sort={sort}&per_page={limit}` — отримання списку публічних репозиторіїв із параметрами запиту:
   - `username` — логін користувача GitHub (змінює ресурс у запиті);
   - `sort` — сортування (`updated`, `created`, `pushed`, `full_name`);
   - `per_page` — кількість репозиторіїв (`1..50`).

Застосунок додає обов’язкові заголовки `User-Agent` та `Accept: application/vnd.github+json`, а за наявності змінної середовища `GITHUB_TOKEN` — заголовок `Authorization: Bearer <token>`.

---

## Архітектура та структура проєкту

```text
github-repo-explorer/
├── GitHubRepoExplorer.sln
├── Dockerfile
├── docker-compose.yml
├── .dockerignore
├── .env.example
├── .gitignore
├── README.md
├── src/
│   └── GitHubRepoExplorer/
│       ├── Program.cs                  # Точка входу, спільний HttpClient, запуск сервера
│       ├── Config/AppConfig.cs         # Конфігурація з ENV / .env без секретів у коді
│       ├── Models/
│       │   ├── GitHubDtos.cs           # DTO для десеріалізації JSON
│       │   └── DbModels.cs             # Моделі БД та відповідей API
│       ├── Services/
│       │   ├── ApiException.cs         # Типізовані помилки API з HTTP-статусами
│       │   ├── IGitHubApiClient.cs
│       │   └── GitHubApiClient.cs      # Клієнт GitHub API + валідація + обробка помилок
│       ├── Data/
│       │   └── SqliteRepository.cs     # SQLite: DDL, параметризований upsert, JOIN-запити
│       ├── Web/
│       │   └── AppWebServer.cs         # Легкий HTTP-сервер (HttpListener) + REST API
│       └── wwwroot/
│           ├── index.html              # Web GUI
│           ├── styles.css
│           └── app.js
└── tests/
    └── GitHubRepoExplorer.Tests/
        ├── GitHubApiClientTests.cs      # Юніт-тести HTTP-клієнта та обробки помилок
        ├── SqliteRepositoryTests.cs     # Тести БД: FK, JOIN, дедуплікація, SQL-ін'єкції
        └── WebServerIntegrationTests.cs # Інтеграційні тести веб-сервера
```

---

## Схема бази даних SQLite (2 таблиці + FK)

На кожному підключенні до SQLite обов’язково вмикається перевірка зовнішніх ключів: `PRAGMA foreign_keys = ON;`.

1. **`github_users`**
   - `id` (`INTEGER PRIMARY KEY AUTOINCREMENT`)
   - `github_id` (`INTEGER NOT NULL UNIQUE`)
   - `login` (`TEXT NOT NULL UNIQUE COLLATE NOCASE`)
   - `name`, `bio`, `location`, `followers`, `public_repos`, `avatar_url`, `html_url`, `fetched_at`

2. **`repositories`**
   - `id` (`INTEGER PRIMARY KEY AUTOINCREMENT`)
   - `github_repo_id` (`INTEGER NOT NULL UNIQUE`)
   - `user_id` (`INTEGER NOT NULL`) — **зовнішній ключ**: `FOREIGN KEY (user_id) REFERENCES github_users(id) ON DELETE CASCADE`
   - `name`, `description`, `language`, `stars`, `forks`, `html_url`, `updated_at`

### Захист від дублікатів та безпека
- **Без дублікатів**: використовується `INSERT ... ON CONFLICT(...) DO UPDATE SET ...` у транзакції — повторний запит оновлює існуючі рядки замість створення копій.
- **Параметризовані SQL-запити**: усі запити використовують параметри `$name` через `cmd.Parameters.AddWithValue(...)` без конкатенації рядків.
- **Секрети поза кодом**: налаштування та опціональний `GITHUB_TOKEN` зчитуються зі змінних середовища або файлу `.env` (доданого до `.gitignore`).
- **Обробка помилок**: коректні повідомлення та HTTP-коди при статусах 400, 401, 403/429, 404, 5xx, мережевих збоях, таймаутах, порожньому або невалідному JSON.

---

## Вимоги та запуск локально

### Передумови
- **.NET 10 SDK / Runtime** (`net10.0`)
- NuGet-пакет: `Microsoft.Data.Sqlite` (`10.0.0`)

### Налаштування змінних середовища (опціонально)
Застосунок працює одразу без токена (публічний ліміт GitHub API — 60 запитів/год). Щоб отримати ліміт до 5000 запитів/год, створіть personal access token у налаштуваннях GitHub та передайте його через `.env` або змінну середовища:

```powershell
Copy-Item .env.example .env
# За потреби впишіть свій GITHUB_TOKEN у .env (файл .env у .gitignore і не потрапляє в Git)
```

### Запуск веб-застосунку
```powershell
dotnet run --project src/GitHubRepoExplorer/GitHubRepoExplorer.csproj
```
Після запуску відкрийте у браузері: **http://localhost:8080/**

### Запуск тестів (xUnit — 25 тестів)
```powershell
dotnet test
```

---

## Запуск у Docker

```powershell
docker compose up --build
```
Після запуску інтерфейс доступний на **http://localhost:8080/**, а база даних SQLite зберігається у Docker volume `sqlite_data` (`/app/data/app.db`).

Щоб передати токен у контейнер:
```powershell
$env:GITHUB_TOKEN="your_token_here"
docker compose up --build
```

---

## Чек-лист перед здачею
- [x] Переконатися, що `.env` і `*.db` відсутні в Git (`git status`).
- [ ] Зробити 2–3 скриншоти:
  1. Робота Web GUI після пошуку користувача та збереження в SQLite.
  2. Секція перегляду збережених даних (`JOIN`) або повторний запит без дублікатів.
  3. Перегляд таблиць `github_users` та `repositories` у DB Browser for SQLite / DBeaver (або проходження `dotnet test`).
