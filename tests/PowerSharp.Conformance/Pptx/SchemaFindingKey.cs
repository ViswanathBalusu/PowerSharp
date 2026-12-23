// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Pptx;

/// <summary>What makes a schema error of a written package the same error as one of its input: the part, the place and the message, not the line and not the class of a namespace.</summary>
/// <param name="Part">The part.</param>
/// <param name="Path">The path of the element.</param>
/// <param name="Message">The message with every namespace replaced by one word.</param>
internal readonly partial record struct SchemaFindingKey(string Part, string Path, string Message)
{
    /// <summary>Gets the key of a finding.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>The key.</returns>
    public static SchemaFindingKey Of(SchemaFinding finding)
    {
        return new SchemaFindingKey(finding.Part, finding.Path, NamespacePattern().Replace(finding.Message, "ns"));
    }

    [GeneratedRegex("http://[^' ]*", RegexOptions.CultureInvariant)]
    private static partial Regex NamespacePattern();
}
