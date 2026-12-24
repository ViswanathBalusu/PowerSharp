// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.A2A;

/// <summary>Gets the file that a <c>url</c> part of a message names. PowerSharp itself never fetches one: only the application knows which addresses it can trust.</summary>
/// <remarks>
/// The URL comes from a client and can name anything, also an address that only the server can reach. An implementation allows known hosts and schemes only, checks the address
/// behind the name and every redirect, and has limits of time and size.
/// </remarks>
public interface IA2AUrlPartResolver
{
    /// <summary>Opens the file, or refuses it.</summary>
    /// <param name="principal">Who sent the message.</param>
    /// <param name="url">The absolute URL.</param>
    /// <param name="mediaType">What the client says the file is, or <see langword="null"/>. The host looks at the content itself.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The file, which the caller disposes, or <see langword="null"/> to refuse the URL.</returns>
    ValueTask<Stream?> OpenAsync(Principal principal, Uri url, string? mediaType, CancellationToken cancellationToken);
}
