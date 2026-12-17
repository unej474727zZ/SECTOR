<#
.SYNOPSIS
    Monitor en vivo con auto-scroll para todos los procesos en backend (compilacion + tareas Antigravity).
.DESCRIPTION
    Resuelve el error de "Path es null" en Get-Content vigilando automaticamente:
      1) D:\sector\sector-5\build\compilacion_live.log (stream en vivo de compilar_y_publicar.py)
      2) El log mas reciente task-*.log en C:\Users\ildem\.gemini\antigravity\brain\*\.system_generated\tasks\
    Cambia automaticamente al log activo apenas arranca un proceso nuevo y hace auto-scroll continuo con colores.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File "D:\sector\sector-5\ver_procesos_live.ps1"
#>
param(
    [int]$UltimasLineas = 35,
    [int]$TestSegundos = 0
)

$ErrorActionPreference = "SilentlyContinue"
try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch {}
try { $Host.UI.RawUI.WindowTitle = "SECTOR 5 - Monitor LIVE Backend (Auto-Scroll)" } catch {}

$buildLiveLog = "D:\sector\sector-5\build\compilacion_live.log"
$brainRoot    = Join-Path $env:USERPROFILE ".gemini\antigravity\brain"

function Write-ColorLine([string]$line) {
    if ($null -eq $line) { return }
    $color = "Gray"
    if ($line -match "(?i)\b(ERROR|FAILED|EXCEPTION|FATAL|CRASH|fallo)\b") {
        $color = "Red"
    } elseif ($line -match "(?i)\b(WARN|WARNING|ADVERTENCIA)\b") {
        $color = "Yellow"
    } elseif ($line -match "(?i)(\[1/4\]|\[2/4\]|\[3/4\]|\[4/4\]|\[ADB\]|\[LIVE\]|===|>>|COMPILACI|Exportando|Empaquetando)") {
        $color = "Cyan"
    } elseif ($line -match "(?i)\b(Success|OK|PASSED|COMPLETADO|Verificado|verificada|Installed|BUILD SUCCESSFUL|0 Error)\b") {
        $color = "Green"
    } elseif ($line -match "(?i)(Godot|dotnet|gradle|zipalign|apksigner|adb|retarget|katana)") {
        $color = "White"
    }
    Write-Host $line -ForegroundColor $color
}

function Get-BestLiveLog {
    $candidates = New-Object System.Collections.Generic.List[System.IO.FileInfo]

    if (Test-Path -LiteralPath $buildLiveLog) {
        $fi = Get-Item -LiteralPath $buildLiveLog -ErrorAction SilentlyContinue
        if ($fi) { [void]$candidates.Add($fi) }
    }

    if (Test-Path -LiteralPath $brainRoot) {
        $convDirs = Get-ChildItem -LiteralPath $brainRoot -Directory -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 4
        foreach ($cd in $convDirs) {
            $tdir = Join-Path $cd.FullName ".system_generated\tasks"
            if (Test-Path -LiteralPath $tdir) {
                $logs = Get-ChildItem -LiteralPath $tdir -Filter "task-*.log" -File -ErrorAction SilentlyContinue |
                    Where-Object { $_.Length -gt 0 } |
                    Sort-Object LastWriteTime -Descending |
                    Select-Object -First 3
                foreach ($lg in $logs) {
                    [void]$candidates.Add($lg)
                }
            }
        }
    }

    if ($candidates.Count -eq 0) { return $null }

    # Preferir el archivo modificado mas recientemente; si compilacion_live.log esta dentro de 4s del mas reciente, priorizarlo
    $sorted = $candidates | Sort-Object LastWriteTime -Descending
    $newest = $sorted[0]
    $liveFi = $candidates | Where-Object { $_.FullName -ieq $buildLiveLog } | Select-Object -First 1
    if ($liveFi -and $newest.FullName -ine $buildLiveLog) {
        $diffSec = ($newest.LastWriteTime - $liveFi.LastWriteTime).TotalSeconds
        if ($diffSec -le 4.0) { return $liveFi }
    }
    return $newest
}

