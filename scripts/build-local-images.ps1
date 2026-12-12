<#
.SYNOPSIS  Builds every image from artifacts/publish (run scripts/publish-all.ps1 first) and the two Next.js apps, tagged
           local/shipforme-<name>:local. Used to test the Kubernetes manifests on kind without a registry.
#>
param([string]$Gateway = "http://localhost:5100", [string]$Storage = "http://localhost:19000")
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")
$services = 'identity','profiles','trips','requests','matching','orders','payments','notifications','media','reviews','disputes','chat','fraud','adminbff','gateway'
$names = @{ identity='Identity'; profiles='Profiles'; trips='Trips'; requests='Requests'; matching='Matching'; orders='Orders'; payments='Payments'; notifications='Notifications'; media='Media'; reviews='Reviews'; disputes='Disputes'; chat='Chat'; fraud='Fraud'; adminbff='AdminBff'; gateway='Gateway' }
foreach ($s in $services) {
  docker build -q -f src/Dockerfile.prebuilt --build-arg "ASSEMBLY=ShipForMe.$($names[$s])" -t "local/shipforme-${s}:local" "artifacts/publish/$s"
  if ($LASTEXITCODE) { throw "build failed: $s" }
}
foreach ($app in 'web','admin') {
  $site = if ($app -eq 'admin') { 'http://localhost:3001' } else { 'http://localhost:3000' }
  docker build -q -f apps/Dockerfile --build-arg "APP=$app" --build-arg "NEXT_PUBLIC_GATEWAY_URL=$Gateway" --build-arg "NEXT_PUBLIC_STORAGE_URL=$Storage" --build-arg "NEXT_PUBLIC_SITE_URL=$site" -t "local/shipforme-${app}:local" .
  if ($LASTEXITCODE) { throw "build failed: $app" }
}
