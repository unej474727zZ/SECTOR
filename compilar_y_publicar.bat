@echo off
title "Maracay Destructible - Compilar Windows + Android y Publicar en VPS"
cd /d "%~dp0"
python compilar_y_publicar.py --bump-bin --deploy %*
pause
