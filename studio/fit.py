"""Подгонка длины урока: python fit.py 027 [--target=58.5]
Длина сцены = max(min, голос + 0.35). Скрипт печатает прогноз и при --target меняет min в HTML."""
import re, sys, subprocess, glob
from pathlib import Path
HERE = Path(__file__).parent
EP = sys.argv[1]; TARGET = next((float(a.split('=')[1]) for a in sys.argv if a.startswith('--target=')), None)
TAIL = 0.0
page = Path(glob.glob(str(HERE / f"{EP}_*.html"))[0]); src = page.read_text('utf-8')
def dur(f): return float(subprocess.check_output(['ffprobe','-v','error','-show_entries','format=duration','-of','csv=p=0',str(f)]))
sc = [(m.group(1), float(m.group(2))) for m in re.finditer(r"id:'(\w+)',min:([\d.]+)", src)]
v = {i: dur(HERE/'audio'/EP/f'{i}.mp3')+.35 for i,_ in sc}
tot = lambda mins: sum(max(mins[i], v[i]) for i in mins) + TAIL
mins = dict(sc); print(page.name, 'прогноз', round(tot(mins),1))
if TARGET:
    for _ in range(200):
        d = tot(mins) - TARGET
        if abs(d) < .1: break
        slack = {i: mins[i]-v[i] for i in mins}
        if d > 0:
            ks = [i for i in mins if slack[i] > .05]
            if not ks: print('голос длиннее цели — режь текст'); break
            for i in ks: mins[i] = round(max(v[i], mins[i] - d/len(ks)), 2)
        else:
            for i in mins: mins[i] = round(max(mins[i], v[i]) + (-d)/len(mins), 2)
    for i in mins: src = src.replace(f"id:'{i}',min:{dict(sc)[i]:g}", f"id:'{i}',min:{mins[i]:g}")
    page.write_text(src, 'utf-8'); print('после', round(tot(mins),1), mins)
