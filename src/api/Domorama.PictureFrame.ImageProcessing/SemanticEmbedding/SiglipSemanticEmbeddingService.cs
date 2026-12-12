using System.Security.Cryptography;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;

namespace Domorama.PictureFrame.ImageProcessing.SemanticEmbedding;

/// <summary>Runs Domorama's fixed-resolution SigLIP 2 vision encoder on the CPU.</summary>
public sealed class SiglipSemanticEmbeddingService : ISemanticEmbeddingService, IDisposable
{
    private const int _embeddingSize = 768;
    private const string _inputName = "pixel_values";
    private const string _outputName = "image_embedding";
    private static readonly int[] _inputShape = [1, 3, SiglipImagePreprocessor.ImageSize, SiglipImagePreprocessor.ImageSize];
    private static readonly int[] _outputShape = [1, _embeddingSize];
    private readonly InferenceSession _session;

    public SiglipSemanticEmbeddingService(SemanticEmbeddingServiceConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration.ModelPath))
            throw new InvalidOperationException("Set SemanticEmbeddingServiceConfiguration.ModelPath to the exported SigLIP 2 ONNX model.");

        using (var modelFile = File.OpenRead(configuration.ModelPath))
        {
            var modelHash = Convert.ToHexString(SHA256.HashData(modelFile));
            Version = $"siglip2-base-patch16-224:{SiglipImagePreprocessor.Version}:{modelHash}";
            _session = new InferenceSession(configuration.ModelPath);
        }

        if (MatchesTensor(_session.InputMetadata, _inputName, _inputShape)
            && MatchesTensor(_session.OutputMetadata, _outputName, _outputShape))
            return;

        _session.Dispose();
        throw new InvalidDataException("The ONNX inputs or outputs do not match Domorama's SigLIP 2 exporter.");
    }

    /// <inheritdoc />
    public string Version { get; }

    /// <inheritdoc />
    public Model.Embedding Encode(Mat image)
    {
        var pixels = new DenseTensor<float>(SiglipImagePreprocessor.CreatePixelValues(image), _inputShape);
        using var results = _session.Run([NamedOnnxValue.CreateFromTensor(_inputName, pixels)]);
        var embedding = results.Single().AsTensor<float>().ToArray();
        var norm = Math.Sqrt(embedding.Sum(component => (double)component * component));
        if (!double.IsFinite(norm) || norm == 0)
            throw new InvalidDataException("SigLIP 2 returned an invalid embedding.");

        for (var index = 0; index < embedding.Length; index++)
            embedding[index] = (float)(embedding[index] / norm);

        return new Model.Embedding(Version, embedding);
    }

    /// <inheritdoc />
    public bool Validate(Model.Embedding embedding)
    {
        if (embedding.Vector is not { Length: _embeddingSize }
            || string.IsNullOrWhiteSpace(Version))
            return false;

        var squaredNorm = embedding.Vector.Sum(component => (double)component * component);
        return Math.Abs(squaredNorm - 1) <= 0.001;
    }

    public void Dispose() => _session.Dispose();

    private static bool MatchesTensor(IReadOnlyDictionary<string, NodeMetadata> metadata, string name, int[] shape)
    {
        return metadata.Count == 1
               && metadata.TryGetValue(name, out var tensor)
               && tensor.ElementType == typeof(float)
               && tensor.Dimensions.SequenceEqual(shape);
    }
}