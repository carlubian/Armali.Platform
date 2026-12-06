namespace Blackwing.Persistence.Ownership;

/// <summary>An entity that belongs to exactly one user's collection.</summary>
public interface IOwned
{
    int OwnerId { get; }
}
