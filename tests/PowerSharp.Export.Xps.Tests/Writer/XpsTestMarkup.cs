// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Helpers of the tests of the brush writers (S28.04): a page written by the page emitter and read back with <see cref="XDocument"/>, and the compact tree
/// <c>Name[a=v;b=w](children)</c> that the tests compare, without the namespace declarations.
/// </summary>
internal static class XpsTestMarkup
{
    public const string MsXpsNamespace = "http://schemas.microsoft.com/xps/2005/06";

    public static readonly SizeF PageSize = new(960f, 540f);

    public static readonly ColorF Red = new(1f, 0f, 0f, 1f);

    public static readonly ColorF Blue = new(0f, 0f, 1f, 1f);

    public static GradientStops RedBlue()
    {
        return GradientStops.Create([new GradientStop(0f, Red), new GradientStop(1f, Blue)]);
    }

    public static Path Rectangle(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    public static DisplayListBuilder Builder()
    {
        return new DisplayListBuilder(PageSize);
    }

    public static void Fill(DisplayListBuilder builder, Path path, Paint paint, FillRule rule = FillRule.NonZero)
    {
        builder.FillPath(builder.AddPath(path), builder.AddPaint(paint), rule);
    }

    /// <summary>Writes a page with the emitter and returns the markup; the page has <c>FixedPage.Resources</c> when the resources or the shared content ask for it.</summary>
    public static XDocument Emit(
        DisplayList display,
        XpsContentHandler? content = null,
        XpsPageBrushResources? resources = null,
        XpsImageSourceResolver? images = null,
        XpsSharedContent? shared = null,
        XpsVariant variant = XpsVariant.MsXps)
    {
        string? remote = shared is not null && shared.UsesSharedContent(display) ? shared.PartName : null;
        Action<XmlWriter, string>? writeResources = resources is null && remote is null
            ? null
            : (xml, ns) => (resources ?? XpsPageBrushResources.Scan(display, variant)).Write(xml, ns, display, content, images, remote);
        using var stream = new MemoryStream();
        using (var writer = FixedPageWriter.Begin(variant, 960d, 540d, null, null, stream, writeResources))
        {
            var emitter = new XpsPageEmitter(writer, content, resources: resources, images: images, shared: shared);
            emitter.EmitPage(display);
            writer.Complete();
        }

        return XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
    }

    /// <summary>The children of the root canvas of a page as a compact tree.</summary>
    public static string Content(XDocument page)
    {
        XElement root = page.Root!.Elements().Single(static e => e.Name.LocalName == "Canvas");
        Assert.AreEqual("1.33333,0,0,1.33333,0,0", (string?)root.Attribute("RenderTransform"));
        return string.Concat(root.Elements().Select(Tree));
    }

    /// <summary>The <c>FixedPage.Resources</c> element of a page as a compact tree; empty when there is none.</summary>
    public static string Resources(XDocument page)
    {
        return string.Concat(page.Root!.Elements().Where(static e => e.Name.LocalName == "FixedPage.Resources").Select(Tree));
    }

    public static string Tree(XElement element)
    {
        var text = new StringBuilder(element.Name.LocalName);
        XAttribute[] attributes = [.. element.Attributes().Where(static a => !a.IsNamespaceDeclaration)];
        if (attributes.Length != 0)
        {
            _ = text.Append('[').AppendJoin(';', attributes.Select(static a => a.Name.LocalName + "=" + a.Value)).Append(']');
        }

        if (element.HasElements)
        {
            _ = text.Append('(').Append(string.Concat(element.Elements().Select(Tree))).Append(')');
        }

        return text.ToString();
    }

    /// <summary>The tree of a linear gradient brush from red at offset 0 to blue at offset 1 with the attributes the brush writer gives a pad gradient.</summary>
    public static string RedBlueBrush(string start, string end)
    {
        return "LinearGradientBrush[ColorInterpolationMode=SRgbLinearInterpolation;SpreadMethod=Pad;MappingMode=Absolute;StartPoint=" + start + ";EndPoint=" + end
            + "](LinearGradientBrush.GradientStops(GradientStop[Color=#FF0000;Offset=0]GradientStop[Color=#0000FF;Offset=1]))";
    }
}
