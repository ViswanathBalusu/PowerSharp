// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PowerSharp.Mcp.Sandbox;

/// <summary>Gives each principal its sandbox: the one that all share, or one of its own when the host says which directories it has.</summary>
internal sealed class SandboxProvider(IReadOnlyList<string> roots, Func<string, IReadOnlyList<string>>? rootsOfPrincipal, bool mayOverwrite)
{
    private readonly PathSandbox _shared = new(rootsOfPrincipal is null ? roots : []);

    /// <summary>Gets whether a file may be replaced when nobody can be asked.</summary>
    internal bool MayOverwrite { get; } = mayOverwrite;

    internal static bool AreValid(IReadOnlyList<string> roots)
    {
        return roots.All(static root => !string.IsNullOrEmpty(root) && Path.IsPathFullyQualified(root));
    }

    /// <summary>Gets the sandbox of a principal. Without a principal there is no file access when each one has its own directories.</summary>
    /// <exception cref="InvalidOperationException">The host gave no absolute paths.</exception>
    internal PathSandbox For(string? principal)
    {
        if (rootsOfPrincipal is null || principal is null)
        {
            return _shared;
        }

        IReadOnlyList<string>? own = rootsOfPrincipal(principal);
        return own is not null && AreValid(own) ? new PathSandbox(own) : throw new InvalidOperationException("RootsOfPrincipal must return absolute paths of directories.");
    }
}
