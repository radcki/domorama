using System.Net;
using System.Text.Json;
using Domorama.PictureFrame.ImageProcessing.Geocoding;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Model;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Nominatim;
using Microsoft.Extensions.Logging.Abstractions;

namespace Domorama.PictureFrame.Core.Tests;

public class GeoLocationServiceTests : IAsyncLifetime
{
    private readonly ReverseGeocodingHandler _handler = new();
    private readonly GeoLocationService _service;

    public GeoLocationServiceTests()
    {
        _service = new GeoLocationService(new NominatimApiClient(_handler), new(), new NullLogger<GeoLocationService>());
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _service.StopProcessing();
        _handler.Dispose();
    }

    [Fact]
    public async Task NearbyRequestsShareOneLookupAndKeepTheirPhotoCoordinates()
    {
        var firstPhoto = new GeoCoordinates(52, 21);
        var nearbyPhoto = new GeoCoordinates(52.001, 21);
        var releaseLookup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.ResponseGate = releaseLookup.Task;

        var firstLookup = _service.GetAddressForLocation(firstPhoto);
        var nearbyLookup = _service.GetAddressForLocation(nearbyPhoto);
        releaseLookup.SetResult();
        var locations = await Task.WhenAll(firstLookup, nearbyLookup);

        Assert.Equal(1, _handler.RequestCount);
        Assert.Equal(nearbyPhoto, locations[1].GeoCoordinates);
        Assert.Equal(firstPhoto, locations[1].AddressLookupCoordinates);
        Assert.Equal("Warsaw", locations[1].AddressDictionary["city"]);
        Assert.NotSame(locations[0].AddressDictionary, locations[1].AddressDictionary);
    }

    [Fact]
    public async Task SavedAddressesUseTheClosestOriginalLookupAfterReload()
    {
        var originalLookup = new GeoCoordinates(52, 21);
        var reusedAddress = new GeoLocation(new GeoCoordinates(52.002, 21), new() { ["city"] = "Saved city" })
                            {
                                AddressLookupCoordinates = originalLookup
                            };
        var reloadedAddress = JsonSerializer.Deserialize<GeoLocation>(JsonSerializer.Serialize(reusedAddress));
        await _service.SubmitKnownGeoLocations([Assert.IsType<GeoLocation>(reloadedAddress)]);
        const string legacyAddress = """
                                     {"GeoCoordinates":{"Latitude":52.005,"Longitude":21},"AddressDictionary":{"city":"Other saved city"}}
                                     """;
        await _service.SubmitKnownGeoLocations([Assert.IsType<GeoLocation>(JsonSerializer.Deserialize<GeoLocation>(legacyAddress))]);

        var closeToOriginal = await _service.GetAddressForLocation(new GeoCoordinates(52.001, 21));
        var closeToLegacy = await _service.GetAddressForLocation(new GeoCoordinates(52.0055, 21));
        Assert.Equal("Saved city", closeToOriginal.AddressDictionary["city"]);
        Assert.Equal("Other saved city", closeToLegacy.AddressDictionary["city"]);
        Assert.Equal(0, _handler.RequestCount);

        var outsideBothRadii = await _service.GetAddressForLocation(new GeoCoordinates(52.0025, 21));
        Assert.Equal("Warsaw", outsideBothRadii.AddressDictionary["city"]);
        Assert.Equal(1, _handler.RequestCount);
    }

    [Fact]
    public async Task ClosestSavedAddressWinsWhenRadiiOverlap()
    {
        await _service.SubmitKnownGeoLocations([
            new GeoLocation(new GeoCoordinates(52, 21), new() { ["city"] = "Farther city" }),
            new GeoLocation(new GeoCoordinates(52.002, 21), new() { ["city"] = "Closer city" })
        ]);

        var location = await _service.GetAddressForLocation(new GeoCoordinates(52.0015, 21));

        Assert.Equal("Closer city", location.AddressDictionary["city"]);
        Assert.Equal(0, _handler.RequestCount);
    }

    [Fact]
    public async Task FailedLookupCanBeRetriedForANearbyPhoto()
    {
        _handler.FailNextRequest = true;

        await Assert.ThrowsAsync<HttpRequestException>(() => _service.GetAddressForLocation(new GeoCoordinates(52, 21)));
        var location = await _service.GetAddressForLocation(new GeoCoordinates(52.001, 21));

        Assert.Equal("Warsaw", location.AddressDictionary["city"]);
        Assert.Equal(2, _handler.RequestCount);
    }

    private sealed class ReverseGeocodingHandler : HttpMessageHandler, IHttpClientFactory
    {
        public int RequestCount { get; private set; }
        public bool FailNextRequest { get; set; }
        public Task ResponseGate { get; set; } = Task.CompletedTask;

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            await ResponseGate.WaitAsync(cancellationToken);
            if (FailNextRequest)
            {
                FailNextRequest = false;
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
                   {
                       Content = new StringContent("""{"display_name":"Warsaw, Poland","address":{"city":"Warsaw"}}""")
                   };
        }
    }
}