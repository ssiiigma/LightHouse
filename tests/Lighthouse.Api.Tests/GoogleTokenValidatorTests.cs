using Lighthouse.Api.Options;
using Lighthouse.Api.Services.Auth;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace Lighthouse.Api.Tests;

public class GoogleTokenValidatorTests
{
    private static GoogleTokenValidator Create(params string[] clientIds) =>
        new(MsOptions.Create(new GoogleOptions { ClientIds = clientIds }), NullLogger<GoogleTokenValidator>.Instance);

    [Fact]
    public async Task WithoutConfiguredClientIds_NoTokenIsAccepted() =>
        Assert.Null(await Create().ValidateAsync("anything", default));

    [Theory]
    [InlineData("not-a-jwt")]
    [InlineData("a.b.c")]
    [InlineData("")]
    public async Task MalformedTokens_AreRejected_WithoutAnyNetworkAccess(string token) =>
        Assert.Null(await Create("123.apps.googleusercontent.com").ValidateAsync(token, default));
}