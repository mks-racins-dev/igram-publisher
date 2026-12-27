# anyone_cancode

SQL-уроки в формате коротких вертикальных видео: рендер, брендинг и автоматическая публикация
в **Instagram Reels**, **YouTube Shorts** и **Threads**.

## Структура

```
program/            C#-публикатор (.NET 8, без NuGet-пакетов)
  Core/             настройки, подписи, очередь, ffmpeg, HTTP
  Platforms/        Instagram, YouTube (+ Google OAuth), Threads
  Commands/         status, upload, publish, validate, auth
branding/
  covers/NNN.png    обложки 1080×1920 (генерирует make_covers.py)
  captions/NNN.md   подпись урока; _hashtags.md — общие хэштеги
videos/             мастер-видео NNN_slug.mp4 (рендерит studio/render.py)
studio/             всё для производства: страницы уроков, движок, озвучка, музыка, скрипты
queue/<площадка>.json   что площадка уже опубликовала (ссылка, ID, дата)
.github/workflows/  ci.yml — сборка и проверка, publish.yml — ежедневная публикация
docs/               GitHub Pages: главная, политика конфиденциальности, условия
CLAUDE.md           память проекта для Claude Code
.claude/skills/new-episode/   как делать новый урок; правила серии — series-rules.md
```

Очередь — это GitHub Releases `ep-NNN` (`NNN.mp4`, `NNN.jpg`, `NNN.md`): есть видео в релизе — оно выйдет по расписанию,
по возрастанию номера, без одобрения. Чтобы выпустить ролик заново, убери его запись из `queue/<площадка>.json`.

## Новый урок: от рендера до публикации

```powershell
cd studio
python make_voice.py               # озвучка (ключи ElevenLabs — в .env в корне)
python render.py 026_sql_union.html # → videos/026_sql_union.mp4 (звук уже 48 кГц стерео)
cd ..
python branding/make_covers.py      # → branding/covers/026.png (урок добавь в список в скрипте)
# подпись: branding/captions/026.md

dotnet run --project program -- validate
dotnet run --project program -- upload 026     # видео, обложка, подпись → релиз ep-026; дальше всё делает GitHub Actions
```

## Команды

```powershell
dotnet run --project program -- status
dotnet run --project program -- upload 026-030 [--force]
dotnet run --project program -- publish all --dry-run
dotnet run --project program -- publish youtube [--count 3]
dotnet run --project program -- now 4 [--dry-run]   # сразу на YouTube: film/shorts/youtube/4_*.mp4
dotnet run --project program -- now --watch         # сразу на YouTube всё новое, что появится в этой папке
dotnet run --project program -- validate
dotnet run --project program -- auth youtube
```

`now` берёт текст из `branding/captions/NNN.md` (уроки `NNN_*.mp4`) или из раздела `===== файл.mp4 =====` в
`film/shorts/youtube/тексты.txt`; без текста видео не выходит. Вышедшее записывается в `queue/youtube.json` и пушится,
поэтому в 12:00 ролик не повторится. `now all` выложит всё неопубликованное, у чего есть текст.

`upload` перекодирует звук в 48 кГц стерео, если нужно (Instagram не принимает больше 48 кГц), и
конвертирует обложку в JPEG. Нужны `ffmpeg` в PATH (или `FFMPEG=` в `.env`) и GitHub CLI `gh` со входом.

Instagram и Threads скачивают видео по публичной ссылке релиза.

## CI/CD

- **CI** (`ci.yml`) на каждый push и pull request: сборка, `validate` (подписи, обложки, звук), `status`.
- **Publish** (`publish.yml`):
  - каждый день в 12:00 по Риге — по одному следующему уроку и одному short из фильма на каждую площадку;
  - вручную: *Actions → Publish → Run workflow* — площадка, количество, dry-run;
  - результат записывается в `queue/<площадка>.json` и коммитится ботом;
  - площадка без секретов пропускается, ошибка одной площадки не мешает другим.

### Секреты (Settings → Secrets and variables → Actions)

| Секрет | Откуда |
|---|---|
| `IG_TOKEN` | Meta for Developers → приложение → Instagram API → Generate token |
| `IG_USER_ID` | там же, число под именем аккаунта |
| `YT_CLIENT_ID`, `YT_CLIENT_SECRET` | Google Cloud Console → Credentials → OAuth client (Desktop app) |
| `YT_REFRESH_TOKEN` | `auth youtube` локально → `youtube_token.json` |
| `THREADS_TOKEN`, `THREADS_USER_ID` | Meta for Developers → Threads API → User Token Generator |

Переменная (не секрет) `YT_PRIVACY`: `public` (по умолчанию), `unlisted` или `private`.

С GitHub CLI из корня репозитория:

```powershell
gh secret set IG_TOKEN
gh secret set IG_USER_ID --body 17841412262794686
$c = (Get-Content client_secret.json | ConvertFrom-Json).installed
gh secret set YT_CLIENT_ID --body $c.client_id
gh secret set YT_CLIENT_SECRET --body $c.client_secret
gh secret set YT_REFRESH_TOKEN --body (Get-Content youtube_token.json | ConvertFrom-Json).refresh_token
gh secret set THREADS_TOKEN
```

Важно для YouTube: OAuth-приложение в Google Cloud должно быть в статусе **In production**
(Google Auth Platform → Audience → Publish app), иначе вход истекает через 7 дней и публикация
начнёт падать. После перевода выполни `auth youtube` заново и обнови `YT_REFRESH_TOKEN`.

## Локальные файлы (не в git)

`.env` (токены, ключи ElevenLabs), `client_secret.json`, `youtube_token.json`, `studio/out/` (временные записи рендера).
