using System.Collections.Concurrent;
using Domorama.PictureFrame.Core.Model;

namespace Domorama.PictureFrame.Core.Slideshow;

public class SlideshowState
{
    public Guid CurrentSlideId { get; set; }
    public ConcurrentQueue<Guid> NextSlideIds { get; set; } = [];
    public DateTime LastSlideChange { get; set; }
    public long SlideChangeCounter { get; set; } = 0;

    public Guid SlideshowConfigurationId { get; set; }
    public SlideshowConfiguration? SlideshowConfiguration { get; set; }
}