param(
    [string]$InstallDir = "$env:ProgramFiles\MYFASSET WarehousePro",
    [int]$Port = 5080
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot "src\WarehousePro.Web\WarehousePro.Web.csproj"
$publishDir = Join-Path $env:TEMP "warehousepro-publish"
$dataDir = Join-Path $env:ProgramData "MYFASSET\WarehousePro"
$email = Read-Host "Initial administrator email"
$password = Read-Host "Initial administrator password" -AsSecureString

if ([string]::IsNullOrWhiteSpace($email) -or !$password) {
    throw "Administrator email and password are required."
}

$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($password)
try { $plainPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }

New-Item -ItemType Directory -Force -Path $InstallDir, $dataDir | Out-Null

dotnet publish $project `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    --output $publishDir

Copy-Item (Join-Path $publishDir "*") $InstallDir -Recurse -Force

$databasePath = Join-Path $dataDir "warehousepro.db"
$escapedDatabasePath = $databasePath.Replace('\', '\\')
$escapedPassword = $plainPassword.Replace('\', '\\').Replace('"', '\"')
$escapedEmail = $email.Trim().Replace('"', '\"')
$config = @"
{
  "ConnectionStrings": {
    "WarehousePro": "Data Source=$escapedDatabasePath"
  },
  "WarehousePro": {
    "InitialAdminEmail": "$escapedEmail",
    "InitialAdminPassword": "$escapedPassword"
  },
  "Urls": "http://127.0.0.1:$Port"
}
"@
Set-Content -Path (Join-Path $InstallDir "appsettings.Production.json") -Value $config -Encoding UTF8

$launcher = Join-Path $InstallDir "Start-WarehousePro.cmd"
Set-Content -Path $launcher -Value @"
@echo off
cd /d "$InstallDir"
set ASPNETCORE_ENVIRONMENT=Production
start "" "http://127.0.0.1:$Port"
WarehousePro.Web.exe
"@ -Encoding ASCII

$shell = New-Object -ComObject WScript.Shell
$startMenu = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\MYFASSET WarehousePro.lnk"
$shortcut = $shell.CreateShortcut($startMenu)
$shortcut.TargetPath = $launcher
$shortcut.WorkingDirectory = $InstallDir
$shortcut.Description = "MYFASSET WarehousePro"
$shortcut.Save()

Write-Host "WarehousePro installed successfully."
Write-Host "Open it from the Start Menu: MYFASSET WarehousePro"
& $launcher
