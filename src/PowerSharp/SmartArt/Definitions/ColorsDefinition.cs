// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>A colors definition (<c>dgm:colorsDef</c>; SR-SMA-080). It is immutable.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ColorsDefinition
{
    private readonly IReadOnlyList<LocalizedText> _titles = [];
    private readonly IReadOnlyList<LocalizedText> _descriptions = [];
    private readonly IReadOnlyList<DefinitionCategory> _categories = [];
    private readonly IReadOnlyList<ColorStyleLabel> _labels = [];

    internal ColorsDefinition()
    {
    }

    /// <summary>Gets the unique ID (<c>@uniqueId</c>); empty when absent.</summary>
    public string UniqueId { get; internal init; } = string.Empty;

    /// <summary>Gets the minimum version (<c>@minVer</c>), or <see langword="null"/> when absent.</summary>
    public string? MinVersion { get; internal init; }

    /// <summary>Gets the titles, one per language, in file order.</summary>
    public IReadOnlyList<LocalizedText> Titles
    {
        get => _titles;
        internal init => _titles = DefinitionList.Copy(value);
    }

    /// <summary>Gets the descriptions, one per language, in file order.</summary>
    public IReadOnlyList<LocalizedText> Descriptions
    {
        get => _descriptions;
        internal init => _descriptions = DefinitionList.Copy(value);
    }

    /// <summary>Gets the categories in file order.</summary>
    public IReadOnlyList<DefinitionCategory> Categories
    {
        get => _categories;
        internal init => _categories = DefinitionList.Copy(value);
    }

    /// <summary>Gets the style labels in file order.</summary>
    public IReadOnlyList<ColorStyleLabel> Labels
    {
        get => _labels;
        internal init => _labels = DefinitionList.Copy(value);
    }

    /// <summary>Gets the entries of the extension list (<c>dgm:extLst</c>) in the order of the file, also those that PowerSharp does not interpret (FR-SMA-032).</summary>
    public IReadOnlyList<ExtensionPayload> Extensions => SmartArtExtensions.Of(Preservation.Payloads);

    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;

    /// <summary>Finds a style label.</summary>
    /// <param name="name">The name, which is case-sensitive.</param>
    /// <returns>The first label with the name, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public ColorStyleLabel? GetLabel(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (ColorStyleLabel label in _labels)
        {
            if (string.Equals(label.Name, name, StringComparison.Ordinal))
            {
                return label;
            }
        }

        return null;
    }
}
