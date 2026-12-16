using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using ServiceDesk.Host.Files;

namespace ServiceDesk.IntegrationTests.Files;

/// <summary>B-007 AC 2 and AC 5: the local filesystem storage, against a temporary root that is deleted afterwards.</summary>
public sealed class LocalFileStorageTests : IDisposable
{
    private readonly string _root = System.IO.Directory.CreateTempSubdirectory("sd-files-").FullName;
    private readonly LocalFileStorage _storage;

    public LocalFileStorageTests() =>
        _storage = new LocalFileStorage(Options.Create(new FileStorageOptions { RootPath = _root }));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SaveAsync_round_trips_content_with_size_and_sha256()
    {
        var content = RandomNumberGenerator.GetBytes(300_000);

        using var source = new MemoryStream(content);
        var stored = await _storage.SaveAsync(source, Ct);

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
        using var first = new MemoryStream([1, 2, 3]);
        using var second = new MemoryStream([4, 5, 6]);

        var a = await _storage.SaveAsync(first, Ct);
        var b = await _storage.SaveAsync(second, Ct);

        Assert.NotEqual(a.Key, b.Key);
        var files = StoredFiles();
        Assert.Equal(2, files.Count);
        Assert.All(files, f => Assert.True(Guid.TryParseExact(Path.GetFileName(f), "D", out _), $"{f} is not named by its key"));
        Assert.Contains(_storage.PathFor(a.Key), files);
        Assert.Contains(_storage.PathFor(b.Key), files);
        Assert.Empty(TempFiles());
    }

    [Fact]
    public async Task SaveAsync_writes_to_a_temp_file_and_renames_it_only_when_complete()
    {
        await using var source = new GatedStream(chunk: new byte[64 * 1024], chunks: 4);
        var save = _storage.SaveAsync(source, Ct);

        try
        {
            await source.HalfwayReached.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
            Assert.Empty(StoredFiles()); // nothing at a final path while writing
            Assert.Single(TempFiles());
        }
        finally
        {
            source.Continue.TrySetResult(); // let the save finish (and close its file) even if an assertion failed
        }

        var stored = await save;

        Assert.Equal(4 * 64 * 1024, stored.SizeBytes);
        Assert.Equal([_storage.PathFor(stored.Key)], StoredFiles());
        Assert.Empty(TempFiles());
    }

    [Fact]
    public async Task SaveAsync_cancelled_midway_leaves_nothing_behind()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await using var source = new CancellingStream(cts, chunk: new byte[64 * 1024]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _storage.SaveAsync(source, cts.Token));

        Assert.Empty(System.IO.Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task SaveAsync_with_a_failing_source_leaves_nothing_behind()
    {
        await using var source = new FailingStream(chunk: new byte[64 * 1024]);

        await Assert.ThrowsAsync<IOException>(() => _storage.SaveAsync(source, Ct));

        Assert.Empty(System.IO.Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task OpenReadAsync_missing_key_returns_null()
    {
        Assert.Null(await _storage.OpenReadAsync(Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task DeleteAsync_twice_succeeds_and_the_file_is_gone()
    {
        using var source = new MemoryStream([1, 2, 3]);
        var stored = await _storage.SaveAsync(source, Ct);

        await _storage.DeleteAsync(stored.Key, Ct);
        await _storage.DeleteAsync(stored.Key, Ct);
        await _storage.DeleteAsync(Guid.NewGuid(), Ct); // never stored

        Assert.Null(await _storage.OpenReadAsync(stored.Key, Ct));
        Assert.Empty(StoredFiles());
    }

    public void Dispose() => System.IO.Directory.Delete(_root, recursive: true);

    private string TempFolder => Path.Combine(_root, ".tmp");

    private List<string> StoredFiles() =>
        [.. System.IO.Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)
            .Where(f => !f.StartsWith(TempFolder + Path.DirectorySeparatorChar, StringComparison.Ordinal))];

    private List<string> TempFiles() =>
        System.IO.Directory.Exists(TempFolder) ? [.. System.IO.Directory.EnumerateFiles(TempFolder)] : [];

    /// <summary>Returns <c>chunks</c> chunks, pausing after half of them until <see cref="Continue"/> is set.</summary>
    private sealed class GatedStream(byte[] chunk, int chunks) : ChunkStream(chunk)
    {
        private int _served;

        public TaskCompletionSource HalfwayReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_served == chunks)
            {
                return 0;
            }

            if (_served == chunks / 2)
            {
                HalfwayReached.TrySetResult();
                await Continue.Task.WaitAsync(cancellationToken);
            }

            _served++;
            return Serve(buffer);
        }
    }

    /// <summary>Serves one chunk, then cancels the token on the next read.</summary>
    private sealed class CancellingStream(CancellationTokenSource cts, byte[] chunk) : ChunkStream(chunk)
    {
        private bool _served;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_served)
            {
                _served = true;
                return Serve(buffer);
            }

            await cts.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
            return Serve(buffer);
        }
    }

    /// <summary>Serves one chunk, then fails as a dropped connection would.</summary>
    private sealed class FailingStream(byte[] chunk) : ChunkStream(chunk)
    {
        private bool _served;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_served)
            {
                throw new IOException("The client disconnected.");
            }

            _served = true;
            return ValueTask.FromResult(Serve(buffer));
        }
    }

    private abstract class ChunkStream(byte[] chunk) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public abstract override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected int Serve(Memory<byte> buffer)
        {
            var count = Math.Min(buffer.Length, chunk.Length);
            chunk.AsSpan(0, count).CopyTo(buffer.Span);
            return count;
        }
    }
}
