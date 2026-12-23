// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>What the document says about graphics for people who cannot see them.</summary>
/// <param name="IsArtifact">Whether they are decoration.</param>
/// <param name="IsTagged">Whether the structure has them.</param>
/// <param name="AltText">The description, or <see langword="null"/>.</param>
internal readonly record struct GraphicsAccess(bool IsArtifact, bool IsTagged, string? AltText);

/// <summary>
/// Marks graphics as decorative and gives pictures their alt text (spec 31 FR-IMP-302, SR-IMP-020, T31.21.04). Without a structure all lines and rectangles count as untagged.
/// </summary>
/// <param name="structure">The structure, or <see langword="null"/>.</param>
internal sealed class AccessibilityMapper(StructureTree? structure)
{
    /// <summary>Reads what the document says about a mark.</summary>
    /// <param name="mark">The mark.</param>
    /// <returns>The result.</returns>
    public GraphicsAccess Read(PageMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        MarkedContentScope? scope = mark.Scope;
        if (scope is null)
        {
            return default;
        }

        StructureElement? element = structure?.Find(scope);
        if (scope.IsArtifact || element?.Find(StructureKind.Artifact) is not null)
        {
            return new GraphicsAccess(true, false, null);
        }

        string? text = element?.Find(StructureKind.Figure)?.Alternate;
        text = string.IsNullOrWhiteSpace(text) ? scope.Alternate : text;
        text = string.IsNullOrWhiteSpace(text) ? scope.ActualText : text;
        return new GraphicsAccess(false, element is not null, string.IsNullOrWhiteSpace(text) ? null : text);
    }

    /// <summary>Writes what the document says to a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="access">What the document says.</param>
    public static void Apply(in NamedShape shape, in GraphicsAccess access)
    {
        bool isRule = shape.Kind is PathConverter.RectangleKind or PathConverter.ConnectorKind;
        if (access.IsArtifact || (isRule && !access.IsTagged && access.AltText is null))
        {
            shape.Shape.AltText = null;
            shape.Shape.IsDecorative = true;
        }
        else if (access.AltText is { } text && PdfImportRun.Clean(text) is { } clean)
        {
            shape.Shape.AltText = clean;
        }
    }
}
