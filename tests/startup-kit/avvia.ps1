# Kalei - ticket 10a, criterion 8: cold start of the real window on the reference VM. Windows PowerShell 5.1, NOT elevated. ASCII only.
# Usage (normal PowerShell, from the kit folder copied to C:\KaleiStart):
#     Set-ExecutionPolicy -Scope Process Bypass
#     .\avvia.ps1
# It resumes by itself after every reboot (RunOnce at the next sign-in). Other modes:  .\avvia.ps1 -Report   |   .\avvia.ps1 -Annulla
#
# Method of W7 (ticket 03c): reboot, wait 150 s of uptime, ONE start of the App, the time of the second frame read from the App itself
# (Kalei.App.exe --startup-marks <file>, the shipped binary). The first start after the copy is its own row. 10 cold starts.
# Design rules (lessons of the kits of #47, 03c and 07b):
#  - the state is written BEFORE every step that can fail or reboot the machine;
#  - measurements are only appended to stato\misure.jsonl (one JSON object per line); progress is recomputed by counting rows;
#  - nothing deletes stato\ or risultati\;
#  - no automatic sign-in, no LSA secret, no password: the VM signs in without one.
param(
    [switch]$Resume,        # used by the automatic resume (RunOnce) after each reboot
    [switch]$Annulla,       # stop the measures, clean up and write the report with what exists
    [switch]$Report,        # only write the report from the data collected so far
    [switch]$DryRun,        # host test only: no waiting, no reboot; the measures are warm and NOT valid
    [int]$Cycles = 10,      # cold starts (reboot, settle, one start)
    [int]$SettleSeconds = 150,   # uptime to wait for before the start (method W7)
    [switch]$NoReboot,      # host test only: prints REBOOT and exits instead of restarting the machine
    [int]$FakeUptime = -1,  # host test only: pretends the machine has been up this many seconds
    [string]$DataDir = ''   # where stato\ and risultati\ go (default: the kit folder)
)
$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
if (-not $DataDir) { $DataDir = $Root }
$State = Join-Path $DataDir 'stato'
$Out = Join-Path $DataDir 'risultati'
. (Join-Path $Root 'lib\common.ps1')
foreach ($d in $State, $Out) { New-Item -ItemType Directory -Force -Path $d | Out-Null }

$StatoFile = Join-Path $State 'stato.json'
$Misure = Join-Path $State 'misure.jsonl'
$EnvFile = Join-Path $State 'env.json'
$RunOnceKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce'
$AppDir = Join-Path $Root 'app'
$AppExe = Join-Path $AppDir 'Kalei.App.exe'
$WorkerExe = Join-Path $AppDir 'worker\Kalei.Worker.Builtin.exe'
$ThresholdMs = 1300      # W7, revised 2026-11-12: median of 10 cold starts at the second frame
$StartTimeoutMs = 120000
$MaxFailuresInARow = 3
$MarkOrder = @('runtime', 'main', 'frameworkReady', 'windowCreated', 'opened', 'frame1', 'frame2', 'ready')
$MarkText = @{
    runtime = 'processo creato -> primo codice gestito'
    main = 'ingresso in Main'
    frameworkReady = 'Avalonia pronta (OnFrameworkInitializationCompleted)'
    windowCreated = 'finestra creata'
    opened = 'finestra aperta'
    frame1 = 'primo frame'
    frame2 = 'secondo frame (la cifra di W7)'
    ready = 'avvio completo (recupero del journal, manifest, sandbox)'
}

