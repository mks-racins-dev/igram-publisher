# IgPublisher

Console app (.NET 8, no NuGet packages) that publishes the anyone_cancode SQL lesson Reels to Instagram via the Instagram API (Instagram Login, resumable upload).

Put `.env` in the project folder. Point it at the `IGRAM` folder with `IGRAM_ROOT` (or keep the project inside `IGRAM`, or next to it). It reads:

- videos: `IGRAM\episodes\out\NNN_*.mp4`
- captions: `IGRAM\branding\captions.md` (`## #NNN` sections + shared hashtags at the top)
- settings: `.env` in the project folder (falls back to `IGRAM\.env`)

## .env

```
IGRAM_ROOT=C:\Users\mks\Desktop\DEV\IGRAM
IG_TOKEN=...          # required, Instagram user access token (instagram_business_content_publish)
IG_USER_ID=...        # optional, looked up via /me if empty
COVER_BASE_URL=...    # optional, default: this repo's covers/ on raw.githubusercontent.com -> covers/001.jpg
THUMB_OFFSET_MS=...   # optional, cover frame in ms when COVER_BASE_URL is not set
```

## Usage

```powershell
dotnet run -- list                 # episodes, captions, what is already posted
dotnet run -- next --dry-run       # preview the next post
dotnet run -- next                 # publish the next unpublished episode
dotnet run -- episode 005          # publish a specific episode (--force to repost)
dotnet run -- all --delay-min 60   # publish all remaining, one per N minutes
dotnet run -- quota                # API publishing quota for the last 24 h
dotnet run -- check                # test the token on both API hosts
```

Covers are `covers/NNN.jpg` in this repo (1080×1920, converted from `IGRAM\branding\covers\NNN.png`). Instagram downloads them by URL, so the repo must stay public. If a cover URL is not reachable, nothing is published (use `--no-cover` to post with a video frame).

Videos are `videos/NNN.mp4` in this repo (audio re-encoded to AAC 48 kHz stereo, video stream untouched). By default Instagram downloads them by URL (`video_url`), so nothing is uploaded from your PC.

With `--local-upload` the local file is sent via rupload instead; then each video goes through ffmpeg (needs `ffmpeg` in PATH or `FFMPEG=` in `.env`): the video stream is copied, audio is re-encoded to AAC 48 kHz stereo, because Instagram rejects the 96 kHz audio of the renders. Originals in `episodes\out` are not touched. `--no-transcode` skips this.

Published episodes are recorded in `IGRAM\episodes\posted.json`, so nothing is posted twice.

## YouTube Shorts

The same episodes go to YouTube as Shorts (title = first caption line + `#Shorts`, description = full caption, category Education, cover from `IGRAM\branding\covers\NNN.png` if the channel allows custom thumbnails).

One-time setup:

1. https://console.cloud.google.com → new project → **APIs & Services → Library** → enable **YouTube Data API v3**.
2. **OAuth consent screen** → External → fill in the app name and your email → add yourself under **Test users**.
3. **Credentials → Create credentials → OAuth client ID → Desktop app** → download the JSON, save it next to `.env` as `client_secret.json`.
4. `dotnet run -- yt auth` — the browser opens, sign in with the channel's Google account.

```powershell
dotnet run -- yt next --dry-run    # preview title/description
dotnet run -- yt next              # upload the next episode not on YouTube yet
dotnet run -- yt episode 005       # one episode (--force to re-upload)
dotnet run -- yt all --delay-min 60
dotnet run -- yt list
```

`.env` (optional): `YT_PRIVACY=public|unlisted|private` (default public).

Uploaded episodes are recorded in `IGRAM\episodes\youtube_posted.json`. While the OAuth app is in Testing mode, Google expires the sign-in after 7 days — run `yt auth` again then.
YouTube may lock videos uploaded from unverified API projects as private; the script prints a warning when the returned privacy differs from the requested one.
