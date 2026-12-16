using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using ServiceDesk.Host.Files;
using ServiceDesk.SharedKernel.Files;

namespace ServiceDesk.IntegrationTests.Files;

/// <summary>
/// B-007 AC 2 and AC 5: the local filesystem storage, against a temporary root that is deleted afterwards. Every save
/// goes through <see cref="UploadValidator"/>, as <see cref="IFileStorage.SaveAsync"/> only accepts a
/// <see cref="ValidatedUpload"/>.
/// </summary>
public sealed class LocalFileStorageTests : IDisposable
{
    private const int _chunk = 64 * 1024;

    private static readonly byte[] _pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly UploadValidator _validator = new(Options.Create(new UploadLimits()));

    private readonly string _root = System.IO.Directory.CreateTempSubdirectory("sd-files-").FullName;
    private readonly LocalFileStorage _storage;

    public LocalFileStorageTests() => _storage = StorageWith(new UploadLimits());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SaveAsync_round_trips_content_with_size_and_sha256()
    {
        var content = Png(300_000, random: true);
        using var source = new MemoryStream(content);

        var stored = await _storage.SaveAsync(await ValidateAsync(source), Ct);

        Assert.NotEqual(Guid.Empty, stored.Key);
        Assert.Equal(content.Length, stored.SizeBytes);
        Assert.Equal(SHA256.HashData(content), stored.Sha256.ToArray());

        await using var read = await _storage.OpenReadAsync(stored.Key, Ct);
        Assert.NotNull(read);
        using var copy = new MemoryStream();
        await read.CopyToAsync(copy, Ct);
        Assert.Equal(content, copy.ToArray());
    }

    [Fact]
    public async Task SaveAsync_stores_files_under_their_generated_key_only()
    {
        using var first = new MemoryStream(Png(100));
        using var second = new MemoryStream(Png(200));

        var a = await _storage.SaveAsync(await ValidateAsync(first, "../../etc/evil name.png"), Ct);
        var b = await _storage.SaveAsync(await ValidateAsync(second), Ct);

        Assert.NotEqual(a.Key, b.Key);
        var files = StoredFiles();
        Assert.Equal(2, files.Count);
        Assert.All(files, f => Assert.True(Guid.TryParseExact(Path.GetFileName(f), "D", out _), $"{f} is not named by its key"));
        Assert.DoesNotContain(files, f => f.Contains("evil", StringComparison.Ordinal));
        Assert.Contains(_storage.PathFor(a.Key), files);
        Assert.Contains(_storage.PathFor(b.Key), files);
        Assert.Empty(TempFiles());
    }

    [Fact]
    public async Task SaveAsync_writes_to_a_temp_file_and_renames_it_only_when_complete()
    {
        await using var source = new ScriptedStream(Png(4 * _chunk));
        var upload = await ValidateAsync(source);
        var halfway = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.OnReadPastFirstChunk = async _ =>
        {
            source.OnReadPastFirstChunk = null;
            halfway.TrySetResult();
            await proceed.Task;
        };

        var save = _storage.SaveAsync(upload, Ct);
        try
        {
            await halfway.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
            Assert.Empty(StoredFiles()); // nothing at a final path while writing
            Assert.Single(TempFiles());
        }
        finally
        {
            proceed.TrySetResult(); // let the save finish (and close its file) even if an assertion failed
        }

        var stored = await save;

        Assert.Equal(4 * _chunk, stored.SizeBytes);
        Assert.Equal([_storage.PathFor(stored.Key)], StoredFiles());
        Assert.Empty(TempFiles());
    }

    [Fact]
    public async Task SaveAsync_cancelled_midway_leaves_nothing_behind()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await using var source = new ScriptedStream(Png(4 * _chunk));
        var upload = await ValidateAsync(source);
        source.OnReadPastFirstChunk = async token =>
        {
            await cts.CancelAsync();
            token.ThrowIfCancellationRequested();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _storage.SaveAsync(upload, cts.Token));

