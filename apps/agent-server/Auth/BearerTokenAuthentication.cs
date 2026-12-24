// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net.Http.Headers;
using PowerSharp.Agents;
using PowerSharp.Mcp;

namespace PowerSharp.AgentServer.Auth;

/// <summary>The mode for several people (FR-AGT-353): tokens of an issuer, checked by the validator that the MCP server uses as well (FR-AIS-124).</summary>
internal sealed class BearerTokenAuthentication(IMcpTokenValidator validator) : ITokenAuthentication
{
    internal static BearerTokenAuthentication Create(BearerOptions options, Func<CancellationToken, ValueTask<ReadOnlyMemory<byte>>> fetchKeys, TimeProvider clock)
    {
        return new BearerTokenAuthentication(new JwtTokenValidator(new JwtTokenValidatorOptions
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            SubjectClaim = options.PrincipalClaim,
            FetchKeys = fetchKeys,
            TimeProvider = clock,
        }));
    }

    public async ValueTask<ServerIdentity?> AuthenticateAsync(string token, CancellationToken cancellationToken)
    {
        // The ID has the issuer in it, so the same subject of two issuers is not one person.
        return await validator.ValidateAsync(token, cancellationToken) is { } found && found.Id.Length <= Principal.MaxIdLength
            ? new ServerIdentity(new Principal(found.Id), found.Scopes, found.ExpiresAt)
            : null;
    }
}

/// <summary>Fetches the keys of the issuer from the address of the configuration: the server never follows an address of a token or of a request.</summary>
internal sealed class KeySetClient : IDisposable
{
    private const int MaxBytes = 1024 * 1024;

    private readonly Uri _address;
    private readonly HttpClient _client;

    internal KeySetClient(Uri address, HttpMessageHandler? handler = null)
    {
        _address = address;
        _client = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = MaxBytes,
        };
        _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    internal async ValueTask<ReadOnlyMemory<byte>> FetchAsync(CancellationToken cancellationToken)
    {
        return await _client.GetByteArrayAsync(_address, cancellationToken);
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}
