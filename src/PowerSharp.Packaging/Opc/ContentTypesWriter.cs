// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// Writes the content-types stream <c>[Content_Types].xml</c> of a package (ECMA-376-2:2021 clause 10.1.2.2; FR-PKG-137, FR-PKG-138, FR-PKG-135,
/// SR-PKG-002, SR-PKG-003).
/// </summary>
/// <remarks>
/// <para>
/// The input is the list of parts of the package with the content type of each. The output is the deterministic XML of
/// <see cref="SafeXml.CreateWriter(Stream, SafeXmlWriterOptions)"/>: UTF-8 without a byte order mark, the standalone declaration, no
/// indentation. The root is <c>Types</c>; all <c>Default</c> children come first (SR-PKG-002), then the <c>Override</c> children.
/// </para>
/// <list type="bullet">
/// <item><description>A <c>Default</c> is written for every extension whose parts all have the conventional content type of spec 06 section 6.5 (<see cref="ConventionalContentTypes.IsConventional"/>: the same media type up to ASCII case), sorted by extension, ordinally. The extension is in lowercase without a dot (SR-PKG-003).</description></item>
/// <item><description>The extensions <c>rels</c> and <c>xml</c> always get a <c>Default</c>, whether or not the package has parts with them, as PowerPoint writes them (FR-PKG-138). A part with such an extension and a content type that is not the conventional one gets an <c>Override</c>, since the <c>Default</c> would give it another type.</description></item>
/// <item><description>Every other part gets an <c>Override</c>, sorted by part name as <see cref="PartName.CompareTo(PartName)"/> orders them, and written with its canonical name (SR-PKG-003). That includes the parts of an extension of which only some parts have the conventional type, and the parts without an extension.</description></item>
/// <item><description>A content type is written as it was given, so one that was read and is not changed is written as read (FR-PKG-135). A <c>Default</c> takes the text of the first part, in part-name order, that has the conventional type of its extension, or the text of the table when there is none.</description></item>
/// </list>
/// <para>
/// The stream itself is not a part and is not listed. Memory is linear in the number of parts.
/// </para>
/// </remarks>
public static class ContentTypesWriter
{
    /// <summary>
    /// Writes the content-types stream for the given parts and their content types.
    /// </summary>
    /// <param name="parts">The parts of the package, each with its content type, in any order. No two names may be the same part (names are equal up to ASCII case).</param>
    /// <param name="output">The stream that receives the content-types stream. The method does not close it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> or <paramref name="output"/> is <see langword="null"/>, or a content type is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A part name is <c>default</c>, a content type is not a media type (<see cref="ContentType.TryParse(ReadOnlySpan{char}, out ContentType)"/>),
    /// two entries name the same part, or <paramref name="output"/> cannot be written.
    /// </exception>
    public static void Write(IEnumerable<KeyValuePair<PartName, string>> parts, Stream output)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(output);

