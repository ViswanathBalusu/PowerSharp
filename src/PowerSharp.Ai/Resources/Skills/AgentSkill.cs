// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace PowerSharp.Ai;

/// <summary>
/// The instructions that teach an agent to work with PowerSharp (FR-ENH-300): the skill folder <c>agents/skills/powersharp</c> of the repository, which is in this package. A host can write the files to
/// the skill folder of an agent, or give their text to a model.
/// </summary>
public static class AgentSkill
{
    /// <summary>The file that an agent reads first. It names the others.</summary>
    public const string MainFile = "SKILL.md";

    private const string Prefix = "PowerSharp.Ai.Skills.powersharp/";

    /// <summary>Gets the paths of the files below the skill folder, with <c>/</c> between folders, in ordinal order.</summary>
    public static IReadOnlyList<string> Files { get; } =
    [
        .. Assembly.GetManifestResourceNames().Where(static name => name.StartsWith(Prefix, StringComparison.Ordinal)).Select(static name => name[Prefix.Length..].Replace('\\', '/')).Order(StringComparer.Ordinal),
    ];

    private static Assembly Assembly => typeof(AgentSkill).Assembly;

    /// <summary>Reads a file.</summary>
    /// <param name="path">One of <see cref="Files"/>.</param>
    /// <returns>The text in Markdown.</returns>
    /// <exception cref="ArgumentException">There is no such file.</exception>
    public static string Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string? name = Assembly.GetManifestResourceNames().FirstOrDefault(name => name.StartsWith(Prefix, StringComparison.Ordinal) && name[Prefix.Length..].Replace('\\', '/') == path);
        using Stream stream = name is null ? throw new ArgumentException("The skill has no such file.", nameof(path)) : Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
