// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Gives the shapes that came out of <c>mc:AlternateContent</c> their <see cref="AlternateContentInfo"/> (spec 09 section 5.6, SR-SHP-070, SR-SHP-075,
/// FR-SHP-009): the second half of the alternate-content read of a shape tree, once the part is complete.
/// </summary>
/// <remarks>
/// <para>
/// <b>What the markup-compatibility layer already did.</b> While the shape tree is read, the markup-compatibility reader of the part (spec 06 section 6.7)
/// selects the first <c>mc:Choice</c> whose <c>Requires</c> prefixes all resolve, in the scope of that <c>mc:Choice</c>, to namespaces the PPTX reader
/// understands (<see cref="PptxUnderstoodNamespaces"/>), else the <c>mc:Fallback</c>, and shows the shape of that branch in place of the block, so the
/// <see cref="ShapeTreeReader"/> creates the model class of that shape (SR-SHP-070). Attributes of shape elements in ignorable namespaces
/// (<c>mc:Ignorable</c>, SR-SHP-075) never reach the shape reader; the reader of the part keeps them and the writer puts them back. The preserver of the part
/// (<see cref="AlternateContentPreserver"/>) keeps the whole block as a payload of the tree or group that holds it, with every branch, and binds the shapes
/// of the selected branch to it.
/// </para>
/// <para>
/// <b>What this class adds.</b> <see cref="Apply"/> runs once per part, after <see cref="AlternateContentPreserver.Complete"/> (the page mapper calls it). For
/// each block whose selected branch produced a shape at the level of the block it sets <see cref="Shape.AlternateContent"/> of that shape: the block (the
/// payload that holds the whole element), the <c>Requires</c> prefixes of the selected <c>mc:Choice</c> with the namespaces they resolve to, in attribute
/// order (none when the fallback is selected), and the kind of the shape in <c>mc:Fallback</c> (the kind of the modeled shape itself when the fallback is
/// selected). The prefixes are the ones the markup-compatibility layer resolved to select the branch (<see cref="AlternateContentBlock.SelectedRequires"/>),
/// in the scope of the <c>mc:Choice</c>, whether they are declared on <c>mc:AlternateContent</c>, on an ancestor of it or on the <c>mc:Choice</c> itself.
/// The raw XML of the block cannot be asked: it repeats only the declarations that the reader stack lists, and the namespace-normalizing reader of the part
/// lists none.
/// </para>
/// <para>
/// <b>One shape per branch.</b> The model has one shape for a block (SR-SHP-070). A selected branch that holds more than one shape is read as written, every
/// shape in its place, but only the first carries the information; the block is reported once with PS0652. A block whose selected branch holds no shape, or
/// that selects no branch (PS2111, reported by the reader of the part), gives no information. A block nested inside the selected branch of another is
/// described for the shapes of its own selected branch; the outer block then has no shape at its level.
/// </para>
/// <para>
/// <b>Fallback kind.</b> The kind of the fallback shape is decided from its first element and what is inside it, without modelling it: <c>p:sp</c> is an auto
/// shape, or a text box when <c>p:cNvSpPr</c> says <c>txBox</c>; <c>p:grpSp</c> a group; <c>p:cxnSp</c> a connector; <c>p:pic</c> a picture, or an audio or video
/// frame when it holds <c>a:audioFile</c>, <c>a:wavAudioFile</c>, <c>a:audioCd</c>, <c>a:videoFile</c> or <c>a:quickTimeFile</c>; <c>p:graphicFrame</c> the
/// kind its <c>a:graphicData@uri</c> names (an unknown frame for another URI and for a legacy drawing, whose VML target is not known here); a content part
/// an unknown content part (the target is not known here); every other element an unknown shape. A <c>mc:Fallback</c> without an element gives no fallback kind.
/// </para>
/// </remarks>
internal static class AlternateContentShapeReader
{
    private const string P14Namespace = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string MalformedMessage = "Malformed mc:AlternateContent: ";

