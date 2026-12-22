// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;

namespace PowerSharp.SmartArt;

/// <content>Which built-in layout and styles the diagram has (FR-SMA-002).</content>
public sealed partial class SmartArtDiagram
{
    /// <summary>Gets the built-in layout with the identifier of the diagram's layout definition, or <see cref="SmartArtLayout.Custom"/>. The definition itself stays the one of the file (FR-SMA-003).</summary>
    public SmartArtLayout Layout => SmartArtLibrary.BuiltIn.IdentifyLayout(Definitions?.Layout?.UniqueId ?? DocumentProperties?.LayoutTypeId ?? string.Empty);

    /// <summary>Gets the built-in color style with the identifier of the diagram's colors definition, or <see langword="null"/> when it is not a built-in one.</summary>
    public SmartArtColorStyle? ColorStyle => SmartArtLibrary.BuiltIn.IdentifyColors(Definitions?.Colors?.UniqueId ?? DocumentProperties?.ColorsTypeId ?? string.Empty);

    /// <summary>Gets the built-in quick style with the identifier of the diagram's quick-style definition, or <see langword="null"/> when it is not a built-in one.</summary>
    public SmartArtQuickStyle? QuickStyle => SmartArtLibrary.BuiltIn.IdentifyQuickStyle(Definitions?.QuickStyle?.UniqueId ?? DocumentProperties?.QuickStyleTypeId ?? string.Empty);

    // PowerPoint uses the identifiers of the document point when a definition part is missing.
    internal PointPropertySet? DocumentProperties => Data.Points.FirstOrDefault(static point => point.Type == PointType.Document)?.PropertySet;
}
