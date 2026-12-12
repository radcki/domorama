namespace Domorama.PictureFrame.ImageProcessing.Geocoding;

public class GeoLocationServiceConfiguration
{
    /// <summary>
    /// Maximum distance in meters for reusing a resolved address, inclusive.
    /// A value of zero limits reuse to identical coordinates.
    /// </summary>
    public double AddressReuseRadiusMeters
    {
        get;
        init
        {
            if (!double.IsFinite(value) || value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The radius must be finite and nonnegative.");
            }

            field = value;
        }
    } = 250;

    public List<string> PreferredLanguages { get; init; } = ["pl", "en"];
}