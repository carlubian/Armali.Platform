using Microsoft.Extensions.Options;

namespace Blackwing.Api.Configuration;

internal sealed class StorageOptionsValidator : IValidateOptions<StorageOptions>
{
    public ValidateOptionsResult Validate(string? name, StorageOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ImagesPath))
        {
            failures.Add($"{StorageOptions.SectionName}:ImagesPath is required.");
        }

        if (string.IsNullOrWhiteSpace(options.BackupsPath))
        {
            failures.Add($"{StorageOptions.SectionName}:BackupsPath is required.");
        }

        if (string.IsNullOrWhiteSpace(options.DataProtectionKeysPath))
        {
            failures.Add($"{StorageOptions.SectionName}:DataProtectionKeysPath is required.");
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
