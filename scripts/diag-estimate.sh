#!/usr/bin/env bash
# Шлях «орієнтовна тривалість»: форма → локальна база → сервер.
# Спершу створіть у застосунку завдання «Тест тривалості» з тривалістю 1 год 15 хв і зачекайте 10 с.
cd "$(dirname "$0")/.."
export PATH="$PATH:$HOME/Library/Android/sdk/platform-tools"

echo "=== 1. Журнал застосунку (очікую form='75' minutes=75; saved local=75; remote=75):"
adb logcat -d -s Lighthouse:I | tr -d '\r' | grep LH_EST | tail -10

echo; echo "=== 2. Локальна база пристрою:"
DB=$(adb shell run-as com.lighthouse.planner find . -name 'lighthouse.db3' 2>/dev/null | tr -d '\r' | head -1)
if [ -z "$DB" ]; then
  echo "бази немає (Release-збірка або дані стерто)"
else
  mkdir -p /tmp/lh-est && rm -f /tmp/lh-est/*
  for ext in "" -wal -shm; do
    adb exec-out run-as com.lighthouse.planner cat "$DB$ext" > "/tmp/lh-est/lighthouse.db3$ext" 2>/dev/null
    [ -s "/tmp/lh-est/lighthouse.db3$ext" ] || rm -f "/tmp/lh-est/lighthouse.db3$ext"
  done
  sqlite3 -separator ' | ' /tmp/lh-est/lighthouse.db3 "SELECT Title, EstimatedMinutes, SyncState FROM Tasks WHERE Title LIKE 'Тест тривалості%'"
fi

echo; echo "=== 3. Сервер:"
SA=$(grep '^MSSQL_SA_PASSWORD=' .env | cut -d= -f2-)
docker exec -e SQLCMDPASSWORD="$SA" lighthouse-db /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -d Lighthouse -W -Q "SELECT Title, EstimatedMinutes FROM Tasks WHERE Title LIKE N'Тест тривалості%' AND IsDeleted = 0"