        Assert.Empty(AllFiles());
    }

    [Fact]
    public async Task SaveAsync_with_a_failing_source_leaves_nothing_behind()
    {
        await using var source = new ScriptedStream(Png(4 * _chunk));
        var upload = await ValidateAsync(source);
        source.OnReadPastFirstChunk = _ => throw new IOException("The client disconnected.");

        await Assert.ThrowsAsync<IOException>(() => _storage.SaveAsync(upload, Ct));

        Assert.Empty(AllFiles());
    }

    [Fact]
    public async Task SaveAsync_over_the_size_cap_stops_and_leaves_nothing_behind()
    {
        // The validator allows 10 MB; this storage is configured for 100 KB.
        var storage = StorageWith(new UploadLimits { MaxFileBytes = 100 * 1024 });
        using var source = new MemoryStream(Png(300_000));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await storage.SaveAsync(await ValidateAsync(source), Ct));

        Assert.Contains("nothing was stored", error.Message, StringComparison.Ordinal);
        Assert.Empty(AllFiles());
    }

    [Theory]
    [InlineData(+1)]
    [InlineData(-1)]
    public async Task SaveAsync_of_content_changed_after_validation_leaves_nothing_behind(int change)
    {
        using var source = new MemoryStream();
        source.Write(Png(200_000));
        source.Position = 0;
        var upload = await ValidateAsync(source);
        source.SetLength(source.Length + (change * 1000));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _storage.SaveAsync(upload, Ct));

        Assert.Empty(AllFiles());
    }

    [Fact]
    public async Task OpenReadAsync_missing_key_returns_null()
    {
        Assert.Null(await _storage.OpenReadAsync(Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task DeleteAsync_twice_succeeds_and_the_file_is_gone()
    {
        using var source = new MemoryStream(Png(100));
        var stored = await _storage.SaveAsync(await ValidateAsync(source), Ct);

        await _storage.DeleteAsync(stored.Key, Ct);
        await _storage.DeleteAsync(stored.Key, Ct);
        await _storage.DeleteAsync(Guid.NewGuid(), Ct); // never stored

        Assert.Null(await _storage.OpenReadAsync(stored.Key, Ct));
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task DeleteAsync_while_a_download_is_streaming_succeeds()
    {
        var content = Png(200_000, random: true);
        using var source = new MemoryStream(content);
        var stored = await _storage.SaveAsync(await ValidateAsync(source), Ct);

        await using (var reading = await _storage.OpenReadAsync(stored.Key, Ct))
        {
            Assert.NotNull(reading);

            await _storage.DeleteAsync(stored.Key, Ct); // FileShare.Delete: no sharing violation on Windows
            await _storage.DeleteAsync(stored.Key, Ct);

            using var copy = new MemoryStream();
            await reading.CopyToAsync(copy, Ct); // the open download still completes
            Assert.Equal(content, copy.ToArray());
        }

        Assert.Null(await _storage.OpenReadAsync(stored.Key, Ct));
        Assert.Empty(StoredFiles());
    }

    public void Dispose() => System.IO.Directory.Delete(_root, recursive: true);

    private LocalFileStorage StorageWith(UploadLimits limits) =>
        new(Options.Create(new FileStorageOptions { RootPath = _root }), Options.Create(limits));

    private static async Task<ValidatedUpload> ValidateAsync(Stream content, string name = "shot.png")
    {
        var result = await _validator.ValidateAsync(name, content, Ct);
        Assert.True(result.IsValid, $"{result.Failure}");
        return result.Upload;
    }

    /// <summary>A PNG signature followed by zeros (or random bytes).</summary>
    private static byte[] Png(int length, bool random = false)
    {
        var bytes = random ? RandomNumberGenerator.GetBytes(length) : new byte[length];
        _pngSignature.CopyTo(bytes, 0);
        return bytes;
    }

    private string TempFolder => Path.Combine(_root, ".tmp");

    private List<string> AllFiles() => [.. System.IO.Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)];

    private List<string> StoredFiles() =>
        [.. AllFiles().Where(f => !f.StartsWith(TempFolder + Path.DirectorySeparatorChar, StringComparison.Ordinal))];

    private List<string> TempFiles() =>
        System.IO.Directory.Exists(TempFolder) ? [.. System.IO.Directory.EnumerateFiles(TempFolder)] : [];

    /// <summary>
    /// A seekable in-memory upload that runs <see cref="OnReadPastFirstChunk"/> before any read starting at or after
    /// 64 KB. Validation only reads the first bytes, so the hook fires during the save.
    /// </summary>
    private sealed class ScriptedStream(byte[] content) : MemoryStream(content, writable: false)
    {
        public Func<CancellationToken, Task>? OnReadPastFirstChunk { get; set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position >= _chunk && OnReadPastFirstChunk is { } hook)
            {
                await hook(cancellationToken);
            }

            return await base.ReadAsync(buffer, cancellationToken);
        }
    }
}
