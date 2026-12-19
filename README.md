# IgPublisher

Console app (.NET 8, no NuGet packages) that publishes the anyone_cancode SQL lesson Reels to Instagram via the Instagram API (Instagram Login, resumable upload).

It expects to live inside the `IGRAM` folder (as `IGRAM\publisher`) and reads:

- videos: `IGRAM\episodes\out\NNN_*.mp4`
- captions: `IGRAM\branding\captions.md` (`## #NNN` sections + shared hashtags at the top)
- settings: `IGRAM\.env`

## .env

```
IG_TOKEN=...          # required, Instagram user access token (instagram_business_content_publish)
IG_USER_ID=...        # optional, looked up via /me if empty
COVER_BASE_URL=...    # optional, public URL prefix of covers -> COVER_BASE_URL/001.png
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
```

Published episodes are recorded in `IGRAM\episodes\posted.json`, so nothing is posted twice.
