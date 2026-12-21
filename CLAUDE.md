# anyone_cancode

SQL-уроки по 60 секунд (дальше Python) для Instagram Reels, YouTube Shorts и Threads.
Аудитория русскоязычная, подача «понятно даже кассиру».

## Где что лежит

- `program/` — C#-публикатор (.NET 8, без NuGet). `Core/`, `Platforms/{Instagram,YouTube,Threads}`, `Commands/`.
- `studio/` — производство роликов: страницы сцен `NNN_*.html`, `engine/`, озвучка `audio/`, `make_*.py`, `render.py`.
- `branding/` — `covers/NNN.png`, `captions/NNN.md` (+ `_hashtags.md`), логотип, аватар.
- `videos/` — мастер-видео `NNN_slug.mp4`, только локально (в git не попадают).
- GitHub Releases `ep-NNN` — хранилище: `NNN.mp4`, `NNN.jpg`, `NNN.md` (подпись). Оттуда качают все площадки.
- `queue/approved.json` — одобренные уроки; `queue/<площадка>.json` — что площадка уже опубликовала.
- `docs/` — GitHub Pages: главная, политика конфиденциальности, условия (нужны Google OAuth).
- `.github/workflows/` — `ci.yml` (build + validate), `review.yml` (просмотр + кнопка Approve, environment `approval`),
  `publish.yml` (ежедневно 13:17 UTC + ручной запуск; отдельный блок на каждую площадку).
- `.claude/skills/new-episode/` — как делать новый урок; правила серии в `series-rules.md`.

## Команды

```
dotnet build program
dotnet run --project program -- status | validate
dotnet run --project program -- upload 026-030 [--force] [--no-review]   # → релизы + запуск Review
dotnet run --project program -- approve 026                             # делает Review после Approve
dotnet run --project program -- publish <all|instagram|youtube|threads> [--count N] [--dry-run]
dotnet run --project program -- auth youtube
```

## Правила

- Новый урок делается по навыку `new-episode`; правила серии — в `.claude/skills/new-episode/series-rules.md`.
- Секреты только в `.env` (локально) и GitHub Secrets. Никогда не коммитить `.env`, `client_secret.json`, `youtube_token.json`.
- Звук роликов — AAC 48 кГц стерео (Instagram не принимает больше 48 кГц). `render.py` и `upload` это обеспечивают.
- Поток: рендер → `upload NNN` → в Actions «Review» пользователь смотрит видео и жмёт Approve → каждая площадка
  публикует свой следующий по номеру одобренный урок. Пропусков нет: если следующий номер не одобрен, площадка ждёт.
- Видео никогда не коммитить (`videos/`, `*.mp4` в .gitignore). Репозиторий публичный: ссылки релизов открываются без токена.
- Публикация реальная и публичная: `publish` без `--dry-run`, `upload` (релиз публичен сразу)
  и ручной запуск workflow — только по явной просьбе пользователя.
- Не переименовывать переменные окружения workflow в `PLATFORM`/`CONFIGURATION`: dotnet считает их свойствами MSBuild.
