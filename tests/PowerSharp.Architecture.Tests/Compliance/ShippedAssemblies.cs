// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Architecture.Tests.Layering;

namespace PowerSharp.Architecture.Tests.Compliance;

/// <summary>The compiled assemblies of the projects under src/ that the compliance tests read, found the way the layering test finds them.</summary>
internal static class ShippedAssemblies
{
    private static readonly Lazy<IReadOnlyList<ComplianceFacts>> s_all = new(Read);

    /// <summary>Gets the facts of every compiled assembly of a project under src/, in name order.</summary>
    public static IReadOnlyList<ComplianceFacts> All => s_all.Value;

    /// <summary>Gets whether the build of this repository could know the source revision: the repository root is a git checkout whose HEAD names a commit.</summary>
    public static bool SourceRevisionAvailable => GitCheckout.HasCommit(RepositoryReader.Root);

    private static IReadOnlyList<ComplianceFacts> Read()
    {
        return
        [
            .. RepositoryReader.ReadCompiledAssemblies()
                .Select(static assembly => ComplianceFacts.ReadFile(assembly.Path))
                .OrderBy(static facts => facts.AssemblyName, StringComparer.Ordinal),
        ];
    }
}
