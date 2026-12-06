using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using Blackwing.Api.Configuration;

namespace Blackwing.Api.Features.Images.Storage;

/// <summary>
/// Filesystem <see cref="IImageStore"/> under the configured images root:
/// <code>
/// originals/&lt;owner&gt;/&lt;shard&gt;/&lt;id&gt;.&lt;ext&gt;
/// derivatives/&lt;owner&gt;/&lt;shard&gt;/&lt;id&gt;.thumb.webp | .preview.webp
/// staging/&lt;id&gt;.upload
/// </code>
/// The shard is the last two hex digits of the id: the random tail of a UUIDv7,
/// so files spread evenly over 256 folders per owner.
/// </summary>
internal sealed class LocalImageStore : IImageStore
{
    private const int BufferSize = 81_920;
    private const string TemporarySuffix = ".tmp";

    private readonly string originalsRoot;
    private readonly string derivativesRoot;
    private readonly string stagingRoot;

    public LocalImageStore(StoragePaths paths)
        : this(paths?.ImagesRoot ?? throw new ArgumentNullException(nameof(paths)))
    {
    }

    public LocalImageStore(string imagesRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagesRoot);
        originalsRoot = Path.Combine(imagesRoot, "originals");
        derivativesRoot = Path.Combine(imagesRoot, "derivatives");
        stagingRoot = Path.Combine(imagesRoot, "staging");
    }

    /// <summary>Folder name for an image: the last two lower-case hex digits of its id.</summary>
    public static string GetShard(Guid imageId) => imageId.ToString("N")[^2..];

    public async Task<StagedUpload> StageAsync(
        Guid imageId,
        Stream content,
        long maximumBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        EnsureId(imageId);

        var target = GetStagedPath(imageId);
        var temporary = CreateTemporaryPath(target);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        long size = 0;
        try
        {
            await using (var output = OpenNew(temporary))
            {
                int read;
                while ((read = await content.ReadAsync(buffer.AsMemory(0, BufferSize), cancellationToken)) > 0)
                {
                    size += read;
                    if (size > maximumBytes)
                    {
                        throw new ImageTooLargeException(maximumBytes);
                    }

                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                await output.FlushAsync(cancellationToken);
                output.Flush(flushToDisk: true);
            }

            File.Move(temporary, target, overwrite: true);
            return new StagedUpload(imageId, size, hash.GetHashAndReset());
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public string GetStagedPath(Guid imageId)
    {
        EnsureId(imageId);
        return Path.Combine(stagingRoot, $"{imageId:N}.upload");
    }

    public void DeleteStaged(Guid imageId) => TryDelete(GetStagedPath(imageId));

    public void PromoteOriginal(ImageFileKey key)
    {
        var staged = GetStagedPath(key.ImageId);
        var target = GetPath(key, ImageVariant.Original);
        if (!File.Exists(staged))
        {
            if (File.Exists(target))
            {
                return;
            }

            throw new FileNotFoundException("The staged upload does not exist.", staged);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(staged, target, overwrite: true);
    }

    public async Task WriteDerivativeAsync(
        ImageFileKey key,
        ImageVariant variant,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (variant == ImageVariant.Original)
        {
            throw new ArgumentException("Originals are stored with PromoteOriginal.", nameof(variant));
        }

        var target = GetPath(key, variant);
        var temporary = CreateTemporaryPath(target);
        try
        {
            await using (var output = OpenNew(temporary))
            {
                await content.CopyToAsync(output, BufferSize, cancellationToken);
                await output.FlushAsync(cancellationToken);
                output.Flush(flushToDisk: true);
            }

            File.Move(temporary, target, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    public string GetPath(ImageFileKey key, ImageVariant variant)
    {
        EnsureId(key.ImageId);
        var owner = key.OwnerId.ToString(CultureInfo.InvariantCulture);
        var shard = GetShard(key.ImageId);
        var id = key.ImageId.ToString("N");
        return variant switch
        {
            ImageVariant.Original => Path.Combine(originalsRoot, owner, shard, $"{id}.{key.Extension}"),
            ImageVariant.Thumbnail => Path.Combine(derivativesRoot, owner, shard, $"{id}.thumb.webp"),
            ImageVariant.Preview => Path.Combine(derivativesRoot, owner, shard, $"{id}.preview.webp"),
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unknown image variant."),
        };
    }

    public bool Exists(ImageFileKey key, ImageVariant variant) => File.Exists(GetPath(key, variant));

    public void Delete(ImageFileKey key)
    {
        // Derivatives first: an interrupted delete leaves the original, which can
        // regenerate them, rather than derivatives without an original.
        TryDelete(GetPath(key, ImageVariant.Thumbnail));
        TryDelete(GetPath(key, ImageVariant.Preview));
        TryDelete(GetPath(key, ImageVariant.Original));
        DeleteStaged(key.ImageId);
    }

    private static FileStream OpenNew(string path) => new(
        path,
        FileMode.CreateNew,
        FileAccess.Write,
        FileShare.None,
        BufferSize,
        FileOptions.Asynchronous);

    private static string CreateTemporaryPath(string target)
    {
        var directory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}{TemporarySuffix}");
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    private static void EnsureId(Guid imageId)
    {
        if (imageId == Guid.Empty)
        {
            throw new ArgumentException("The image id must not be empty.", nameof(imageId));
        }
    }
}
