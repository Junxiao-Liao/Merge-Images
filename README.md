# Merge Images

Merge Images is a cross-platform desktop application for combining images and scrolling screenshots into one PNG.

## Features

- Import PNG, JPEG, WebP, BMP, and TIFF images
- Reorder images before merging
- Merge vertically or horizontally
- Direct mode for ordinary concatenation
- Scroll Stitch mode for scrolling screenshot sequences with repeated interface chrome or overlapping content
- Transparent background fill by default
- PNG output

Scroll Stitch uses a bundled ONNX model. Confidence is available as Low, Medium, and High; High is the default and applies stitching to more pairs. Inputs that do not match are concatenated directly without cropping.

## Download

Windows, macOS, and Linux builds are available from [GitHub Releases](https://github.com/Junxiao-Liao/Merge-Images/releases).

A browser version is maintained at [Junxiao-Liao/Merge-Images-Web](https://github.com/Junxiao-Liao/Merge-Images-Web).

## Scroll Stitch model

Scroll Stitch uses a small open model trained on a public synthetic dataset:

- [Scroll Stitch dataset on Hugging Face](https://huggingface.co/datasets/jxxxll/scrollstitch-pairs)
- [Scroll Stitch model on Hugging Face](https://huggingface.co/jxxxll/scrollstitch-onnx)

## Development

Requirements: .NET 8 SDK

```bash
dotnet build MergeImages.sln --configuration Release
dotnet run --project MergeImages.E2E/MergeImages.E2E.csproj --configuration Release
```

The E2E project checks repository coding standards and exercises direct, vertical, horizontal, Scroll Stitch, and fallback merge behavior.
