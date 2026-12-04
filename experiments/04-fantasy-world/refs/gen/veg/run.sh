#!/bin/sh
# Концепти рослинності для 04 (6 × 9 кр, nano-banana-pro) — референси для image-to-3D. Запуск з теки 04-fantasy-world.
export PYTHONUTF8=1
bal(){ python - <<'PY'
import os,json,urllib.request
k=[l.split('=',1)[1].strip() for l in open('../../.env',encoding='utf-8') if l.startswith('MESHY_API_KEY=')][0]
r=urllib.request.Request('https://api.meshy.ai/openapi/v1/balance',headers={'Authorization':'Bearer '+k})
print('balance', json.load(urllib.request.urlopen(r)).get('balance'))
PY
}
bal
for t in tree jungle palm bush fern giant; do
  python ../01-before-inspection/tools/gen_raw.py "veg_$t" "refs/prompts/veg_$t.txt" "refs/gen/veg/veg_$t.png" \
    --ref refs/gen/01_keyart_nano-banana-pro.png --size 1024x1024 --model nano-banana-pro 2>&1 | tail -n 1
done
bal
