// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace PowerSharp.DeckAsCode;

/// <summary>
/// Writes shapes with the values that people read and edit as members of their own, and everything else as markup (spec 40 FR-ENH-020, FR-ENH-021). A value is in one place only: what is a member
/// is not in the markup.
/// </summary>
/// <remarks>
/// Each shape is built again from what was written and compared with the original. One that would differ is written as markup alone, so no content depends on the members covering it.
/// </remarks>
internal sealed class ShapeCode(IDictionary<string, string> scope)
{
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly Dictionary<XName, CodeShapeKind> s_kinds = new()
    {
        [s_p + "sp"] = CodeShapeKind.Shape,
        [s_p + "pic"] = CodeShapeKind.Picture,
        [s_p + "cxnSp"] = CodeShapeKind.Connector,
        [s_p + "graphicFrame"] = CodeShapeKind.Frame,
        [s_p + "grpSp"] = CodeShapeKind.Group,
    };

    /// <summary>Whether a child of the shape tree is a shape.</summary>
    public static bool IsShape(XElement element)
    {
        return s_kinds.ContainsKey(element.Name) || element.Name == s_p + "contentPart" || element.Name.LocalName == "AlternateContent";
    }

    /// <summary>Writes a shape.</summary>
    public ShapeContract Write(XElement element)
    {
        CodeShapeKind kind = s_kinds.GetValueOrDefault(element.Name, CodeShapeKind.Other);
        if (kind != CodeShapeKind.Other)
        {
            ShapeContract shape = Take(new XElement(element), kind);
            if (MarkupText.Canonical(Read(shape)) == MarkupText.Canonical(element))
            {
                return shape;
            }
        }

        return new ShapeContract { Kind = kind, Markup = MarkupText.Write(element, scope) };
    }

    /// <summary>Builds the element of a shape.</summary>
    public XElement Read(ShapeContract shape)
    {
        XElement element = shape.Markup is { } markup ? MarkupText.Read(markup, scope) : Skeleton(shape.Kind);
        if (shape.Kind == CodeShapeKind.Other)
        {
            return element;
        }

        if (IdentityOf(element) is { } identity)
        {
            Set(identity, "id", shape.Id?.ToString(CultureInfo.InvariantCulture));
            Set(identity, "name", shape.Name ?? (shape.Markup is null ? string.Empty : null));
            Set(identity, "descr", shape.Description);
        }

        ReadProperties(shape, element);
        if (shape.Text is { } text)
        {
            XElement? body = element.Element(s_p + "txBody");
            if (body is null)
            {
                body = DefaultBody();
                (element.Element(s_p + "style") ?? element.Element(s_p + "spPr") ?? element.Elements().Last()).AddAfterSelf(body);
            }

            body.Add(text.Select(Read));
        }

        if (shape.Shapes is { } shapes && element.Element(s_p + "grpSpPr") is { } group)
        {
            group.AddAfterSelf(shapes.Select(Read));
        }

        return element;
    }

    private static void ReadProperties(ShapeContract shape, XElement element)
    {
        XElement? properties = PropertiesOf(element);
        if (properties is null)
        {
            return;
        }

        if (shape is { X: { } x, Y: { } y, Width: { } width, Height: { } height })
        {
            XName name = shape.Kind == CodeShapeKind.Frame ? s_p + "xfrm" : s_a + "xfrm";
            XElement? transform = properties.Element(name);
            if (transform is null)
            {
                transform = new XElement(name);
                if (shape.Kind == CodeShapeKind.Frame)
                {
                    element.Element(s_p + "nvGraphicFramePr")?.AddAfterSelf(transform);
                }
                else
                {
                    properties.AddFirst(transform);
                }
            }

            transform.AddFirst(
                new XElement(s_a + "off", new XAttribute("x", x), new XAttribute("y", y)),
                new XElement(s_a + "ext", new XAttribute("cx", width), new XAttribute("cy", height)));
        }

        if (shape.Geometry is { } geometry)
        {
            Place(new XElement(s_a + "prstGeom", new XAttribute("prst", geometry), new XElement(s_a + "avLst")), "xfrm");
        }

        if (shape.Fill is { } fill)
        {
            Place(fill == "none" ? new XElement(s_a + "noFill") : new XElement(s_a + "solidFill", ColorOf(fill)), "xfrm", "prstGeom", "custGeom");
        }

        void Place(XElement added, params ReadOnlySpan<string> before)
        {
            XElement? last = null;
            foreach (XElement child in properties.Elements())
            {
                if (before.Contains(child.Name.LocalName))
                {
                    last = child;
                }
            }

            if (last is null)
            {
                properties.AddFirst(added);
            }
            else
            {
                last.AddAfterSelf(added);
            }
        }
    }

