param([switch]$Test)
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" }
if (-not (Test-Path $dotnet)) { throw '.NET SDK not found: https://dotnet.microsoft.com/download' }

function Build-Glint($config) {
  & $dotnet build Glint.csproj -c $config -v q --nologo -clp:ErrorsOnly
  if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Push-Location $PSScriptRoot
try {
  Build-Glint 'Release'
  if ($Test) {
    Build-Glint 'Checks'
    & .\bin\Checks\net48\Glint.Checks.exe
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
  }
  Copy-Item -LiteralPath 'bin\Release\net48\Glint.exe' -Destination 'Glint.exe' -Force -ErrorAction Stop
  "Built Glint.exe ($([math]::Round((Get-Item Glint.exe).Length / 1KB)) KB)"
} finally { Pop-Location }
