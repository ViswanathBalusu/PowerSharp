// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Objects;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>
/// Writes a control that was not read (spec 15 sections 4.9 and 5.3): its property-bag part, the relationship of the slide, and its element in the form that PowerPoint writes, with the picture in the branch for
/// consumers without VML.
/// </summary>
internal static class ActiveXControlWriter
{
    /// <summary>The namespace of markup compatibility.</summary>
    internal const string Mce = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private const string Ax = "http://schemas.microsoft.com/office/2006/activeX";
    private const string ContentType = "application/vnd.ms-office.activeX+xml";
    private const string RelationshipType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "control";

    /// <summary>Writes <c>p:controls</c> for a slide whose file had none.</summary>
    /// <param name="session">The write.</param>
    /// <param name="page">The page.</param>
    /// <param name="images">What creates the relationships of the part.</param>
    /// <param name="parts">The parts of the save.</param>
    public static void Write(PageWriteSession session, SlideBase page, IBlipWriteHost images, ClonedParts parts)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(page);
        if (page is not Slide { ControlsOrNull: { Count: > 0 } controls })
        {
            return;
        }

        XNamespace p = PptxNames.PresentationMl;
        var element = new XElement(p + PptxNames.Controls, CreateElements(session, page, controls, images, parts));
        element.WriteTo(session.Writer.Writer);
    }

    /// <summary>Adds the parts of new controls and gives their elements.</summary>
    /// <param name="session">The write.</param>
    /// <param name="page">The page.</param>
    /// <param name="controls">The controls.</param>
    /// <param name="images">What creates the relationships of the part.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <returns>One <c>mc:AlternateContent</c> for each control.</returns>
    public static List<XElement> CreateElements(PageWriteSession session, SlideBase page, IEnumerable<ActiveXControl> controls, IBlipWriteHost images, ClonedParts parts)
    {
        uint id = page.Shapes.Descendants().Where(static shape => shape.HasId).Select(static shape => shape.Id).DefaultIfEmpty(1u).Max();
        var elements = new List<XElement>();
        foreach (ActiveXControl control in controls)
        {
            PartName name = parts.Add(PartKind.ActiveXControl, ContentType, "xml", WritePart(control), "/ppt/activeX/activeX");
            string relationshipId = images.CarryRelationship(new Relationship(string.Empty, RelationshipType, name.Value, TargetMode.Internal) { ResolvedTarget = name })!;
            elements.Add(CreateElement(session, page, control, relationshipId, ++id, images));
        }

        return elements;
    }

    private static XElement CreateElement(PageWriteSession session, SlideBase page, ActiveXControl control, string relationshipId, uint id, IBlipWriteHost images)
    {
        XNamespace p = PptxNames.PresentationMl;
        XNamespace mc = Mce;
        XElement Control()
        {
            // The size in the control is in whole hundredths of a millimeter.
            const long unit = WindowsMediaPlayerTemplate.EmuPerHimetric;
            return new XElement(
                p + "control",
                new XAttribute("name", OoxmlValues.EncodeXstring(control.Name)),
                new XAttribute(XName.Get("id", PptxNames.Relationships), relationshipId),
                new XAttribute("imgW", (control.Frame.Width.Emu / unit * unit).ToString(CultureInfo.InvariantCulture)),
                new XAttribute("imgH", (control.Frame.Height.Emu / unit * unit).ToString(CultureInfo.InvariantCulture)));
        }

        XElement withPicture = Control();
        if (control.Fallback is { } fill)
        {
            XElement picture = PreviewPicture.GetOrAdd(withPicture);
            XElement properties = picture.Element(p + "nvPicPr")!.Element(p + "cNvPr")!;
            properties.SetAttributeValue("id", id.ToString(CultureInfo.InvariantCulture));
            properties.SetAttributeValue("name", OoxmlValues.EncodeXstring(control.Name));
            ShapeFrame frame = control.Frame;
            PreviewPicture.SetTransform(picture, new DeclaredTransform(frame.Offset, frame.Extent, frame.Rotation, frame.FlipHorizontal, frame.FlipVertical));
            PreviewPicture.SetFill(picture, session.Writer, fill, KeptImageWriteHost.For(images, page), details: null);
        }

        return new XElement(
            mc + "AlternateContent",
            new XAttribute(XNamespace.Xmlns + "mc", Mce),
            new XElement(mc + "Choice", new XAttribute(XNamespace.Xmlns + "v", "urn:schemas-microsoft-com:vml"), new XAttribute("Requires", "v"), Control()),
            new XElement(mc + "Fallback", withPicture));
    }

    private static byte[] WritePart(ActiveXControl control)
    {
        XNamespace ax = Ax;
        var root = new XElement(
            ax + "ocx",
            new XAttribute(XNamespace.Xmlns + "ax", Ax),
            new XAttribute(XNamespace.Xmlns + "r", PptxNames.Relationships),
            new XAttribute(ax + "classid", control.ClassId.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant()),
            new XAttribute(ax + "persistence", "persistPropertyBag"),
            control.WrittenProperties.Select(property => new XElement(ax + "ocxPr", new XAttribute(ax + "name", property.Name), new XAttribute(ax + "value", property.Value ?? string.Empty))));
        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CheckCharacters = false }))
        {
            new XDocument(root).Save(writer);
        }

        return output.ToArray();
    }
}