    // Takes the members out of the element, whose rest is the markup.
    private ShapeContract Take(XElement element, CodeShapeKind kind)
    {
        var shape = new ShapeContract { Kind = kind };
        if (kind == CodeShapeKind.Group)
        {
            XElement[] shapes = [.. element.Elements().Where(IsShape)];
            shape.Shapes = [.. shapes.Select(Write)];
            shapes.Remove();
        }

        if (IdentityOf(element) is { } identity)
        {
            if (uint.TryParse(identity.Attribute("id")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint id))
            {
                shape.Id = id;
                identity.SetAttributeValue("id", null);
            }

            shape.Name = Take(identity, "name");
            shape.Description = Take(identity, "descr");
        }

        if (PropertiesOf(element) is { } properties)
        {
            TakeProperties(shape, properties);
        }

        if (kind == CodeShapeKind.Shape && element.Element(s_p + "txBody") is { } body)
        {
            XElement[] paragraphs = [.. body.Elements(s_a + "p")];
            shape.Text = [.. paragraphs.Select(WriteParagraph)];
            paragraphs.Remove();
            if (MarkupText.Canonical(body) == MarkupText.Canonical(DefaultBody()))
            {
                body.Remove();
            }
        }

        // The name of the skeleton is empty, not missing.
        if (kind != CodeShapeKind.Frame && shape.Name is not null && MarkupText.Canonical(element) == MarkupText.Canonical(Skeleton(kind)))
        {
            shape.Name = shape.Name.Length == 0 ? null : shape.Name;
        }
        else
        {
            shape.Markup = MarkupText.Write(element, scope);
        }

        return shape;
    }

    private static void TakeProperties(ShapeContract shape, XElement properties)
    {
        if ((properties.Element(s_a + "xfrm") ?? properties.Element(s_p + "xfrm")) is { } transform
            && transform.Element(s_a + "off") is { } offset && transform.Element(s_a + "ext") is { } extent
            && Number(offset, "x") is { } x && Number(offset, "y") is { } y && Number(extent, "cx") is { } width && Number(extent, "cy") is { } height)
        {
            (shape.X, shape.Y, shape.Width, shape.Height) = (x, y, width, height);
            offset.Remove();
            extent.Remove();
            if (transform is { HasElements: false, HasAttributes: false })
            {
                transform.Remove();
            }
        }

        if (shape.Kind is CodeShapeKind.Frame or CodeShapeKind.Group)
        {
            return;
        }

        if (properties.Element(s_a + "prstGeom") is { } geometry && geometry.Attribute("prst")?.Value is { } preset && geometry.Elements().Count() == 1
            && geometry.Element(s_a + "avLst") is { HasElements: false })
        {
            shape.Geometry = preset;
            geometry.Remove();
        }

        if (properties.Element(s_a + "noFill") is { } none)
        {
            shape.Fill = "none";
            none.Remove();
        }
        else if (properties.Element(s_a + "solidFill") is { } solid && ColorOf(solid) is { } color)
        {
            shape.Fill = color;
            solid.Remove();
        }
    }

    private ParagraphContract WriteParagraph(XElement element)
    {
        return Written(element, new ParagraphContract(), Read, static markup => new ParagraphContract { Markup = markup }, (copy, paragraph) =>
        {
            if (copy.Element(s_a + "pPr") is { } properties)
            {
                if (Number(properties, "lvl") is { } level and >= 0 and <= 8)
                {
                    paragraph.Level = (int)level;
                    properties.SetAttributeValue("lvl", null);
                }

                paragraph.Properties = paragraph.Level is not null && properties is { HasAttributes: false, HasElements: false } ? null : MarkupText.Write(properties, scope);
            }

            paragraph.End = copy.Element(s_a + "endParaRPr") is { } end ? MarkupText.Write(end, scope) : null;
            RunContract[] runs = [.. copy.Elements().Where(static child => child.Name != s_a + "pPr" && child.Name != s_a + "endParaRPr").Select(WriteRun)];
            paragraph.Runs = runs.Length == 0 ? null : runs;
        });
    }

    private XElement Read(ParagraphContract paragraph)
    {
        if (paragraph.Markup is { } markup)
        {
            return MarkupText.Read(markup, scope);
        }

        var element = new XElement(s_a + "p");
        if (paragraph.Properties is not null || paragraph.Level is not null)
        {
            XElement properties = paragraph.Properties is { } text ? MarkupText.Read(text, scope) : new XElement(s_a + "pPr");
            Set(properties, "lvl", paragraph.Level?.ToString(CultureInfo.InvariantCulture));
            element.Add(properties);
        }

        element.Add((paragraph.Runs ?? []).Select(ReadRun));
        if (paragraph.End is { } end)
        {
            element.Add(MarkupText.Read(end, scope));
        }

        return element;
    }

    private RunContract WriteRun(XElement element)
    {
        return Written(element, new RunContract(), ReadRun, static markup => new RunContract { Markup = markup }, (copy, run) =>
        {
            if (copy.Name == s_a + "br")
            {
                run.Break = true;
            }
            else if (copy.Name == s_a + "r")
            {
                run.Text = copy.Element(s_a + "t")?.Value;
            }

            if (copy.Element(s_a + "rPr") is not { } format)
            {
                return;
            }

            run.Bold = Flag(format, "b");
            run.Italic = Flag(format, "i");
            run.Language = Take(format, "lang");
            if (Number(format, "sz") is { } size)
            {
                run.Size = size / 100m;
                format.SetAttributeValue("sz", null);
            }

            if (format.Elements().FirstOrDefault() is { } first && first.Name == s_a + "solidFill" && ColorOf(first) is { } color)
            {
                run.Color = color;
                first.Remove();
            }

            bool isTaken = run.Bold is not null || run.Italic is not null || run.Language is not null || run.Size is not null || run.Color is not null;
            run.Format = isTaken && format is { HasAttributes: false, HasElements: false } ? null : MarkupText.Write(format, scope);
        });
    }

