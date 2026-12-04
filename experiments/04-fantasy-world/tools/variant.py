# tools/variant.py — колірний варіант текстури землі (для «плям», що ламають повтор плитки).
#   python tools/variant.py IN.png OUT.png R G B [GAMMA]
# R G B — множники каналів (1 = без змін); GAMMA < 1 світлить темні місця, > 1 — затемнює.
import sys
import numpy as np
from PIL import Image

src, out = sys.argv[1], sys.argv[2]
mul = np.array([float(v) for v in sys.argv[3:6]], dtype=np.float32)
gamma = float(sys.argv[6]) if len(sys.argv) > 6 else 1.0
img = np.asarray(Image.open(src).convert('RGB')).astype(np.float32) / 255.0
img = np.power(img, gamma) * mul                      # спершу яскравість (гамма), потім відтінок
Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)).save(out)
print('ok', out)
