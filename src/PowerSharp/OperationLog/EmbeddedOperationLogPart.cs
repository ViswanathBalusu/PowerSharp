// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Privacy;

namespace PowerSharp.AgentInterface.History;

/// <summary>The part of a package that holds the operation log (spec 40 FR-ENH-263, SR-ENH-002). Office does not know it and keeps it, and a deck opens without it as well (SR-ENH-004).</summary>
internal static class EmbeddedOperationLogPart
{
    /// <summary>The content type.</summary>
    public const string ContentType = "application/x-ndjson";

    /// <summary>The type of the relationship of the package.</summary>
    public const string RelationshipType = "http://schemas.powersharp.dev/2026/relationships/oplog";

    // A longer log is kept in the file, but not read.
    private const int MaxLength = 64 * 1024 * 1024;

    /// <summary>Gets the name of the part.</summary>
    public static PartName Name { get; } = PartName.Parse("/powersharp/oplog/log.jsonl");

    /// <summary>Tells whether a relationship of the package leads to an operation log.</summary>
    /// <param name="relationship">The relationship.</param>
    public static bool IsLog(Relationship relationship)
    {
        return relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: not null } && string.Equals(relationship.Type, RelationshipType, StringComparison.Ordinal);
    }

    /// <summary>Finds the logs of the source package that a save would keep, readable or not.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The parts; usually none or one.</returns>
    public static IReadOnlyList<PreservedPart> Find(Presentation presentation)
    {
        if (presentation.PreservedPartsOrNull is not { } parts)
        {
            return [];
        }

        var found = new List<PreservedPart>();
        foreach (PreservedLink link in parts.GetLinks(null))
        {
            if (IsLog(link.Relationship)
                && link.Relationship.ResolvedTarget is { } name
                && !presentation.IsPreservedPartRemoved(name)
                && parts.TryGetPart(name, out PreservedPart? part)
                && part is not null
                && !found.Contains(part))
            {
                found.Add(part);
            }
        }

        return found;
    }

    /// <summary>
    /// Reads the texts of the log for a search: each string of the operations and each actor, of the part and of the entries in memory. A line that is in both is read once, and one that is no JSON is
    /// a text as it stands.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The texts with the name of the part, or <see langword="null"/> for an entry in memory.</returns>
    public static IEnumerable<(string Text, string? PartName)> ReadTexts(Presentation presentation)
    {
        var lines = new HashSet<string>(StringComparer.Ordinal);
        foreach (PreservedPart part in Find(presentation))
        {
            using Stream content = part.OpenRead();
            using var reader = new StreamReader(content, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                if (lines.Add(line))
                {
                    foreach (string text in JsonTexts.Read(line))
                    {
                        yield return (text, part.Name.Value);
                    }
                }
            }
        }

        foreach (OperationLogEntry entry in presentation.OperationLog)
        {
            string line = OperationLogJsonl.ToText([entry]).TrimEnd('\n');
            if (lines.Add(line))
            {
                foreach (string text in JsonTexts.Read(line))
                {
                    yield return (text, null);
                }
            }
        }
    }

    /// <summary>Writes the content of the part.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The JSON Lines in UTF-8.</returns>
    public static byte[] Write(IReadOnlyList<OperationLogEntry> entries)
    {
        using var stream = new MemoryStream();
        OperationLogJsonl.Write(entries, stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Puts the log of the loaded package into the recorder. A log that is damaged or too long is no reason to refuse a deck (SR-ENH-004): the recorder stays empty, and the part stays in the package as it is.
    /// </summary>
    /// <param name="presentation">The presentation that was just loaded.</param>
    /// <param name="recorder">Its recorder, without entries.</param>
    public static void Restore(Presentation presentation, OperationLogRecorder recorder)
    {
        if (presentation.PreservedPartsOrNull is not { } parts
            || parts.GetLinks(null).Select(static link => link.Relationship).FirstOrDefault(IsLog)?.ResolvedTarget is not { } name
            || !parts.TryGetPart(name, out PreservedPart? part))
        {
            return;
        }

        try
        {
            using Stream content = part!.OpenRead();
            using var copy = new MemoryStream();
            byte[] buffer = new byte[81_920];
            int count;
            while ((count = content.Read(buffer)) > 0)
            {
                if (copy.Length + count > MaxLength)
                {
                    return;
                }

                copy.Write(buffer, 0, count);
            }

            copy.Position = 0;
            recorder.Restore(OperationLogJsonl.Read(copy));
        }
        catch (Exception exception) when (exception is PowerSharpException or IOException)
        {
            // See the summary.
        }
    }
}