Write-Host "======================================================================" -ForegroundColor DarkCyan
Write-Host "  SECTOR 5 - MONITOR EN VIVO DE PROCESOS BACKEND (AUTO-SCROLL ACTIVO) " -ForegroundColor Cyan
Write-Host "  Vigila compilacion_live.log + tareas activas | Ctrl+C para salir    " -ForegroundColor DarkGray
Write-Host "======================================================================" -ForegroundColor DarkCyan

$currentPath = $null
$currentPos  = [long]0
$lastCheck   = [DateTime]::MinValue
$startTime   = Get-Date
$waitingMsgShown = $false

while ($true) {
    if ($TestSegundos -gt 0 -and ((Get-Date) - $startTime).TotalSeconds -ge $TestSegundos) {
        Write-Host "`n[LIVE] Prueba de monitor finalizada correctamente." -ForegroundColor Green
        break
    }

    $now = Get-Date
    if (($now - $lastCheck).TotalMilliseconds -ge 900) {
        $lastCheck = $now
        $best = Get-BestLiveLog
        if ($null -eq $best) {
            if (-not $waitingMsgShown) {
                Write-Host "[LIVE] Esperando a que inicie un proceso de compilacion o tarea en backend..." -ForegroundColor DarkYellow
                $waitingMsgShown = $true
            }
            Start-Sleep -Milliseconds 350
            continue
        }
        $waitingMsgShown = $false

        if ($currentPath -ine $best.FullName) {
            $currentPath = $best.FullName
            $currentPos = 0
            Write-Host ""
            Write-Host "----------------------------------------------------------------------" -ForegroundColor DarkCyan
            Write-Host ("[LIVE {0}] Conectado a: {1}" -f (Get-Date -Format "HH:mm:ss"), $currentPath) -ForegroundColor Cyan
            Write-Host "----------------------------------------------------------------------" -ForegroundColor DarkCyan

            # Mostrar ultimas N lineas iniciales y fijar el cursor al final exacto
            try {
                $fs = [System.IO.File]::Open($currentPath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
                try {
                    $sr = New-Object System.IO.StreamReader($fs, [System.Text.Encoding]::UTF8, $true)
                    $all = New-Object System.Collections.Generic.List[string]
                    while (-not $sr.EndOfStream) {
                        [void]$all.Add($sr.ReadLine())
                    }
                    $currentPos = $fs.Position
                    $startIdx = [Math]::Max(0, $all.Count - $UltimasLineas)
                    for ($i = $startIdx; $i -lt $all.Count; $i++) {
                        Write-ColorLine $all[$i]
                    }
                } finally {
                    $fs.Dispose()
                }
            } catch {}
        }
    }

    if ($currentPath -and (Test-Path -LiteralPath $currentPath)) {
        try {
            $fiNow = Get-Item -LiteralPath $currentPath -ErrorAction SilentlyContinue
            if ($fiNow) {
                if ($fiNow.Length -lt $currentPos) {
                    # El archivo fue truncado (nueva compilacion en compilacion_live.log)
                    $currentPos = 0
                    Write-Host ""
                    Write-Host ("[LIVE {0}] Nueva ejecucion detectada en {1}" -f (Get-Date -Format "HH:mm:ss"), (Split-Path $currentPath -Leaf)) -ForegroundColor Cyan
                }
                if ($fiNow.Length -gt $currentPos) {
                    $fs = [System.IO.File]::Open($currentPath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
                    try {
                        [void]$fs.Seek($currentPos, [System.IO.SeekOrigin]::Begin)
                        $sr = New-Object System.IO.StreamReader($fs, [System.Text.Encoding]::UTF8, $true)
                        while (-not $sr.EndOfStream) {
                            $ln = $sr.ReadLine()
                            Write-ColorLine $ln
                        }
                        $currentPos = $fs.Position
                    } finally {
                        $fs.Dispose()
                    }
                }
            }
        } catch {}
    }

    Start-Sleep -Milliseconds 180
}
