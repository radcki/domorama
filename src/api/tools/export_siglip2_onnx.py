# /// script
# requires-python = ">=3.12,<3.14"
# dependencies = [
#     "numpy==2.2.6",
#     "onnx==1.19.0",
#     "onnxruntime==1.22.1",
#     "pillow==11.3.0",
#     "torch==2.8.0",
#     "transformers==4.53.3",
# ]
#
# [tool.uv.sources]
# torch = { index = "pytorch-cpu" }
#
# [[tool.uv.index]]
# name = "pytorch-cpu"
# url = "https://download.pytorch.org/whl/cpu"
# explicit = true
# ///

"""Export and verify the fixed-resolution SigLIP 2 vision encoder used by Domorama."""

import argparse
from pathlib import Path
from tempfile import TemporaryDirectory

import numpy as np
import onnxruntime
import torch
from PIL import Image, ImageOps
from transformers import SiglipImageProcessor, SiglipModel

MODEL_ID = "google/siglip2-base-patch16-224"
REVISION = "75de2d55ec2d0b4efc50b3e9ad70dba96a7b2fa2"


class VisionEncoder(torch.nn.Module):
    """Expose the pooled image features without tracing the text encoder."""

    def __init__(self, model):
        super().__init__()
        self.vision_model = model.vision_model

    def forward(self, pixel_values):
        return self.vision_model(pixel_values=pixel_values, return_dict=False)[1]


def validation_images(paths):
    """Yield known landscape and portrait frames followed by any supplied photographs."""
    for width, height in ((431, 277), (181, 379)):
        y, x = np.indices((height, width))
        pixels = np.stack(((7 * x + 3 * y) % 256, (x + 5 * y) % 256, (2 * x + y) % 256), axis=-1)
        yield Image.fromarray(pixels.astype(np.uint8))

    for path in paths:
        with Image.open(path) as image:
            yield ImageOps.exif_transpose(image).convert("RGB")


def verify(output, model, processor, paths):
    """Compare every exported embedding to Transformers on the same reference input."""
    session = onnxruntime.InferenceSession(str(output), providers=["CPUExecutionProvider"])
    for index, image in enumerate(validation_images(paths), start=1):
        pixels = processor(images=image, return_tensors="pt").pixel_values
        expected = model.get_image_features(pixel_values=pixels).numpy()
        actual = session.run(["image_embedding"], {"pixel_values": pixels.numpy()})[0]
        assert actual.shape == (1, 768)
        np.testing.assert_allclose(actual, expected, rtol=2e-3, atol=2e-4)
        print(f"Verified image {index} ({image.width}x{image.height})")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="Local path to the single ONNX file")
    parser.add_argument("photos", type=Path, nargs="*", help="Optional photos for parity checks")
    args = parser.parse_args()
    if args.output.exists():
        parser.error(f"Output already exists: {args.output}")

    processor = SiglipImageProcessor.from_pretrained(MODEL_ID, revision=REVISION)
    model = SiglipModel.from_pretrained(MODEL_ID, revision=REVISION, attn_implementation="eager").eval()
    pixels = processor(images=next(validation_images([])), return_tensors="pt").pixel_values
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=args.output.parent) as temp, torch.inference_mode():
        exported = Path(temp) / args.output.name
        torch.onnx.export(
            VisionEncoder(model).eval(),
            (pixels,),
            str(exported),
            input_names=["pixel_values"],
            output_names=["image_embedding"],
            opset_version=17,
            dynamo=False,
            external_data=False,
        )
        verify(exported, model, processor, args.photos)
        exported.rename(args.output)
    print(f"Exported {args.output}")


if __name__ == "__main__":
    main()
