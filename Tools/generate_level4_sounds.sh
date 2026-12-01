#!/bin/bash
# Genera i suoni sintetici del Level 4 (segmento) in Assets/Audio/Level4/ con ffmpeg.
# Sono WAV mono 44.1 kHz (i tick sono cosi' brevi che l'MP3 aggiungerebbe ritardo di codifica).
#
# Uso: bash Tools/generate_level4_sounds.sh
#
# Suoni:
#   tick         tacca sulla striscia (il SegmentManager ne cambia il pitch: grave a sinistra, acuto a destra)
#   contact      il dito entra sulla striscia
#   leave        il dito esce dalla striscia (colpetto sommesso)
#   endpoint_a   estremo sinistro: tono grave
#   endpoint_b   estremo destro: tono acuto
#   point        punto mobile P: doppia campanella
#   grab         P afferrato
#   midpoint     P supera il punto medio (solo se attivo nel profilo)
#   (corretto, sbagliato e completato riusano i suoni di Level 1 e 2: stessi segnali in ogni livello)
set -euo pipefail

command -v ffmpeg >/dev/null || { echo "ERRORE: ffmpeg non trovato"; exit 1; }

OUT="$(cd "$(dirname "$0")/.." && pwd)/Assets/Audio/Level4"
mkdir -p "$OUT"

# tone <nome> <Hz> <durata s> <fade-in s> <fade-out s> <volume>
tone() {
  local fade_start
  fade_start=$(awk -v d="$3" -v f="$5" 'BEGIN { s = d - f; if (s < 0) s = 0; printf "%.4f", s }')
  ffmpeg -y -loglevel error -f lavfi -i "sine=frequency=$2:duration=$3:sample_rate=44100" \
    -af "afade=t=in:d=$4,afade=t=out:st=${fade_start}:d=$5,volume=$6" \
    -ar 44100 -ac 1 -c:a pcm_s16le "$OUT/$1.wav"
  echo "  + $1.wav"
}

tone tick       1800 0.030 0.002 0.026 0.9
tone contact     520 0.090 0.010 0.070 0.7
tone leave       330 0.080 0.005 0.070 0.5
tone endpoint_a  196 0.260 0.010 0.200 0.9
tone endpoint_b  587 0.260 0.010 0.200 0.8
tone grab        140 0.120 0.005 0.100 0.9
tone midpoint   1000 0.100 0.005 0.080 0.8

# point: doppia campanella 660 Hz + 880 Hz
ffmpeg -y -loglevel error \
  -f lavfi -i "sine=frequency=660:duration=0.09:sample_rate=44100" \
  -f lavfi -i "sine=frequency=880:duration=0.14:sample_rate=44100" \
  -filter_complex "[0]afade=t=out:st=0.06:d=0.03[a];[1]afade=t=out:st=0.10:d=0.04[b];[a][b]concat=n=2:v=0:a=1,volume=0.8" \
  -ar 44100 -ac 1 -c:a pcm_s16le "$OUT/point.wav"
echo "  + point.wav"

echo "Fatto: suoni in ${OUT#"$(pwd)"/}. Apri Unity per importarli."
