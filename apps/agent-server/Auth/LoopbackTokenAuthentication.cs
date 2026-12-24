// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Agents;

namespace PowerSharp.AgentServer.Auth;

/// <summary>
/// The mode for one person on this machine (FR-AGT-353): a random token of 256 bits that lives as long as the process. Other accounts and web pages can reach a port of the
/// loopback address as well, so the address alone proves nothing.
/// </summary>
internal sealed class LoopbackTokenAuthentication : ITokenAuthentication
{
    /// <summary>The ID of the only principal. It names the same decks after a restart, when the token is another one.</summary>
    internal const string PrincipalId = "local";

    private const int TokenBytes = 32;

    private static readonly ServerIdentity s_identity = new(new Principal(PrincipalId), [], null);

    private readonly byte[] _digest;
    private string? _token;

    internal LoopbackTokenAuthentication()
    {
        _token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        _digest = SHA256.HashData(Encoding.UTF8.GetBytes(_token));
    }

    /// <summary>Gives the token to the one who prints it, once. The server keeps only its digest.</summary>
    internal string TakeToken()
    {
        return Interlocked.Exchange(ref _token, null) ?? throw new InvalidOperationException("The token was given away already.");
    }

    public ValueTask<ServerIdentity?> AuthenticateAsync(string token, CancellationToken cancellationToken)
    {
        // Digests have one length, so the time says nothing about the token, not even how long it is.
        byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return ValueTask.FromResult(CryptographicOperations.FixedTimeEquals(digest, _digest) ? s_identity : null);
    }
}
