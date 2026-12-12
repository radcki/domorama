using Domorama.PictureFrame.ImageProcessing.ColorPallete;
using Domorama.PictureFrame.ImageProcessing.FaceDetection.Model;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Model;
using System.Text.Json.Serialization;
using Domorama.PictureFrame.ImageProcessing.SemanticEmbedding.Model;

namespace Domorama.PictureFrame.Core.Model;

public class PictureInfo()
{
    public bool IsCaptureDateExtractionDone { get; set; } = false;
    public bool IsGeolocationExtractionDone { get; set; } = false;
    public bool IsDominantColorExtractionDone { get; set; } = false;
    public bool IsFaceDetectionDone { get; set; } = false;
    public bool IsSemanticIndexingDone { get; set; } = false;

    public DateTime? CaptureDate { get; set; } = null;
    public List<DetectedFace> DetectedFaces { get; init; } = [];
    public List<Color> DominantColors { get; init; } = [];
    public GeoLocation? GeoLocation { get; set; } = null;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Embedding? SemanticEmbedding { get; set; }

}
