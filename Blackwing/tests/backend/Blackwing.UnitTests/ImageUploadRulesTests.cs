using Blackwing.Api.Features.Images;
using Blackwing.Api.Features.Images.Processing;
using Blackwing.Api.Features.Images.Uploads;
using Blackwing.Tests.Shared;

namespace Blackwing.UnitTests;

public sealed class ImageUploadRulesTests
{
    [Fact]
    public void Formats_are_recognised_by_content()
    {
        Assert.Equal(ImageFormats.Jpeg, ImageFormats.Detect(TestImages.Jpeg()));
        Assert.Equal(ImageFormats.Png, ImageFormats.Detect(TestImages.Png()));
        Assert.Equal(ImageFormats.Webp, ImageFormats.Detect(TestImages.Webp()));
    }

    [Fact]
    public void Other_content_is_not_an_accepted_format()
    {
        Assert.Null(ImageFormats.Detect(TestImages.Gif()));
        Assert.Null(ImageFormats.Detect([]));
        Assert.Null(ImageFormats.Detect("RIFF\0\0\0\0WAVE"u8));
        // HEIC: an ISO-BMFF "ftyp" box.
        Assert.Null(ImageFormats.Detect([0, 0, 0, 0x18, .. "ftypheic"u8]));
    }

    [Theory]
    [InlineData("IMG_0001.jpg", "IMG_0001.jpg")]
    [InlineData("%C3%81lvaro%20en%20la%20playa.JPG", "Álvaro en la playa.JPG")]
    [InlineData("C%3A%5Cphotos%5Csummer.png", "summer.png")]
    [InlineData("..%2F..%2Fetc%2Fpasswd", "passwd")]
    [InlineData("  spaced.webp  ", "spaced.webp")]
    [InlineData("tab%09name.jpg", "tabname.jpg")]
    public void File_names_are_decoded_and_cleaned(string header, string expected) =>
        Assert.Equal(expected, UploadFileName.Normalize(header));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("photos%2F")]
    [InlineData("..")]
    public void Unusable_file_names_are_refused(string? header) =>
        Assert.Null(UploadFileName.Normalize(header));

    [Fact]
    public void Long_file_names_are_shortened_keeping_the_extension()
    {
        var name = UploadFileName.Normalize(new string('a', 400) + ".jpeg");

        Assert.NotNull(name);
        Assert.Equal(255, name.Length);
        Assert.EndsWith("a.jpeg", name, StringComparison.Ordinal);
    }

    [Fact]
    public void Transient_failures_back_off_then_give_up_after_five_attempts()
    {
        var options = new ImageProcessingOptions();

        Assert.Equal(5, options.MaxAttempts);
        Assert.Equal(TimeSpan.FromSeconds(30), options.DelayAfterAttempt(1));
        Assert.Equal(TimeSpan.FromMinutes(2), options.DelayAfterAttempt(2));
        Assert.Equal(TimeSpan.FromMinutes(10), options.DelayAfterAttempt(3));
        Assert.Equal(TimeSpan.FromMinutes(30), options.DelayAfterAttempt(4));
        Assert.Null(options.DelayAfterAttempt(5));
    }
}
