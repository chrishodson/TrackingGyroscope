# Tracking Gyroscope

## Project

Target the retail Steam edition of Space Engineers 2. The last verified game version is `4.1.1.97`. Recheck it after game updates.

Use Keen's PrototypeEngineers skill directly from `Tools\Se2PrototypeHubandSkill\prototype-engineers`. Read its `SKILL.md` and the repository's `setup\codex.md`. Follow Keen's development and compatibility guidance within the restrictions below. Skip global registration, helper installation and automatic update checks.

## Environment

Use native Windows and PowerShell. Keep downloaded tools under `Tools\`, separate from project source. Do not modify Keen's repository. Preserve the versioned API cache under `.local\prototype-engineers\api-cache\`.

Run this in a fresh PowerShell process from the TrackingGyroscope root. Reuse the process-local settings for game discovery and API searches. Close that process when finished.

```powershell
$env:LOCALAPPDATA = Join-Path $PWD '.local'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$skill = Join-Path $PWD 'Tools\Se2PrototypeHubandSkill\prototype-engineers'
$found = powershell -NoProfile -ExecutionPolicy Bypass -File "$skill\scripts\find-game.ps1"
if ($LASTEXITCODE -ne 0 -or $found -notmatch '^Steam\|') { throw "Game discovery failed: $found" }
$store, $game, $version = $found -split '\|'

$exe = (Get-ChildItem "$HOME\.dotnet\tools\.store\ilspycmd\11.3.0.10298" -Recurse -Filter ilspycmd.exe -ErrorAction Stop).FullName
if (@($exe).Count -ne 1 -or !$exe) { throw 'Check the local ILSpy executable.' }
$source = Get-Content "$skill\scripts\api-search.ps1" -Raw -ErrorAction Stop
if (!$source.Contains('$ilspy = Get-Ilspy') -or !$source.Contains(' -l cisde')) {
    throw 'Review the changed API search script before running it.'
}
$source = $source.Replace('$ilspy = Get-Ilspy','$ilspy = $exe').Replace(' -l cisde',' -l cisde --disable-updatecheck')
$search = [scriptblock]::Create($source)
& $search -Game2Dir $game -Type '(Gyro|OreDetector)\w*Component$' | Out-Host
```

This reproduces the offline type search in memory. The original decompile branch uses a separate ILSpy command. For decompilation, invoke `$exe` directly with `--disable-updatecheck` and keep output under `.local\prototype-engineers\api-cache\<version>\decompiled\`. Review any new ILSpy invocation for offline operation.

## Security

- Maintain restricted workspace permissions. Never request full access or administrator privileges.
- Ask before accessing the internet, writing outside this project, installing dependencies, or launching or terminating the game. Check for implicit downloads and external writes before builds or restores.
- Do not modify installed game files, existing saved games or global configuration.
- Do not use Docker, WSL or Cygwin.
- Do not publish or upload project files. Keep decompiled game code local and out of Git.

## Development

- Verify game APIs against the installed build before implementing features. After game updates, check compatibility using Keen's guidance before testing.
- Maintain compatibility with Keen's prototype framework. Isolate game integration in `Game\` and keep the shared core unchanged.
- Prefer modular, maintainable code. Keep target selection and resolution independent of gyroscope control. Document design decisions and their rationale.
- Maintain local Git source control. Exclude caches, decompiled code and assemblies, build artifacts, machine-specific settings and downloaded tools. Review staged files before committing.

## Initial feature

Add a new gyroscope type named **Tracking Gyroscope** that automatically orients the grid toward a selected target. Initially support targeting by ore type through a radial ore selector wheel. Design targeting so future categories can be added without changing gyroscope control.
