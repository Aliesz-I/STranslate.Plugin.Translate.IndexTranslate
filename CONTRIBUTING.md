# Contributing

Thanks for your interest in contributing to **STranslate.Plugin.Translate.IndexTranslate**.

## Development Workflow (GitHub Flow)

1. Keep `main` always buildable and passing all tests.
2. Create a short-lived branch from `main` for each change:
   - `feat/<short-name>` for new features
   - `fix/<short-name>` for bug fixes
   - `docs/<short-name>` for documentation updates
   - `refactor/<short-name>` / `test/<short-name>` for refactoring or tests
3. Open a Pull Request targeting `main` and make sure CI passes before merging.

## Commit Message Convention

This repository follows [Conventional Commits](https://www.conventionalcommits.org/) in English:

```text
<type>(<scope>): <short description>
```

Common types:
- `feat`: new feature
- `fix`: bug fix
- `docs`: documentation only
- `refactor`: code change without changing behavior
- `test`: adding or updating tests
- `chore`: build, CI, dependency, or release tasks

Examples:
- `feat(settings): add syllable target control for Index-Homura models`
- `fix(protocol): strip split think tags across SSE chunks`
- `docs(readme): add local vLLM deployment example`
- `chore(release): v1.0.1`

## Local Build & Testing

Requires [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
# Build plugin and tests
dotnet build STranslate.Plugin.Translate.IndexTranslate.sln -c Release

# Run unit tests
dotnet test STranslate.Plugin.Translate.IndexTranslate.sln -c Release --no-build
```

The Release build automatically generates `.artifacts/plugins/STranslate.Plugin.Translate.IndexTranslate.spkg`.

## Release Checklist (Maintainers)

1. Update `"Version"` in `STranslate.Plugin.Translate.IndexTranslate/plugin.json` and add a matching `## [X.Y.Z] - YYYY-MM-DD` section in `CHANGELOG.md`.
2. Commit and create an annotated tag `vX.Y.Z`:
   ```powershell
   git add STranslate.Plugin.Translate.IndexTranslate/plugin.json CHANGELOG.md
   git commit -m "chore(release): v1.0.1"
   git tag -a "v1.0.1" -m "Release v1.0.1"
   ```
3. Push `main` and the tag:
   ```powershell
   git push origin main --tags
   ```
   GitHub Actions will verify that the tag matches `plugin.json`, run all unit tests, package `.spkg` + `.spkg.sha256`, and publish the GitHub Release automatically.
