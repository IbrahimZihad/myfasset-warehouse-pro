param(
    [string]$InstallDir = "$env:ProgramFiles\MYFASSET WarehousePro",
    [switch]$RemoveData
)

$shortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\MYFASSET WarehousePro.lnk"
if (Test-Path $shortcut) { Remove-Item $shortcut -Force }

Get-CimInstance Win32_Process |
    Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($InstallDir, [System.StringComparison]::OrdinalIgnoreCase) } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force }

if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force }

if ($RemoveData) {
    $dataDir = Join-Path $env:ProgramData "MYFASSET\WarehousePro"
    if (Test-Path $dataDir) { Remove-Item $dataDir -Recurse -Force }
}

Write-Host "WarehousePro uninstalled."
