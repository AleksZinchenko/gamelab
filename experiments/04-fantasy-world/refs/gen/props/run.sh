#!/bin/sh
# Предмети й живність для острова: 8 концептів (9 кр) → 8 моделей Smart Topology (15 кр). Запуск з теки 04-fantasy-world.
export PYTHONUTF8=1
G=../01-before-inspection/tools/gen_raw.py
M=../01-before-inspection/tools/meshy3d.py
R=refs/gen/01_keyart_nano-banana-pro.png
gen() {   # $1 — назва, $2 — трикутників
  [ -f refs/gen/props/prop_$1.png ] || python $G "prop_$1" "refs/prompts/prop_$1.txt" "refs/gen/props/prop_$1.png" --ref $R --size 1024x1024 --model nano-banana-pro > refs/gen/props/$1.log 2>&1
  [ -f refs/gen/props/3d/$1/model.fbx ] || python $M prop "refs/gen/props/prop_$1.png" "refs/gen/props/3d/$1" $2 >> refs/gen/props/$1.log 2>&1
  echo "$1: $(tail -n 1 refs/gen/props/$1.log)"
}
gen boulder 3000 & gen stones 4000 & gen log 4000 & gen stump 4000 &
gen flowerbush 6000 & gen bird 2000 & gen fish 1500 & gen barrel 3000 &
wait
