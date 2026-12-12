namespace Domorama.PictureFrame.ImageProcessing.SemanticEmbedding.Model;

/// <summary>Stores an image embedding together with the model used to compute it.</summary>
public sealed record Embedding(
    string Version,
    float[] Vector)
{
    /// <summary>Returns the cosine similarity of two validated unit vectors.</summary>
    public static double CosineSimilarity(Embedding reference, Embedding candidate)
    {
        if (reference.Version != candidate.Version)
            throw new ArgumentException("Embeddings must use the same model and preprocessing.", nameof(candidate));

        var dotProduct = 0d;
        for (var index = 0; index < reference.Vector.Length; index++)
            dotProduct += (double)reference.Vector[index] * candidate.Vector[index];

        return Math.Clamp(dotProduct, -1, 1);
    }
};