        List<KeyValuePair<PartName, string>> sorted = Prepare(parts);
        Dictionary<string, ExtensionUsage> usage = Survey(sorted);
        var defaults = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, ExtensionUsage> entry in usage)
        {
            if (entry.Value.AllConventional)
            {
                defaults.Add(entry.Key, entry.Value.FirstConventional!);
            }
        }

        // FR-PKG-138: rels and xml always have a Default.
        AddAlways(defaults, usage, "rels");
        AddAlways(defaults, usage, "xml");

        var overrides = new List<KeyValuePair<PartName, string>>();
        foreach (KeyValuePair<PartName, string> part in sorted)
        {
            string extension = part.Key.Extension;
            if (extension.Length > 0 && defaults.ContainsKey(extension) && ConventionalContentTypes.IsConventional(extension, part.Value))
            {
                continue;
            }

            overrides.Add(part);
        }

        WriteEntries(defaults, overrides, output);
    }

    /// <summary>
    /// Writes the content-types stream for a list of <c>Default</c> entries and a list of <c>Override</c> entries that the caller decided, in
    /// the canonical order: the defaults sorted by extension, ordinally, then the overrides sorted by part name (SR-PKG-002, SR-PKG-003).
    /// </summary>
    /// <remarks>
    /// Use this when a format has its own rule for which extensions get a <c>Default</c>, such as spec 21 FR-PPTX-065. The extensions
    /// <c>rels</c> and <c>xml</c> always get a <c>Default</c> (FR-PKG-138): when <paramref name="defaults"/> has none for one of them, the
    /// conventional content type of spec 06 section 6.5 is written. The method writes the entries as given and does not check that they
    /// give every part its content type.
    /// </remarks>
    /// <param name="defaults">The <c>Default</c> entries: extension (lowercase ASCII, no dot) to content type, in any order.</param>
    /// <param name="overrides">The <c>Override</c> entries: part name to content type, in any order.</param>
    /// <param name="output">The stream that receives the content-types stream. The method does not close it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="defaults"/>, <paramref name="overrides"/> or <paramref name="output"/> is <see langword="null"/>, or a content type is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// An extension is empty, has a dot or an uppercase or non-ASCII letter, or is listed twice; a part name is <c>default</c> or listed twice
    /// (equal up to ASCII case); a content type is not a media type; or <paramref name="output"/> cannot be written.
    /// </exception>
    public static void Write(IEnumerable<KeyValuePair<string, string>> defaults, IEnumerable<KeyValuePair<PartName, string>> overrides, Stream output)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(overrides);
        ArgumentNullException.ThrowIfNull(output);

        var sortedDefaults = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> entry in defaults)
        {
            ArgumentNullException.ThrowIfNull(entry.Key, nameof(defaults));
            ArgumentNullException.ThrowIfNull(entry.Value, nameof(defaults));
            if (!IsExtension(entry.Key))
            {
                throw new ArgumentException("An extension is empty or is not in lowercase ASCII without a dot.", nameof(defaults));
            }

            if (!ContentType.TryParse(entry.Value, out _))
            {
                throw new ArgumentException("The content type of the extension " + entry.Key + " is not a media type.", nameof(defaults));
            }

            if (!sortedDefaults.TryAdd(entry.Key, entry.Value))
            {
                throw new ArgumentException("The extension " + entry.Key + " is listed twice.", nameof(defaults));
            }
        }

        foreach (string extension in (ReadOnlySpan<string>)["rels", "xml"])
        {
            if (!sortedDefaults.ContainsKey(extension))
            {
                // The two extensions are in the table of spec 06 section 6.5.
                ConventionalContentTypes.TryGet(extension, out string? conventional);
                sortedDefaults.Add(extension, conventional!);
            }
        }

        WriteEntries(sortedDefaults, Prepare(overrides), output);
    }

    private static bool IsExtension(string extension)
    {
        if (extension.Length == 0)
        {
            return false;
        }

        foreach (char c in extension)
        {
            if (c <= ' ' || c >= '\u007f' || c is '.' or '/' || char.IsAsciiLetterUpper(c))
            {
                return false;
            }
        }

        return true;
    }

    private static void WriteEntries(SortedDictionary<string, string> defaults, List<KeyValuePair<PartName, string>> overrides, Stream output)
    {
        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        writer.WriteStartElement("Types", ContentTypesReader.Namespace);
        foreach (KeyValuePair<string, string> entry in defaults)
        {
            writer.WriteStartElement("Default", ContentTypesReader.Namespace);
            writer.WriteAttributeString("Extension", entry.Key);
            writer.WriteAttributeString("ContentType", entry.Value);
            writer.WriteEndElement();
        }

        foreach (KeyValuePair<PartName, string> part in overrides)
        {
            writer.WriteStartElement("Override", ContentTypesReader.Namespace);
            writer.WriteAttributeString("PartName", part.Key.Value);
            writer.WriteAttributeString("ContentType", part.Value);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.Flush();
    }
    /// <summary>
    /// Writes the content-types stream for the given parts, taking the content type of each from a map (<see cref="ContentTypeMap.GetContentType(PartName)"/>).
    /// </summary>
    /// <param name="map">The content types of the package, for example as the reader gave them. Entries for parts that are not in <paramref name="parts"/> are not written.</param>
    /// <param name="parts">The parts of the package, in any order, without duplicates.</param>
    /// <param name="output">The stream that receives the content-types stream. The method does not close it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="map"/>, <paramref name="parts"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The map has no content type for a part, a part name is <c>default</c>, a content type is not a media type, two entries name the same part,
    /// or <paramref name="output"/> cannot be written.
    /// </exception>
    public static void Write(ContentTypeMap map, IEnumerable<PartName> parts, Stream output)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(output);

        var typed = new List<KeyValuePair<PartName, string>>();
        foreach (PartName part in parts)
        {
            string contentType = map.GetContentType(part)
                ?? throw new ArgumentException("The map has no content type for the part " + part.Value + ".", nameof(map));
            typed.Add(new KeyValuePair<PartName, string>(part, contentType));
        }

        Write(typed, output);
    }

    // Copies and validates the entries, in part-name order.
    private static List<KeyValuePair<PartName, string>> Prepare(IEnumerable<KeyValuePair<PartName, string>> parts)
    {
        var sorted = new List<KeyValuePair<PartName, string>>();
        foreach (KeyValuePair<PartName, string> part in parts)
        {
            if (part.Key.Value.Length == 0)
            {
                throw new ArgumentException("A part name is the default value, which names no part.", nameof(parts));
            }

            ArgumentNullException.ThrowIfNull(part.Value, nameof(parts));
            if (!ContentType.TryParse(part.Value, out _))
            {
                throw new ArgumentException("The content type of the part " + part.Key.Value + " is not a media type.", nameof(parts));
            }

            sorted.Add(part);
        }

        sorted.Sort(static (left, right) => left.Key.CompareTo(right.Key));
        for (int i = 1; i < sorted.Count; i++)
        {
            if (sorted[i - 1].Key.Equals(sorted[i].Key))
            {
                throw new ArgumentException("The part " + sorted[i].Key.Value + " is listed twice.", nameof(parts));
            }
        }

        return sorted;
    }

    // Per extension: whether every part has the conventional type, and the text of the first part that has it.
    private static Dictionary<string, ExtensionUsage> Survey(List<KeyValuePair<PartName, string>> sorted)
    {
        var usage = new Dictionary<string, ExtensionUsage>(StringComparer.Ordinal);
        foreach (KeyValuePair<PartName, string> part in sorted)
        {
            string extension = part.Key.Extension;
            if (extension.Length == 0)
            {
                continue;
            }

            ExtensionUsage state = usage.TryGetValue(extension, out ExtensionUsage? known) ? known : (usage[extension] = new ExtensionUsage());
            if (ConventionalContentTypes.IsConventional(extension, part.Value))
            {
                state.FirstConventional ??= part.Value;
            }
            else
            {
                state.AllConventional = false;
            }
        }

        return usage;
    }

    private static void AddAlways(SortedDictionary<string, string> defaults, Dictionary<string, ExtensionUsage> usage, string extension)
    {
        if (defaults.ContainsKey(extension))
        {
            return;
        }

        if (usage.TryGetValue(extension, out ExtensionUsage? state) && state.FirstConventional is not null)
        {
            defaults.Add(extension, state.FirstConventional);
        }
        else
        {
            // The two extensions are in the table of spec 06 section 6.5.
            ConventionalContentTypes.TryGet(extension, out string? conventional);
            defaults.Add(extension, conventional!);
        }
    }

    private sealed class ExtensionUsage
    {
        public bool AllConventional { get; set; } = true;

        public string? FirstConventional { get; set; }
    }
}
