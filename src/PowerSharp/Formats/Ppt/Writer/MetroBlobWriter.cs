// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Media;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Writes the DrawingML of a shape as its <c>metroBlob</c> property, from which a program that knows DrawingML restores what the binary shape cannot hold (FR-PPT-333).</summary>
/// <remarks>
/// The package has the parts and the relationship types that PowerPoint 16.0 writes (measured): <c>drs/shapexml.xml</c> for a shape and <c>drs/e2oDoc.xml</c> for a graphic frame.
/// PowerPoint adds a part <c>drs/downrev.xml</c> with checksums of the binary shape, which [MS-PPT] leaves to the application; this writer has no way to compute them and leaves the
/// part out. Readers of this library compare the shape and the package instead (FR-PPT-291).
/// </remarks>
internal static class MetroBlobWriter
{
    private const string ShapePart = "/drs/shapexml.xml";
    private const string ShapeContentType = "application/vnd.ms-office.DrsShape+xml";
    private const string ShapeRelationship = "http://schemas.microsoft.com/office/2006/relationships/shapeXml";
    private const string FramePart = "/drs/e2oDoc.xml";
    private const string FrameContentType = "application/vnd.ms-office.DrsE2oDoc+xml";
    private const string FrameRelationship = "http://schemas.microsoft.com/office/2006/relationships/graphicFrameDoc";
    private const string MarkupCompatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string FrameName = "graphicFrame";
    private static readonly XNamespace s_presentation = PptxNames.PresentationMl;
    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false };
    private static readonly IPptLossRule[] s_rules =
        [new TextLossRules(), new EffectLossRules(ModelFeatureSource.Instance), new FormattingLossRules(ModelFeatureSource.Instance)];

    /// <summary>Writes the property of a shape that needs it.</summary>
    /// <param name="properties">The properties of the binary shape.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="context">The save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void Write(OfficeArtPropertyWriter properties, Shape shape, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(context);
        if (!CanWrite(shape, context) || shape.Tree is not { } tree)
        {
            return;
        }

        ShapePackageStates? states = context.Presentation.PptShapePackages;
        ReadOnlyMemory<byte>? kept = states?.IsRefused(shape) == true ? null : FindKept(shape);
        if (kept is null && !IsNeeded(shape, context))
        {
            return;
        }

        if (kept is { } same && states?.IsCurrent(shape) == true)
        {
            properties.SetComplex(PropertyIds.MetroBlob, same);
            return;
        }

        using RoundTripPackageWriter package = CreatePackage(shape, context.Presentation, context.Scope);
        if (Write(shape, tree, package, context.Scope) is { } element)
        {
            // Readers take the identifier of the package. That of a shape which only stands for a diagram belongs to another shape of the page.
            if (ShapeWriter.IsStandIn(shape) && context.FileShapeIds.TryGetValue(shape, out uint id))
            {
                element.Descendants(s_presentation + "cNvPr").FirstOrDefault()?.SetAttributeValue("id", id);
            }

            properties.SetComplex(PropertyIds.MetroBlob, kept is { } read && IsUnchanged(read, Compare(element, package), context.Keeper) ? read : Finish(element, package));
        }
    }

    /// <summary>Gets whether a shape is of a kind that this property is written for.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="context">The save.</param>
    /// <returns><see langword="false"/> for a group, a graphic frame that is no table, a medium, and a text that a picture of its own frame stands for.</returns>
    internal static bool CanWrite(Shape shape, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Plan.WritesRoundTripRecords
            && shape is (AutoShape or Connector or PictureFrame or Table)
            && shape is not (MediaFrame or CameraFeedFrame)
            && context.Forms.Get(shape)?.Picture?.Area is null;
    }

    /// <summary>Gets whether the binary shape loses something of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="context">The save.</param>
    /// <returns><see langword="true"/> for a table, whose style has no binary form, for a decorative shape or a title of the alternative text, which have none, and for a shape with a loss of text, format or effects.</returns>
    internal static bool IsNeeded(Shape shape, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (shape is Table || shape.IsDecorative || !string.IsNullOrEmpty(shape.AltTextTitle) || context.Forms.Get(shape) is not null)
        {
            return true;
        }

        var recorder = new PptLossRecorder(context.Presentation, context.Options, DocumentFormat.Ppt);
        recorder.Begin(shape);
        foreach (IPptLossRule rule in s_rules)
        {
            rule.Plan(shape, recorder);
            if (recorder.Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static RoundTripPackageWriter CreatePackage(Shape shape, Presentation presentation, OperationScope scope)
    {
        bool isFrame = shape is GraphicFrame;
        return new RoundTripPackageWriter(
            PartName.Parse(isFrame ? FramePart : ShapePart), isFrame ? FrameContentType : ShapeContentType, isFrame ? FrameRelationship : ShapeRelationship, presentation, scope);
    }

    private static ReadOnlyMemory<byte> Finish(XElement element, RoundTripPackageWriter package)
    {
        using (Stream output = package.Part.OpenWrite())
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new System.Text.UTF8Encoding(false), CloseOutput = false }))
        {
            writer.WriteStartDocument(true);
            element.WriteTo(writer);
            writer.WriteEndDocument();
        }

        return package.Finish();
    }

    // What two packages of a shape are compared by: the XML with the pictures, and the frame.
    private static (string Content, string? Frame) Compare(XElement element, RoundTripPackageWriter package)
    {
        // The number of the shape and its placeholder are in records of their own, and only layouts have the mark of a shape that a person drew.
        XElement plain = new(element);
        plain.Descendants(s_presentation + "cNvPr").FirstOrDefault()?.SetAttributeValue("id", null);
        XElement? properties = plain.Descendants(s_presentation + "nvPr").FirstOrDefault();
        properties?.SetAttributeValue("userDrawn", null);
        properties?.Element(s_presentation + "ph")?.Remove();
        XElement? frame = plain.Descendants().FirstOrDefault(static item => item.Name.LocalName == "xfrm");
        frame?.Remove();
        return (plain.ToString(System.Xml.Linq.SaveOptions.DisableFormatting) + package.DescribePictures(), frame?.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    private static XElement? Write(Shape shape, ShapeTree tree, RoundTripPackageWriter package, OperationScope owner)
    {
        string partName = package.Part.Name.Value;
        using var output = new MemoryStream();

        // What the writers of the page report about the shape is in the report of this save already.
        using (var scope = new OperationScope(owner.Limits, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: owner.Cancellation))
        using (var xml = new PptxXmlWriter(output, scope, partName))
        {
            var writers = new PageShapeWriters(package.Images, package.Hyperlinks);
            PageShapeTreeWriter shapes = writers.ShapeTree;
            var emitter = new PreservedXmlEmitter(scope, readContext: null, partName);
            var session = new PageWriteSession(
                xml,
                emitter,
                AlternateContentLayout.Empty.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, partName),
                ExtensionListHandler.Default,
                PagePartLayout.Empty,
                shapes);
            var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            writers.PlanShape(session, namespaces, tree, shape);
            emitter.StartRoot(xml, PptxNames.SpTree, namespaces);
            session.WriteNode(xml.Writer, shape);
            xml.EndElement();
            xml.Complete();
        }

        output.Position = 0;
        using var reader = XmlReader.Create(output, s_settings);
        var root = XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        XElement? element = root.Elements().FirstOrDefault();
        if (element?.Name == XName.Get("AlternateContent", MarkupCompatibility))
        {
            // The programs that read this property know the choice.
            element = element.Elements(XName.Get("Choice", MarkupCompatibility)).FirstOrDefault()?.Elements().FirstOrDefault();
        }

        if (element is null || element.Name.Namespace != s_presentation)
        {
            return null;
        }

        XName name = element.Name.LocalName == FrameName ? s_presentation + "E2oFrame" : element.Name;
        string[] used = [.. element.DescendantsAndSelf().SelectMany(static item => item.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).Select(static attribute => attribute.Name.NamespaceName).Append(item.Name.NamespaceName)).Distinct()];
        return new XElement(
            name,
            root.Attributes().Where(attribute => attribute.IsNamespaceDeclaration && used.Contains(attribute.Value)),
            element.Attributes(),
            element.Nodes());
    }

    // The reader keeps the package among the properties that the model has no place for.
    private static ReadOnlyMemory<byte>? FindKept(Shape shape)
    {
        if (PreservedRecords.Find(shape, Drawing.PreservedRecords.UnmappedPropertiesName) is not { } table)
        {
            return null;
        }

        var properties = new OfficeArtPropertyWriter();
        properties.AddPreserved(table.Span, static id => id == PropertyIds.MetroBlob);
        return properties.GetComplex(PropertyIds.MetroBlob);
    }

    private static bool IsUnchanged(ReadOnlyMemory<byte> kept, (string Content, string? Frame) now, RoundTripKeeper keeper)
    {
        (RoundTripPayloads payloads, Presentation presentation, OperationScope scope) = keeper.Open();

        // With an overhang, the package describes a binary shape that is a picture of the effects. The one of this writer has the frame of the shape itself.
        if (MetroBlobReader.Read(payloads, presentation, kept, 0) is not { Shape: { } shape, Overhang: null })
        {
            return false;
        }

        ShapeTree tree = presentation.Masters[0].Layouts[0].Shapes;
        tree.Shapes.Add(shape);
        try
        {
            using RoundTripPackageWriter package = CreatePackage(shape, presentation, scope);
            if (Write(shape, tree, package, scope) is not { } element)
            {
                return false;
            }

            // The frame of the binary shape counts for a reader. A placeholder with the frame of its master has none in the model.
            (string content, string? frame) = Compare(element, package);
            return content == now.Content && (frame is null || now.Frame is null || frame == now.Frame);
        }
        finally
        {
            _ = tree.Shapes.Remove(shape);
        }
    }
}
