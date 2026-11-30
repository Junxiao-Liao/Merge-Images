# MergeImages

A cross-platform desktop app for merging images locally. It supports ordinary vertical/horizontal concatenation and learned Scroll Stitch composition for scrolling captures.

## How to use

1. Add images with **Select Images** or drag files into the window.
2. Reorder thumbnails by dragging them.
3. Choose vertical or horizontal direction.
4. Choose **Direct** or **Scroll Stitch** mode.
5. Adjust Scroll Stitch confidence when using Scroll Stitch.
6. Merge, preview, and save as PNG, JPEG, WEBP, BMP, or TIFF.

## Scroll Stitch

Scroll Stitch uses the bundled shared ONNX model to detect confident forward scrolling captures and crop repeated chrome plus duplicated overlap. Inputs that do not pass the confidence threshold fall back to exact direct concatenation without repair or cropping.

Horizontal Scroll Stitch rotates inputs internally, performs vertical inference/composition with the same model, and rotates the result back.

## Project structure

```text
MergeImages.sln
MergeImages.Core/       F# direct merge, validation, encoding, and export logic
MergeImages.UI/         Avalonia application and Scroll Stitch ONNX integration
MergeImages.E2E/        application-level end-to-end verification harness
tools/                  coding-standard enforcement
```

## Verification

```bash
dotnet build MergeImages.sln
python3 tools/check_standards.py
dotnet run --project MergeImages.E2E/MergeImages.E2E.csproj
```

CI runs the same build, standards check, and E2E harness before release packaging. Unit tests are intentionally not part of this repository.
