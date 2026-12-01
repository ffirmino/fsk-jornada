#!/bin/sh
# Backup diário do banco (pg_dump formato custom) com retenção de N dias.
# Roda em loop dentro do contêiner "backup"; o horário vem de BACKUP_HORA (padrão 02:30, horário de Brasília).
set -eu
DESTINO=/backups
RETENCAO="${BACKUP_RETENCAO_DIAS:-14}"
HORA="${BACKUP_HORA:-02:30}"

fazer_backup() {
  arquivo="$DESTINO/fsk_jornada_$(date +%Y-%m-%d_%H%M).dump"
  echo "[backup] gerando $arquivo"
  pg_dump -h postgres -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc -Z 6 -f "$arquivo.parcial"
  mv "$arquivo.parcial" "$arquivo"
  find "$DESTINO" -name 'fsk_jornada_*.dump' -mtime +"$RETENCAO" -print -delete
  echo "[backup] ok ($(du -h "$arquivo" | cut -f1))"
}

mkdir -p "$DESTINO"
[ "${1:-}" = "agora" ] && { fazer_backup; exit 0; }

while true; do
  agora=$(date +%s)
  alvo=$(date -d "$(date +%Y-%m-%d) $HORA" +%s 2>/dev/null || date -D '%Y-%m-%d %H:%M' -d "$(date +%Y-%m-%d) $HORA" +%s)
  [ "$alvo" -le "$agora" ] && alvo=$((alvo + 86400))
  echo "[backup] próximo em $(( (alvo - agora) / 60 )) min"
  sleep $((alvo - agora))
  fazer_backup || echo "[backup] FALHOU"
done
