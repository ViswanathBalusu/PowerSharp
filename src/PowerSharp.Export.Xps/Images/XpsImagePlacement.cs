// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Xml;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Images;

/// <summary>Places images: <c>DrawImage</c> (spec 28 FR-XPS-080, section 6.5), and pattern tiles.</summary>
internal static class XpsImagePlacement
{
    public const string UnitSquare = "M0,0 L1,0 1,1 0,1 Z";

    public static void Draw(XpsRendition rendition, XpsPageEmitter emitter, DrawImageView view, DisplayList page)
    {
        if (page.Resources[view.Image] is not ImageResource image)
        {
            throw new ArgumentException("The image of the command is not an image resource.", nameof(view));
        }

        RectangleF source = view.SourceRect;
        Matrix3x2 m = view.Transform;
        float opacity = view.Opacity * emitter.Alpha;
        if (opacity <= 0f || !(source.Width > 0f && source.Height > 0f) || m.GetDeterminant() == 0f)
        {
            return;
        }

        if (image.IsVector)
        {
            XpsVectorImageWriter.Draw(rendition, emitter, view, image, page);
            return;
        }

        if (image.Format is PowerSharp.Graphics.Images.ImageFormat.Emf)
        {
            XpsDiagnostics.ReportNotWritten(rendition.Reporter, "of a metafile image");
            return;
        }

        int index = rendition.Images.Intern(XpsRenditionKind.Picture, image);
        Matrix3x2 placed = m * emitter.CurrentTransform;
        rendition.Images.Place(index, new Vector2(placed.M11, placed.M12).Length() / source.Width, new Vector2(placed.M21, placed.M22).Length() / source.Height);
        rendition.UseImage(index);
        emitter.PrepareContent();
        Write(emitter, index, source, m, opacity);
    }

    /// <summary>Writes the path of an image: the unit square under a matrix, filled with the part of the image that the source rectangle selects.</summary>
    public static void Write(XpsPageEmitter emitter, int index, RectangleF source, Matrix3x2 m, float opacity)
    {
        XmlWriter xml = emitter.Page.Xml;
        string ns = emitter.Page.Namespace;
        xml.WriteStartElement("Path", ns);
        xml.WriteAttributeString("Data", UnitSquare);
        xml.WriteAttributeString("RenderTransform", XpsNumberFormat.Matrix(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32));
        xml.WriteStartElement("Path.Fill", ns);
        xml.WriteStartElement("ImageBrush", ns);
        if (opacity < 1f)
        {
            xml.WriteAttributeString("Opacity", XpsNumberFormat.Coordinate(Math.Max(0f, opacity)));
        }

        xml.WriteAttributeString("ImageSource", ImageToken(index));
        xml.WriteAttributeString("Viewbox", ViewboxToken(index, source));
        xml.WriteAttributeString("ViewboxUnits", "Absolute");
        xml.WriteAttributeString("Viewport", "0,0,1,1");
        xml.WriteAttributeString("ViewportUnits", "Absolute");
        xml.WriteAttributeString("TileMode", "None");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    /// <summary>Resolves the image of a pattern tile.</summary>
    public static XpsImageSource Tile(XpsRendition rendition, DisplayList page, ImageId id)
    {
        var image = (ImageResource)page.Resources[id];
        int index = rendition.Images.Intern(XpsRenditionKind.Tile, image);
        rendition.UseImage(index);
        double dpiX = image.DpiX > 0f ? image.DpiX : 96d;
        double dpiY = image.DpiY > 0f ? image.DpiY : 96d;
        bool native = image.Format is PowerSharp.Graphics.Images.ImageFormat.Png or PowerSharp.Graphics.Images.ImageFormat.Jpeg;
        return new XpsImageSource(
            ImageToken(index),
            image.PixelSize.Width * (native ? 96d / dpiX : 1d),
            image.PixelSize.Height * (native ? 96d / dpiY : 1d));
    }

    // The part name and the viewbox are known once every image is encoded; the pages hold these tokens until then.
    internal static string ImageToken(int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"~i{index}");
    }

    internal static string ViewboxToken(int index, RectangleF source)
    {
        return string.Create(CultureInfo.InvariantCulture, $"~v{index}:{source.X:R},{source.Y:R},{source.Width:R},{source.Height:R}");
    }
}
