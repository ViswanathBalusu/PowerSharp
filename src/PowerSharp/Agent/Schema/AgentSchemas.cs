// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The JSON schemas of the agent interface that are embedded in the PowerSharp assembly (spec 38 section 11, FR-AIX-201): the files of
/// <c>schemas/agent</c>, checked in, compared with a fresh generation in CI (<c>tools/PowerSharp.SchemaGen generate --check</c>) and
/// embedded by <c>PowerSharp.csproj</c> under the logical name <c>PowerSharp.Agent.Schemas.{path with . for /}</c>, for example
/// <c>PowerSharp.Agent.Schemas.operations.setTitle.schema.json</c> for the document <c>operations/setTitle</c>.
/// </summary>
/// <remarks>
/// A document name is the path of the file below <c>schemas/agent</c> without <c>.schema.json</c>, with <c>/</c> separators. Names never
/// contain a dot, so the mapping to resource names is reversible. The members read manifest resources only, which trimming and NativeAOT
/// keep, and are safe to use from any thread.
/// </remarks>
internal static class AgentSchemas
{
    /// <summary>The prefix of every schema resource; <c>codes.json</c> shares it (<see cref="PowerSharp.Diagnostics.CodeCatalog"/>).</summary>
    internal const string ResourcePrefix = "PowerSharp.Agent.Schemas.";

    /// <summary>The suffix that marks a schema resource and its checked-in file.</summary>
    internal const string ResourceSuffix = ".schema.json";

    private static readonly Lazy<string[]> s_names = new(ReadNames, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the names of the embedded schema documents in ordinal order, for example <c>deck-view</c> and <c>operations/setTitle</c>.</summary>
    internal static IReadOnlyList<string> Names => s_names.Value;

    /// <summary>Returns the manifest resource name of a document.</summary>
    /// <param name="name">The document name, for example <c>operations/setTitle</c>.</param>
    /// <returns>The resource name, for example <c>PowerSharp.Agent.Schemas.operations.setTitle.schema.json</c>.</returns>
    internal static string GetResourceName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return ResourcePrefix + name.Replace('/', '.') + ResourceSuffix;
    }

    /// <summary>Reads the text of an embedded schema document.</summary>
    /// <param name="name">The document name, for example <c>deck-view</c>.</param>
    /// <param name="text">The JSON text exactly as checked in (UTF-8 without a byte order mark, LF line ends), or <see langword="null"/> when no document has the name.</param>
    /// <returns><see langword="true"/> when the document is embedded.</returns>
    internal static bool TryGetText(string name, [NotNullWhen(true)] out string? text)
    {
        using Stream? stream = typeof(AgentSchemas).Assembly.GetManifestResourceStream(GetResourceName(name));
        if (stream is null)
        {
            text = null;
            return false;
        }

        using var reader = new StreamReader(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), detectEncodingFromByteOrderMarks: false);
        text = reader.ReadToEnd();
        return true;
    }

    private static string[] ReadNames()
    {
        var names = new List<string>();
        foreach (string resource in typeof(AgentSchemas).Assembly.GetManifestResourceNames())
        {
            if (resource.StartsWith(ResourcePrefix, StringComparison.Ordinal) && resource.EndsWith(ResourceSuffix, StringComparison.Ordinal)
                && resource.Length > ResourcePrefix.Length + ResourceSuffix.Length)
            {
                names.Add(resource[ResourcePrefix.Length..^ResourceSuffix.Length].Replace('.', '/'));
            }
        }

        names.Sort(StringComparer.Ordinal);
        return [.. names];
    }
}
