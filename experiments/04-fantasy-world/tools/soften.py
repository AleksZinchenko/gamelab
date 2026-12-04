# tools/soften.py — прибирає з безшовної текстури великий «малюнок» (купини, що стоять рядами), лишаючи дрібні штрихи.
#   python -P tools/soften.py IN.png OUT.png [BIG=40] [FINE=6] [DETAIL=0.6]
#
# Навіщо: на великій площі текстура повторюється кожні 12–17 м, і великі однакові купини складаються в «грядки».
# Як: результат = сильно розмита картинка (лише плями кольору, радіус BIG)
#                + дрібні деталі (картинка мінус її легке розмиття радіусом FINE) × DETAIL.
# Розмиваємо копію, складену 3×3 плиткою, і вирізаємо середину — так край лишається безшовним.
import sys
import numpy as np
from PIL import Image, ImageFilter

src, out = sys.argv[1], sys.argv[2]
big = float(sys.argv[3]) if len(sys.argv) > 3 else 40
fine = float(sys.argv[4]) if len(sys.argv) > 4 else 6
detail = float(sys.argv[5]) if len(sys.argv) > 5 else 0.6

img = Image.open(src).convert('RGB')
w, h = img.size


def blur_wrapped(im, r):
    # 3×3 плитка → розмиття → середня клітинка: розмиття «перетікає» через край, як у плитки на землі
    tile = Image.new('RGB', (w * 3, h * 3))
    for i in range(3):
        for j in range(3):
            tile.paste(im, (i * w, j * h))
    return np.asarray(tile.filter(ImageFilter.GaussianBlur(r)).crop((w, h, 2 * w, 2 * h))).astype(np.float32)


orig = np.asarray(img).astype(np.float32)
base = blur_wrapped(img, big)                       # лише плями кольору
fine_detail = orig - blur_wrapped(img, fine)        # лише дрібні штрихи (травинки), без купин
res = base + fine_detail * detail
Image.fromarray(np.clip(res, 0, 255).astype(np.uint8)).save(out)
print('ok', out)
