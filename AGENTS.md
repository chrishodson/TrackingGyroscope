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

Develop **Tracking Gyroscope** as a single-player prototype using an explicitly designated vanilla gyroscope. Tracking starts disabled. Keep research into a separate buildable block independent of the prototype roadmap.

## Working practices

- Read ROADMAP.md and DESIGN.md before making implementation changes.
- Treat confirmed design decisions as requirements.
- Clearly distinguish confirmed requirements from proposals.
- Ask before changing an agreed design decision.
- Explain significant technical limitations in plain English.
- Do not introduce unrelated features.
- Prefer simple, maintainable implementations.
- Avoid unnecessary dependencies.
- Keep changes focused on the requested feature.
- Update documentation when functionality changes.

## Development workflow

- Research actual game APIs before writing integration code.
- Never fabricate API methods or signatures.
- Build and verify changes before declaring them complete.
- Clearly distinguish compiled, tested and untested features.
- Maintain a known-working version before major changes.
- Use local Git commits at meaningful milestones.
- Do not commit broken builds without explicit approval.
- Never push to a remote repository without permission.

## Game integration

- Prefer existing SE2 mechanics and UI conventions.
- Preserve vanilla block behaviour.
- Do not modify original game assets or assemblies.
- Use the official prototype plugin loading mechanism.
- Fail gracefully if an expected game API is unavailable.
- Ensure disabling the plugin restores normal behaviour.
- Avoid expensive operations every simulation tick.
- Keep gameplay calculations independent of UI code.

## Project continuity

- Treat [ROADMAP.md](ROADMAP.md) as the authoritative development roadmap for milestone order and priorities.
- Maintain DESIGN.md as the authoritative design document.
- Maintain CHANGELOG.md for implemented changes.
- Keep implementation tasks, unresolved issues and validation checks in TODO.md. When priorities change, synchronize TODO.md with ROADMAP.md and preserve open issues.
- At the end of a development session, summarize progress,
  outstanding issues and recommended next steps.

## Technical architecture

- Read Documentation/Feasibility.md before implementing
  game integration.
- Treat assembly inspection findings as evidence requiring
  runtime validation.
- Prefer native SE2 UI components.
- Keep target providers independent of rotational control.
- Keep UI operations separate from simulation operations.
- Use existing game physics and available gyroscope torque.
- Never directly teleport or rotate grid transforms.
- Never bypass ore detector restrictions through raw
  voxel scanning.
- Prevent conflicting control commands on the same grid.
- Preserve conventional gyroscope functionality.
- Disable tracking safely when required data is unavailable.
- Keep persistent plugin data separate from game saves.
- Initially target single-player operation.

## Tracking safeguards

- Separate target providers, alignment controller, grid coordinator, game adapters and UI. Follow the approved requirements in DESIGN.md and the milestone order in ROADMAP.md.
- Balance native same-grid detector subscriptions and cleanup. Reject stale or ineligible targets. Never apply automatic thrust or manipulate grid transforms.
- Allow only one controller per grid. Manual rotation immediately disengages steering until explicit re-engagement. Keep the ore selection and follow the handoff requirements in DESIGN.md. Translation alone must not suspend tracking.
- Never modify vanilla save data. Restore uncertain block bindings disarmed. On failure, stop issuing tracking commands and return control to the game.
- Keep planned milestones separate from verified implementation in the changelog.

## Block development

Use explicit per-block designation for the prototype. Preserve ordinary gyroscope behaviour and torque contributions. Designation alone must not enable tracking.

A separate buildable Tracking Gyroscope remains the
intended final objective.

Do not replace vanilla block definitions or modify
installed game content.

## Session checklist

1. Read [ROADMAP.md](ROADMAP.md) for priorities and [DESIGN.md](DESIGN.md) for approved behaviour before implementing any change. Review [TODO.md](TODO.md), [CHANGELOG.md](CHANGELOG.md) and the local Git status for outstanding work and existing edits.
2. Consult [the feasibility report](Documentation/Feasibility.md) for API evidence and open questions. Follow its architecture. DESIGN.md governs approved behaviour where the report still describes proposals. Record approved changes in DESIGN.md before relying on them.
3. For alignment work, use the mounted gyroscope's own local forward axis transformed into world space. The grid supplies the coordinate transform. Neither the cockpit nor the grid selects the aim axis. Check differently mounted gyros with the cockpit unchanged.
4. Keep the initial selector focused on ore material. Obtain approval before adding target categories.
5. Record completed work under Unreleased in CHANGELOG.md. Keep unresolved decisions and validation tasks in TODO.md. Label static inspection, successful builds and in-game results separately. For documentation-only work, verify the files without building or launching SE2.

## Development world playtests

Default to live mode for authorized flight tests, with steering initially Off. Use dry run only when a specific risk justifies it and explain that risk first. Stage the chosen mode in the project-local launch settings and verify the loaded mode before engagement. Continue to require launch authorization and explicit pilot engagement.

Refer to the three test gyroscopes by color in guidance and reports. Use Blue (Forward), Red (Up in the v0.0.8 Nickel test) and Yellow. Match runtime numbers to the current session using mounting direction and pilot observations. Never assume that designation numbers or ore choices persist between sessions.

## Milestone status report

End every development milestone response, starting with 0.0.1, with a copyable plain-text code block for the user's other ChatGPT conversation. Keep it to five lines whenever possible. Use the current version and choose one result. Include exact error or warning text when relevant. State whether the user should keep SE2 running, close it or leave it closed. This recommendation does not authorize starting or stopping the game.

```text
VERSION: <version>
RESULT: PASS / FAIL / PARTIAL
VERIFIED: <brief summary of successful checks>
ISSUES: <None, or brief description with exact errors>
NEXT: <recommended next action and game state>
```
