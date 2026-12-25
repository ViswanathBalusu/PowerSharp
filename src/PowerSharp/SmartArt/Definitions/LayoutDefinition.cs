// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>A title or description in one language (<c>dgm:title</c>, <c>dgm:desc</c>; SR-SMA-051).</summary>
/// <param name="Language">The language tag (<c>@lang</c>); empty when the file declares none.</param>
/// <param name="Value">The text (<c>@val</c>).</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record LocalizedText(string Language, string Value)
{
    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}

/// <summary>A gallery category of a definition (<c>dgm:cat</c>; SR-SMA-051).</summary>
/// <param name="Type">The category URI (<c>@type</c>).</param>
/// <param name="Priority">The sort priority in the category (<c>@pri</c>).</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record DefinitionCategory(string Type, uint Priority)
{
    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}

/// <summary>A layout definition (<c>dgm:layoutDef</c>; SR-SMA-050). It is immutable.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class LayoutDefinition
{
    private readonly IReadOnlyList<LocalizedText> _titles = [];
    private readonly IReadOnlyList<LocalizedText> _descriptions = [];
    private readonly IReadOnlyList<DefinitionCategory> _categories = [];

    internal LayoutDefinition(LayoutNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Root = root;
    }

    /// <summary>Gets the unique ID (<c>@uniqueId</c>); empty when absent.</summary>
    public string UniqueId { get; internal init; } = string.Empty;

    /// <summary>Gets the minimum version (<c>@minVer</c>), or <see langword="null"/> when absent.</summary>
    public string? MinVersion { get; internal init; }

    /// <summary>Gets the default quick style (<c>@defStyle</c>), or <see langword="null"/> when absent.</summary>
    public string? DefaultStyle { get; internal init; }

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

    /// <summary>Gets the sample data of the gallery (<c>dgm:sampData</c>).</summary>
    public SampleDataModel? SampleData { get; internal init; }

    /// <summary>Gets the sample data of the quick-style gallery (<c>dgm:styleData</c>).</summary>
    public SampleDataModel? StyleData { get; internal init; }

    /// <summary>Gets the sample data of the colors gallery (<c>dgm:clrData</c>).</summary>
    public SampleDataModel? ColorData { get; internal init; }

    /// <summary>Gets the root layout node.</summary>
    public LayoutNode Root { get; }

    /// <summary>Checks the structure and the references of the definition (FR-SMA-079).</summary>
    /// <returns>The errors, each with its element path.</returns>
    public DefinitionValidationResult Validate()
    {
        return DefinitionValidator.Validate(this);
    }

    /// <summary>Gets the entries of the extension list (<c>dgm:extLst</c>) in the order of the file, also those that PowerSharp does not interpret (FR-SMA-032).</summary>
    public IReadOnlyList<ExtensionPayload> Extensions => SmartArtExtensions.Of(Preservation.Payloads);

    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}
