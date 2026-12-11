// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The content types of a package: the <c>Default</c> entries by extension and the <c>Override</c> entries by part name, as the content-types
/// stream <c>[Content_Types].xml</c> declares them (ECMA-376-2:2021 clause 10.1.2.2; FR-PKG-130, FR-PKG-131, FR-PKG-135).
/// </summary>
/// <remarks>
/// <para>
/// A part's content type is its override, else the default of its extension, else none (<see cref="GetContentType(PartName)"/>). The content types
/// are kept as the stream wrote them, so that an unchanged type is written back as read; <see cref="ContentType.TryParse"/> turns one into a
/// media type for comparison.
/// </para>
/// <para>
/// The keys of <see cref="Defaults"/> are extensions in lowercase ASCII without a dot and are looked up without regard to the case of ASCII
/// letters; the keys of <see cref="Overrides"/> are part names, which are equal up to ASCII case. Both dictionaries enumerate in the order of the
/// stream. A reader that infers the content type of a part that had none (FR-PKG-132) records the inferred type as an override of that part.
/// </para>
/// <para>
/// The map of an <see cref="OpcPackage"/> follows the edits of the package, so that the content type of every part is always
/// <see cref="OpcPart.ContentType"/>: adding a part, renaming it or setting its content type adds an override unless the default of its extension
/// gives the same text, and deleting or renaming a part removes the override of its old name (FR-PKG-181, FR-PKG-182). The defaults are never
/// changed. Where an override that an edit adds enumerates is not specified (it depends only on the sequence of edits); the writer sorts the
/// entries anyway (FR-PKG-137).
/// </para>
/// </remarks>
public sealed class ContentTypeMap
{
    private readonly ReadOnlyDictionary<string, string> _defaults;
    private readonly ReadOnlyDictionary<PartName, string> _overrides;
    private readonly Dictionary<PartName, string> _overrideEntries;

    internal ContentTypeMap(Dictionary<string, string> defaults, Dictionary<PartName, string> overrides)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(overrides);
        _defaults = new ReadOnlyDictionary<string, string>(defaults);
        _overrides = new ReadOnlyDictionary<PartName, string>(overrides);
        _overrideEntries = overrides;
    }

    /// <summary>Gets the <c>Default</c> entries: extension (lowercase ASCII, no dot) to content type.</summary>
    public IReadOnlyDictionary<string, string> Defaults => _defaults;

    /// <summary>Gets the <c>Override</c> entries: part name to content type.</summary>
    public IReadOnlyDictionary<PartName, string> Overrides => _overrides;

    /// <summary>Gets the content type of a part: its override if there is one, else the default of its extension (FR-PKG-131).</summary>
    /// <param name="part">The part name.</param>
    /// <returns>The content type as the stream wrote it, or <see langword="null"/> when the part has none.</returns>
    public string? GetContentType(PartName part)
    {
        if (_overrides.TryGetValue(part, out string? contentType))
        {
            return contentType;
        }

        string extension = part.Extension;
        return extension.Length > 0 && _defaults.TryGetValue(extension, out contentType) ? contentType : null;
    }

    /// <summary>
    /// Records the content type of a part after an edit of the package (FR-PKG-181, FR-PKG-182): no override when the default of its extension
    /// gives exactly this text, an override otherwise, so that <see cref="GetContentType(PartName)"/> returns it.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="contentType">Its content type.</param>
    internal void Set(PartName part, string contentType)
    {
        _ = _overrideEntries.Remove(part);
        if (!string.Equals(GetContentType(part), contentType, StringComparison.Ordinal))
        {
            _overrideEntries[part] = contentType;
        }
    }

    /// <summary>Removes the override of a part that was deleted or renamed (FR-PKG-181, FR-PKG-182); the defaults stay.</summary>
    /// <param name="part">The part.</param>
    internal void Remove(PartName part)
    {
        _ = _overrideEntries.Remove(part);
    }
}
