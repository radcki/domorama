using System.Collections.Concurrent;
using Domorama.PictureFrame.Core.Model;
using Microsoft.Extensions.Logging;

namespace Domorama.PictureFrame.Core.Slideshow;

public interface ISlideBuilder
{
    public Task<Slide> GenerateSlide(Playlist playlist, SlideLayoutDefinition layoutDefinition, ePictureMatchingMode pictureMatchingMode, CancellationToken cancellationToken = default);
}

public interface ISlideManager
{
    public Slide? GetSlide(Guid slideId);
    public Task<Guid?> TryPrepareSlide(Playlist playlist, SlideLayoutDefinition layoutDefinition, ePictureMatchingMode pictureMatchingMode);
    public void DisposeSlide(Guid slideId);
}

public class SlideManager(ISlideBuilder slideBuilder, ILogger<SlideManager> logger) : ISlideManager
{
    private readonly ConcurrentDictionary<Guid, Slide> _slides = [];

    /// <inheritdoc />
    public Slide? GetSlide(Guid slideId)
    {
        _slides.TryGetValue(slideId, out var slide);
        return slide;
    }

    /// <inheritdoc />
    public async Task<Guid?> TryPrepareSlide(Playlist playlist, SlideLayoutDefinition layoutDefinition, ePictureMatchingMode pictureMatchingMode)
    {
        try
        {
            logger.LogTrace("Attemptint to generate slide");
            var slide = await slideBuilder.GenerateSlide(playlist, layoutDefinition, pictureMatchingMode);
            _slides.TryAdd(slide.SlideId, slide);
            logger.LogTrace("Slide {SlideId} created", slide.SlideId);
            return slide.SlideId;
        }
        catch (Exception e)
        {
            logger.LogError(e, $"Failed to generate the slide");
            return null;
        }
    }

    /// <inheritdoc />
    public void DisposeSlide(Guid slideId)
    {
        if (!_slides.TryRemove(slideId, out var slide))
        {
            logger.LogWarning("Slide {SlideId} not removed as it is found", slideId);
            return;
        }

        if (!slide.IsDisposed)
        {
            logger.LogDebug("Disposing slide {SlideId}", slideId);
            slide.Dispose();
        }

        logger.LogTrace("Slide {SlideId} removed", slideId);
    }
}

public enum ePictureMatchingMode
{
    Random,
    SemanticSimiliarity,
    Color,
    GeoLocation,
    TimeOfYear
}