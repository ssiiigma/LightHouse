#!/usr/bin/env bash
# Перевірка серверної частини без застосунку: чи зберігається тривалість і чи з'являється порада про нестачу часу.
# Запуск: ./scripts/api-estimate-check.sh [email] [пароль]   (типово контрольний акаунт)
HOST="${HOST:-http://localhost:5080}"
EMAIL="${1:-control2.test@example.com}"
PASS="${2:-Test!2026pass}"

TOKEN=$(curl -s -X POST "$HOST/api/auth/login" -H 'Content-Type: application/json' \
  -d "{\"email\":\"$EMAIL\",\"password\":\"$PASS\"}" | python3 -c "import sys,json; print(json.load(sys.stdin)['accessToken'])")
[ -z "$TOKEN" ] && { echo "Не вдалося увійти (перевірте email і пароль)"; exit 1; }

ID=$(python3 -c "import uuid; print(uuid.uuid4())")
NOW=$(date -u +%Y-%m-%dT%H:%M:%SZ)
DL=$(date -u -v+2H +%Y-%m-%dT%H:%M:%SZ)
BODY="{\"title\":\"Реферат через API\",\"description\":null,\"deadlineUtc\":\"$DL\",\"priority\":0,\"categoryId\":null,\"reminderAtUtc\":null,\"completedAtUtc\":null,\"estimatedMinutes\":480,\"subtasks\":[],\"clientUpdatedAtUtc\":\"$NOW\"}"

echo "1) Створення завдання (тривалість 480 хв, дедлайн +2 год): HTTP $(curl -s -o /dev/null -w '%{http_code}' -X PUT "$HOST/api/tasks/$ID" -H 'Content-Type: application/json' -H "Authorization: Bearer $TOKEN" -d "$BODY")   (очікую 200)"
echo "2) Що зберіг сервер:"
curl -s "$HOST/api/tasks" -H "Authorization: Bearer $TOKEN" | python3 -c "
import sys, json
for t in json.load(sys.stdin):
    if t['title'] == 'Реферат через API':
        print('   ', t['title'], '| estimatedMinutes =', t.get('estimatedMinutes'), '| priority =', t.get('priority'))"
echo "3) Поради сервера щодо обмежень (очікую запис про нестачу часу):"
curl -s "$HOST/api/recommendations/ranking" -H "Authorization: Bearer $TOKEN" | python3 -c "
import sys, json
d = json.load(sys.stdin)
print('   resolutions:', [(r.get('kind'), len(r.get('taskIds', []))) for r in d.get('resolutions', [])] or 'порожньо')"
