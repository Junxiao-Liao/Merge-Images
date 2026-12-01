# Merge Images

Merge Images is a desktop app for combining images and long scrolling screenshots into one clean PNG. Arrange your captures in order, choose vertical or horizontal merging, and save the result locally.

**Direct** mode joins images exactly as they are. **Scroll Stitch** mode can recognize confident scrolling screenshot sequences and remove repeated browser or app chrome plus duplicated overlap. If a pair looks uncertain or unrelated, it is simply merged without alteration.

The app is available for Windows, macOS, and Linux from the project's GitHub releases.

Scroll Stitch is powered by a small open model trained on a public synthetic dataset:

- [Scroll Stitch dataset on Hugging Face](https://huggingface.co/datasets/jxxxll/scrollstitch-pairs)
- [Scroll Stitch model on Hugging Face](https://huggingface.co/jxxxll/scrollstitch-onnx)
