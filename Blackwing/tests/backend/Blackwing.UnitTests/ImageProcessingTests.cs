using Blackwing.Api.Features.Images.Processing;
using Blackwing.Api.Platform.Time;
using Blackwing.Tests.Shared;
using Microsoft.Extensions.Options;

namespace Blackwing.UnitTests;

public sealed class ImageProcessingTests : IDisposable
{
    private static readonly TimeZoneInfo Madrid = TimeZoneInfo.FindSystemTimeZoneById(AppTimeZone.ZoneId);

    private readonly string directory = Path.Combine(Path.GetTempPath(), $"blackwing-unit-{Guid.NewGuid():N}");

    public ImageProcessingTests() => Directory.CreateDirectory(directory);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void Capture_dates_use_the_exif_offset_when_present()
    {
        var resolved = CaptureDateReader.Resolve("2024:05:01 10:30:00", "-05:00", Madrid);

        Assert.Equal(new DateTimeOffset(2024, 5, 1, 15, 30, 0, TimeSpan.Zero), resolved);
    }

    [Theory]
    // Summer time (UTC+2) and winter time (UTC+1) in Madrid.
    [InlineData("2024:07:15 23:30:00", "2024-07-15T21:30:00Z")]
    [InlineData("2024:01:31 23:30:00", "2024-01-31T22:30:00Z")]
    [InlineData("2024-01-31 23:30:00", "2024-01-31T22:30:00Z")]
    public void Capture_dates_without_offset_are_household_time(string exif, string expectedUtc) =>
        Assert.Equal(DateTimeOffset.Parse(expectedUtc, System.Globalization.CultureInfo.InvariantCulture), CaptureDateReader.Resolve(exif, null, Madrid));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0000:00:00 00:00:00")]
    [InlineData("    :  :     :  :  ")]
    [InlineData("not a date")]
    public void Placeholder_capture_dates_are_ignored(string? exif) =>
        Assert.Null(CaptureDateReader.Resolve(exif, "+02:00", Madrid));

    [Fact]
    public void Malformed_offsets_fall_back_to_household_time() =>
        Assert.Equal(
            new DateTimeOffset(2024, 7, 15, 8, 0, 0, TimeSpan.Zero),
            CaptureDateReader.Resolve("2024:07:15 10:00:00", "+2", Madrid));

    [Fact]
    public void The_capture_date_is_read_from_the_file()
    {
        var path = Save(TestImages.Jpeg(dateTimeOriginal: "2023:12:24 20:15:00", offsetTimeOriginal: "+01:00"));

        Assert.Equal(new DateTimeOffset(2023, 12, 24, 19, 15, 0, TimeSpan.Zero), CaptureDateReader.Read(path, Madrid));
        Assert.Null(CaptureDateReader.Read(Save(TestImages.Png()), Madrid));
    }

    [Fact]
    public void Derivatives_are_webp_within_their_bounds()
    {
        var generator = Generator();

        var result = generator.Generate(Save(TestImages.Jpeg(width: 3000, height: 1000)));

        Assert.Equal((3000, 1000), (result.Width, result.Height));
        Assert.Equal((2048, 683), TestImages.SizeOf(result.Preview));
        Assert.Equal((400, 133), TestImages.SizeOf(result.Thumbnail));
        Assert.Equal("RIFF"u8.ToArray(), result.Thumbnail[..4]);
    }

    [Fact]
    public void Small_images_are_not_enlarged()
    {
        var result = Generator().Generate(Save(TestImages.Png(width: 300, height: 120)));

        Assert.Equal((300, 120), TestImages.SizeOf(result.Preview));
        Assert.Equal((300, 120), TestImages.SizeOf(result.Thumbnail));
    }

    [Fact]
    public void Exif_orientation_is_applied_to_the_size_and_the_derivatives()
    {
        // Stored landscape, displayed portrait (orientation 6 = rotate 90° clockwise).
        var result = Generator().Generate(Save(TestImages.Jpeg(width: 800, height: 600, orientation: 6)));

        Assert.Equal((600, 800), (result.Width, result.Height));
        Assert.Equal((600, 800), TestImages.SizeOf(result.Preview));
        Assert.Equal((300, 400), TestImages.SizeOf(result.Thumbnail));
    }

    [Fact]
    public void Images_over_the_pixel_limit_fail_permanently()
    {
        var generator = Generator(new ImageProcessingOptions { MaxPixels = 10_000 });

        var exception = Assert.Throws<PermanentProcessingException>(() =>
            generator.Generate(Save(TestImages.Png(width: 200, height: 100))));
        Assert.Contains("too large", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Undecodable_files_fail_permanently() =>
        Assert.Throws<PermanentProcessingException>(() => Generator().Generate(Save(TestImages.CorruptJpeg())));

    private static ImageDerivativeGenerator Generator(ImageProcessingOptions? options = null) =>
        new(Options.Create(options ?? new ImageProcessingOptions()));

    private string Save(byte[] bytes)
    {
        var path = Path.Combine(directory, $"{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
