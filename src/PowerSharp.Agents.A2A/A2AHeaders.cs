// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace PowerSharp.Agents.A2A;

/// <summary>What A2A says in headers: the version of the protocol (FR-AGT-257) and the extensions that the client activates (FR-AGT-258).</summary>
internal static class A2AHeaders
{
    /// <summary>The one version of the protocol that the door speaks.</summary>
    internal const string ProtocolVersion = "1.0";

    private const string Version = "A2A-Version";
    private const string Extensions = "A2A-Extensions";

    // Clients of A2UI still send the name from before A2A 1.0.
    private const string OldExtensions = "X-A2A-Extensions";

    /// <summary>Checks the version. Without one the client speaks A2A 0.3. A client that cannot set a header may put it into the query.</summary>
    /// <exception cref="A2AException">It is another version, or there is none.</exception>
    internal static void RequireVersion(HttpRequest request)
    {
        StringValues values = request.Headers[Version];
        if (values.Count == 0)
        {
            values = request.Query[Version];
        }

        if (values.Count != 1 || values[0]?.Trim() != ProtocolVersion)
        {
            throw A2AError.VersionNotSupported.Because();
        }
    }

    /// <summary>Gets the extensions that both sides know. The answer names them again, and the others are ignored.</summary>
    internal static IReadOnlyList<string> ReadExtensions(IHeaderDictionary headers, IReadOnlyCollection<string> known)
    {
        return
        [
            .. headers[Extensions].Concat(headers[OldExtensions])
                .SelectMany(value => (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                .Where(uri => known.Contains(uri))
                .Distinct(StringComparer.Ordinal),
        ];
    }

    /// <summary>Tells the client which extensions are active for this request.</summary>
    internal static void AnswerExtensions(HttpContext context, IReadOnlyCollection<string> known)
    {
        IReadOnlyList<string> active = ReadExtensions(context.Request.Headers, known);
        if (active.Count > 0)
        {
            context.Response.Headers[Extensions] = string.Join(", ", active);
        }
    }
}
