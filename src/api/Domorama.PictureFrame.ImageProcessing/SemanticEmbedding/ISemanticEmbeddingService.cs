using OpenCvSharp;

namespace Domorama.PictureFrame.ImageProcessing.SemanticEmbedding;

/// <summary>Encodes photos into a shared vector space for content comparison.</summary>
public interface ISemanticEmbeddingService
{
    /// <summary>The identity of the model weights and image preprocessing.</summary>
    string Version { get; }

    /// <summary>Returns a unit-length embedding for a decoded OpenCV image.</summary>
    Model.Embedding Encode(Mat image);

    /// <summary>Checks that a embedding contains a valid unit vector.</summary>
    bool Validate(Model.Embedding embedding);
}