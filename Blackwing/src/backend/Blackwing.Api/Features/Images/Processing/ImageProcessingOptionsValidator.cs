using Microsoft.Extensions.Options;

namespace Blackwing.Api.Features.Images.Processing;

internal sealed class ImageProcessingOptionsValidator : IValidateOptions<ImageProcessingOptions>
{
    public ValidateOptionsResult Validate(string? name, ImageProcessingOptions options)
    {
        var failures = new List<string>();
        var section = ImageProcessingOptions.SectionName;

        if (options.MaxUploadBytes <= 0)
        {
            failures.Add($"{section}:MaxUploadBytes must be positive.");
        }

        if (options.MaxPixels <= 0)
        {
            failures.Add($"{section}:MaxPixels must be positive.");
        }

        if (options.ThumbnailSize <= 0 || options.PreviewSize < options.ThumbnailSize)
        {
            failures.Add($"{section}:ThumbnailSize must be positive and not larger than PreviewSize.");
        }

        if (options.WebpQuality is < 1 or > 100)
        {
            failures.Add($"{section}:WebpQuality must be between 1 and 100.");
        }

        if (options.WorkerCount is < 1 or > 16)
        {
            failures.Add($"{section}:WorkerCount must be between 1 and 16.");
        }

        if (options.PollInterval <= TimeSpan.Zero || options.LeaseDuration <= TimeSpan.Zero)
        {
            failures.Add($"{section}:PollInterval and LeaseDuration must be positive.");
        }

        if (options.RetryDelays.Any(delay => delay < TimeSpan.Zero))
        {
            failures.Add($"{section}:RetryDelays must not be negative.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
