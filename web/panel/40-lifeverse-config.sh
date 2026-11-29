#!/bin/sh
# writes the address of the API where the pages read it, when the container starts
set -eu
url="${API_URL:-}"
url="${url%/}"
case "$url" in
  https://*|http://*) ;;
  "") echo "lifeverse: API_URL is empty; the panel will call its own address" >&2 ;;
  *) echo "lifeverse: API_URL must start with https:// (or http://)" >&2; exit 1 ;;
esac
case "$url" in
  *[\"\'\\\<\>\;\ ]*) echo "lifeverse: API_URL has characters that are not allowed" >&2; exit 1 ;;
esac
printf 'window.LIFEVERSE = { api: "%s" };\n' "$url" > /usr/share/nginx/html/config.js
