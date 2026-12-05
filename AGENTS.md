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
- For three or more same-size portrait captures, Scroll Stitch can retry a failed overlap check without repeated translucent bars. It trims the outer bars only when every retried join verifies.
- Inputs that do not pass the confidence threshold must fall back to exact direct concatenation without cropping, repair, or normalization.
- Scroll Stitch confidence is exposed as Low, Medium, and High. High is the default and is the most aggressive level.
- Output is PNG.

## Scroll Stitch architecture

- `MergeImages.UI/Services/ScrollStitchService.cs` runs ONNX pair inference and builds a stitch plan.
- `MergeImages.UI/Services/StitchPostprocessor.cs` is the versioned classical postprocessor: zero-shift repeated-chrome guard, native-pixel seam refinement, low-energy cut placement, and sequence consistency enforcement.
- `MergeImages.UI/Services/StitchPlan.cs` is the diagnostic stitch-plan schema; keep it conceptually aligned with the web contract.
- `MergeImages.UI/Services/StitchSession.cs` owns composition from original inputs plus the current crop plan, seam adjustment, and reset behavior.
- `MergeImages.UI/Services/CoreBridge.cs` exposes `MergeDetailedAsync` returning output bytes plus the stitch session, and publishes sessions through `StitchSessionRegistry` for the preview to adopt.
- `MergeImages.UI/Services/LocalizationService.cs` owns the English and Simplified Chinese catalogs, system-language detection, and persisted manual language selection.
- Manual seam editing operates on the stitch plan, never on flattened bitmaps. Vertical seam editing is supported in the preview; horizontal seam editing is disabled until rotation mapping is E2E-covered.
- Fallback pairs must remain exact direct concatenation, byte-identical to Direct mode.

## Verification

```bash
dotnet build MergeImages.sln --configuration Release
dotnet run --project MergeImages.E2E/MergeImages.E2E.csproj --configuration Release
```
