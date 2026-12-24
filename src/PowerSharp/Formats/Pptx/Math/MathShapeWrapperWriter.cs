// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// Writes the shape-level <c>mc:AlternateContent</c> around the shapes with math of a page (spec 19 sections 5.1 and 6.8, SR-MTH-005 to SR-MTH-008, FR-MTH-213, T19.04.02, T19.04.03).
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the block is.</b> Around each shape or table with an equation, not around its group, as PowerPoint writes it. The choice holds the shape. A shape that was read in a block keeps the block:
/// <see cref="AlternateContentShapeWriter"/> writes it, and asks here for a new fallback when <see cref="IsFallbackCurrent"/> says that the old one shows other math.
/// </para>
/// <para>
/// <b>Picture.</b> The fallback of PowerPoint 16.0 (build 20625) repeats the non-visual properties, with every lock set but <c>noGrp</c> and <c>noSelect</c>, and the transform, geometry, line and effects of the shape; its
/// fill is the picture, it has no <c>p:style</c>, and its text is one space without a fill.
/// </para>
/// <para>
/// <b>Linear text.</b> The shape as in the choice, with a run of UnicodeMath in the place of each equation. PowerPoint writes this one for notes pages, and so does the save, whatever the policy.
/// </para>
/// </remarks>
internal sealed class MathShapeWrapperWriter
{
    /// <summary>The resolution of the fallback pictures (FR-MTH-212).</summary>
    public const int PictureDotsPerInch = 192;

