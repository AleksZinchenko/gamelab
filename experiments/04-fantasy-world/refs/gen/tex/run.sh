#!/bin/sh
# Пачка текстур землі для 04 (6 × 9 кр, nano-banana-pro). Запуск з теки 04-fantasy-world.
export PYTHONUTF8=1
bal(){ python - <<'PY'
import os,json,urllib.request
k=[l.split('=',1)[1].strip() for l in open('../../.env',encoding='utf-8') if l.startswith('MESHY_API_KEY=')][0]
r=urllib.request.Request('https://api.meshy.ai/openapi/v1/balance',headers={'Authorization':'Bearer '+k})
print('balance', json.load(urllib.request.urlopen(r)).get('balance'))
PY
}
bal
for t in grass moss rock dirt sand path; do
  python ../01-before-inspection/tools/gen_raw.py "tex_$t" "refs/prompts/tex_$t.txt" "refs/gen/tex/tex_$t.png" \
    --ref refs/gen/01_keyart_nano-banana-pro.png --size 1024x1024 --model nano-banana-pro 2>&1 | tail -n 1
done
bal
