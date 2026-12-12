<#
.SYNOPSIS
  Runs a command inside the .NET SDK container against a clean copy of the repository.

.DESCRIPTION
  Useful on machines where Windows Application Control / Smart App Control blocks locally built, unsigned assemblies
  (so `dotnet test` and `dotnet ef` cannot load them), and for reproducing CI exactly. The repo is copied into the
  container without bin/obj so Windows build output is never mixed with Linux output.

.EXAMPLE
  ./scripts/docker-dotnet.ps1 -Command "dotnet test ShipForMe.slnx"
  ./scripts/docker-dotnet.ps1 -Command "dotnet tool restore && dotnet ef migrations add Initial --project src/Services/Identity --output-dir Data/Migrations" -CopyBack src/Services/Identity/Data/Migrations
#>
param(
  [Parameter(Mandatory)][string]$Command,
  [string[]]$CopyBack = @(),
  [string]$Image = "mcr.microsoft.com/dotnet/sdk:10.0",
  [string[]]$ExtraDockerArgs = @()
)

$repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$copy = ($CopyBack | ForEach-Object { "mkdir -p /repo/$(Split-Path $_ -Parent) && rm -rf /repo/$_ && cp -r /work/$_ /repo/$_" }) -join " && "
if (-not $copy) { $copy = "true" }

$script = @"
set -e
mkdir -p /work
cd /repo
tar --exclude=bin --exclude=obj --exclude=node_modules --exclude=.git --exclude=.next --exclude=TestResults -cf - . | tar -xf - -C /work
cd /work
$Command
$copy
"@

docker run --rm `
  -v "${repo}:/repo" `
  -v sfm-nuget:/root/.nuget/packages `
  -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 -e ASPNETCORE_ENVIRONMENT=Development `
  @ExtraDockerArgs `
  $Image bash -c ($script -replace "`r","")
