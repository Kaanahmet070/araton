# Builds, tests and packs Araton:   powershell -ExecutionPolicy Bypass -File build.ps1
# Needs the .NET SDK 8 or newer. Everything lands in dist\.
param([string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-Dotnet { & $Dotnet @args; if ($LASTEXITCODE) { throw "dotnet $args failed" } }
$version = (Get-Content VERSION -Raw).Trim()
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
New-Item dist -ItemType Directory | Out-Null

Invoke-Dotnet build src\Araton -c Release -nologo -v quiet
Invoke-Dotnet run --project tests -c Release
Invoke-Dotnet restore installer -nologo -v quiet
Invoke-Dotnet msbuild installer '-t:MakeSetup' -nologo '-v:quiet'  # unquoted, PowerShell 7 splits these at the colon

$bin = 'src\Araton\bin\Release\net48'
if (-not (Test-Path "dist\Araton-Setup-$version.exe")) { throw "no setup program was made" }
Compress-Archive -Path "$bin\Araton.exe", "$bin\Araton.exe.config", LICENSE -DestinationPath "dist\Araton-$version-portable.zip"
$sums = Get-ChildItem dist -File | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)`n" }
Set-Content dist\SHA256SUMS.txt ($sums -join '') -Encoding ascii -NoNewline  # Linux tools stumble over CRLF
Get-ChildItem dist | Format-Table Name, Length
