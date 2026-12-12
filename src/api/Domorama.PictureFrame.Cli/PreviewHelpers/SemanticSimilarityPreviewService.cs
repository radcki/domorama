using Domorama.PictureFrame.Core.DataSource;
using Domorama.PictureFrame.Core.Library.Files;
using Domorama.PictureFrame.Core.Library.PictureFrameEntries;
using Domorama.PictureFrame.Core.Model;
using Domorama.PictureFrame.ImageProcessing.SemanticEmbedding;
using Domorama.PictureFrame.ImageProcessing.SemanticEmbedding.Model;
using Microsoft.Extensions.Logging;
using OpenCvSharp;

namespace Domorama.PictureFrame.Cli.PreviewHelpers;

/// <summary>Shows each reference photo alongside its nearest neighbors from the saved index.</summary>
internal sealed class SemanticSimilarityPreviewService(
    FileLibrary fileLibrary,
    IPictureDataSource pictureDataSource,
    ISemanticEmbeddingService semanticEmbeddingService,
    ILogger<SemanticSimilarityPreviewService> logger)
{
    private const string _windowName = "Semantic similarity";
    private const int _tileWidth = 400;
    private const int _imageHeight = 300;
    private const int _tileHeight = _imageHeight + 36;

    public async Task ShowAsync(IEnumerable<PictureFrameEntry> entries, string? currentVersion)
    {
        var pictures = new List<IndexedPicture>();
        foreach (var entry in entries)
        {
            var embedding = entry.PictureInfo.SemanticEmbedding;
            if (embedding == null || !semanticEmbeddingService.Validate(embedding)
                                  || (currentVersion != null && embedding.Version != currentVersion))
                continue;

            var group = await fileLibrary.TryGetPictureFileCollectionsAsync(entry.FileLibraryEntryCollectionId);

            var file = group?.Items.OrderBy(x => x.FilesystemRecord.ByteCount).First();
            if (file != null)
                pictures.Add(new IndexedPicture(entry.FileLibraryEntryCollectionId, file, embedding, entry.PictureInfo));
        }

        if (pictures.Count == 0)
        {
            Console.WriteLine("No current semantic embeddings are available for preview.");
            return;
        }

        await Task.Run(() => Show(pictures));
    }

    private void Show(List<IndexedPicture> pictures)
    {
        var shown = false;
        try
        {
            foreach (var reference in pictures.OrderBy(picture => Guid.NewGuid()))
            {
                using var board = new Mat(2 * _tileHeight, 3 * _tileWidth, MatType.CV_8UC3, new Scalar(29, 29, 29));
                if (!TryDrawPhoto(board, reference, 0, 0, "Reference"))
                    continue;

                var neighbors = pictures
                               .Where(x => x.PictureInfo.CaptureDate != null)
                               .Where(picture => picture.Id != reference.Id
                                                 && picture.Embedding.Version == reference.Embedding.Version
                                                 && picture.PictureInfo.CaptureDate?.Date != reference.PictureInfo.CaptureDate?.Date)
                               .Select(picture => (Picture: picture, Score: Embedding.CosineSimilarity(reference.Embedding, picture.Embedding)))
                               .GroupBy(x => x.Picture.PictureInfo.CaptureDate?.Date)
                               .Select(x => x.MaxBy(s => s.Score))
                               .OrderByDescending(match => match.Score)
                               .ThenBy(match => match.Picture.Id);

                var displayed = 0;
                foreach (var match in neighbors)
                {
                    if (TryDrawPhoto(board, match.Picture, 1 + displayed % 2, displayed / 2, $"{match.Score:F3}"))
                        displayed++;

                    if (displayed == 3)
                        break;
                }

                shown = true;
                Cv2.ImShow(_windowName, board);
                if (!WaitForNextReference())
                    return;
            }

            if (!shown)
                Console.WriteLine("No indexed photos could be opened for preview.");
        }
        finally
        {
            if (shown)
                Cv2.DestroyAllWindows();
        }
    }

    private static bool WaitForNextReference()
    {
        while (true)
        {
            var key = Cv2.WaitKeyEx(50);
            if (Cv2.GetWindowProperty(_windowName, WindowPropertyFlags.Visible) < 1)
                return false;

            if (key >= 0)
                return key != 27;
        }
    }

    private bool TryDrawPhoto(Mat board, IndexedPicture picture, int column, int row, string label)
    {
        try
        {
            // HighGUI keeps a native window on this worker thread for the entire preview.
            using var image = pictureDataSource.LoadImage(picture.File).GetAwaiter().GetResult();
            if (image != null && !image.Empty())
            {
                DrawPhoto(board, image, column, row, label);
                return true;
            }

            logger.LogWarning("Could not decode {Path} for the semantic preview", picture.File.FilesystemRecord.GetFullPath());
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not display {Path} in the semantic preview", picture.File.FilesystemRecord.GetFullPath());
        }

        return false;
    }

    private static void DrawPhoto(Mat board, Mat image, int column, int row, string label)
    {
        var scale = Math.Min((double)(_tileWidth - 16) / image.Width, (double)_imageHeight / image.Height);
        var width = Math.Max(1, (int)Math.Round(image.Width * scale));
        var height = Math.Max(1, (int)Math.Round(image.Height * scale));
        using var resized = new Mat();
        Cv2.Resize(image, resized, new Size(width, height), interpolation: scale < 1 ? InterpolationFlags.Area : InterpolationFlags.Linear);
        if (resized.Channels() == 4)
            Cv2.CvtColor(resized, resized, ColorConversionCodes.BGRA2BGR);
        else if (resized.Channels() == 1)
            Cv2.CvtColor(resized, resized, ColorConversionCodes.GRAY2BGR);

        var left = column * _tileWidth;
        var top = row * _tileHeight;
        using var imageArea = new Mat(board, new Rect(left + (_tileWidth - width) / 2, top + (_imageHeight - height) / 2, width, height));
        resized.CopyTo(imageArea);
        Cv2.PutText(board, label, new Point(left + 8, top + _imageHeight + 23), HersheyFonts.HersheySimplex,
                    0.6, Scalar.White, 1, LineTypes.AntiAlias);
    }

    private sealed record IndexedPicture(Guid Id, FileLibraryEntry File, Embedding Embedding, PictureInfo PictureInfo);
}