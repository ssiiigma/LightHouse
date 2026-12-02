#!/usr/bin/env bash
# Демонстрація заходів безпеки на працюючому API (таблиця 3.25 пояснювальної записки).
# Запуск: ./scripts/security-demo.sh  (API має працювати на http://localhost:5080 зі стандартними лімітами запитів)
HOST="${HOST:-http://localhost:5080}"
PASS='Demo!Pass-12345'
STAMP=$(date +%s)
JSON='Content-Type: application/json'

status() { curl -s -o /dev/null -w '%{http_code}' "$@"; }
field() { python3 -c "import sys,json; print(json.load(sys.stdin)$1)"; }
register() {
  curl -s -X POST "$HOST/api/auth/register" -H "$JSON" -d "{\"name\":\"Demo\",\"email\":\"$1\",\"password\":\"$PASS\"}"
}
login_status() { status -X POST "$HOST/api/auth/login" -H "$JSON" -d "{\"email\":\"$1\",\"password\":\"$2\"}"; }

echo "=== Захист доступу ==="
echo "1) Запит без токена: HTTP $(status "$HOST/api/tasks")   (очікується - 401)"

A=$(register "demo-a-$STAMP@example.com"); B=$(register "demo-b-$STAMP@example.com")
TA=$(echo "$A" | field "['accessToken']"); RA=$(echo "$A" | field "['refreshToken']"); TB=$(echo "$B" | field "['accessToken']")
LIFE=$(python3 - "$TA" <<'PY'
import sys, json, base64, time
payload = sys.argv[1].split('.')[1]
payload += '=' * (-len(payload) % 4)
print(round((json.loads(base64.urlsafe_b64decode(payload))['exp'] - time.time()) / 60))
PY
)
echo "2) Час життя access-токена: близько $LIFE хв   (очікується - 15)"
echo "3) Підроблений токен: HTTP $(status -H "Authorization: Bearer ${TA:0:${#TA}-3}AAA" "$HOST/api/tasks")   (очікується - 401)"

NEW=$(curl -s -X POST "$HOST/api/auth/refresh" -H "$JSON" -d "{\"refreshToken\":\"$RA\"}")
echo "4) Оновлення сеансу видало новий токен: $(echo "$NEW" | field "['accessToken']" >/dev/null 2>&1 && echo так || echo ні)"
echo "   Повторне використання старого refresh-токена: HTTP $(status -X POST "$HOST/api/auth/refresh" -H "$JSON" -d "{\"refreshToken\":\"$RA\"}")   (очікується - 401: токен замінюється)"

echo; echo "=== Ізоляція даних користувачів ==="
TASK=$(python3 -c "import uuid; print(uuid.uuid4())")
NOWISO=$(date -u +%Y-%m-%dT%H:%M:%SZ)
BODY="{\"title\":\"Приватне завдання\",\"description\":null,\"deadlineUtc\":null,\"priority\":1,\"categoryId\":null,\"reminderAtUtc\":null,\"completedAtUtc\":null,\"estimatedMinutes\":30,\"subtasks\":[],\"clientUpdatedAtUtc\":\"$NOWISO\"}"
echo "5) Користувач A створює завдання: HTTP $(status -X PUT "$HOST/api/tasks/$TASK" -H "$JSON" -H "Authorization: Bearer $TA" -d "$BODY")   (очікується - 200)"
echo "   Користувач B змінює чуже завдання: HTTP $(status -X PUT "$HOST/api/tasks/$TASK" -H "$JSON" -H "Authorization: Bearer $TB" -d "$BODY")   (очікується - 404)"
echo "   Користувач B видаляє чуже завдання: HTTP $(status -X DELETE "$HOST/api/tasks/$TASK" -H "Authorization: Bearer $TB")   (очікується - 404)"

echo; echo "Пауза 61 с (скидання лічильника обмеження частоти)..."; sleep 61
echo; echo "=== Блокування після невдалих входів ==="
C="demo-c-$STAMP@example.com"; register "$C" >/dev/null
for i in 1 2 3 4 5; do echo "   невдала спроба $i: HTTP $(login_status "$C" 'wrong-password')   (очікується - 401)"; done
echo "6) Вхід із ПРАВИЛЬНИМ паролем після 5 невдалих: HTTP $(login_status "$C" "$PASS")   (очікується - 423: акаунт заблоковано на 15 хв)"

echo; echo "Пауза 61 с..."; sleep 61
echo; echo "=== Обмеження частоти запитів ==="
printf "7) 12 запитів входу підряд: "
for i in $(seq 1 12); do printf "%s " "$(login_status 'nobody@example.com' 'wrong')"; done; echo
echo "   (очікується - десять 401, далі 429)"
echo "   Заголовок відповіді: $(curl -s -i -X POST "$HOST/api/auth/login" -H "$JSON" -d '{"email":"nobody@example.com","password":"wrong"}' | grep -i '^retry-after' | tr -d '\r')"
