using System.Collections.Concurrent;
using System.Diagnostics;
using Domorama.PictureFrame.Cli.PreviewHelpers;
using Domorama.PictureFrame.Core.DataSource;
using Domorama.PictureFrame.Core.DataSource.Filesystem;
using Domorama.PictureFrame.Core.Library;
using Domorama.PictureFrame.Core.Library.DataStorage;
using Domorama.PictureFrame.Core.Library.Files;
using Domorama.PictureFrame.Core.Library.Files.Services;
using Domorama.PictureFrame.Core.Library.PictureFrameEntries;
using Domorama.PictureFrame.Core.Model;
using Microsoft.Extensions.DependencyInjection;
using OpenCvSharp;
using Domorama.PictureFrame.ImageProcessing.ColorPallete;
using Domorama.PictureFrame.ImageProcessing.FaceDetection;
using Domorama.PictureFrame.ImageProcessing.FaceDetection.HaarCascade;
using Domorama.PictureFrame.ImageProcessing.FaceDetection.ONNX;
using Domorama.PictureFrame.ImageProcessing.Geocoding;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Nominatim;
using Domorama.PictureFrame.ImageProcessing.Metadata;
using Domorama.PictureFrame.ImageProcessing.SemanticEmbedding;
using Domorama.PictureFrame.ImageProcessing.Utils;
using Microsoft.Extensions.Logging;

