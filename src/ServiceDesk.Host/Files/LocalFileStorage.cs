using System.Buffers;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using ServiceDesk.SharedKernel.Files;

namespace ServiceDesk.Host.Files;

/// <summary>
/// <see cref="IFileStorage"/> on the local filesystem (ARCHITECTURE §3.4). A file lives at
/// <c>&lt;root&gt;/&lt;first two key characters&gt;/&lt;key&gt;</c>; it is written to <c>&lt;root&gt;/.tmp/&lt;random&gt;</c> first and
/// then renamed, on the same volume, so a reader never sees a partial file. Only generated GUIDs appear in paths.
/// </summary>
internal sealed class LocalFileStorage : IFileStorage
{
    private const int _bufferSize = 81920;
    private const string _tempFolder = ".tmp";

    private const UnixFileMode _ownerOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode _ownerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly string _root;
    private readonly long _maxFileBytes;

    public LocalFileStorage(IOptions<FileStorageOptions> options, IOptions<UploadLimits> limits)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(limits);
        _root = options.Value.RootPath ?? throw new InvalidOperationException("FileStorage:RootPath is not set.");
        _maxFileBytes = limits.Value.MaxFileBytes;
    }

    /// <summary>
    /// Defence in depth: the content must still be exactly the validated length and within
    /// <see cref="UploadLimits.MaxFileBytes"/>; otherwise the save stops, the temp file is deleted and it throws.
    /// </summary>
    public async Task<StoredFile> SaveAsync(ValidatedUpload upload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(upload);
        var content = upload.Content;
        var allowed = Math.Min(_maxFileBytes, upload.SizeBytes);
        content.Position = 0;

        var key = Guid.NewGuid();
        var tempPath = Path.Combine(CreateDirectory(Path.Combine(_root, _tempFolder)), Guid.NewGuid().ToString("N"));
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long size = 0;
            await using (var file = new FileStream(tempPath, NewFileOptions()))
            {
                var buffer = ArrayPool<byte>.Shared.Rent(_bufferSize);
                try
                {
                    int read;
                    while ((read = await content.ReadAsync(buffer.AsMemory(0, _bufferSize), cancellationToken)) > 0)
                    {
                        if (size + read > allowed)
                        {
                            throw new InvalidOperationException(
                                "The upload is larger than validated or than Uploads:MaxFileBytes; nothing was stored.");
                        }

                        hash.AppendData(buffer, 0, read);
                        await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                        size += read;
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }

                await file.FlushAsync(cancellationToken);
                file.Flush(flushToDisk: true);
            }

            if (size != upload.SizeBytes)
            {
                throw new InvalidOperationException("The upload is shorter than validated; nothing was stored.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            var finalPath = PathFor(key);
            CreateDirectory(Path.GetDirectoryName(finalPath)!);
            File.Move(tempPath, finalPath, overwrite: false);
            return new StoredFile(key, size, hash.GetHashAndReset());
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    public Task<Stream?> OpenReadAsync(Guid key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            Stream stream = new FileStream(PathFor(key), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, _bufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return Task.FromResult<Stream?>(stream);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    public Task DeleteAsync(Guid key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            File.Delete(PathFor(key));
        }
        catch (DirectoryNotFoundException)
        {
            // Never stored, or already gone: deleting is idempotent.
        }

        return Task.CompletedTask;
    }

    /// <summary>The final path of a key. Built from the GUID only, never from client input.</summary>
    internal string PathFor(Guid key)
    {
        var name = key.ToString("D");
        return Path.Combine(_root, name[..2], name);
    }

    private static string CreateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            System.IO.Directory.CreateDirectory(path);
        }
        else
        {
            System.IO.Directory.CreateDirectory(path, _ownerOnlyDirectory);
        }

        return path;
    }

    private static FileStreamOptions NewFileOptions()
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous,
            BufferSize = 0,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = _ownerOnlyFile;
        }

        return options;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort; the original exception matters more.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
