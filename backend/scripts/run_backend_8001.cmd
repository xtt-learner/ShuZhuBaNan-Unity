@echo off
setlocal
set "PUBLIC_BASE_URL=http://127.0.0.1:8001"
cd /d "%~dp0.."
if not exist ".venv\Scripts\python.exe" (
    echo Create the Python virtual environment in backend first.
    exit /b 1
)
".venv\Scripts\python.exe" -m uvicorn app.main:app --host 0.0.0.0 --port 8001
