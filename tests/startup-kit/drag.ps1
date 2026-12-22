# Kalei - ticket 12b, criterion 7 (W10): time from the first drag-enter over the real window to the second frame, with the window edge on.
# Windows PowerShell 5.1, NOT elevated. ASCII only. Run it at the screen of the reference VM (a drag needs a hand).
# Usage (normal PowerShell, in the kit folder copied to C:\KaleiStart):
#     Set-ExecutionPolicy -Scope Process Bypass
#     .\drag.ps1
# Method of ticket 04 (W10), confirmed by the owner for 12b: a NEW PROCESS for every run, the first drag-enter of that process is the cold one (it also
# creates the Donut, which is made at the first drag), no reboots, because criterion 7 measures the reaction to the drag and not the cold start. The first
# run after the copy (cold files, Defender) is reported on its own. Kalei.App.exe --drag-marks <file> writes one JSON line after the second frame of the first drag-enter.
# For each run: wait for the window, drag ONE picture file from Explorer over the window, keep the pointer over it,
# then let go or press Esc. About 3 seconds after the drag-enter the script closes the App by itself and starts the next run.
# Other modes:  .\drag.ps1 -Report   (write the report from the rows collected so far)
param(
    [int]$Runs = 10,
    [switch]$Report,
    [string]$DataDir = ''
)
$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
if (-not $DataDir) { $DataDir = $Root }
$Out = Join-Path $DataDir 'risultati'
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Rows = Join-Path $Out 'misure-12b.jsonl'
$AppExe = Join-Path $Root 'app\Kalei.App.exe'
$LimitMs = 100

function Get-Median([double[]]$v) {
    $s = @($v | Sort-Object)
    if ($s.Count -eq 0) { return [double]::NaN }
    $m = [int][math]::Floor($s.Count / 2)
    if ($s.Count % 2 -eq 1) { return $s[$m] }
    return ($s[$m - 1] + $s[$m]) / 2
}

function Invoke-Run([int]$N) {
    $file = Join-Path $Out ('tmp-' + [guid]::NewGuid().ToString('N') + '.jsonl')
    $p = Start-Process -FilePath $AppExe -ArgumentList @('--drag-marks', ('"{0}"' -f $file)) -PassThru
    Write-Host ('Giro {0}: trascina un file immagine sulla finestra di Kalei, tienilo fermo sopra la finestra; dopo 3 secondi Kalei si chiude da solo: rilascia o premi Esc.' -f $N)
    $deadline = (Get-Date).AddSeconds(240)
    while ((Get-Date) -lt $deadline -and -not (Test-Path -LiteralPath $file) -and -not $p.HasExited) { Start-Sleep -Milliseconds 300 }
    Start-Sleep -Seconds 3   # the report is written after the second frame; this is the time to see the ring whole
    $row = $null
    if (Test-Path -LiteralPath $file) {
        try {
            $j = [IO.File]::ReadAllText($file) | ConvertFrom-Json
            $m = $j.marks
            if ($m.PSObject.Properties['dragEnter'] -and $m.PSObject.Properties['dragFrame2']) {
                $row = [ordered]@{ n = $N; whenUtc = (Get-Date).ToUniversalTime().ToString('o'); ok = $true
                    frame1Ms = [math]::Round($m.dragFrame1 - $m.dragEnter, 1); frame2Ms = [math]::Round($m.dragFrame2 - $m.dragEnter, 1)
                    enterAtMs = [math]::Round($m.dragEnter, 1); peakWorkingSetMB = $j.peakWorkingSetMB }
            }
        } catch { }
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
    }
    if (-not $row) { $row = [ordered]@{ n = $N; whenUtc = (Get-Date).ToUniversalTime().ToString('o'); ok = $false } }
    if (-not $p.HasExited) {
        try { $null = $p.CloseMainWindow() } catch { }
        if (-not $p.WaitForExit(8000)) { try { $p.Kill() } catch { } }
    }
    return $row
}

function Write-Report {
    $all = @()
    if (Test-Path -LiteralPath $Rows) { $all = @(Get-Content -LiteralPath $Rows | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json }) }
    $ok = @($all | Where-Object { $_.ok })
    $first = @($ok | Where-Object { $_.n -eq 1 })     # the first run after the copy: cold files, Defender scanning the new binaries; reported on its own
    $rest = @($ok | Where-Object { $_.n -ne 1 })
    $f2 = @($ok | ForEach-Object { [double]$_.frame2Ms })
    $f1 = @($ok | ForEach-Object { [double]$_.frame1Ms })
    $median = Get-Median $f2
    $max = if ($f2.Count) { ($f2 | Measure-Object -Maximum).Maximum } else { [double]::NaN }
    $under = @($f2 | Where-Object { $_ -le $LimitMs }).Count
    $restMedian = Get-Median @($rest | ForEach-Object { [double]$_.frame2Ms })
    $firstMs = if ($first.Count) { [double]$first[0].frame2Ms } else { [double]::NaN }
    $verdict = if ($ok.Count -ge 10 -and $median -le $LimitMs -and $max -le $LimitMs) { 'RISPETTATO' } else { 'NON dimostrato' }
    $lines = @(
        'Kalei - ticket 12b, criterio 7 (W10), bordo acceso',
        ('Giri validi: {0} su {1} (servono 10)' -f $ok.Count, $all.Count),
        ('Secondo frame dal primo drag-enter: mediana {0} ms, massimo {1} ms (soglia {2} ms), {3} su {4} sotto la soglia' -f $median, $max, $LimitMs, $under, $ok.Count),
        ('Primo frame: mediana {0} ms' -f (Get-Median $f1)),
        ('Primo giro dopo la copia (file freddi, Defender), a parte: secondo frame {0} ms; mediana degli altri giri {1} ms' -f $firstMs, $restMedian),
        ('Verdetto: {0}' -f $verdict),
        'Metodo: processo nuovo per ogni giro, primo drag-enter del processo (crea anche la ciambella), cache dei file calda.'
    )
    $lines | Set-Content -LiteralPath (Join-Path $Out 'report-12b.txt') -Encoding ASCII
    [pscustomobject]@{ valid = $ok.Count; runs = $all.Count; frame2MedianMs = $median; frame2MaxMs = $max; firstRunAfterCopyMs = $firstMs; frame2MedianWithoutFirstMs = $restMedian; limitMs = $LimitMs; verdict = $verdict; rows = $all } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'report-12b.json') -Encoding ASCII
    $lines | ForEach-Object { Write-Host $_ }
}

if (-not $Report) {
    if (-not (Test-Path -LiteralPath $AppExe)) { throw 'Kalei.App.exe non trovato in app\' }
    $have = 0
    if (Test-Path -LiteralPath $Rows) { $have = @(Get-Content -LiteralPath $Rows | Where-Object { $_.Trim() }).Count }
    for ($n = $have + 1; $n -le $Runs; $n++) {
        $row = Invoke-Run $n
        ($row | ConvertTo-Json -Compress) | Add-Content -LiteralPath $Rows -Encoding ASCII
        if ($row.ok) { Write-Host ('  secondo frame {0} ms' -f $row.frame2Ms) } else { Write-Host '  giro non valido (nessun drag-enter letto): lo ripeti con .\drag.ps1 dopo aver cancellato questa riga da misure-12b.jsonl' }
    }
    # The first start made the AppContainer profile of the Worker and the access on its folder: the uninstaller's command takes them away.
    $c = Start-Process -FilePath $AppExe -ArgumentList @('--remove-sandbox') -PassThru -Wait
    Write-Host ('Pulizia: --remove-sandbox, codice {0}' -f $c.ExitCode)
}
Write-Report
