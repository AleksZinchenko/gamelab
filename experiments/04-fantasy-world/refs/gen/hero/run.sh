#!/bin/sh
# Концепти героя (3 × 9 кр) і новий кущ (9 кр) — nano-banana-pro, еталон стилю key art. Запуск з теки 04-fantasy-world.
export PYTHONUTF8=1
G=../01-before-inspection/tools/gen_raw.py
R=refs/gen/01_keyart_nano-banana-pro.png
for t in a b c; do
  python $G "hero_$t" "refs/prompts/hero_$t.txt" "refs/gen/hero/hero_$t.png" --ref $R --size 1024x1024 --model nano-banana-pro 2>&1 | tail -n 1 &
done
python $G veg_bush2 refs/prompts/veg_bush.txt refs/gen/veg/veg_bush2.png --ref $R --size 1024x1024 --model nano-banana-pro 2>&1 | tail -n 1
wait
