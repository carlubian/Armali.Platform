using Blackwing.Api.Platform.Api;

namespace Blackwing.UnitTests;

public sealed class ApiErrorCodesTests
{
    [Theory]
    [InlineData(400, ApiErrorCodes.BadRequest)]
    [InlineData(401, ApiErrorCodes.Unauthorized)]
    [InlineData(403, ApiErrorCodes.Forbidden)]
    [InlineData(404, ApiErrorCodes.NotFound)]
    [InlineData(409, ApiErrorCodes.Conflict)]
    [InlineData(413, ApiErrorCodes.RequestTooLarge)]
    [InlineData(429, ApiErrorCodes.RateLimited)]
    [InlineData(500, ApiErrorCodes.Unexpected)]
    public void Status_codes_map_to_stable_codes(int status, string expected) =>
        Assert.Equal(expected, ApiErrorCodes.ForStatus(status));
}