# ---------------------------------------------------------------------------------------------------- state
function Get-State {
    $s = Read-JsonFile $StatoFile
    if ($s) { return $s }
    return [pscustomobject]@{ schema = 1; fase = 'ambiente'; failures = 0; attempts = 0; inCorso = $false; rebootRequestedUnix = 0; startedUtc = (Get-Date).ToUniversalTime().ToString('o') }
}
function Save-State($s) { Write-JsonAtomic $s $StatoFile }
function Get-UnixNow { return [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() }
function Get-Rows { return @(Read-JsonlRows $Misure) }
function Get-UptimeSeconds {
    if ($FakeUptime -ge 0) { return [double]$FakeUptime }
    return ((Get-Date) - (Get-CimInstance Win32_OperatingSystem).LastBootUpTime).TotalSeconds
}

function Save-RunOnce {
    $cmd = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "{0}" -Resume -Cycles {1} -SettleSeconds {2}' -f (Join-Path $Root 'avvia.ps1'), $Cycles, $SettleSeconds
    if ($DataDir -ne $Root) { $cmd += (' -DataDir "{0}"' -f $DataDir) }
    if (-not (Test-Path $RunOnceKey)) { New-Item -Path $RunOnceKey -Force | Out-Null }
    Set-ItemProperty -Path $RunOnceKey -Name 'KaleiStart10a' -Value $cmd
}
function Remove-RunOnce { Remove-ItemProperty -Path $RunOnceKey -Name 'KaleiStart10a' -ErrorAction SilentlyContinue }

# ---------------------------------------------------------------------------------------------------- one start of the App
# The App closes itself after "ready". Returns an object with Ok, Detail and, when Ok, the marks (ms from process creation), cpuMs, peakWorkingSetMB.
function Invoke-App {
    if (-not (Test-Path -LiteralPath $AppExe)) { return [pscustomobject]@{ Ok = $false; Detail = 'App mancante' } }
    $file = Join-Path $State ('marks-' + [guid]::NewGuid().ToString('N') + '.jsonl')
    $p = Start-Process -FilePath $AppExe -ArgumentList @('--startup-marks', ('"{0}"' -f $file)) -PassThru
    if (-not $p.WaitForExit($StartTimeoutMs)) {
        try { $p.Kill() } catch { }
        return [pscustomobject]@{ Ok = $false; Detail = 'l''App non si e'' chiusa entro 120 s' }
    }
    if ($p.ExitCode -ne 0) { return [pscustomobject]@{ Ok = $false; Detail = ('codice di uscita ' + $p.ExitCode) } }
    $text = ''
    if (Test-Path -LiteralPath $file) { $text = [IO.File]::ReadAllText($file); Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
    try { $j = $text | ConvertFrom-Json } catch { return [pscustomobject]@{ Ok = $false; Detail = 'riga dei marcatori non valida' } }
    if (-not $j.marks.PSObject.Properties['frame2']) { return [pscustomobject]@{ Ok = $false; Detail = 'manca il secondo frame' } }
    return [pscustomobject]@{ Ok = $true; Detail = ''; marks = $j.marks; cpuMs = $j.cpuMs; peakWorkingSetMB = $j.peakWorkingSetMB; assemblies = $j.assemblies }
}

function New-Row([string]$Kind, [int]$N, $Result, [double]$UptimeS) {
    $row = [ordered]@{ kind = $Kind; n = $N; whenUtc = (Get-Date).ToUniversalTime().ToString('o'); uptimeS = [math]::Round($UptimeS); dryRun = [bool]($DryRun -or $NoReboot -or $FakeUptime -ge 0); ok = [bool]$Result.Ok; detail = [string]$Result.Detail }
    if ($Result.Ok) { $row['marks'] = $Result.marks; $row['cpuMs'] = $Result.cpuMs; $row['peakWorkingSetMB'] = $Result.peakWorkingSetMB; $row['assemblies'] = $Result.assemblies }
    return [pscustomobject]$row
}

# ---------------------------------------------------------------------------------------------------- environment
function Get-EnvInfo {
    $cv = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $cs = Get-CimInstance Win32_ComputerSystem
    $def = 'non letto'
    try { $m = Get-MpComputerStatus -ErrorAction Stop; $def = ('protezione in tempo reale {0}, servizio {1}' -f $m.RealTimeProtectionEnabled, $m.AMServiceEnabled) } catch { }
    $displayVersion = ''
    if ($cv.PSObject.Properties['DisplayVersion']) { $displayVersion = [string]$cv.DisplayVersion }
    $r2r = Test-ReadyToRun (Join-Path $AppDir 'Kalei.App.dll')
    return [pscustomobject]@{
        os = [string]$cv.ProductName
        osVersione = $displayVersion
        build = ('{0}.{1}' -f $cv.CurrentBuild, $cv.UBR)
        cpuLogici = [int]$cs.NumberOfLogicalProcessors
        ramGB = [math]::Round($cs.TotalPhysicalMemory / 1GB, 1)
        defender = $def
        appReadyToRun = $r2r
        psVersione = [string]$PSVersionTable.PSVersion
        elevata = (Test-Elevated)
        dryRun = [bool]$DryRun
    }
}

# ---------------------------------------------------------------------------------------------------- clean-up of what the App made
# The first start creates the AppContainer profile of the Worker and the access on its folder; the uninstaller's command takes them away.
function Invoke-Cleanup {
    $result = [pscustomobject]@{ ok = $false; text = 'non eseguita' }
    try {
        $p = Start-Process -FilePath $AppExe -ArgumentList @('--remove-sandbox') -PassThru -Wait
        $result = [pscustomobject]@{ ok = ($p.ExitCode -eq 0); text = ('--remove-sandbox, codice ' + $p.ExitCode) }
    } catch { $result = [pscustomobject]@{ ok = $false; text = 'errore durante la pulizia' } }
    return $result
}

# ---------------------------------------------------------------------------------------------------- report
function Get-Stats([double[]]$Values) {
    if ($Values.Count -eq 0) { return $null }
    $sorted = @($Values | Sort-Object)
    return [pscustomobject]@{ n = $Values.Count; min = [math]::Round($sorted[0], 1); mediana = [math]::Round((Get-Median $Values), 1); max = [math]::Round($sorted[$sorted.Count - 1], 1) }
}
function Get-Mark($Row, [string]$Name) { if ($Row.marks.PSObject.Properties[$Name]) { return [double]$Row.marks.$Name } else { return [double]::NaN } }

function Write-Report($Cleanup) {
    $rows = Get-Rows
    $env0 = Read-JsonFile $EnvFile
    $first = @($rows | Where-Object { $_.kind -eq 'dopo-copia' -and $_.ok })
    $cold = @($rows | Where-Object { $_.kind -eq 'freddo' -and $_.ok })
    $failed = @($rows | Where-Object { -not $_.ok })
    $dry = ($rows | Where-Object { $_.dryRun }).Count -gt 0
    $frame2 = Get-Stats ([double[]]@($cold | ForEach-Object { Get-Mark $_ 'frame2' }))
    $ready = Get-Stats ([double[]]@($cold | ForEach-Object { Get-Mark $_ 'ready' }))
    $phases = [ordered]@{}
    foreach ($m in $MarkOrder) {
        $vals = @($cold | ForEach-Object { Get-Mark $_ $m } | Where-Object { -not [double]::IsNaN($_) })
        if ($vals.Count -gt 0) { $phases[$m] = Get-Stats ([double[]]$vals) }
    }
    $enough = $cold.Count -ge $Cycles
    $passed = $(if ($frame2) { $frame2.mediana -le $ThresholdMs } else { $null })

    $data = [pscustomobject]@{
        schema = 1
        generatoUtc = (Get-Date).ToUniversalTime().ToString('o')
        validita = $(if ($dry) { 'NON VALIDO: prova a secco, misure a caldo' } elseif (-not $enough) { 'INCOMPLETO: meno di ' + $Cycles + ' avvii a freddo' } else { 'valido' })
        ambiente = $env0
        sogliaMs = $ThresholdMs
        primoAvvioDopoCopia = $(if ($first.Count -gt 0) { $first[0] } else { $null })
        avviiAFreddo = $cold
        tentativiFalliti = $failed
        statisticheSecondoFrame = $frame2
        statisticheAvvioCompleto = $ready
        fasi = [pscustomobject]$phases
        soglia = [pscustomobject]@{ medianaSecondoFrameMs = $(if ($frame2) { $frame2.mediana } else { $null }); rispettata = $passed }
        pulizia = $Cleanup
    }

    $t = New-Object System.Text.StringBuilder
    [void]$t.AppendLine('KALEI - ticket 10a: avvio a freddo della finestra vera')
    [void]$t.AppendLine('Validita: ' + $data.validita)
    if ($env0) {
        [void]$t.AppendLine(('Macchina: {0} {1} (build {2}), {3} CPU logiche, {4} GB; {5}; App {6}; PowerShell elevata: {7}' -f $env0.os, $env0.osVersione, $env0.build, $env0.cpuLogici, $env0.ramGB, $env0.defender, $(if ($env0.appReadyToRun -eq $true) { 'ReadyToRun' } else { 'NON ReadyToRun o non determinabile' }), $env0.elevata))
    }
    [void]$t.AppendLine('')
    [void]$t.AppendLine('Tempi in ms dalla creazione del processo (metodo W7: riavvio, 150 s di assestamento, un solo avvio).')
    if ($first.Count -gt 0) { [void]$t.AppendLine(('Primo avvio dopo la copia (file nuovi, Defender): secondo frame {0} ms, avvio completo {1} ms' -f (Get-Mark $first[0] 'frame2'), (Get-Mark $first[0] 'ready'))) }
    foreach ($r in $cold) { [void]$t.AppendLine(('  freddo {0,2}: uptime {1,4} s, secondo frame {2,7} ms, avvio completo {3,7} ms' -f $r.n, $r.uptimeS, (Get-Mark $r 'frame2'), (Get-Mark $r 'ready'))) }
    if ($failed.Count -gt 0) { [void]$t.AppendLine(('  tentativi falliti: {0}' -f $failed.Count)) }
    [void]$t.AppendLine('')
    if ($frame2) {
        [void]$t.AppendLine(('SECONDO FRAME, {0} avvii a freddo: min {1}, MEDIANA {2}, max {3}' -f $frame2.n, $frame2.min, $frame2.mediana, $frame2.max))
        if ($ready) { [void]$t.AppendLine(('AVVIO COMPLETO, {0} avvii a freddo: min {1}, mediana {2}, max {3}' -f $ready.n, $ready.min, $ready.mediana, $ready.max)) }
        [void]$t.AppendLine('Dove va il tempo (mediana per fase, ms dalla creazione del processo):')
        foreach ($m in $phases.Keys) { [void]$t.AppendLine(('  {0,-15} {1,7}   {2}' -f $m, $phases[$m].mediana, $MarkText[$m])) }
        [void]$t.AppendLine('')
        if ($passed) { [void]$t.AppendLine(('SOGLIA {0} ms: RISPETTATA (mediana {1} ms).' -f $ThresholdMs, $frame2.mediana)) }
        else { [void]$t.AppendLine(('SOGLIA {0} ms: NON RISPETTATA (mediana {1} ms). Si riconsiderano 03d (rendering software), AOT (38) e le altre leve di 03c prima di toccare la soglia.' -f $ThresholdMs, $frame2.mediana)) }
    } else { [void]$t.AppendLine('Nessuna misura a freddo valida.') }
    [void]$t.AppendLine('')
    [void]$t.AppendLine(('Pulizia (profilo AppContainer del Worker e accesso alla sua cartella): {0}' -f $(if ($Cleanup.ok) { 'ok' } else { 'NON confermata' })))

    $textOut = Protect-Text $t.ToString() $Root
    $jsonOut = Protect-Text (ConvertTo-Json -InputObject $data -Depth 8) $Root
    if (-not ((Test-TextClean $textOut) -and (Test-TextClean $jsonOut))) {
        Write-Bad 'Il report contiene ancora nome utente, nome del computer o un percorso personale: NON scritto. Dati grezzi in stato\.'
        return $false
    }
    Write-TextFile (Join-Path $Out 'report-10a.txt') $textOut
    Write-TextFile (Join-Path $Out 'report-10a.json') $jsonOut
    Copy-Item -LiteralPath $Misure -Destination (Join-Path $Out 'misure-10a.jsonl') -Force -ErrorAction SilentlyContinue
    Write-Good ('Report scritto in ' + $Out)
    return $true
}

function Copy-ToHost {
    $dest = '\\tsclient\E\Kalei\vm-10a\risultati'
    if (Test-Path '\\tsclient\E') {
        try {
            New-Item -ItemType Directory -Force -Path $dest | Out-Null
            Copy-Item -Path (Join-Path $Out '*') -Destination $dest -Force
            Write-Good ('Report copiato nel disco E: del PC (' + $dest + ').')
            return
        } catch { Write-Warn 'Copia automatica non riuscita.' }
    }
    Write-Warn 'Il disco E: del PC non e'' condiviso (serve la sessione avanzata). Copia a mano dalla VM:'
    Write-Info ('  ' + $Out + '\report-10a.json, report-10a.txt, misure-10a.jsonl   ->   E:\Kalei\vm-10a\risultati\')
}

function Finish([bool]$Cancelled) {
    Write-Step 'Fine: pulizia e report'
    Remove-RunOnce
    $cleanup = Invoke-Cleanup
    $s = Get-State
    $s.fase = 'fine'
    $s.inCorso = $false
    Save-State $s
    $ok = Write-Report $cleanup
    if ($ok) { Copy-ToHost }
    if (-not $cleanup.ok) { Write-Warn 'La pulizia non e'' confermata: dopo aver messo al sicuro il report torna al checkpoint della VM.' }
    Write-Info 'Quando i file sono sul PC, scrivi a Claude: "Ho il report 10a, leggi E:\Kalei\vm-10a\risultati\report-10a.json"'
}

# ---------------------------------------------------------------------------------------------------- main
if (Test-Elevated) { Write-Bad 'Questa PowerShell e'' ELEVATA: chiudila e apri una PowerShell normale.'; exit 1 }
foreach ($f in $AppExe, $WorkerExe) {
    if (-not (Test-Path -LiteralPath $f)) { Write-Bad ('File del kit mancante: ' + (Split-Path -Leaf $f)); exit 1 }
}
if ($Report) { $c = Invoke-Cleanup; [void](Write-Report $c); exit 0 }
if ($Annulla) { Finish $true; exit 0 }

$s = Get-State
Write-Info ('Fase: ' + $s.fase)
while ($true) {
    $s = Get-State
    switch ($s.fase) {
        'ambiente' {
            Write-Step 'Ambiente'
            Write-JsonAtomic (Get-EnvInfo) $EnvFile
            $s.fase = 'dopo-copia'; Save-State $s
        }
        'dopo-copia' {
            Write-Step 'Primo avvio dopo la copia (file nuovi: Defender li scansiona; set-up della sandbox incluso)'
            $s.fase = 'freddo'; Save-State $s     # written before: a crash here does not repeat the "first start"
            $r = Invoke-App
            Add-JsonlRow (New-Row 'dopo-copia' 0 $r (Get-UptimeSeconds)) $Misure
            if ($r.Ok) { Write-Info ('Secondo frame {0} ms, avvio completo {1} ms' -f $r.marks.frame2, $r.marks.ready) } else { Write-Warn ('Primo avvio non riuscito: ' + $r.Detail) }
        }
        'freddo' {
            $rows = Get-Rows
            $done = @($rows | Where-Object { $_.kind -eq 'freddo' -and $_.ok }).Count
            if ($done -ge $Cycles) { $s.fase = 'fine'; Save-State $s; continue }
            if ($s.failures -ge $MaxFailuresInARow -or $s.attempts -ge ($Cycles + 8)) { Write-Warn 'Troppi tentativi senza una misura valida: mi fermo.'; $s.fase = 'fine'; Save-State $s; continue }

            if ($DryRun) {
                Write-Step ('Avvio a caldo {0} di {1} (prova a secco: NON valido)' -f ($done + 1), $Cycles)
                $r = Invoke-App
                Add-JsonlRow (New-Row 'freddo' ($done + 1) $r (Get-UptimeSeconds)) $Misure
                $s.attempts++; $s.failures = $(if ($r.Ok) { 0 } else { $s.failures + 1 }); Save-State $s
                continue
            }

            $bootUnix = (Get-UnixNow) - [long](Get-UptimeSeconds)
            if ($s.inCorso -and $bootUnix -ge ($s.rebootRequestedUnix - 5)) {
                # We are after the reboot that was asked for: wait for the desktop to settle, then ONE start.
                $wait = $SettleSeconds - (Get-UptimeSeconds)
                Write-Step ('Avvio a freddo {0} di {1}: assestamento ({2:N0} s ancora)' -f ($done + 1), $Cycles, [math]::Max(0, $wait))
                if ($wait -gt 0) { Start-Sleep -Seconds ([int][math]::Ceiling($wait)) }
                $s.attempts++; $s.inCorso = $false; Save-State $s     # written before the start
                $uptime = Get-UptimeSeconds
                $r = Invoke-App
                Add-JsonlRow (New-Row 'freddo' ($done + 1) $r $uptime) $Misure
                if ($r.Ok) { $s.failures = 0; Write-Info ('Secondo frame {0} ms, avvio completo {1} ms (uptime {2:N0} s)' -f $r.marks.frame2, $r.marks.ready, $uptime) } else { $s.failures++; Write-Warn ('Avvio non riuscito: ' + $r.Detail) }
                Save-State $s
                continue
            }

            # Before the reboot: write the state and the resume entry first, then restart.
            Write-Step ('Riavvio per l''avvio a freddo {0} di {1}' -f ($done + 1), $Cycles)
            $s.inCorso = $true; $s.rebootRequestedUnix = (Get-UnixNow); Save-State $s
            Save-RunOnce
            Write-Info 'La VM si riavvia tra 10 secondi. Dopo il riavvio entra (senza password) e NON toccare nulla: lo script riprende da solo.'
            if ($NoReboot) { Write-Info 'REBOOT (test)'; exit 0 }
            & shutdown.exe /r /t 10 /c 'Kalei 10a: avvio a freddo'
            Start-Sleep -Seconds 60
            exit 0
        }
        default { Finish $false; exit 0 }
    }
}
