<#
.SYNOPSIS
  Generates appsettings.json (secret-free, production-safe defaults) and appsettings.Development.json for a service.
  Handy when scaffolding a new microservice.

.EXAMPLE
  ./scripts/new-service-settings.ps1 -Dir src/Services/Trips -Name trips -Port 5103
#>
param(
  [Parameter(Mandatory)][string]$Dir,
  [Parameter(Mandatory)][string]$Name,
  [Parameter(Mandatory)][int]$Port,
  [string]$BaseExtra = "",
  [string]$DevExtra = "",
  [switch]$NoDatabase
)

$baseExtraBlock = if ($BaseExtra) { ",`n  $BaseExtra" } else { "" }
$devExtraBlock = if ($DevExtra) { ",`n  $DevExtra" } else { "" }
$pgBase = if ($NoDatabase) { "" } else { '"Postgres": "",' }
$pgDev = if ($NoDatabase) { "" } else { "`"Postgres`": `"Host=localhost;Port=5432;Database=shipforme_$Name;Username=postgres;Password=postgres`"," }

$base = @"
{
  "Serilog": { "MinimumLevel": { "Default": "Information" } },
  "AllowedHosts": "*",
  "ConnectionStrings": {
    $pgBase
    "Redis": ""
  },
  "RabbitMq": {
    "Host": "rabbitmq",
    "Port": 5672,
    "VirtualHost": "/",
    "Username": "",
    "Password": "",
    "UseTls": false
  },
  "Kafka": { "Enabled": false, "BootstrapServers": "kafka:9092", "SecurityProtocol": "Plaintext" },
  "Jwt": {
    "Issuer": "shipforme",
    "Audience": "shipforme-api",
    "SigningKey": "",
    "AccessTokenMinutes": 15,
    "RefreshTokenDays": 30
  },
  "Security": { "DenylistFailClosed": true },
  "Database": { "AutoMigrate": false },
  "Cors": { "Origins": [] }$baseExtraBlock
}
"@

$dev = @"
{
  "Urls": "http://localhost:$Port",
  "Serilog": { "MinimumLevel": { "Default": "Debug" } },
  "ConnectionStrings": {
    $pgDev
    "Redis": "localhost:6379"
  },
  "RabbitMq": { "Host": "localhost", "Username": "shipforme", "Password": "shipforme" },
  "Kafka": { "Enabled": false, "BootstrapServers": "localhost:9092" },
  "Jwt": { "SigningKey": "dev-only-signing-key-change-me-0123456789abcdef-shipforme" },
  "Database": { "AutoMigrate": true },
  "Cors": { "Origins": [ "http://localhost:3000", "http://localhost:3001" ] }$devExtraBlock
}
"@

New-Item -ItemType Directory -Force $Dir | Out-Null
Set-Content -Path (Join-Path $Dir "appsettings.json") -Value $base -Encoding utf8
Set-Content -Path (Join-Path $Dir "appsettings.Development.json") -Value $dev -Encoding utf8
