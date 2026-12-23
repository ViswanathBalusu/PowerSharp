// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Ai;

/// <summary>
/// Gives each principal its <see cref="PresentationSession"/> (FR-AIS-108). A host that shows the same open decks through several front ends, such as an
/// MCP endpoint and a web app, implements it once and gives it to each of them.
/// </summary>
/// <remarks>
/// An implementation is called concurrently. It returns the same session for the same principal for as long as the session lives, never returns the
/// session of one principal for another, and stays the owner of the sessions: the callers do not dispose them.
/// </remarks>
public interface IPresentationSessionProvider
{
    /// <summary>Gets the session of a principal, which is made when the principal has none.</summary>
    /// <param name="principal">Who asks: a stable text that the front end derives from the authenticated identity, compared ordinally.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The session.</returns>
    ValueTask<PresentationSession> GetSessionAsync(string principal, CancellationToken cancellationToken);
}
