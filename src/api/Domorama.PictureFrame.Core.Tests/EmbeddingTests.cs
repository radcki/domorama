using Domorama.PictureFrame.Core.DataSource;
using Domorama.PictureFrame.Core.DataSource.Filesystem;
using Domorama.PictureFrame.Core.Library.DataStorage;
using Domorama.PictureFrame.Core.Library.Files;
using Domorama.PictureFrame.Core.Library.Files.Services;
using Domorama.PictureFrame.Core.Library.PictureFrameEntries;
using Domorama.PictureFrame.Core.Model;
using Domorama.PictureFrame.ImageProcessing.ColorPallete;
using Domorama.PictureFrame.ImageProcessing.FaceDetection;
using Domorama.PictureFrame.ImageProcessing.FaceDetection.Model;
using Domorama.PictureFrame.ImageProcessing.Geocoding;
using Domorama.PictureFrame.ImageProcessing.Geocoding.Nominatim;
using Domorama.PictureFrame.ImageProcessing.Metadata;
using Domorama.PictureFrame.ImageProcessing.SemanticEmbedding;
using Domorama.PictureFrame.ImageProcessing.SemanticEmbedding.Model;
using Microsoft.Extensions.Logging.Abstractions;
using OpenCvSharp;

namespace Domorama.PictureFrame.Core.Tests;

public sealed class EmbeddingTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("domorama-embedding-");
    private readonly IProgress<PictureLibraryTaskProgress> _progress = new Progress<PictureLibraryTaskProgress>();
    private readonly StubPictureDataSource _pictureDataSource = new();


    [Fact]
    public async Task FailedJsonSaveCanBeRetriedWithoutReencoding()
    {
        var fileLibrary = await CreateFileLibrary(new FileLibraryEntryCollection([CreateFile("photo.jpg", "test")]));
        var (storage, path) = PictureStorage("missing");
        var library = await LoadPictureLibrary(fileLibrary, storage);
        var encoder = new CountingEmbeddingService();
        await library.PerformSemanticEmbeddingExtraction(encoder, _progress);
        Assert.False(File.Exists(path));
        Assert.NotNull(Assert.Single(library.GetEntries()).PictureInfo.SemanticEmbedding);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await library.PerformSemanticEmbeddingExtraction(encoder, _progress);
        Assert.Equal(1, encoder.Encodings);
        Assert.NotNull(Assert.Single((await storage.Load()).PictureFrameEntries).PictureInfo.SemanticEmbedding);
    }

    [Fact]
    public void SimilarityUsesUnitVectorsFromTheSameIndex()
    {
        var reference = new Embedding("model", new float[768]);
        reference.Vector[0] = 1;
        var different = reference with { Vector = new float[reference.Vector.Length] };
        different.Vector[1] = 1;

        Assert.Equal(1, Embedding.CosineSimilarity(reference, reference));
        Assert.Equal(0, Embedding.CosineSimilarity(reference, different));
        Assert.Throws<ArgumentException>(() => Embedding.CosineSimilarity(reference, different with { Version = "other" }));
    }

    private FileLibraryEntry CreateFile(string name, string content)
    {
        var path = Path.Combine(_directory.FullName, name);
        File.WriteAllText(path, content);
        return new FileLibraryEntry(new(_directory.FullName, "", name, new FileInfo(path).Length), content)
               {
                   CompatibilityCheckDone = true,
                   CompatibilityCheckResult = new() { IsPicture = true }
               };
    }

    private async Task<FileLibrary> CreateFileLibrary(FileLibraryEntryCollection collection)
    {
        var storage = new JsonDataStorage<FileLibraryData>(NullLogger<JsonDataStorage<FileLibraryData>>.Instance,
                                                           new() { Path = Path.Combine(_directory.FullName, "library.json") });
        var data = new FileLibraryData();
        data.KnownFiles.AddRange(collection.Items);
        data.PictureFileInfoCollections.Add(collection);
        await storage.Save(data);
        var library = new FileLibrary(new FileGroupingService(new()), new FilesystemPictureDataSource(new(), new()),
                                      storage, NullLogger<FileLibrary>.Instance);
        await library.LoadAsync();
        return library;
    }

    private (JsonDataStorage<PictureFrameEntryLibraryData> Storage, string Path) PictureStorage(string subdirectory = "")
    {
        var path = Path.Combine(_directory.FullName, subdirectory, "picture-library.json");
        var storage = new JsonDataStorage<PictureFrameEntryLibraryData>(
                                                                        NullLogger<JsonDataStorage<PictureFrameEntryLibraryData>>.Instance, new() { Path = path });
        return (storage, path);
    }

    private async Task<PictureFrameEntryLibrary> LoadPictureLibrary(FileLibrary fileLibrary, IDataStorage<PictureFrameEntryLibraryData> storage)
    {
        var geolocation = new GeoLocationService(new NominatimApiClient(new OfflineHttpClientFactory()), new(),
                                                 NullLogger<GeoLocationService>.Instance);
        var library = new PictureFrameEntryLibrary(fileLibrary, storage, NullLogger<PictureFrameEntryLibrary>.Instance,
                                                   new MetadataExtractionService(), new DominantColorService(),
                                                   new UnusedFaceDetectionService(), _pictureDataSource, geolocation);
        await library.LoadAsync();
        return library;
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private sealed class OfflineHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("This test uses no external services.");
    }

    private sealed class UnusedFaceDetectionService : IFaceDetectionService
    {
        public IEnumerable<DetectedFace> DetectFaces(Mat image) => throw new NotSupportedException();
    }

    private sealed class StubPictureDataSource : IPictureDataSource
    {
        public Guid UnreadableFile { get; set; }

        public IAsyncEnumerable<FilesystemRecord> ScanAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Mat?> LoadImage(FileLibraryEntry file) =>
            Task.FromResult<Mat?>(file.FileId == UnreadableFile ? null : new Mat(1, 1, MatType.CV_8UC3, Scalar.White));
    }

    private sealed class CountingEmbeddingService : ISemanticEmbeddingService
    {
        private const int _embeddingSize = 768;
        public string Version { get; set; } = "test-model";

        /// <inheritdoc />
        Embedding ISemanticEmbeddingService.Encode(Mat image)
        {
            Encodings++;
            var vector = new float[_embeddingSize];
            vector[0] = 1;
            return new Embedding(Version, vector);
        }

        /// <inheritdoc />
        public bool Validate(Embedding embedding)
        {
            return embedding.Version == Version && embedding.Vector.Length == _embeddingSize;
        }

        public int Encodings { get; private set; }
    }
}