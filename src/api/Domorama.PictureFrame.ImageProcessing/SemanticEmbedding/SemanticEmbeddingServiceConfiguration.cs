namespace Domorama.PictureFrame.ImageProcessing.SemanticEmbedding;

/// <summary>Controls local extraction of image embeddings.</summary>
public class SemanticEmbeddingServiceConfiguration
{
    public bool Enabled { get; init; }

    /// <summary>Path to the single-file SigLIP 2 vision encoder exported for Domorama.</summary>
    public string? ModelPath { get; init; }
}
