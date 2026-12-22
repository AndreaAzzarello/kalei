# Builds the kit for the reference VM (ticket 10a, criterion 8: cold start of the real window). Windows PowerShell 5.1 or PowerShell 7. ASCII only.
#     .\tests\startup-kit\build-kit.ps1                          # -> E:\Kalei\vm-12b (E:\Kalei\vm-<ticket>)
#     .\tests\startup-kit\build-kit.ps1 -Target C:\some\dir
# The App and the Worker are published as they ship (self-contained, trimmed, ReadyToRun), each in its own folder: app\ and app\worker\.
# Replaces app\, lib\, avvia.ps1 and LEGGIMI.txt. NEVER touches stato\ or risultati\ (data is never deleted).
param([string]$Target = 'E:\Kalei\vm-12b')
$ErrorActionPreference = 'Stop'
$kit = $PSScriptRoot
$repo = (Resolve-Path (Join-Path $kit '..\..')).Path

function Publish([string]$Project, [string]$To) {
    & dotnet publish (Join-Path $repo $Project) -c Release -r win-x64 --self-contained -p:TreatWarningsAsErrors=true -o $To
    if ($LASTEXITCODE -ne 0) { throw "publish of $Project failed" }
}

New-Item -ItemType Directory -Force -Path $Target | Out-Null
foreach ($sub in 'app', 'lib') {
    $p = Join-Path $Target $sub
    if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force }
}

Publish 'src\Kalei.App' (Join-Path $Target 'app')
Publish 'src\Kalei.Worker.Builtin' (Join-Path $Target 'app\worker')

Copy-Item -LiteralPath (Join-Path $kit 'avvia.ps1') -Destination $Target -Force
Copy-Item -LiteralPath (Join-Path $kit 'drag.ps1') -Destination $Target -Force # ticket 12b, W10
Copy-Item -LiteralPath (Join-Path $kit 'LEGGIMI.txt') -Destination $Target -Force
# The helpers are the ones of the 07b kit: one copy in the repository, not two.
Copy-Item -LiteralPath (Join-Path $repo 'tests\Kalei.SandboxCheck\kit\lib') -Destination $Target -Recurse -Force
New-Item -ItemType Directory -Force -Path (Join-Path $Target 'risultati') | Out-Null

$size = (Get-ChildItem -LiteralPath $Target -Recurse -File | Measure-Object -Property Length -Sum).Sum / 1MB
Write-Host ('Kit pronto in {0} ({1:N0} MB)' -f $Target, $size)