    private XElement ReadRun(RunContract run)
    {
        if (run.Markup is { } markup)
        {
            return MarkupText.Read(markup, scope);
        }

        var element = new XElement(run.Break == true ? s_a + "br" : s_a + "r");
        if (run.Format is not null || run.Bold is not null || run.Italic is not null || run.Language is not null || run.Size is not null || run.Color is not null)
        {
            XElement format = run.Format is { } text ? MarkupText.Read(text, scope) : new XElement(s_a + "rPr");
            Set(format, "b", run.Bold is { } bold ? (bold ? "1" : "0") : null);
            Set(format, "i", run.Italic is { } italic ? (italic ? "1" : "0") : null);
            Set(format, "lang", run.Language);
            Set(format, "sz", run.Size is { } size ? decimal.Truncate(size * 100).ToString(CultureInfo.InvariantCulture) : null);
            if (run.Color is { } color)
            {
                format.AddFirst(new XElement(s_a + "solidFill", ColorOf(color)));
            }

            element.Add(format);
        }

        if (run.Break != true)
        {
            element.Add(new XElement(s_a + "t", run.Text));
        }

        return element;
    }

    // Takes something apart and checks that it can be put together again; otherwise it is written as markup.
    private T Written<T>(XElement element, T target, Func<T, XElement> read, Func<string, T> whole, Action<XElement, T> take)
    {
        take(new XElement(element), target);
        return MarkupText.Canonical(read(target)) == MarkupText.Canonical(element) ? target : whole(MarkupText.Write(element, scope));
    }

    private static XElement Skeleton(CodeShapeKind kind)
    {
        string name = kind switch
        {
            CodeShapeKind.Shape => "sp",
            CodeShapeKind.Picture => "pic",
            CodeShapeKind.Connector => "cxnSp",
            CodeShapeKind.Group => "grpSp",
            _ => throw new FormatException("A shape of the kind '" + (kind == CodeShapeKind.Frame ? "frame" : "other") + "' needs the member 'markup'."),
        };
        string properties = "nv" + char.ToUpperInvariant(name[0]) + name[1..] + "Pr";
        return new XElement(
            s_p + name,
            new XElement(s_p + properties, new XElement(s_p + "cNvPr"), new XElement(s_p + ("cNv" + char.ToUpperInvariant(name[0]) + name[1..] + "Pr")), new XElement(s_p + "nvPr")),
            new XElement(s_p + (kind == CodeShapeKind.Group ? "grpSpPr" : "spPr")));
    }

    private static XElement DefaultBody()
    {
        return new XElement(s_p + "txBody", new XElement(s_a + "bodyPr"), new XElement(s_a + "lstStyle"));
    }

    private static XElement? IdentityOf(XElement element)
    {
        return element.Elements().FirstOrDefault()?.Element(s_p + "cNvPr");
    }

    // A frame has its transform in itself.
    private static XElement? PropertiesOf(XElement element)
    {
        return element.Name == s_p + "graphicFrame" ? element : element.Element(s_p + "spPr") ?? element.Element(s_p + "grpSpPr");
    }

    private static XElement ColorOf(string color)
    {
        return color.StartsWith('#')
            ? new XElement(s_a + "srgbClr", new XAttribute("val", color[1..]))
            : new XElement(s_a + "schemeClr", new XAttribute("val", color));
    }

    // A color without changes such as a tint.
    private static string? ColorOf(XElement fill)
    {
        return fill.Elements().FirstOrDefault() is { HasElements: false } color && color.Attribute("val")?.Value is { } value
            ? color.Name == s_a + "srgbClr" && value.Length == 6 && value.All(char.IsAsciiHexDigit) ? "#" + value : color.Name == s_a + "schemeClr" && !value.StartsWith('#') ? value : null
            : null;
    }

    private static bool? Flag(XElement element, string name)
    {
        bool? flag = element.Attribute(name)?.Value switch
        {
            "1" => true,
            "0" => false,
            _ => null,
        };
        if (flag is not null)
        {
            element.SetAttributeValue(name, null);
        }

        return flag;
    }

    private static string? Take(XElement element, string name)
    {
        string? value = element.Attribute(name)?.Value;
        element.SetAttributeValue(name, null);
        return value;
    }

    // Only a number in its usual form, because it is written so again.
    private static long? Number(XElement element, string name)
    {
        return element.Attribute(name)?.Value is { } text && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)
            && number.ToString(CultureInfo.InvariantCulture) == text ? number : null;
    }

    private static void Set(XElement element, string name, string? value)
    {
        if (value is not null)
        {
            element.SetAttributeValue(name, value);
        }
    }
}
