# anyone_cancode

SQL-уроки в формате коротких вертикальных видео: рендер, брендинг и автоматическая публикация
в **Instagram Reels**, **YouTube Shorts** и **Threads**.

## Структура

```
program/            C#-публикатор (.NET 8, без NuGet-пакетов)
  Core/             настройки, подписи, очередь, ffmpeg, HTTP
  Platforms/        Instagram, YouTube (+ Google OAuth), Threads
  Commands/         status, add, publish, validate, auth
branding/
  covers/NNN.png    обложки 1080×1920 (генерирует make_covers.py)
  captions/NNN.md   подпись урока; _hashtags.md — общие хэштеги
videos/             мастер-видео NNN_slug.mp4 (рендерит studio/render.py)
studio/             всё для производства: страницы уроков, движок, озвучка, музыка, скрипты
instagram/ youtube/ threads/
  to_publish/       NNN.mp4 + NNN.jpg — ждут публикации, по возрастанию номера
  published/        то же после публикации + NNN.json (ссылка, ID, дата)
.github/workflows/  ci.yml — сборка и проверка, publish.yml — ежедневная публикация
docs/               GitHub Pages: главная, политика конфиденциальности, условия
CLAUDE.md           память проекта для Claude Code
.claude/skills/new-episode/   как делать новый урок; правила серии — series-rules.md
```

Очередь — это просто папки: чтобы выпустить ролик заново, верни файлы из `published/` в `to_publish/`;
чтобы поменять порядок — переименуй.

## Новый урок: от рендера до публикации

```powershell
cd studio
python make_voice.py               # озвучка (ключи ElevenLabs — в .env в корне)
python render.py 026_sql_union.html # → videos/026_sql_union.mp4 (звук уже 48 кГц стерео)
cd ..
python branding/make_covers.py      # → branding/covers/026.png (урок добавь в список в скрипте)
# подпись: branding/captions/026.md

dotnet run --project program -- add 026        # кладёт видео и обложку в to_publish всех площадок
dotnet run --project program -- validate
git add -A; git commit -m "Урок 026"; git push   # дальше всё делает GitHub Actions
```

## Команды

```powershell
dotnet run --project program -- status
dotnet run --project program -- add 026-030 [--to instagram,youtube] [--force]
dotnet run --project program -- publish all --dry-run
dotnet run --project program -- publish youtube [--episode 012] [--count 3]
dotnet run --project program -- validate
dotnet run --project program -- auth youtube
```

`add` перекодирует звук в 48 кГц стерео, если нужно (Instagram не принимает больше 48 кГц), и
конвертирует обложку в JPEG. Нужен `ffmpeg` в PATH или `FFMPEG=` в `.env`.

Instagram и Threads скачивают видео по ссылке с GitHub (raw), поэтому перед публикацией файлы из
`to_publish` должны быть запушены. В GitHub Actions это происходит само.

## CI/CD

- **CI** (`ci.yml`) на каждый push и pull request: сборка, `validate` (подписи, обложки, звук), `status`.
- **Publish** (`publish.yml`):
  - каждый день в 18:05 по Риге (16:05 UTC) — по одному следующему ролику на каждую площадку;
  - вручную: *Actions → Publish → Run workflow* — площадка, номер эпизода, количество, dry-run;
  - опубликованное переносится в `published/` и коммитится ботом;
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
