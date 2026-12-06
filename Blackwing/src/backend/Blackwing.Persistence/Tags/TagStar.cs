namespace Blackwing.Persistence.Tags;

/// <summary>
/// One star given to a tag on one calendar day (<c>Europe/Madrid</c>). The primary
/// key allows at most one star per tag per day.
/// </summary>
public sealed class TagStar
{
    public Guid TagId { get; set; }

    public DateOnly Day { get; set; }

    public Tag Tag { get; set; } = null!;
}
