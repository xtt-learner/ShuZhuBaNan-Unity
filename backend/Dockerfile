FROM python:3.13-slim
WORKDIR /app
ENV PYTHONDONTWRITEBYTECODE=1
ENV PYTHONUNBUFFERED=1
COPY requirements.txt ./requirements.txt
RUN pip install --no-cache-dir -r requirements.txt
COPY app/*.py ./app/
COPY app/models/*.py ./app/models/
COPY app/routers/*.py ./app/routers/
COPY app/services/*.py ./app/services/
COPY app/utils/*.py ./app/utils/
COPY scripts/*.py ./scripts/
COPY com.py ./com.py
