// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai;

/// <summary>
/// A prompt of a feature: an embedded text with a version (FR-AIS-150). The instructions are the same bytes in every call and come first, so that a prompt cache can use them; what
/// belongs to the call comes after them, and content of documents last and only inside <c>&lt;document_content&gt;</c> blocks (FR-AIS-200).
/// </summary>
/// <remarks>The text of a version does not change: a change is a new file with the next version.</remarks>
internal sealed class PromptTemplate
{
    private const string Prefix = "PowerSharp.Ai.Prompts.";

    // What every prompt begins with.
    private static readonly Lazy<string> s_common = new(static () => Read("Common", 1));

    private readonly Lazy<string> _instructions;

    private PromptTemplate(string name, int version)
    {
        Name = name;
        Version = version;
        _instructions = new Lazy<string>(() => s_common.Value + "\n\n" + Read(name, version));
    }

    /// <summary>Gets the prompt that asks for a correction of an answer (T39.06.04).</summary>
    internal static PromptTemplate Repair { get; } = new("Repair", 1);

    /// <summary>Gets the prompt that translates segments (T39.11.03).</summary>
    internal static PromptTemplate Translate { get; } = new("Translate", 1);

    /// <summary>Gets the prompt that describes a picture (T39.10.02).</summary>
    internal static PromptTemplate AltText { get; } = new("AltText", 1);

    /// <summary>Gets the prompt that writes speaker notes (T39.10.03).</summary>
    internal static PromptTemplate Notes { get; } = new("Notes", 1);

    /// <summary>Gets the prompt that summarizes (T39.12.01).</summary>
    internal static PromptTemplate Summary { get; } = new("Summary", 1);

    /// <summary>Gets the prompt that reviews a deck (T39.12.02).</summary>
    internal static PromptTemplate Review { get; } = new("Review", 1);

    /// <summary>Gets the prompt that answers a question (T39.12.04).</summary>
    internal static PromptTemplate Answer { get; } = new("Answer", 1);

    /// <summary>Gets the prompt that plans a deck (T39.09.01).</summary>
    internal static PromptTemplate Outline { get; } = new("Outline", 1);

    /// <summary>Gets the prompt that corrects the deck after it was built (T39.09.05).</summary>
    internal static PromptTemplate Revise { get; } = new("Revise", 1);

    /// <summary>Gets every prompt.</summary>
    internal static IReadOnlyList<PromptTemplate> All { get; } = [Repair, Translate, AltText, Notes, Summary, Review, Answer, Outline, Revise];

    /// <summary>Gets the name.</summary>
    internal string Name { get; }

    /// <summary>Gets the version of the text.</summary>
    internal int Version { get; }

    /// <summary>Gets the instructions, which depend on nothing.</summary>
    internal string Instructions => _instructions.Value;

    /// <summary>Makes the messages of a call.</summary>
    /// <param name="settings">The settings of the call, such as a language, by name. They come from the program and not from a document.</param>
    /// <param name="content">The content of documents, by names that the program gives.</param>
    /// <returns>The instructions as the system message, and one user message with the settings and then the content.</returns>
    /// <exception cref="ArgumentException">A name is not a plain word, or a setting has more than one line.</exception>
    internal IReadOnlyList<ChatMessage> Render(IReadOnlyList<KeyValuePair<string, string>> settings, IReadOnlyList<PromptContent> content)
    {
        var text = new StringBuilder();
        foreach ((string name, string value) in settings)
        {
            RequireName(name, nameof(settings));
            if (value.AsSpan().ContainsAny('\r', '\n', '<'))
            {
                throw new ArgumentException("The setting '" + name + "' is not one plain line. Text of a document belongs in the content.", nameof(settings));
            }

            _ = text.Append(name).Append(": ").Append(value).Append('\n');
        }

        foreach (PromptContent piece in content)
        {
            RequireName(piece.Name, nameof(content));
            _ = text.Append(piece.Name).Append(":\n");
            ContentDelimiting.Append(text, piece);
            _ = text.Append('\n');
        }

        return [new ChatMessage(ChatRole.System, Instructions), new ChatMessage(ChatRole.User, text.ToString())];
    }

    private static void RequireName(string name, string parameter)
    {
        if (name.Length == 0 || !name.All(static c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '_'))
        {
            throw new ArgumentException("A name has only letters, digits and spaces.", parameter);
        }
    }

    private static string Read(string name, int version)
    {
        string resource = Prefix + name + ".v" + version.ToString(CultureInfo.InvariantCulture) + ".md";
        using Stream stream = typeof(PromptTemplate).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException("The prompt '" + resource + "' is not embedded.");
        using var reader = new StreamReader(stream, Encoding.UTF8);

        // The same bytes everywhere, whatever a checkout does to line ends.
        return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd();
    }
}
