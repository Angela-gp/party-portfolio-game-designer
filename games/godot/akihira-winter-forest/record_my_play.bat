@echo off
chcp 65001 >nul
set "ROOT=%~dp0..\..\.."
set "GODOT="
for %%f in ("%ROOT%\tools\Godot*.exe") do set "GODOT=%%f"
if not defined GODOT (
  echo Не найден Godot. Скачай Godot 4.3 для Windows с godotengine.org
  echo и распакуй .exe в папку tools рядом с папками games и recordings.
  pause
  exit /b 1
)
if not exist "%ROOT%\recordings" mkdir "%ROOT%\recordings"
echo Запись твоей игры. Закрой окно игры, чтобы остановить запись.
"%GODOT%" --path "%~dp0." --write-movie "%ROOT%\recordings\akihira_play.avi" --fixed-fps 60
echo Готово: %ROOT%\recordings\akihira_play.avi
pause
