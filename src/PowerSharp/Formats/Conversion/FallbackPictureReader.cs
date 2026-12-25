// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Conversion;

/// <summary>Finds the picture that a file has for programs that do not know a shape: that of the <c>mc:Fallback</c> branch the shape was read with.</summary>
/// <remarks>Mostly nothing else of the document shows the picture, and then it is no image of the model; its bytes are read from the package that the presentation was loaded from.</remarks>
internal static class FallbackPictureReader
{
    private const string MarkupCompatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string RelationshipsSuffix = "/relationships";

    /// <summary>Reads the first picture of the fallback of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The picture, or <see langword="null"/> when the shape was read without a fallback, it has no picture that can be found, or a redaction masked what the picture shows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    internal static FramePicture? Read(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape.AlternateContent is not { IsFallbackSelected: false, Block: { Text: { } text } block } || shape is ChartFrame { IsFallbackRedacted: true })
        {
            return null;
        }

        var names = new NameTable();
        var namespaces = new XmlNamespaceManager(names);
        foreach (PreservedNamespace declaration in block.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns"))
            {
                namespaces.AddNamespace(declaration.Prefix, declaration.NamespaceUri);
            }
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, NameTable = names };
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), settings, new XmlParserContext(names, namespaces, null, XmlSpace.None));
            if (!reader.ReadToFollowing("Fallback", MarkupCompatibility))
            {
                return null;
            }

            using XmlReader fallback = reader.ReadSubtree();
            while (fallback.Read())
            {
                if (fallback.NodeType == XmlNodeType.Element && fallback.LocalName == "blip" && FindRelationship(fallback) is { } id)
                {
                    return FindPart(shape, id) is { } part ? Create(shape, part, ReadFillRect(fallback)) : null;
                }
            }
        }
        catch (XmlException)
        {
            // A block that cannot be read has no picture.
        }

        return null;
    }

    private static FramePicture Create(Shape shape, OpcPart part, RelativeRect? area)
    {
        string name = part.Name.Value;
        if (shape.Presentation!.Images.FirstOrDefault(image => image.SourcePartNames.Contains(name, StringComparer.OrdinalIgnoreCase)) is { } known)
        {
            return new FramePicture(new PictureFill(new Blip(known.Reference)), default, area, FramePictureSource.Fallback);
        }

        using Stream content = part.OpenRead();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return new FramePicture(null, copy.ToArray(), area, FramePictureSource.Fallback);
    }

    // The picture of a text with equations reaches beyond the box of its shape by negative offsets.
    private static RelativeRect? ReadFillRect(XmlReader blip)
    {
        while (blip.Read() && !(blip.NodeType == XmlNodeType.EndElement && blip.LocalName == "blipFill"))
        {
            if (blip.NodeType == XmlNodeType.Element && blip.LocalName == "fillRect")
            {
                return new RelativeRect(SideOf(blip, "l"), SideOf(blip, "t"), SideOf(blip, "r"), SideOf(blip, "b"));
            }
        }

        return null;
    }

    // ST_Percentage: thousandths of a percent, or a number with a percent sign.
    private static Ratio SideOf(XmlReader fillRect, string name)
    {
        string? value = fillRect.GetAttribute(name);
        return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int units) ? new Ratio(units)
            : value is not null && Ratio.TryParse(value, CultureInfo.InvariantCulture, out Ratio ratio) ? ratio : Ratio.Zero;
    }

    private static string? FindRelationship(XmlReader blip)
    {
        while (blip.MoveToNextAttribute())
        {
            if (blip.LocalName == "embed" && blip.NamespaceURI.EndsWith(RelationshipsSuffix, StringComparison.Ordinal))
            {
                return blip.Value;
            }
        }

        return null;
    }

    // The part that a relationship of the page of the shape targets, in the package that the page was read from.
    private static OpcPart? FindPart(Shape shape, string relationshipId)
    {
        return shape.Tree?.Parent is SlideBase page
            && shape.Presentation?.SourcePackage is { } package
            && package.Pages.TryGetValue(page, out SourcePage? source)
            && package.Content.Tracker is { } tracker
            && tracker.TryGetPart(source.Part.Name, out SourcePart? part)
            && part!.Relationships.FirstOrDefault(relationship => relationship.Id == relationshipId)?.ResolvedTarget is { } target
                ? package.Package.GetPart(target)
                : null;
    }
}
