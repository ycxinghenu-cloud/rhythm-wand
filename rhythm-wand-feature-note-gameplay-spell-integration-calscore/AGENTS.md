# Repository Guidelines

## Project Structure

- `Unity_Project_MusicGame/` is the Unity 6000.3.24f1 game project. Keep `Assets/` files paired with their `.meta` files; `Packages/` and `ProjectSettings/` are source-controlled configuration.
- `browser/` contains the Python/WebRTC connection service, phone and desktop web pages, PowerShell launchers, and browser/network tests.
- `tools/` contains chart-authoring, project-plan, and source-preservation utilities. Treat `tools/prepare_integration.py` as historical and do not rerun it on the current project.
- `docs/` holds plans, design/source data, verification records, and screenshots. `test/` is reserved for team submission exercises.

## Build, Test, and Development Commands

Run from the repository root on Windows:

```powershell
node --test .\browser\test_orientation.mjs
python .\browser\test_connection_recovery.py --lan-ip <physical-ipv4>
powershell -NoProfile -ExecutionPolicy Bypass -File .\browser\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\browser\start.ps1 -NoLaunch
```

The first two commands run browser and connection regression tests. `build.ps1` rebuilds the Unity integration; `start.ps1 -NoLaunch` starts the service for an already-running Unity session. For an end-to-end demo, use `启动整合试玩.cmd`; stop it with `停止网页连接.cmd`.

## Coding Style and Naming

Use repository-local conventions: C# types and public members use PascalCase; Python functions and variables use `snake_case`; JavaScript modules use the existing lower-case naming style. Match surrounding indentation and keep changes focused. Format JSON consistently and preserve chart ordering and numeric precision. Do not commit `Library/`, `Temp/`, `Obj/`, `Logs/`, `node_modules/`, `browser/vendor/`, `browser/runtime/`, builds, or secrets.

## Testing Guidelines

Run the relevant automated checks before opening a PR, then perform real-device checks for sensor, pairing, reconnection, and P1/P2 behavior when changing the browser or input path. Record OS, Unity, phone, browser, and network details; do not claim unperformed checks.

## Commits and Pull Requests

Use one task branch per change, such as `feature/note-spell` or `fix/reconnect-state`. Use Conventional-style subjects: `feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `chore:`, or `style:`. PRs target `main`, include the linked Issue, a concise change summary, actual verification results, known limitations, and AI-assistance disclosure when applicable. Request review from at least one non-author teammate; attach screenshots or short videos for UI/device changes.

## Security and Configuration

Never commit credentials, private keys, personal network configuration, or runtime logs. Use `WAND_PYTHON`, `WAND_UNITY_EDITOR`, and `WAND_CLOUDFLARED` for machine-specific paths. Keep the documented ports (`8766`, `8767`, and `5005`) in mind when diagnosing conflicts.
