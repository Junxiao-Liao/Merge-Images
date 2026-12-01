# Agent Rules

## Project structure

- `MergeImages.Core/` contains the F# merge domain logic.
- `MergeImages.UI/` contains the Avalonia desktop application.
- `MergeImages.E2E/` contains application-level E2E coverage.

## Coding standards

- Do not add comments to source files.
- Do not add unit tests or unit-test projects.
- Use `MergeImages.E2E` for application-level E2E coverage.
- Run the E2E project before committing; it enforces the repository coding standards before behavioral checks.
- Keep this file updated as the project changes.

## Scroll Stitch behavior

- User-facing mode names are Direct and Scroll Stitch.
- Direct mode is ordinary concatenation.
- Scroll Stitch uses the shared bundled ONNX model.
- Vertical inference is native. Horizontal Scroll Stitch rotates inputs, performs vertical inference/composition, and rotates the result back.
- Inputs that do not pass the confidence threshold must fall back to exact direct concatenation without cropping, repair, or normalization.
- Scroll Stitch confidence is exposed as Low, Medium, and High. High is the default and is the most aggressive level.
- Output is PNG.

## Verification

```bash
dotnet build MergeImages.sln --configuration Release
dotnet run --project MergeImages.E2E/MergeImages.E2E.csproj --configuration Release
```
