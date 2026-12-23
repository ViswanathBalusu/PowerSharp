// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Xml;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Xps.Navigation;

/// <summary>Writes the links of a page as transparent paths above its content (spec 28 FR-XPS-090), and its further link targets.</summary>
internal static class XpsLinkWriter
{
    private const string Transparent = "#00FFFFFF";

    /// <summary>Writes into the root canvas of a page, after the content of the page.</summary>
    /// <param name="page">The page, with no canvas open but the root.</param>
    /// <param name="variant">The variant.</param>
    /// <param name="list">The display list, which has the links.</param>
    /// <param name="targets">The link targets of the document.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    public static void Write(FixedPageWriter page, XpsVariant variant, DisplayList list, XpsLinkTargets targets, int pageIndex)
    {
        XmlWriter xml = page.Xml;
        string ns = XpsVariantInfo.Get(variant).MarkupNamespace;

        // FR-XPS-095: the further slides of a handout page have a canvas of their own, which carries the name.
        for (int i = 1; i < targets.GetNames(pageIndex).Count; i++)
        {
            xml.WriteStartElement("Canvas", ns);
            xml.WriteAttributeString("Name", targets.GetNames(pageIndex)[i]);
            xml.WriteEndElement();
        }

        var data = new StringBuilder();
        foreach (LinkRegion link in LinkRegions.Of(list))
        {
            if (targets.Resolve(link.Target, pageIndex) is not { } uri)
            {
                continue;
            }

            _ = data.Clear();
            foreach (LinkQuad quad in link.GetQuads())
            {
                _ = data.Append(data.Length == 0 ? "F1 M " : " M ");
                Append(data, quad.TopLeft);
                _ = data.Append(" L ");
                Append(data, quad.TopRight);
                _ = data.Append(' ');
                Append(data, quad.BottomRight);
                _ = data.Append(' ');
                Append(data, quad.BottomLeft);
                _ = data.Append(" Z");
            }

            xml.WriteStartElement("Path", ns);
            xml.WriteAttributeString("Data", data.ToString());
            xml.WriteAttributeString("Fill", Transparent);
            xml.WriteAttributeString("FixedPage.NavigateUri", uri);
            xml.WriteEndElement();
        }

        static void Append(StringBuilder data, Vector2 point)
        {
            _ = data.Append(XpsNumberFormat.Coordinate(point.X)).Append(',').Append(XpsNumberFormat.Coordinate(point.Y));
        }
    }
}
