using Blackwing.Persistence.Tags;

namespace Blackwing.UnitTests;

public sealed class TagNamesTests
{
    [Theory]
    [InlineData("Álvaro", "Álvaro", "alvaro")]
    [InlineData("  Ana   María\t", "Ana María", "ana maria")]
    [InlineData("São  Paulo", "São Paulo", "sao paulo")]
    [InlineData("CAFÉ", "CAFÉ", "cafe")]
    [InlineData("Zürich", "Zürich", "zurich")]
    [InlineData("Ñandú", "Ñandú", "nandu")]
    public void Names_are_trimmed_collapsed_and_normalized(string input, string display, string normalized)
    {
        Assert.True(TagNames.TryNormalize(input, out var displayName, out var normalizedName));
        Assert.Equal(display, displayName);
        Assert.Equal(normalized, normalizedName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_names_are_invalid(string? input) =>
        Assert.False(TagNames.TryNormalize(input, out _, out _));

    [Fact]
    public void Names_have_at_most_64_characters_after_trimming()
    {
        Assert.True(TagNames.TryNormalize($"  {new string('a', 64)}  ", out var displayName, out _));
        Assert.Equal(64, displayName.Length);
        Assert.False(TagNames.TryNormalize(new string('a', 65), out _, out _));
    }

    [Fact]
    public void Accent_and_case_variants_share_the_normalized_name() =>
        Assert.Equal(TagNames.Normalize("ÁLVARO"), TagNames.Normalize("alvaro"));

    [Fact]
    public void Normalized_names_fit_their_column()
    {
        // Hangul syllables decompose into several jamo before recomposition.
        Assert.True(TagNames.TryNormalize(new string('한', 64), out _, out var normalized));
        Assert.InRange(normalized.Length, 1, TagNames.MaximumNormalizedLength);
    }

    [Fact]
    public void Tags_are_created_and_renamed_through_the_rules()
    {
        var createdAt = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        var tag = Tag.TryCreate(3, TagCategory.Places, " Málaga ", createdAt);

        Assert.NotNull(tag);
        Assert.Equal("Málaga", tag.Name);
        Assert.Equal("malaga", tag.NormalizedName);
        Assert.Equal(3, tag.OwnerId);
        Assert.NotEqual(Guid.Empty, tag.Id);

        Assert.False(tag.TryRename("   "));
        Assert.Equal("Málaga", tag.Name);
        Assert.True(tag.TryRename("Costa  del Sol"));
        Assert.Equal("costa del sol", tag.NormalizedName);
        Assert.Null(Tag.TryCreate(3, TagCategory.Places, "", createdAt));
    }
}
