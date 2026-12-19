"""Фоновая музыка через ElevenLabs Music: python make_music.py [длина_сек]"""
import sys, pathlib
from dotenv import load_dotenv

load_dotenv(pathlib.Path(__file__).resolve().parent.parent / ".env")
from elevenlabs import ElevenLabs

SECONDS = int(sys.argv[1]) if len(sys.argv) > 1 else 120
OUT = pathlib.Path(__file__).parent / "music" / "bg.mp3"
PROMPT = ("Instrumental background music for an educational tech explainer video. "
          "Warm, curious and optimistic minimal electronic lo-fi: soft plucked synth arpeggio, "
          "mellow Rhodes chords, gentle sidechained pads, light crisp hi-hats, subtle sub bass. "
          "Around 95 BPM, steady and unobtrusive so a voiceover sits clearly on top. "
          "No vocals, no dramatic drops, loop-friendly, clean modern mix.")

OUT.parent.mkdir(parents=True, exist_ok=True)
audio = ElevenLabs().music.compose(prompt=PROMPT, music_length_ms=SECONDS * 1000,
                                   model_id="music_v2_5", force_instrumental=True)
OUT.write_bytes(b"".join(audio))
print("ok", OUT)
