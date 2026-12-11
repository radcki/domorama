# domorama
WIP: Self hosted solution for home smart display / picture frame

## Semantic photo similarity

Export the SigLIP 2 vision model with [uv](https://docs.astral.sh/uv/). The script
downloads the pinned model revision and verifies the ONNX output against
Transformers on landscape and portrait inputs.

```powershell
uv run src/api/tools/export_siglip2_onnx.py C:/models/siglip2-base-patch16-224.onnx
```