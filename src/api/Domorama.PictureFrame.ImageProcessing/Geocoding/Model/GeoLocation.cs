namespace Domorama.PictureFrame.ImageProcessing.Geocoding.Model;

public class GeoLocation(GeoCoordinates geoCoordinates, Dictionary<string, string> addressDictionary)
{
    public GeoCoordinates GeoCoordinates { get; init; } = geoCoordinates;
    public Dictionary<string, string> AddressDictionary { get; init; } = addressDictionary;

    /// <summary>
    /// Coordinates of the original lookup for a reused address.
    /// A null value indicates that the photo coordinates are the lookup coordinates.
    /// </summary>
    public GeoCoordinates? AddressLookupCoordinates { get; init; }
}