    private static readonly XmlReaderSettings s_settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        ConformanceLevel = ConformanceLevel.Fragment,
    };

    private readonly MathFallbackPolicy _policy;
    private readonly Func<Shape, string?>? _picture;

    /// <summary>Initializes the writer of one part.</summary>
    /// <param name="policy">What the fallbacks are.</param>
    /// <param name="picture">Renders a shape and gives the relationship of the part to the picture, or <see langword="null"/> when it cannot; <see langword="null"/> without a service.</param>
    public MathShapeWrapperWriter(MathFallbackPolicy policy, Func<Shape, string?>? picture = null)
    {
        _policy = policy;
        _picture = picture;
    }

    /// <summary>Gets a value indicating whether a fallback is written at all.</summary>
    public bool WritesFallback => _policy != MathFallbackPolicy.None;

    /// <summary>Writes a shape that has math and no block of its own in a new block.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the shape was written; <see langword="false"/> when it needs no block.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public bool TryWrite(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (shape is GroupShape || services.Emitter.IsLinearMath || !MathShapeWrapperReader.HasMath(shape) || IsInsideWrittenBlock(shape))
        {
            return false;
        }

        XmlWriter xml = services.Writer.Writer;
        xml.WriteStartElement(MathNamespaces.MarkupCompatibilityPrefix, "AlternateContent", MathNamespaces.MarkupCompatibility);
        xml.WriteStartElement(MathNamespaces.MarkupCompatibilityPrefix, "Choice", MathNamespaces.MarkupCompatibility);
        xml.WriteAttributeString("xmlns", MathNamespaces.ItemPrefix, XNamespace.Xmlns.NamespaceName, MathItem.ElementNamespace);
        xml.WriteAttributeString("Requires", MathNamespaces.ItemPrefix);
        ShapeTreeWriter.WriteShape(services, shape);
        xml.WriteEndElement();
        if (WritesFallback)
        {
            xml.WriteStartElement(MathNamespaces.MarkupCompatibilityPrefix, "Fallback", MathNamespaces.MarkupCompatibility);
            WriteFallback(services, shape);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        return true;
    }

    /// <summary>Writes the content of the <c>mc:Fallback</c> of a shape: the shape with a picture or with linear text.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void WriteFallback(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        bool hasMath = MathShapeWrapperReader.HasMath(shape);
        if (hasMath && _policy == MathFallbackPolicy.Picture && MathGraphicFrameWrapper.CanBePicture(shape) && _picture?.Invoke(shape) is { } relationship)
        {
            string? around = services.MathPicture;
            services.MathPicture = relationship;
            try
            {
                ShapeTreeWriter.WriteShape(services, shape);
            }
            finally
            {
                services.MathPicture = around;
            }

            Report(services, shape, DiagnosticDescriptors.FallbackPictureRegeneratedBecauseMathChanged);
            return;
        }

        bool wasLinear = services.Emitter.IsLinearMath;
        services.Emitter.IsLinearMath = true;
        try
        {
            ShapeTreeWriter.WriteShape(services, shape);
        }
        finally
        {
            services.Emitter.IsLinearMath = wasLinear;
        }

        if (hasMath)
        {
            Report(services, shape, DiagnosticDescriptors.MathConvertedToLinearText);
        }
    }

    /// <summary>Writes the text body of a picture fallback: one space without a fill.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public static void WritePictureText(PptxXmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.StartElement("p", "txBody");
        writer.StartElement("a", "bodyPr");
        writer.EndElement();
        writer.StartElement("a", "lstStyle");
        writer.EndElement();
        writer.StartElement("a", "p");
        writer.StartElement("a", "r");
        writer.StartElement("a", "rPr");
        writer.StartElement("a", "noFill");
        writer.EndElement();
        writer.EndElement();
        writer.StartElement("a", "t");
        writer.Writer.WriteString(" ");
        writer.EndElement();
        writer.EndElement();
        writer.EndElement();
        writer.EndElement();
    }

    /// <summary>Writes the fill of a picture fallback: the picture, stretched over the shape.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <param name="relationship">The relationship to the picture.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WritePictureFill(PptxXmlWriter writer, string relationship)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(relationship);
        writer.StartElement("a", "blipFill");
        writer.StartElement("a", "blip");
        writer.Writer.WriteAttributeString("r", "embed", PptxNames.Relationships, relationship);
        writer.EndElement();
        writer.StartElement("a", "stretch");
        writer.StartElement("a", "fillRect");
        writer.EndElement();
        writer.EndElement();
        writer.EndElement();
    }

    /// <summary>Gets the formatting of the linear text of an equation: the drawing properties of its first run that has any.</summary>
    /// <param name="content">The equation.</param>
    /// <returns>The properties, or <see langword="null"/> when no run has any.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static RunProperties? FindFormatting(MathContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        RunProperties? found = null;
        MathWriter.Visit(content, node => found ??= (node as MathRun)?.DeclaredDrawingProperties);
        return found;
    }

    /// <summary>Tells whether the block of a shape is one for math: its selected choice requires the namespace of <c>a14:m</c> and held math, or the shape has math now.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="branch">The selected branch as read.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static bool IsMathBlock(Shape shape, XElement branch)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(branch);
        return shape.AlternateContent is { } info && MathShapeWrapperReader.RequiresMath(info) && (MathShapeWrapperReader.HasMath(shape) || Items(branch).Any());
    }

    /// <summary>Tells whether the fallback of a block still shows the math of its shape: the shape has the equations that the selected branch had, in their order, and none was edited (SR-MTH-008).</summary>
    /// <param name="shape">The shape as it is now.</param>
    /// <param name="branch">The selected branch as read.</param>
    /// <returns><see langword="true"/> when the fallback can stay.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static bool IsFallbackCurrent(Shape shape, XElement branch)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(branch);
        XElement[] read = [.. Items(branch)];
        int index = 0;
        foreach (PreservedPayload? element in MathShapeWrapperReader.GetElements(shape))
        {
            if (index == read.Length || element is null || !IsSame(read[index++], element))
            {
                return false;
            }
        }

        return index == read.Length;
    }

    private static IEnumerable<XElement> Items(XElement branch)
    {
        return branch.Descendants(XName.Get(MathItem.ElementName, MathItem.ElementNamespace));
    }

    // The names, attributes and text of two elements. Where a prefix is declared makes no difference, nor do the relationship identifiers, which a clone maps to those of its part.
    private static bool IsSame(XElement read, PreservedPayload payload)
    {
        var namespaces = new XmlNamespaceManager(new NameTable());
        foreach (PreservedNamespace declared in payload.Namespaces)
        {
            namespaces.AddNamespace(declared.Prefix, declared.NamespaceUri);
        }

        using var reader = XmlReader.Create(new StringReader(payload.Text ?? string.Empty), s_settings, new XmlParserContext(null, namespaces, null, XmlSpace.None));
        return XNode.DeepEquals(Normalize(read), Normalize(XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace)));
    }

    private static XElement Normalize(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration || OoxmlNamespaces.ToTransitional(attribute.Name.NamespaceName) == PptxNames.Relationships).Remove();
        return copy;
    }

    // A shape whose own block could not be written is written on its own, so only the blocks of the groups around it count.
    private static bool IsInsideWrittenBlock(Shape shape)
    {
        return shape.Parent is Shape group && MathShapeWrapperReader.IsWrapped(group);
    }

    private static void Report(ShapeWriteServices services, Shape shape, DiagnosticDescriptor descriptor)
    {
        services.Writer.Scope.Diagnostics.Report(descriptor, new DiagnosticLocation(PartName: services.Writer.PartName), default, shape.Id.ToString(CultureInfo.InvariantCulture));
    }
}
