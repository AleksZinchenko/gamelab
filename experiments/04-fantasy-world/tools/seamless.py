# tools/seamless.py — робить текстуру землі безшовною (tileable) і кладе її в Unity.
#   python tools/seamless.py IN.png OUT.png [--crop 0.42] [--size 1024]
#
# Навіщо: Terrain повторює текстуру плитками. Якщо лівий край картинки не збігається з правим,
# на землі видно сітку стиків. Нейромережа безшовність не гарантує — доробляємо кодом.
#
# Як: беремо копію, зсунуту на пів картинки (її стик тепер у центрі, а краї — суцільні),
# і змішуємо: біля країв — копія, у центрі — оригінал. Стик копії лягає туди, де її вага ~0.
import argparse
import numpy as np
from PIL import Image

ap = argparse.ArgumentParser()
ap.add_argument('src'); ap.add_argument('out')
ap.add_argument('--crop', type=float, default=1.0, help='частка ширини з центру (для стежки — без трави по краях)')
ap.add_argument('--size', type=int, default=1024)
a = ap.parse_args()

im = Image.open(a.src).convert('RGB')
if a.crop < 1.0:
    # Квадрат із центру картинки: відкидаємо краї (наприклад, траву обабіч стежки).
    w, h = im.size
    s = int(min(w, h) * a.crop)
    im = im.crop(((w - s) // 2, (h - s) // 2, (w + s) // 2, (h + s) // 2))
im = im.resize((a.size, a.size), Image.LANCZOS)

img = np.asarray(im).astype(np.float32)
n = a.size

# Вага копії: 1 біля країв, 0 у центральній зоні; перехід плавний (smoothstep).
t = np.abs(np.linspace(-1.0, 1.0, n))                  # 0 у центрі, 1 на краю
edge = np.clip((t - 0.45) / 0.45, 0.0, 1.0)
edge = edge * edge * (3 - 2 * edge)

# По черзі по осях: якщо зсунути одразу по обох, стик копії (хрест через центр)
# вилазить біля країв, де її вага 1. Окремо по x, потім по y — стик завжди там, де вага 0.
wx = edge[None, :, None]
img = img * (1 - wx) + np.roll(img, n // 2, axis=1) * wx   # тепер безшовна зліва-направо
wy = edge[:, None, None]
out = img * (1 - wy) + np.roll(img, n // 2, axis=0) * wy   # і згори-донизу (ліво-право не зіпсується)
Image.fromarray(np.clip(out, 0, 255).astype(np.uint8)).save(a.out)
print('ok', a.out)
