"""Звуковые эффекты через ElevenLabs: python make_sfx.py [--force]. Общие для всех эпизодов."""
import sys, pathlib
from dotenv import load_dotenv

load_dotenv(pathlib.Path(__file__).resolve().parent.parent / ".env")
from elevenlabs import ElevenLabs

OUT = pathlib.Path(__file__).parent / "sfx"
SFX = {
    "whoosh": ("Soft airy cinematic whoosh transition, smooth and short, clean UI motion design sound", 1.0),
    "pop":    ("Tiny soft bubbly UI pop, gentle and pleasant, interface element appearing", 0.5),
    "err":    ("Short low soft error buzz, friendly UI wrong-answer sound, not harsh", 0.7),
    "ding":   ("Bright pleasant success chime, two soft bell notes, UI correct-answer sound", 1.2),
    "fire":   ("Candle falls and paper ignites with a whoosh, then roaring crackling fire burning old scrolls, embers popping", 5.0),
    "typing": ("Fast soft mechanical keyboard typing, short burst of keystrokes", 2.0),
}
OUT.mkdir(exist_ok=True)
el = ElevenLabs()
for name, (text, dur) in SFX.items():
    f = OUT / f"{name}.mp3"
    if f.exists() and "--force" not in sys.argv:
        continue
    audio = el.text_to_sound_effects.convert(text=text, duration_seconds=dur, prompt_influence=0.6,
                                             model_id="eleven_text_to_sound_v3")
    f.write_bytes(b"".join(audio)); print("ok", name)
