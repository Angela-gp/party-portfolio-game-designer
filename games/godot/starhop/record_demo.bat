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
echo Запись демо: игра проходит сама, окно закроется после финала.
"%GODOT%" --path "%~dp0." --resolution 720x1280 --write-movie "%ROOT%\recordings\starhop_demo.avi" --fixed-fps 60 -- --demo --seed=1
echo Готово: %ROOT%\recordings\starhop_demo.avi
pause
