<#
.SYNOPSIS  Publishes every service to artifacts/publish for fast Docker image builds (docker-compose.prebuilt.yml).
#>
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")
$services = 'Identity','Profiles','Trips','Requests','Matching','Orders','Payments','Notifications','Media','Reviews','Disputes','Chat','Fraud','AdminBff'
foreach ($n in $services) {
  dotnet publish "src/Services/$n/ShipForMe.$n.csproj" -c Release -o "artifacts/publish/$($n.ToLower())" /p:UseAppHost=false --nologo -v q
  if ($LASTEXITCODE) { throw "publish failed: $n" }
}
dotnet publish src/Gateway/ShipForMe.Gateway/ShipForMe.Gateway.csproj -c Release -o artifacts/publish/gateway /p:UseAppHost=false --nologo -v q
if ($LASTEXITCODE) { throw "publish failed: gateway" }
