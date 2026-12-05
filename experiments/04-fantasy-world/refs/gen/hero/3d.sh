#!/bin/sh
# Герой A → 3D (30 кр) → спрощення до 30 тис. трикутників (5 кр) → скелет 1.62 м (5 кр). Запуск з теки 04-fantasy-world.
set -e
export PYTHONUTF8=1
M=../01-before-inspection/tools/meshy3d.py
O=refs/gen/hero/3d
python $M model refs/gen/hero/hero_a.png $O
MID=$(python -c "import json;print(json.load(open('$O/model_task.json'))['id'])")
python $M remesh $MID $O 30000
RID=$(python -c "import json;print(json.load(open('$O/remesh_task.json'))['id'])")
python $M rig $RID $O 1.62
echo DONE
