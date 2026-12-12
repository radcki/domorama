using Domorama.PictureFrame.ImageProcessing.FaceDetection.Model;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Model;
using OpenCvSharp;

namespace Domorama.PictureFrame.Core.Slideshow;

public class SlidePicture : IDisposable
{
    public Guid SlidePictureId { get; init; } = Guid.NewGuid();
    public Guid FileLibraryEntryCollectionId { get; init; }
    public Mat Image { get; init; } = new();
    public DateTime? CaptureDate { get; set; } = null;
    public List<DetectedFace> DetectedFaces { get; init; } = [];
    public GeoLocation? GeoLocation { get; set; } = null;

    public bool IsDisposed { get; private set; } = false;

    /// <inheritdoc />
    public void Dispose()
    {
        if (!Image.IsDisposed)
            Image.Dispose();
        IsDisposed = true;
    }
}