# Repository Guidelines

## Project Structure & Module Organization

- `Unity_Project_MusicGame/` is the Unity 6000.3.24f1 project. Keep `Assets/`, `Packages/`, `ProjectSettings/`, and each asset's `.meta` file together.
- `browser/` contains the Python/WebRTC connection service, phone and desktop web UI, hosted service, and JavaScript/Python tests.
- `tools/` contains chart-authoring, source-preservation, and project verification utilities. `docs/` contains plans, validation records, chart sources, and screenshots; `test/` is a Git practice area.
- Root `.cmd` launchers are the supported Windows entry points. Generated `Build/`, `browser/vendor/`, `browser/runtime/`, Unity caches, logs, and local backups are not source files.

## Build, Test, and Development Commands

Run from the repository root in PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\browser\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\browser\start.ps1 -NoLaunch
node --test .\browser\test_orientation.mjs
python .\browser\test_connection_recovery.py --lan-ip <physical-LAN-IP>
```

Use `启动整合试玩.cmd` for the normal local demo; use `重新构建整合试玩.cmd` after Unity or resource changes. The build script installs Python dependencies and runs integration checks. Do not run a second Unity editor/build against the same project while a launcher is active.

## Coding Style & Naming Conventions

Use four spaces for Python, standard C# formatting consistent with neighboring Unity scripts, and two spaces in JSON/JavaScript where the surrounding file does so. Use `snake_case` for Python functions/files, `camelCase` for JavaScript, and PascalCase for C# types and public members. Keep chart JSON times increasing and preserve stable asset names. Run the relevant formatter/linter if one is introduced; no repository-wide formatter is currently configured.

## Testing Guidelines

JavaScript tests use Node's built-in test runner; Python tests use `unittest`/`pytest`-style modules and explicit scripts. Name tests `test_*.py` or `test_*.mjs`. For gameplay or sensor changes, run automated checks plus a real Unity/phone smoke test and record device, browser, network, and result details in the PR.

## Commit & Pull Request Guidelines

Use one task branch per change and target `main`. Follow the documented Conventional Commit-style prefixes: `feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `chore:`, or `style:`. PRs should state the linked Issue, changed behavior, exact verification performed, known limitations, and AI assistance if used. Request review from at least one non-author teammate; attach screenshots or short video for UI/phone changes when useful.

## Security & Configuration Tips

Never commit passwords, tokens, private keys, personal runtime configuration, caches, or build artifacts. Keep phone and computer on the same trusted LAN, avoid exposing local services unnecessarily, and use `WAND_PYTHON` or `WAND_UNITY_EDITOR` for machine-specific executable paths.
