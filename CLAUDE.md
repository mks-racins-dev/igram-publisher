# anyone_cancode

SQL-уроки по 60 секунд (дальше Python) для Instagram Reels, YouTube Shorts и Threads.
Аудитория русскоязычная, подача «понятно даже кассиру».

## Где что лежит

- `program/` — C#-публикатор (.NET 8, без NuGet). `Core/`, `Platforms/{Instagram,YouTube,Threads}`, `Commands/`.
- `studio/` — производство роликов: страницы сцен `NNN_*.html`, `engine/`, озвучка `audio/`, `make_*.py`, `render.py`.
- `branding/` — `covers/NNN.png`, `captions/NNN.md` (+ `_hashtags.md`), логотип, аватар.
- `videos/` — мастер-видео `NNN_slug.mp4`.
- `instagram/ youtube/ threads/` — очереди: `to_publish/NNN.mp4 + NNN.jpg` → `published/` + `NNN.json`.
- `docs/` — GitHub Pages: главная, политика конфиденциальности, условия (нужны Google OAuth).
- `.github/workflows/` — `ci.yml` (build + validate), `publish.yml` (ежедневно 16:05 UTC + ручной запуск).
- `.claude/skills/new-episode/` — как делать новый урок; правила серии в `series-rules.md`.

## Команды

```
dotnet build program
dotnet run --project program -- status | validate
dotnet run --project program -- add 026-030 [--to instagram,youtube] [--force]
dotnet run --project program -- publish <all|instagram|youtube|threads> [--episode NNN] [--count N] [--dry-run]
dotnet run --project program -- auth youtube
```

## Правила

- Новый урок делается по навыку `new-episode`; правила серии — в `.claude/skills/new-episode/series-rules.md`.
- Секреты только в `.env` (локально) и GitHub Secrets. Никогда не коммитить `.env`, `client_secret.json`, `youtube_token.json`.
- Звук роликов — AAC 48 кГц стерео (Instagram не принимает больше 48 кГц). `render.py` и `add` это обеспечивают.
- Instagram и Threads скачивают медиа по raw-ссылке GitHub: файлы в `to_publish/` должны быть запушены, репозиторий — публичный.
- Публикация реальная и публичная: `publish` без `--dry-run`, push в `main` с новыми файлами в `to_publish/`
  и ручной запуск workflow — только по явной просьбе пользователя.
- Не переименовывать переменные окружения workflow в `PLATFORM`/`CONFIGURATION`: dotnet считает их свойствами MSBuild.
