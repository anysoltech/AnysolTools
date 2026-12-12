#!/bin/sh
# Start command for Docker and for Azure App Service (Python code deploy).
# Azure sets PORT / WEBSITES_PORT; default 8000.
cd "$(dirname "$0")"
# The GitHub Actions deploy ships dependencies pre-installed in .deps/
if [ -d .deps ]; then
  export PYTHONPATH="$PWD/.deps${PYTHONPATH:+:$PYTHONPATH}"
fi
PORT="${PORT:-${WEBSITES_PORT:-8000}}"
exec python -m uvicorn app.main:app --host 0.0.0.0 --port "$PORT" \
  --workers "${WEB_CONCURRENCY:-2}" --proxy-headers --forwarded-allow-ips="*" \
  --timeout-keep-alive 75
