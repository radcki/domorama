using System.Runtime.InteropServices;
using OpenCvSharp;

namespace Domorama.PictureFrame.ImageProcessing.SemanticEmbedding;

/// <summary>Prepares decoded images using the fixed-resolution SigLIP 2 RGB processor.</summary>
internal static class SiglipImagePreprocessor
{
    internal const int ImageSize = 224;
    internal const string Version = "rgb-bilinear-224-v1";

    internal static float[] CreatePixelValues(Mat image)
    {
        using var rgb = new Mat();
        var conversion = image.Channels() switch
        {
            1 => ColorConversionCodes.GRAY2RGB,
            3 => ColorConversionCodes.BGR2RGB,
            4 => ColorConversionCodes.BGRA2RGB,
            _ => throw new ArgumentException("Expected a grayscale, BGR or BGRA image.", nameof(image))
        };
        Cv2.CvtColor(image, rgb, conversion);
        if (rgb.Type() != MatType.CV_8UC3)
            throw new ArgumentException("Expected an 8-bit image.", nameof(image));

        var sourceWidth = rgb.Width;
        var sourceHeight = rgb.Height;
        var horizontalFilters = BuildFilters(sourceWidth);
        var verticalFilters = BuildFilters(sourceHeight);
        var sourceRow = new byte[sourceWidth * 3];
        var resizedWidth = new byte[sourceHeight * ImageSize * 3];
        for (var y = 0; y < sourceHeight; y++)
        {
            Marshal.Copy(rgb.Ptr(y), sourceRow, 0, sourceRow.Length);
            for (var x = 0; x < ImageSize; x++)
            for (var channel = 0; channel < 3; channel++)
                resizedWidth[(y * ImageSize + x) * 3 + channel] = Sample(sourceRow, channel, 3, horizontalFilters[x]);
        }

        var pixelValues = new float[3 * ImageSize * ImageSize];
        for (var channel = 0; channel < 3; channel++)
        for (var y = 0; y < ImageSize; y++)
        for (var x = 0; x < ImageSize; x++)
        {
            var value = Sample(resizedWidth, x * 3 + channel, ImageSize * 3, verticalFilters[y]);
            pixelValues[(channel * ImageSize + y) * ImageSize + x] = (value / 255f - 0.5f) / 0.5f;
        }

        return pixelValues;
    }

    private static Filter[] BuildFilters(int sourceSize)
    {
        const int precision = 1 << 22;
        var scale = (double)sourceSize / ImageSize;
        var support = Math.Max(1, scale);
        var filters = new Filter[ImageSize];
        for (var pixel = 0; pixel < ImageSize; pixel++)
        {
            var center = (pixel + 0.5) * scale;
            var start = Math.Max(0, (int)(center - support + 0.5));
            var end = Math.Min(sourceSize, (int)(center + support + 0.5));
            var weights = new double[end - start];
            for (var sample = start; sample < end; sample++)
                weights[sample - start] = Math.Max(0, 1 - Math.Abs((sample - center + 0.5) / support));

            var total = weights.Sum();
            filters[pixel] = new Filter(start, weights.Select(weight => (int)(weight / total * precision + 0.5)).ToArray());
        }

        return filters;
    }

    private static byte Sample(byte[] values, int offset, int stride, Filter filter)
    {
        // Pillow's 8-bit bilinear resize rounds each separable pass with 22-bit coefficients.
        var weightedSum = 1 << 21;
        offset += filter.Start * stride;
        foreach (var weight in filter.Weights)
        {
            weightedSum += values[offset] * weight;
            offset += stride;
        }

        return (byte)Math.Clamp(weightedSum >> 22, 0, 255);
    }

    private record Filter(int Start, int[] Weights);
}
