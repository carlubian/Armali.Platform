namespace Blackwing.Api.Features.Images.Storage;

/// <summary>The upload exceeded the size limit; nothing was kept in staging.</summary>
internal sealed class ImageTooLargeException : Exception
{
    public ImageTooLargeException()
    {
    }

    public ImageTooLargeException(string message)
        : base(message)
    {
    }

    public ImageTooLargeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ImageTooLargeException(long maximumBytes)
        : base($"The upload exceeds the limit of {maximumBytes} bytes.")
    {
        MaximumBytes = maximumBytes;
    }

    public long MaximumBytes { get; }
}
