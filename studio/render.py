"""
Рендер эпизода в MP4 (1080x1920, 30 fps) с голосом и музыкой.
  python render.py 001_sql_select.html
Видео пишет Playwright (Chromium), звук сводит ffmpeg: голос по таймкодам сцен + тихая музыка.
"""
import json, pathlib, subprocess, sys, time, threading, http.server, functools
from playwright.sync_api import sync_playwright

HERE = pathlib.Path(__file__).resolve().parent
PAGE = sys.argv[1] if len(sys.argv) > 1 else "001_sql_select.html"
EP = PAGE.split("_")[0]
OUT = HERE / "out"; OUT.mkdir(exist_ok=True)          # временные записи браузера (в .gitignore)
VIDEOS = HERE.parent / "videos"; VIDEOS.mkdir(exist_ok=True)  # мастер-видео для публикации
MUSIC_VOL = 0.14

# локальный сервер, чтобы страница могла читать аудио и длительности
srv = http.server.ThreadingHTTPServer(("127.0.0.1", 8765),
      functools.partial(http.server.SimpleHTTPRequestHandler, directory=str(HERE)))
threading.Thread(target=srv.serve_forever, daemon=True).start()

info = {}
with sync_playwright() as p:
    browser = p.chromium.launch(args=["--autoplay-policy=no-user-gesture-required", "--force-device-scale-factor=1"])
    ctx = browser.new_context(viewport={"width": 1080, "height": 1920},
                              record_video_dir=str(OUT / "tmp"), record_video_size={"width": 1080, "height": 1920})
    t_video0 = time.time()
    page = ctx.new_page()
    sfx_events = []
    def on_console(m):
        if m.text.startswith("SFX "):
            sfx_events.append(json.loads(m.text[4:]))
        if m.text.startswith("RENDER_START "):
            info.update(json.loads(m.text[13:])); info["t"] = time.time()
    page.on("console", on_console)
    page.goto(f"http://127.0.0.1:8765/{PAGE}?render=1")
    while "t" not in info: page.wait_for_timeout(100)
    page.wait_for_timeout(int((info["total"] + 0.5) * 1000))
    video_path = page.video.path()
    ctx.close(); browser.close()
srv.shutdown()

offset = info["t"] - t_video0          # где в записи начинается ролик
total = info["total"]
print(f"offset {offset:.2f}s, total {total:.1f}s")

# сведение: голос каждой сцены с её таймкода + музыка с плавным входом и выходом
inputs, filters, labels = [], [], []
for i, (sid, start) in enumerate(info["offs"]):
    inputs += ["-i", str(HERE / "audio" / EP / f"{sid}.mp3")]
    ms = int(start * 1000)
    filters.append(f"[{i+1}:a]adelay={ms}|{ms},aresample=44100[v{i}]"); labels.append(f"[v{i}]")
n = len(info["offs"]) + 1
# звуковые эффекты из событий страницы
for j, e in enumerate(ev for ev in sfx_events if ev["t"] < total):
    f = HERE / "sfx" / f"{e['n']}.mp3"
    if not f.exists(): continue
    inputs += ["-i", str(f)]
    ms = int(e["t"] * 1000)
    filters.append(f"[{n}:a]volume={e['v']},adelay={ms}|{ms},aresample=44100[x{j}]"); labels.append(f"[x{j}]")
    n += 1
music = HERE / "music" / "bg.mp3"
if music.exists():
    inputs += ["-stream_loop", "-1", "-i", str(music)]
    filters.append(f"[{n}:a]atrim=0:{total},volume={MUSIC_VOL},afade=t=in:d=1.5,afade=t=out:st={total-2.5}:d=2.5,aresample=44100[m]")
    labels.append("[m]")
filters.append(f"{''.join(labels)}amix=inputs={len(labels)}:normalize=0,loudnorm=I=-14:TP=-1.5[a]")

mp4 = VIDEOS / f"{PAGE.rsplit('.',1)[0]}.mp4"
cmd = ["ffmpeg", "-y", "-ss", f"{offset:.3f}", "-i", str(video_path), *inputs,
       "-filter_complex", ";".join(filters), "-map", "0:v", "-map", "[a]",
       "-t", f"{total:.2f}", "-r", "30", "-c:v", "libx264", "-preset", "slow", "-crf", "16",
       "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",  # Instagram: звук ≤48 кГц
       "-movflags", "+faststart", str(mp4)]
subprocess.run(cmd, check=True)
print("ГОТОВО:", mp4)
