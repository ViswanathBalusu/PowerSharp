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
/// </remarks>
public sealed class ContentTypeMap
{
    private readonly ReadOnlyDictionary<string, string> _defaults;
    private readonly ReadOnlyDictionary<PartName, string> _overrides;

    internal ContentTypeMap(Dictionary<string, string> defaults, Dictionary<PartName, string> overrides)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(overrides);
        _defaults = new ReadOnlyDictionary<string, string>(defaults);
        _overrides = new ReadOnlyDictionary<PartName, string>(overrides);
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
}
