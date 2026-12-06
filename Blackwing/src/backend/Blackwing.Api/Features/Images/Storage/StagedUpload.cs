namespace Blackwing.Api.Features.Images.Storage;

/// <summary>
/// An upload fully written to staging. <see cref="Sha256"/> and
/// <see cref="SizeBytes"/> were computed while streaming.
/// </summary>
internal sealed record StagedUpload(Guid ImageId, long SizeBytes, byte[] Sha256);