    // PS0652 of chapter 06, a warning of the category SourceCorruption: its descriptor is internal to the packaging layer, which reports the malformed blocks.
    private static readonly DiagnosticCode s_malformedCode = DiagnosticCode.Parse("PS0652", CultureInfo.InvariantCulture);

    private static readonly XmlReaderSettings s_settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    /// <summary>Sets <see cref="Shape.AlternateContent"/> of the shapes that the alternate-content blocks of a part produced.</summary>
    /// <param name="layout">The blocks of the part, from <see cref="AlternateContentPreserver.Complete"/>.</param>
    /// <param name="scope">The operation of the read, which receives PS0652.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <returns>The number of shapes that received the information.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    public static int Apply(AlternateContentLayout layout, OperationScope scope, string? partName)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(scope);
        int described = 0;
        foreach (AlternateContentBlock block in layout.Blocks)
        {
            if (!block.IsResolved)
            {
                continue;
            }

            Shape? modeled = null;
            int shapes = 0;
            foreach (AlternateContentItem item in block.Items)
            {
                if (item.Node is Shape shape)
                {
                    shapes++;
                    modeled ??= shape;
                }
            }

            if (modeled is null)
            {
                continue;
            }

            if (shapes > 1)
            {
                ReportSeveralShapes(scope, partName, block, shapes);
            }

            if (modeled.AlternateContent is not null)
            {
                continue;
            }

            modeled.AlternateContent = Describe(block, modeled);
            described++;
        }

