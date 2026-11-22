using System.Threading.Channels;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Model;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Nominatim;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Nominatim.Model;

namespace Domorama.PictureFrame.ImageProcessing.Geocoding
{
    public class GeoLocationService(NominatimApiClient nominatimApiClient)
    {
        private static readonly Channel<WorkUnit> _processingChannel = Channel.CreateUnbounded<WorkUnit>(new UnboundedChannelOptions() { SingleReader = false, SingleWriter = false });
        private static CancellationTokenSource? _cancellationTokenSource;
        private static Task? _worker;

        public void StartProcessing()
        {
            if (_worker != null)
            {
                return;
            }

            _cancellationTokenSource = new CancellationTokenSource();
            _worker = ProcessWorkUnits(_cancellationTokenSource.Token);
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
            var workUnit = new WorkUnit(coordinates, new TaskCompletionSource<GeoLocation>(), cancellationToken);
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
                    var request = new ReversePlaceSearch.Request(workUnit.Request.Latitude, workUnit.Request.Longitude);

                    var response = await nominatimApiClient.ReversePlaceSearch(request);
                    var address = response.Address;
                    address["display_name"] = response.DisplayName;
                    workUnit.Completion.TrySetResult(new GeoLocation(workUnit.Request, address));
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

        private sealed record WorkUnit(
            GeoCoordinates Request,
            TaskCompletionSource<GeoLocation> Completion,
            CancellationToken CancellationToken);
    }
}