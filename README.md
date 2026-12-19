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
