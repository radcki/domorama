namespace Domorama.PictureFrame.Core.Model;

public class Playlist
{
    public Guid PlaylistId { get; set; }
    public string Name { get; set; } = "default";
    
    //todo filters
}

public class SlideshowConfiguration
{
    public Guid SlideshowConfigurationId { get; set; }
    /// <summary>
    /// How often slides change during slideshow. 
    /// </summary>
    public TimeSpan SlideChangeFrequency { get; set; } = TimeSpan.FromSeconds(10);


    public int MinSlidePictures { get; set; } = 1;
    public int MaxSlidePictures { get; set; } = 4;
    public bool EnableKenBurnsEffect { get; set; } = false;
    public double GridSpacing { get; set; }
    public string GridBackgroundHexColor { get; set; } = "#FFFFFF";
}