namespace Domorama.PictureFrame.Cli
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            using var services = new ServiceCollection()
                          .AddHttpClient()
                          .AddTransient<MetadataExtractionService>()
                          .AddSingleton<GeoLocationServiceConfiguration>()
                          .AddSingleton<GeoLocationService>()
                          .AddSingleton<NominatimApiClient>()
                          .AddTransient<IDominantColorService, DominantColorService>()
                          .AddSingleton<IFaceDetectionService, FaceOnnxDetectionService>()
                           // .AddSingleton<IFaceDetectionService, CascadeFaceDetectionService>()
                          .AddSingleton<FilesystemPictureDataSourceConfiguration>(x => new FilesystemPictureDataSourceConfiguration()
                                                                                       {
                                                                                           Directories =
                                                                                           [
                                                                                               @"E:\2025\2025-08-09",
                                                                                               @"E:\2024\2024-10-07",
                                                                                               @"D:\Radek\Nextcloud\Photos\2026",
                                                                                               @"D:\Radek\Nextcloud\Photos\2025",
                                                                                           ]
                                                                                       })
                          .AddTransient<FilesystemPictureDataSource>()
                          .AddTransient<IPictureDataSource, FilesystemPictureDataSource>(x => x.GetRequiredService<FilesystemPictureDataSource>())
                          .AddTransient<MatLoadingService>()
                          .AddTransient<DominantColorsPreviewService>()
                          .AddTransient<FaceDetectionPreviewService>()
                          .AddSingleton(new SemanticEmbeddingServiceConfiguration
                                        {
                                            Enabled = true,
                                            // ModelPath = "siglip2-base-patch16-224.onnx"
                                            ModelPath = "C:/Users/Radek/source/repos/domorama/artifacts/siglip2-verification/siglip2-base-patch16-224.onnx"
                                        })
                          .AddSingleton<ISemanticEmbeddingService, SiglipSemanticEmbeddingService>()
                          .AddSingleton(new SemanticSimilarityPreviewConfiguration { Enabled = true })
                          .AddTransient<SemanticSimilarityPreviewService>()
                          .AddSingleton<FileGroupingServiceConfiguration>()
                          .AddTransient<FileGroupingService>()
                          .AddTransient<JsonDataStorageConfiguration<FileLibraryData>>(provider => new()
                                                                                                   {
                                                                                                       Path = "library.json"
                                                                                                   })
                          .AddTransient<JsonDataStorageConfiguration<PictureFrameEntryLibraryData>>(provider => new()
                                                                                                                {
                                                                                                                    Path = "picture-library.json"
                                                                                                                })
                          .AddTransient(typeof(IDataStorage<>), typeof(JsonDataStorage<>))
                          .AddSingleton<FileLibrary>()
                          .AddSingleton<PictureFrameEntryLibrary>()
                          .AddLogging(logging => logging.AddConsole())
                          .BuildServiceProvider();

            Console.WriteLine("Initialized");
            var dataSource = services.GetRequiredService<FilesystemPictureDataSource>();
            var metadataExtractor = services.GetRequiredService<MetadataExtractionService>();
            var geoLocationExtractor = services.GetRequiredService<GeoLocationService>();
            var faceDetectionService = services.GetRequiredService<IFaceDetectionService>();
            var dominantColorService = services.GetRequiredService<IDominantColorService>();
            var fileGroupingService = services.GetRequiredService<FileGroupingService>();
            var fileLibrary = services.GetRequiredService<FileLibrary>();
            var pictureLibrary = services.GetRequiredService<PictureFrameEntryLibrary>();

            await fileLibrary.LoadAsync();

            var sw = Stopwatch.StartNew();
            var files = await dataSource.ScanAsync().ToListAsync();
            sw.Stop();
            var changesCheckProgress = new Progress<FileLibraryTaskProgress>();
            changesCheckProgress.ProgressChanged += (sender, progress) => { Console.WriteLine($"Changes check progress: {progress.Done}/{progress.Total} (Elapsed: {progress.Elapsed:g})"); };

            await fileLibrary.FindChanges(files, changesCheckProgress);

            var compatibilityCheckProgress = new Progress<FileLibraryTaskProgress>();
            compatibilityCheckProgress.ProgressChanged += (sender, progress) => { Console.WriteLine($"Compatibility check progress: {progress.Done}/{progress.Total} (Elapsed: {progress.Elapsed:g})"); };

            await fileLibrary.CheckMissingFileCompatibility(compatibilityCheckProgress);

            var groupingProgress = new Progress<FileLibraryTaskProgress>();
            groupingProgress.ProgressChanged += (sender, progress) => { Console.WriteLine($"Grouping progress: {progress.Done}/{progress.Total} (Elapsed: {progress.Elapsed:g})"); };

            await fileLibrary.PerformPendingFileGrouping(groupingProgress);
            await fileLibrary.SaveChangesAsync();
            fileLibrary.EnableAutosave();

            await pictureLibrary.LoadAsync();
            pictureLibrary.EnableAutosave();

            var captureDateExtractionProgress = new Progress<PictureLibraryTaskProgress>();
            captureDateExtractionProgress.ProgressChanged += (sender, progress) => { Console.WriteLine($"Capture date extraction progress: {progress.Done}/{progress.Total} (Elapsed: {progress.Elapsed:g})"); };
            await pictureLibrary.PerformCaptureDateExtraction(captureDateExtractionProgress);

            var dominantColorExtractionProgress = new Progress<PictureLibraryTaskProgress>();
            dominantColorExtractionProgress.ProgressChanged += (sender, progress) => { Console.WriteLine($"Dominant color extraction progress: {progress.Done}/{progress.Total} (Elapsed: {progress.Elapsed:g})"); };
            await pictureLibrary.PerformDominantColorsExtraction(dominantColorExtractionProgress);

            var faceDetectionProgress = new Progress<PictureLibraryTaskProgress>();
            faceDetectionProgress.ProgressChanged += (sender, progress) => { Console.WriteLine($"Face detection progress: {progress.Done}/{progress.Total} (Elapsed: {progress.Elapsed:g})"); };
            await pictureLibrary.PerformFaceDetection(faceDetectionProgress);

            var geolocationExtractionProgress = new Progress<PictureLibraryTaskProgress>();
            geolocationExtractionProgress.ProgressChanged += (sender, progress) => { Console.WriteLine($"Geolocation extraction  progress: {progress.Done}/{progress.Total} (Elapsed: {progress.Elapsed:g})"); };
            await pictureLibrary.PerformGeolocationExtraction(geolocationExtractionProgress);

            string? semanticEmbeddingVersion = null;
            if (services.GetRequiredService<SemanticEmbeddingServiceConfiguration>().Enabled)
            {
                var embeddingService = services.GetRequiredService<ISemanticEmbeddingService>();
                semanticEmbeddingVersion = embeddingService.Version;
                var embeddingProgress = new Progress<PictureLibraryTaskProgress>();
                embeddingProgress.ProgressChanged += (_, progress) => { Console.WriteLine($"Semantic indexing progress: {progress.Done}/{progress.Total} (Elapsed: {progress.Elapsed:g})"); };
                await pictureLibrary.PerformSemanticEmbeddingExtraction(embeddingService, embeddingProgress);
            }

            // var colorPreviewService = services.GetRequiredService<DominantColorsPreviewService>();
            // foreach (var pictureFrameEntry in pictureLibrary.GetEntries())
            // {
            //     await colorPreviewService.Show(pictureFrameEntry);
            // }
            if (services.GetRequiredService<SemanticSimilarityPreviewConfiguration>().Enabled)
            {
                var preview = services.GetRequiredService<SemanticSimilarityPreviewService>();
                await preview.ShowAsync(pictureLibrary.GetEntries(), semanticEmbeddingVersion);
            }
            else
            {
                var faceDetectionPreviewService = services.GetRequiredService<FaceDetectionPreviewService>();
                foreach (var pictureFrameEntry in pictureLibrary.GetEntries())
                {
                    await faceDetectionPreviewService.Show(pictureFrameEntry);
                }
            }

            var scanTime
                = sw.Elapsed.TotalSeconds;

        }
    }
}
