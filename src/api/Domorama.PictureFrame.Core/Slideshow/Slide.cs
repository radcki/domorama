namespace Domorama.PictureFrame.Core.Slideshow;

public class Slide : IDisposable
{
    public Guid SlideId { get; init; }
    public List<SlidePicture> Pictures { get; set; } = new();
    public List<Row> Rows { get; init; } = new();
    public bool IsDisposed { get; private set; } = false;


    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var slidePicture in Pictures)
        {
            if (!slidePicture.IsDisposed)
            {
                slidePicture.Dispose();
            }
        }

        IsDisposed = true;
    }

    public class Row(int HeightRatio, List<RowItem> Items);

    public record RowItem(int WidthRatio, Guid SlidePictureId);
}