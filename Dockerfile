# Anysol PDF Suite - container image for Azure App Service (Web App for Containers)
ARG BASE_IMAGE=python:3.13-slim
FROM ${BASE_IMAGE}

# Set INSTALL_OFFICE=false for a much smaller image without Office/HTML to PDF.
ARG INSTALL_OFFICE=true
# OCR languages (Tesseract codes). Set to "" to leave OCR out.
ARG OCR_LANGS="eng hin tel tam kan mar ben fra deu spa ara"

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PORT=8000 \
    WEB_CONCURRENCY=2 \
    TEMP_DIR=/tmp \
    HOME=/tmp

RUN if [ "$INSTALL_OFFICE" = "true" ]; then \
      apt-get update && apt-get install -y --no-install-recommends \
        libreoffice-writer-nogui libreoffice-calc-nogui libreoffice-impress-nogui \
        fonts-dejavu fonts-liberation fonts-noto-core \
      && rm -rf /var/lib/apt/lists/*; \
    fi
RUN if [ -n "$OCR_LANGS" ]; then \
      apt-get update && apt-get install -y --no-install-recommends tesseract-ocr \
        $(for l in $OCR_LANGS; do printf 'tesseract-ocr-%s ' "$(echo $l | tr _ -)"; done) \
      && rm -rf /var/lib/apt/lists/*; \
    fi

WORKDIR /srv
COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt

COPY app ./app
COPY startup.sh .
RUN chmod +x startup.sh && useradd --system --uid 10001 anysol
USER anysol

EXPOSE 8000
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s \
  CMD python -c "import urllib.request,os; urllib.request.urlopen(f'http://127.0.0.1:{os.environ.get(\"PORT\",\"8000\")}/healthz')" || exit 1

CMD ["./startup.sh"]
