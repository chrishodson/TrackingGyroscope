# Tracking Gyroscope 0.0.1 build record

The official new-prototype.ps1 scaffold ran with -Name SE2TrackingGyroscope, Source as ParentDir, the Steam-discovered Game2Dir and -NoBuild. Separate restore and build steps kept network access under explicit control.

## Results

- Steam retail 4.1.1.97. All 18 template game reference files exist under the discovered Game2 folder. Game2Dir.local.props is ignored. No game DLLs are staged.
- SDK 10.0.405 targeting net9.0. Debug build passed with zero warnings and zero errors. The staged DLL matches the Debug build by SHA-256. Keep 0Harmony.dll beside it.
- Keen compat-check.ps1 passed the original and rebuilt plugin. One empty feature declaration, zero gameplay hooks. Local report under .local/prototype-engineers/compat/4.1.1.97.md. This does not prove in-game loading.
- No game launch, world access or gameplay implementation.

## Dependencies and resolved issues

The machine had runtime 9.0.23 but only 10.x SDK reference packs. Empty-source restore failed with NU1100. After approval, the following exact archives were fetched from https://api.nuget.org/v3-flatcontainer/ into .local/feed. NuGet restored only from that directory into .local/nuget/packages.

| Package | Version | Purpose |
|---|---|---|
| Lib.Harmony | 2.3.6 | Template runtime dependency |
| System.Text.Json | 9.0.1 | Harmony net9.0 dependency identified by NU1101 and its manifest, approved separately |
| Microsoft.NETCore.App.Ref | 9.0.23 | SDK targeting pack |
| Microsoft.WindowsDesktop.App.Ref | 9.0.23 | SDK targeting pack |
| Microsoft.AspNetCore.App.Ref | 9.0.23 | SDK targeting pack |
| Microsoft.NETCore.App.Host.win-x64 | 9.0.23 | Compatibility host |

SDK first-use diagnostics mentioned PATH setup and workload verification. No workload update or global configuration was required. The isolated build disables tool PATH setup and online audit. Package vulnerability status was not checked.

## Changes from the template

Added title, product, version, startup diagnostics, immediate startup log flush and timer shutdown on installation exception. Updated the README. The SDK rejected SHA-256 Git revision IDs, so Source Link and source-control queries are disabled locally for these builds. SE2Core matches Keen's core byte for byte. The template hook declaration and tick remain empty.

Keen's host was built from an isolated copy to avoid writing obj into the tools checkout. Windows PowerShell misquoted the output path containing spaces (MSB3027 and MSB3021). PowerShell 7 ran the unchanged checker successfully.

## Repeat offline on this checkout

Run in a fresh PowerShell 7 process at the TrackingGyroscope root. The existing .local/offline.config clears other feeds and selects ./feed. If the local feed or config is missing, stop and review dependencies. These commands do not start SE2.

```powershell
$root=$PWD.Path
$env:LOCALAPPDATA=Join-Path $PWD '.local'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
$env:DOTNET_CLI_HOME="$root\.local\dotnet"
$env:NUGET_PACKAGES="$root\.local\nuget\packages"
$env:NUGET_HTTP_CACHE_PATH="$root\.local\nuget\http"
$env:APPDATA="$root\.local\appdata"
$env:TEMP=$env:TMP="$root\.local\tmp"
$env:DOTNET_NOLOGO='1'
$env:NuGetAudit='false'
$env:UseSharedCompilation='false'
$env:RestoreConfigFile="$root\.local\offline.config"
$p="$root\Source\SE2TrackingGyroscope"
$hostCopy="$root\.local\compat-src"
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='false'
$env:EnableSourceControlManagerQueries='false'
$env:EnableSourceLink='false'
$skill=Join-Path $root 'Tools\Se2PrototypeHubandSkill\prototype-engineers'
if (!(Test-Path $env:RestoreConfigFile)) { throw 'Offline config missing' }
dotnet restore $p --configfile $env:RestoreConfigFile
if ($LASTEXITCODE) { throw 'Restore failed' }
dotnet build $p -c Debug --no-restore
if ($LASTEXITCODE) { throw 'Build failed' }
Copy-Item "$skill\tools\compat-host\*" $hostCopy -Force -Recurse
dotnet build $hostCopy -c Release -o "$env:LOCALAPPDATA\prototype-engineers\compat-host"
if ($LASTEXITCODE) { throw 'Host build failed' }
$g=([xml](Get-Content "$p\Game2Dir.local.props" -Raw)).Project.PropertyGroup.Game2Dir
if((Get-Item "$env:LOCALAPPDATA\prototype-engineers\compat-host\compat-host.exe").LastWriteTime -lt (Get-ChildItem "$skill\tools\compat-host" -File | Measure-Object LastWriteTime -Maximum).Maximum){throw 'Host stale'}
pwsh -NoProfile -ExecutionPolicy Bypass -File "$skill\scripts\compat-check.ps1" -Project $p -Game2Dir $g
Get-Content "$env:LOCALAPPDATA\prototype-engineers\compat\*.md"
```

Inspect all three result columns because the script exits successfully even for a failed rebuild. After passing, stage with `pwsh -NoProfile -File "$p\run-game.ps1" -NoBuild -NoLaunch` in the same process. Close that shell to discard its environment overrides.
