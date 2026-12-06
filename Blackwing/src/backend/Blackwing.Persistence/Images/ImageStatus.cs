namespace Blackwing.Persistence.Images;

/// <summary>
/// Image lifecycle (REQUIREMENTS 3.2). Stored as <c>smallint</c>; the numeric
/// values are part of the schema and must never be renumbered.
/// </summary>
public enum ImageStatus : short
{
    /// <summary>Received; metadata and derivatives are being generated.</summary>
    Processing = 0,

    /// <summary>Waiting in the processing queue to be tagged.</summary>
    Pending = 1,

    /// <summary>In the gallery; always carries at least one tag.</summary>
    Validated = 2,

    /// <summary>Hidden and awaiting purge after the undo grace period.</summary>
    Rejected = 3,

    /// <summary>Processing failed; the only action is to discard it.</summary>
    Failed = 4,
}
