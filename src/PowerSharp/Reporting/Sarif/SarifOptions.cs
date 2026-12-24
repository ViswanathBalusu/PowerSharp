// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Reporting.Sarif;

/// <summary>Options of <see cref="SarifWriter"/>.</summary>
public sealed record SarifOptions
{
    /// <summary>
    /// Gets the path of the file that was checked, or <see langword="null"/> to leave it out. An absolute path becomes the address of the base <c>DECK</c>; of a relative one
    /// only the name is written, because SARIF wants an absolute address there.
    /// </summary>
    public string? SourcePath { get; init; }

    /// <summary>
    /// Gets the presentation that the findings are about, or <see langword="null"/>. When it was loaded from a file, a finding without a part name, as every lint finding,
    /// gets the part of the page that its ref names.
    /// </summary>
    public Presentation? Presentation { get; init; }

    /// <summary>Gets the version of the tool, or <see langword="null"/> for the version of the code catalog.</summary>
    public string? ToolVersion { get; init; }

    /// <summary>Gets the registry that writes the suggested operations, or <see langword="null"/> for the operations of the library.</summary>
    public OperationRegistry? Operations { get; init; }
}
