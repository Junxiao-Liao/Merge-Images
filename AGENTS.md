# Agent Rules

## Coding standards

- Do not add comments to source files.
- Do not add unit tests or unit-test projects.
- Use `MergeImages.E2E` for application-level E2E coverage.
- Run `python3 tools/check_standards.py` before committing.
- Keep this file updated as the project changes.

## Verification

```bash
dotnet build MergeImages.sln
python3 tools/check_standards.py
dotnet run --project MergeImages.E2E/MergeImages.E2E.csproj
```
