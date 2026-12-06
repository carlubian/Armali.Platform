using Microsoft.Extensions.Options;

namespace Blackwing.Api.Configuration;

/// <summary>
/// Resolved absolute storage locations. Directories are created on first use.
/// </summary>
internal sealed class StoragePaths
{
    public StoragePaths(IOptions<StorageOptions> options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        ImagesRoot = Resolve(options.Value.ImagesPath!, environment.ContentRootPath);
        BackupsRoot = Resolve(options.Value.BackupsPath!, environment.ContentRootPath);
        DataProtectionKeys = Resolve(options.Value.DataProtectionKeysPath!, environment.ContentRootPath);
    }

    public string ImagesRoot { get; }

    public string BackupsRoot { get; }

    public string DataProtectionKeys { get; }

    public static string Resolve(string path, string contentRoot) =>
        Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(contentRoot, path));
}
