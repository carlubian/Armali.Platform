namespace Blackwing.Api.Features.Maintenance;

/// <summary>Outcome of one mirror pass.</summary>
internal sealed record MirrorResult(int Files, long Bytes, int Copied, int Removed);

/// <summary>
/// Incremental one-way copy of a directory tree. Originals never change once
/// stored, so a target file with the same relative path and length is taken as
/// up to date and only new files are copied. Copies land in a temporary file and
/// are renamed into place. Hidden files (names starting with a dot: the stores'
/// in-flight temporary files) are never copied.
/// </summary>
internal static class DirectoryMirror
{
    private const string TemporarySuffix = ".tmp";

    /// <param name="removeExtra">Also delete target files that no longer exist in the source.</param>
    public static MirrorResult Mirror(string source, string target, bool removeExtra, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        Directory.CreateDirectory(target);

        var present = new HashSet<string>(StringComparer.Ordinal);
        var files = 0;
        long bytes = 0;
        var copied = 0;
        if (Directory.Exists(source))
        {
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (IsHidden(file))
                {
                    continue;
                }

                var relative = Path.GetRelativePath(source, file);
                var length = new FileInfo(file).Length;
                present.Add(relative);
                files++;
                bytes += length;

                var destination = Path.Combine(target, relative);
                var existing = new FileInfo(destination);
                if (existing.Exists && existing.Length == length)
                {
                    continue;
                }

                if (CopyAtomically(file, destination))
                {
                    copied++;
                }
            }
        }

        var removed = 0;
        if (removeExtra)
        {
            foreach (var file in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (IsHidden(file) || !present.Contains(Path.GetRelativePath(target, file)))
                {
                    File.Delete(file);
                    removed++;
                }
            }
        }

        return new MirrorResult(files, bytes, copied, removed);
    }

    private static bool CopyAtomically(string source, string destination)
    {
        var directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}{TemporarySuffix}");
        try
        {
            File.Copy(source, temporary);
            File.Move(temporary, destination, overwrite: true);
            return true;
        }
        catch (FileNotFoundException)
        {
            // Deleted from the source after it was listed: nothing to mirror.
            TryDelete(temporary);
            return false;
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    private static bool IsHidden(string path) => Path.GetFileName(path).StartsWith('.');

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }
}
