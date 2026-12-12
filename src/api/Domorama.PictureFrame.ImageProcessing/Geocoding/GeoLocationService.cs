using System.Threading.Channels;
using System.Collections.Concurrent;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Model;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Nominatim;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Nominatim.Model;
using Microsoft.Extensions.Logging;

namespace Domorama.PictureFrame.ImageProcessing.Geocoding
{
    public class GeoLocationService(NominatimApiClient nominatimApiClient, GeoLocationServiceConfiguration configuration, ILogger<GeoLocationService> logger)
    {
        private readonly double _addressReuseRadiusMeters = configuration.AddressReuseRadiusMeters;
        private readonly ConcurrentDictionary<GeoCoordinates, GeoLocation> _addressesByLookupCoordinates = new();
        private readonly Channel<WorkUnit> _processingChannel = Channel.CreateUnbounded<WorkUnit>();
        private readonly Lock _workerLock = new();
        private CancellationTokenSource? _cancellationTokenSource;
        private Task? _worker;

        public Task SubmitKnownGeoLocations(IEnumerable<GeoLocation> geoLocations) =>
            Task.Run(() =>
                     {
                         foreach (var geoLocation in geoLocations)
                         {
                             RememberAddress(geoLocation);
                         }
                     });

        private void RememberAddress(GeoLocation location)
        {
            if (location.AddressDictionary.Values.All(string.IsNullOrWhiteSpace))
                return;

            var lookupCoordinates = location.AddressLookupCoordinates ?? location.GeoCoordinates;
            _addressesByLookupCoordinates.TryAdd(lookupCoordinates, location);
        }

        public void StartProcessing()
        {
            lock (_workerLock)
            {
                if (_worker != null)
                {
                    return;
                }

                _cancellationTokenSource = new CancellationTokenSource();
                _worker = ProcessWorkUnits(_cancellationTokenSource.Token);
            }
        }

        public async Task StopProcessing()
        {
            if (_worker == null || _cancellationTokenSource == null)
            {
                return;
            }

            await _cancellationTokenSource.CancelAsync();
            try
            {
                await _worker;
            }
            catch (OperationCanceledException)
            {
                //
            }
            finally
            {
                _worker = null;
            }
        }

        public async Task<GeoLocation> GetAddressForLocation(GeoCoordinates coordinates, CancellationToken cancellationToken = default)
        {
            var workUnit = new WorkUnit(coordinates, new TaskCompletionSource<GeoLocation>(TaskCreationOptions.RunContinuationsAsynchronously), cancellationToken);
            await _processingChannel.Writer.WriteAsync(workUnit, cancellationToken);

            StartProcessing();
            var result = await workUnit.Completion.Task;
            return result;
        }

        private async Task ProcessWorkUnits(CancellationToken cancellationToken)
        {
            await foreach (var workUnit in _processingChannel.Reader.ReadAllAsync(cancellationToken))
            {
                if (workUnit.CancellationToken.IsCancellationRequested)
                {
                    workUnit.Completion.TrySetCanceled(workUnit.CancellationToken);
                    continue;
                }

                try
                {
                    var location = FindNearbyAddress(workUnit.Request) ?? await LookUpAddress(workUnit.Request);

                    workUnit.Completion.TrySetResult(location);
                }
                catch (OperationCanceledException)
                    when (workUnit.CancellationToken.IsCancellationRequested)
                {
                    workUnit.Completion.TrySetCanceled(workUnit.CancellationToken);
                }
                catch (Exception ex)
                {
                    workUnit.Completion.TrySetException(ex);
                }
            }
        }

        private GeoLocation? FindNearbyAddress(GeoCoordinates coordinates)
        {
            GeoLocation? nearestLocation = null;
            var nearestLocationDistanceMeters = double.PositiveInfinity;

            foreach (var (lookupCoordinates, geoLocation) in _addressesByLookupCoordinates)
            {
                var distanceMeters = coordinates.DistanceToMeters(lookupCoordinates);
                if (distanceMeters <= _addressReuseRadiusMeters && distanceMeters < nearestLocationDistanceMeters)
                {
                    nearestLocation = geoLocation;
                    nearestLocationDistanceMeters = distanceMeters;
                }
            }

            if (nearestLocation == null)
                return null;


            logger.LogDebug("Matched geolocation to already known data. Distance: {NearestLocationDistanceMeters} meters", nearestLocationDistanceMeters);
            return new GeoLocation(coordinates, nearestLocation.AddressDictionary)
                   {
                       AddressLookupCoordinates = nearestLocation.GeoCoordinates
                   };
        }

        private async Task<GeoLocation> LookUpAddress(GeoCoordinates coordinates)
        {
            var request = new ReversePlaceSearch.Request(coordinates.Latitude, coordinates.Longitude, configuration.PreferredLanguages);
            var response = await nominatimApiClient.ReversePlaceSearch(request);
            var address = response.Address;
            address["display_name"] = response.DisplayName;
            var location = new GeoLocation(coordinates, address);
            RememberAddress(location);
            return location;
        }

        private sealed record WorkUnit(
            GeoCoordinates Request,
            TaskCompletionSource<GeoLocation> Completion,
            CancellationToken CancellationToken);
    }
}