        return described;
    }

    /// <summary>Describes the block that a shape of its selected branch was read from.</summary>
    /// <param name="block">The block.</param>
    /// <param name="modeled">The shape that the selected branch produced.</param>
    /// <returns>The information.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The block selects no branch.</exception>
    internal static AlternateContentInfo Describe(AlternateContentBlock block, Shape modeled)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(modeled);
        bool fallbackSelected = block.SelectedChoice == PreservedMceContext.FallbackChoice;
        return new AlternateContentInfo(
            block.Payload,
            block.SelectedRequires,
            fallbackSelected ? modeled.Kind : ReadFallbackKind(block.Record.RawXml));
    }

    private static void ReportSeveralShapes(OperationScope scope, string? partName, AlternateContentBlock block, int shapes)
    {
        if (!scope.Diagnostics.IsEnabled(s_malformedCode, DiagnosticSeverity.Warning))
        {
            return;
        }

        scope.Diagnostics.Report(
            new Diagnostic
            {
                Code = s_malformedCode,
                Severity = DiagnosticSeverity.Warning,
                Category = DiagnosticCategory.SourceCorruption,
                Message = MalformedMessage + "the selected branch holds "
                    + shapes.ToString(CultureInfo.InvariantCulture)
                    + " shapes and a block has one; only the first is described by AlternateContentInfo.",
                Location = new DiagnosticLocation(PartName: partName),
            },
            string.Create(CultureInfo.InvariantCulture, $"PS0652:shapes:{block.Ordinal}"));
    }

    // The kind of the first element of the first mc:Fallback of the block, or null when the block has none.
    private static ShapeKind? ReadFallbackKind(string rawXml)
    {
        using XmlReader reader = SafeXml.TryCreatePieceReader(rawXml, s_settings) ?? XmlReader.Create(new StringReader(rawXml), s_settings);
        if (!reader.Read() || reader.NodeType != XmlNodeType.Element || reader.IsEmptyElement)
        {
            return null;
        }

        int blockDepth = reader.Depth;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > blockDepth)
        {
            if (reader.NodeType == XmlNodeType.Element
                && string.Equals(reader.NamespaceURI, PptxNames.MarkupCompatibility, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, "Fallback", StringComparison.Ordinal))
            {
                return ReadFirstElementKind(reader);
            }

            reader.Skip();
        }

        return null;
    }

    // The reader is on mc:Fallback. The kind of its first element, or null when it has none.
    private static ShapeKind? ReadFirstElementKind(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return null;
        }

        int depth = reader.Depth;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                return ClassifyElement(reader);
            }

            reader.Skip();
        }

        return null;
    }

    // Classifies the element the reader is on.
    private static ShapeKind ClassifyElement(XmlReader reader)
    {
        using XmlReader subtree = reader.ReadSubtree();
        return Classify(subtree);
    }

    // The reader is on the start tag of the element that is the fallback shape (a subtree reader).
    private static ShapeKind Classify(XmlReader reader)
    {
        _ = reader.Read();
        string namespaceUri = OoxmlNamespaces.ToTransitional(reader.NamespaceURI);
        string localName = reader.LocalName;
        if (string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal))
        {
            switch (localName)
            {
                case PptxNames.Sp:
                    return IsTextBox(reader) ? ShapeKind.TextBox : ShapeKind.AutoShape;
                case PptxNames.GrpSp:
                    return ShapeKind.Group;
                case PptxNames.CxnSp:
                    return ShapeKind.Connector;
                case PptxNames.Pic:
                    return ClassifyPicture(reader);
                case PptxNames.GraphicFrame:
                    return ClassifyGraphicFrame(reader);
                case PptxNames.ContentPart:
                    return ShapeKind.UnknownContentPart;
                default:
                    return ShapeKind.UnknownShape;
            }
        }

        if (string.Equals(namespaceUri, P14Namespace, StringComparison.Ordinal) && string.Equals(localName, PptxNames.ContentPart, StringComparison.Ordinal))
        {
            return ShapeKind.UnknownContentPart;
        }

        return ShapeKind.UnknownShape;
    }

    // p:cNvSpPr@txBox of the shape.
    private static bool IsTextBox(XmlReader reader)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && string.Equals(reader.LocalName, "cNvSpPr", StringComparison.Ordinal)
                && string.Equals(OoxmlNamespaces.ToTransitional(reader.NamespaceURI), PptxNames.PresentationMl, StringComparison.Ordinal))
            {
                string? value = reader.GetAttribute("txBox");
                return string.Equals(value, "1", StringComparison.Ordinal) || string.Equals(value, "true", StringComparison.Ordinal);
            }
        }

        return false;
    }

    private static ShapeKind ClassifyPicture(XmlReader reader)
    {
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element
                || !string.Equals(OoxmlNamespaces.ToTransitional(reader.NamespaceURI), PptxNames.DrawingMl, StringComparison.Ordinal))
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case "audioFile":
                case "wavAudioFile":
                case "audioCd":
                    return ShapeKind.Audio;
                case "videoFile":
                case "quickTimeFile":
                    return ShapeKind.Video;
                default:
                    break;
            }
        }

        return ShapeKind.Picture;
    }

    private static ShapeKind ClassifyGraphicFrame(XmlReader reader)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && string.Equals(reader.LocalName, "graphicData", StringComparison.Ordinal)
                && string.Equals(OoxmlNamespaces.ToTransitional(reader.NamespaceURI), PptxNames.DrawingMl, StringComparison.Ordinal))
            {
                return GraphicDataUriTable.TryGetKind(reader.GetAttribute("uri"), out GraphicDataKind kind) ? ToShapeKind(kind) : ShapeKind.UnknownGraphicFrame;
            }
        }

        return ShapeKind.UnknownGraphicFrame;
    }

    private static ShapeKind ToShapeKind(GraphicDataKind kind)
    {
        return kind switch
        {
            GraphicDataKind.Table => ShapeKind.Table,
            GraphicDataKind.Chart or GraphicDataKind.ChartEx => ShapeKind.Chart,
            GraphicDataKind.SmartArt => ShapeKind.SmartArt,
            GraphicDataKind.Ole => ShapeKind.OleObject,
            GraphicDataKind.SlideZoom => ShapeKind.SlideZoom,
            GraphicDataKind.SectionZoom => ShapeKind.SectionZoom,
            GraphicDataKind.SummaryZoom => ShapeKind.SummaryZoom,
            GraphicDataKind.Model3D => ShapeKind.Model3D,

            // A legacy drawing is a legacy diagram only when it refers to a VML diagram, which the block does not say.
            _ => ShapeKind.UnknownGraphicFrame,
        };
    }
}
