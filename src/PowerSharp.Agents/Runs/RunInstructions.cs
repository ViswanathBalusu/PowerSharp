// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;

namespace PowerSharp.Agents;

/// <summary>
/// The instructions of the deck agent (FR-AGT-095): an embedded text with a version. It is the same for every run and holds nothing of a person, a deck or a request, so
/// that a prompt cache can use it. A change of the text is a new version.
/// </summary>
internal static class RunInstructions
{
    /// <summary>The version of the text.</summary>
    internal const int Version = 2;

    private const string Resource = "PowerSharp.Agents.Runs.Prompts.RunInstructions.v2.md";

    private static readonly Lazy<string> s_text = new(Read);

    internal static string Text => s_text.Value;

    private static string Read()
    {
        using Stream stream = typeof(RunInstructions).Assembly.GetManifestResourceStream(Resource)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);

        // The same bytes everywhere, whatever a checkout does to line ends.
        return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd();
    }
}
