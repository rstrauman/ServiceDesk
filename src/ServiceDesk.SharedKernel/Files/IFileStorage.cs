namespace ServiceDesk.SharedKernel.Files;

/// <summary>
/// Binary file storage (ARCHITECTURE §3.4). Files are addressed only by a generated <see cref="Guid"/> key, so a
/// caller can never pass a path; the user's file name is metadata kept by the caller. Only a
/// <see cref="ValidatedUpload"/> from <see cref="UploadValidator"/> can be saved.
/// </summary>
public interface IFileStorage
{
    /// <summary>
    /// Stores the whole of <paramref name="upload"/> under a new key. The write is atomic: on failure or cancellation
    /// nothing is left behind. The SHA-256 is computed while streaming. The caller still disposes the upload's stream.
    /// </summary>
    Task<StoredFile> SaveAsync(ValidatedUpload upload, CancellationToken cancellationToken);

    /// <summary>Opens the stored file for reading, or returns <see langword="null"/> when no file has that key.</summary>
    /// <remarks>The caller owns and disposes the returned stream.</remarks>
    Task<Stream?> OpenReadAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>Deletes the file. Deleting a key that does not exist (or no longer exists) succeeds.</summary>
    Task DeleteAsync(Guid key, CancellationToken cancellationToken);
}

/// <summary>The result of <see cref="IFileStorage.SaveAsync"/>.</summary>
/// <param name="Key">The storage key (DB §4.6 <c>StorageKey</c>).</param>
/// <param name="SizeBytes">The number of bytes stored.</param>
/// <param name="Sha256">The 32-byte SHA-256 of the stored content (DB §4.6 <c>Sha256</c>).</param>
public sealed record StoredFile(Guid Key, long SizeBytes, ReadOnlyMemory<byte> Sha256);
