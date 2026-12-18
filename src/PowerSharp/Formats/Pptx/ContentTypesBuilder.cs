// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Decides the <c>Default</c> and <c>Override</c> entries of <c>[Content_Types].xml</c> for the parts of a package that is about to be written
/// and writes the stream (spec 21 section 6.7 step 1, FR-PPTX-065, FR-PKG-137, FR-PKG-138, SR-PKG-002, SR-PKG-003).
/// </summary>
/// <remarks>
/// <para>
/// The caller adds every part that the writer emits, with the content type that it gives the part: generated parts, loaded parts that are
/// written again and preserved parts, in any order. The relationships parts need not be added; <c>rels</c> always has a <c>Default</c>.
/// The result does not depend on the order of the calls.
/// </para>
/// <list type="bullet">
/// <item><description>The extensions <c>rels</c> and <c>xml</c> always get a <c>Default</c> with the content types <c>application/vnd.openxmlformats-package.relationships+xml</c> and <c>application/xml</c>, whether or not a part has them (FR-PKG-138). A part with one of these extensions and another content type gets an <c>Override</c>; a part with that content type does not.</description></item>
/// <item><description>Every other extension gets a <c>Default</c> when all parts that have it share one content type, whatever the type is, including that of an extension that no table knows, as spec 21 FR-PPTX-065 says. Content types are compared as media types (FR-PKG-135, case-insensitive on names), and the text of the first part in part-name order is written. Parts of an extension with mixed types get an <c>Override</c> each, and so does every part without an extension.</description></item>
/// <item><description>Both lists are sorted ordinally ignoring case: the defaults by extension, which is in lowercase without a dot (SR-PKG-003), the overrides by part name as <see cref="PartName.CompareTo(PartName)"/> orders them. The defaults come first (SR-PKG-002).</description></item>
/// </list>
/// <para>
/// This is the one place where the rule of FR-PPTX-065 lives: the stream is written by <see cref="ContentTypesWriter"/>. Memory is linear in
/// the number of parts.
/// </para>
/// </remarks>
internal sealed class ContentTypesBuilder
{
    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string XmlContentType = "application/xml";

    private readonly Dictionary<PartName, TypedPart> _parts = [];

    /// <summary>Gets the number of parts that were added.</summary>
    public int Count => _parts.Count;

    /// <summary>Adds a part that the package will contain.</summary>
    /// <param name="part">The part name.</param>
    /// <param name="contentType">The content type of the part, as it is to be written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="contentType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="part"/> is the default value; <paramref name="contentType"/> is not a media type; or the part was added before
    /// (part names are equal up to ASCII case).
    /// </exception>
    public void Add(PartName part, string contentType)
    {
        if (part.Value.Length == 0)
        {
            throw new ArgumentException("The part name is the default value, which names no part.", nameof(part));
        }

        ArgumentNullException.ThrowIfNull(contentType);
        if (!ContentType.TryParse(contentType, out ContentType parsed))
        {
            throw new ArgumentException("The content type of the part " + part.Value + " is not a media type.", nameof(contentType));
        }

        if (!_parts.TryAdd(part, new TypedPart(contentType, parsed)))
        {
            throw new ArgumentException("The part " + part.Value + " was added before.", nameof(part));
        }
    }

    /// <summary>Gets the <c>Default</c> entries the added parts need: extension (lowercase, no dot) to content type, sorted by extension.</summary>
    /// <returns>The entries; <c>rels</c> and <c>xml</c> are always among them.</returns>
    public IReadOnlyList<KeyValuePair<string, string>> GetDefaults()
    {
        return Compute().Defaults;
    }

    /// <summary>Gets the <c>Override</c> entries the added parts need: part name to content type, sorted by part name.</summary>
    /// <returns>The entries.</returns>
    public IReadOnlyList<KeyValuePair<PartName, string>> GetOverrides()
    {
        return Compute().Overrides;
    }

    /// <summary>Writes <c>[Content_Types].xml</c> for the added parts.</summary>
    /// <param name="output">The stream that receives the content-types stream. It is not closed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written.</exception>
    public void Write(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        (List<KeyValuePair<string, string>> defaults, List<KeyValuePair<PartName, string>> overrides) = Compute();
        ContentTypesWriter.Write(defaults, overrides, output);
    }

    private (List<KeyValuePair<string, string>> Defaults, List<KeyValuePair<PartName, string>> Overrides) Compute()
    {
        var sorted = new List<KeyValuePair<PartName, TypedPart>>(_parts);
        sorted.Sort(static (left, right) => left.Key.CompareTo(right.Key));

        // Per extension, in part-name order: the first part's type, and whether all parts have it.
        var usage = new Dictionary<string, ExtensionUsage>(StringComparer.Ordinal);
        foreach (KeyValuePair<PartName, TypedPart> part in sorted)
        {
            string extension = part.Key.Extension;
            if (extension.Length == 0)
            {
                continue;
            }

            if (!usage.TryGetValue(extension, out ExtensionUsage? state))
            {
                usage.Add(extension, new ExtensionUsage(part.Value));
            }
            else if (!state.First.Parsed.Equals(part.Value.Parsed))
            {
                state.Shared = false;
            }
        }

        var defaults = new Dictionary<string, TypedPart>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, ExtensionUsage> entry in usage)
        {
            if (entry.Value.Shared)
            {
                defaults.Add(entry.Key, entry.Value.First);
            }
        }

        // FR-PKG-138: rels and xml always have a Default, with the conventional type, which the first part of that type spells.
        SetFixedDefault(defaults, sorted, "rels", RelationshipsContentType);
        SetFixedDefault(defaults, sorted, "xml", XmlContentType);

        var defaultList = new List<KeyValuePair<string, string>>(defaults.Count);
        foreach (KeyValuePair<string, TypedPart> entry in defaults)
        {
            defaultList.Add(new KeyValuePair<string, string>(entry.Key, entry.Value.Text));
        }

        defaultList.Sort(static (left, right) => string.CompareOrdinal(left.Key, right.Key));

        var overrideList = new List<KeyValuePair<PartName, string>>();
        foreach (KeyValuePair<PartName, TypedPart> part in sorted)
        {
            string extension = part.Key.Extension;
            if (extension.Length > 0 && defaults.TryGetValue(extension, out TypedPart? covering) && covering.Parsed.Equals(part.Value.Parsed))
            {
                continue;
            }

            overrideList.Add(new KeyValuePair<PartName, string>(part.Key, part.Value.Text));
        }

        return (defaultList, overrideList);
    }

    // Sets the Default of an extension that always has one: the text of the first part, in part-name order, whose type is the conventional one,
    // else the conventional text.
    private static void SetFixedDefault(Dictionary<string, TypedPart> defaults, List<KeyValuePair<PartName, TypedPart>> sorted, string extension, string conventional)
    {
        _ = ContentType.TryParse(conventional, out ContentType expected);
        TypedPart? chosen = null;
        foreach (KeyValuePair<PartName, TypedPart> part in sorted)
        {
            if (string.Equals(part.Key.Extension, extension, StringComparison.Ordinal) && part.Value.Parsed.Equals(expected))
            {
                chosen = part.Value;
                break;
            }
        }

        defaults[extension] = chosen ?? new TypedPart(conventional, expected);
    }

    private sealed record TypedPart(string Text, ContentType Parsed);

    private sealed class ExtensionUsage
    {
        public ExtensionUsage(TypedPart first)
        {
            First = first;
        }

        public TypedPart First { get; }

        public bool Shared { get; set; } = true;
    }
}
