namespace Blackwing.Api.Features.Images.Storage;

/// <summary>
/// Image file storage. Every write lands in a temporary file and is renamed into
/// place, so readers never see a partial file. Callers order database and file
/// changes so a crash leaves at most orphan files, never rows without files.
/// </summary>
internal interface IImageStore
{
    /// <summary>
    /// Streams an upload into staging under the image id, computing its SHA-256
    /// and size. Throws <see cref="ImageTooLargeException"/> (keeping nothing)
    /// when more than <paramref name="maximumBytes"/> arrive.
    /// </summary>
    Task<StagedUpload> StageAsync(
        Guid imageId,
        Stream content,
        long maximumBytes,
        CancellationToken cancellationToken = default);

    /// <summary>Path of a staged upload, for metadata extraction and decoding.</summary>
    string GetStagedPath(Guid imageId);

    /// <summary>Removes a staged upload if it exists.</summary>
    void DeleteStaged(Guid imageId);

    /// <summary>
    /// Moves the staged upload into <c>originals/</c>. Idempotent: when staging is
    /// already empty and the original exists (a retry after a crash) it does
    /// nothing; when neither exists it throws <see cref="FileNotFoundException"/>.
    /// </summary>
    void PromoteOriginal(ImageFileKey key);

    /// <summary>Atomically writes (or replaces) a derivative.</summary>
    Task WriteDerivativeAsync(
        ImageFileKey key,
        ImageVariant variant,
        Stream content,
        CancellationToken cancellationToken = default);

    /// <summary>Absolute path of a stored variant (it may not exist).</summary>
    string GetPath(ImageFileKey key, ImageVariant variant);

    bool Exists(ImageFileKey key, ImageVariant variant);

    /// <summary>Deletes the original, both derivatives, and any staged upload. Idempotent.</summary>
    void Delete(ImageFileKey key);
}
