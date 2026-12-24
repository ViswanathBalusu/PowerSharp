// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Charts;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>The styles of one chart document: those of its elements, the data styles of its numbers and the gradients, dashes and pictures that they name.</summary>
internal sealed class OdfChartStyleWriter
{
    private const int PrefixLength = 512;
    private readonly OdfTargetProfile _profile;
    private readonly OdfThemeResolver _theme;
    private readonly OdfGraphicStyleWriter _graphics;
    private readonly OdfSaveLosses _losses;
    private readonly Size2D _size;
    private readonly List<(string Code, string Name)> _numberFormats = [];

    /// <summary>Initializes the styles of a chart.</summary>
    /// <param name="presentation">The presentation, for its pictures.</param>
    /// <param name="profile">What the target may contain.</param>
    /// <param name="theme">The colors of the chart.</param>
    /// <param name="size">The size of the chart.</param>
    /// <param name="losses">Receives what cannot be written as it is.</param>
    public OdfChartStyleWriter(Presentation presentation, OdfTargetProfile profile, OdfThemeResolver theme, Size2D size, OdfSaveLosses losses)
    {
        _profile = profile;
        _theme = theme;
        _size = size;
        _losses = losses;
        _graphics = new OdfGraphicStyleWriter(profile, reference => presentation.Images.Find(reference.Id), AddPicture) { Losses = losses };
    }

    /// <summary>Gets the pictures that fills use.</summary>
    public List<OdfObjectFile> Pictures { get; } = [];

    /// <summary>Gets the styles of the elements.</summary>
    public AutomaticStyleTable Styles { get; } = new();

    /// <summary>Begins a style.</summary>
    /// <returns>The style.</returns>
    public Builder Begin()
    {
        return new Builder(this);
    }

    /// <summary>Gets the style of a piece of text.</summary>
    /// <param name="text">How it looks.</param>
    /// <returns>The name.</returns>
    public string? GetTextStyle(EffectiveRunProperties text)
    {
        var properties = new List<AutomaticStyleProperty>();
        AddText(properties, text);
        return Styles.GetName(AutomaticStyleFamily.Text, new AutomaticStyleSpec(properties: properties));
    }

    /// <summary>Writes the data styles and the styles of the elements into the automatic styles.</summary>
    /// <param name="xml">The writer.</param>
    public void WriteAutomaticStyles(XmlWriter xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        foreach ((string code, string name) in _numberFormats)
        {
            if (!NumberStyleConverter.Write(xml, name, code))
            {
                _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.chart.numberFormat");
            }
        }

        Styles.Write(xml);
    }

    /// <summary>Writes the gradients, dashes and pictures into the common styles.</summary>
    /// <param name="xml">The writer.</param>
    public void WriteCommonStyles(XmlWriter xml)
    {
        _graphics.WriteResources(xml);
    }

    private static string FormatPoints(Length size)
    {
        return (size.Emu / 12_700.0).ToString("0.##", CultureInfo.InvariantCulture) + "pt";
    }

    private string GetNumberStyle(string code)
    {
        int index = _numberFormats.FindIndex(format => format.Code == code);
        if (index < 0)
        {
            index = _numberFormats.Count;
            _numberFormats.Add((code, "N" + index.ToString(CultureInfo.InvariantCulture)));
        }

        return _numberFormats[index].Name;
    }

    private string AddPicture(IBlobSource source)
    {
        byte[] prefix = new byte[(int)Math.Min(PrefixLength, source.Length)];
        using (Stream stream = source.OpenRead())
        {
            stream.ReadExactly(prefix);
        }

        string path = "Pictures/image" + (Pictures.Count + 1).ToString(CultureInfo.InvariantCulture) + "." + FlatOdfResourceNames.PictureExtension(prefix);
        Pictures.Add(new OdfObjectFile(path, string.Empty, source));
        return path;
    }

    // A document of a chart declares no font faces, so its texts name the family itself.
    private void AddText(List<AutomaticStyleProperty> properties, EffectiveRunProperties text)
    {
        if (OdfGraphicStyleWriter.ColorOf(text.Fill) is { } color)
        {
            Add(OdfNamespace.Fo, "color", OdfColor.Format(_theme.ResolveColor(color)), OdfValueKind.Color);
        }

        if (text.Latin.Typeface.Length > 0)
        {
            Add(OdfNamespace.Fo, "font-family", OdfPageText.Clean(text.Latin.Typeface));
        }

        string size = FormatPoints(text.Size);
        string weight = text.Bold ? "bold" : "normal";
        string style = text.Italic ? "italic" : "normal";
        Add(OdfNamespace.Fo, "font-size", size);
        Add(OdfNamespace.Fo, "font-weight", weight);
        Add(OdfNamespace.Fo, "font-style", style);
        foreach (string script in (ReadOnlySpan<string>)["-asian", "-complex"])
        {
            Add(OdfNamespace.Style, "font-size" + script, size);
            Add(OdfNamespace.Style, "font-weight" + script, weight);
            Add(OdfNamespace.Style, "font-style" + script, style);
        }

        if (text.Underline != TextUnderline.None)
        {
            Add(OdfNamespace.Style, "text-underline-style", "solid");
            Add(OdfNamespace.Style, "text-underline-width", "auto");
            Add(OdfNamespace.Style, "text-underline-color", "font-color");
            if (text.Underline == TextUnderline.Double)
            {
                Add(OdfNamespace.Style, "text-underline-type", "double");
            }
        }

        if (text.Strike != TextStrike.None)
        {
            Add(OdfNamespace.Style, "text-line-through-style", "solid");
        }

        void Add(OdfNamespace ns, string localName, string value, OdfValueKind kind = OdfValueKind.Text)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Text, ns, localName, value, kind));
        }
    }

    /// <summary>The style of one element while it is put together.</summary>
    internal sealed class Builder(OdfChartStyleWriter owner)
    {
        private readonly List<AutomaticStyleProperty> _properties = [];
        private readonly List<AutomaticStyleAttribute> _attributes = [];

        /// <summary>Adds a chart property.</summary>
        /// <param name="localName">The local name.</param>
        /// <param name="value">The value.</param>
        /// <param name="since">The edition that has the property. In a file of an earlier one it is an extension.</param>
        /// <returns>The style.</returns>
        public Builder Set(string localName, string value, OdfVersion since = OdfVersion.Odf12)
        {
            OdfNamespace ns = owner._profile.Version < since ? OdfNamespace.Loext : OdfNamespace.Chart;
            _properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Chart, ns, localName, value));
            return this;
        }

        /// <summary>Adds a property that only LibreOffice has. The caller asks whether the file may have it.</summary>
        /// <param name="localName">The local name.</param>
        /// <param name="value">The value.</param>
        /// <returns>The style.</returns>
        public Builder SetExtension(string localName, string value)
        {
            _properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Chart, OdfNamespace.Loext, localName, value));
            return this;
        }

        public Builder Set(string localName, bool value, OdfVersion since = OdfVersion.Odf12)
        {
            return Set(localName, value ? "true" : "false", since);
        }

        public Builder Set(string localName, double value, OdfVersion since = OdfVersion.Odf12)
        {
            return Set(localName, value.ToString("R", CultureInfo.InvariantCulture), since);
        }

        /// <summary>Turns the text of the element.</summary>
        /// <param name="clockwise">The degrees of the model, with the clock.</param>
        /// <returns>The style.</returns>
        public Builder Rotate(double clockwise)
        {
            double angle = -clockwise % 360;
            _properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Chart, OdfNamespace.Style, "rotation-angle", (angle < 0 ? angle + 360 : Math.Abs(angle)).ToString("0.##", CultureInfo.InvariantCulture)));
            return this;
        }

        public Builder Separate(string text)
        {
            string separator = OdfPageText.Clean(text.Replace("\r\n", "\n", StringComparison.Ordinal));
            string content = separator == "\n" ? string.Empty : separator;
            OdfStyleElement[] breaks = separator == "\n" ? [new OdfStyleElement(OdfNamespaces.TextUri, "line-break", "text", [], [], string.Empty)] : [];
            var paragraph = new OdfStyleElement(OdfNamespaces.TextUri, "p", "text", [], breaks, content);
            var child = new OdfStyleElement(OdfNamespaces.ChartUri, "label-separator", "chart", [], [paragraph], string.Empty);
            _properties.Add(AutomaticStyleProperty.FromElement(OdfPropertyGroup.Chart, child));
            return this;
        }

        public Builder Format(string code, bool isPercentage = false)
        {
            _attributes.Add(new AutomaticStyleAttribute(OdfNamespace.Style, isPercentage ? "percentage-data-style-name" : "data-style-name", owner.GetNumberStyle(code)));
            return this;
        }

        public Builder Line(EffectiveLine line)
        {
            owner._graphics.AddLine(_properties, line, owner._theme);
            return this;
        }

        public Builder Area(EffectiveShapeFormat format)
        {
            Fill fill = format.Fill.Value;
            if (fill is PatternFill or PictureFill or GradientFill or SolidFill)
            {
                owner._graphics.AddFill(_properties, fill, owner._theme, owner._size);
            }
            else
            {
                _properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill", "none"));
            }

            if (format.Effects.Value is EffectList { IsEmpty: false } or EffectDag)
            {
                owner._losses.Report(DiagnosticDescriptors.EffectDroppedOrApproximated, "odf.chart.effect");
            }

            return Line(format.Line);
        }

        /// <summary>Adds the color of the symbols of a line.</summary>
        /// <param name="fill">The fill of the symbols.</param>
        /// <returns>The style.</returns>
        public Builder Symbols(Fill fill)
        {
            if (OdfGraphicStyleWriter.ColorOf(fill) is { } color)
            {
                _properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill-color", OdfColor.Format(owner._theme.ResolveColor(color)), OdfValueKind.Color));
            }

            return this;
        }

        public Builder Text(EffectiveRunProperties text)
        {
            owner.AddText(_properties, text);
            return this;
        }

        /// <summary>Gives the style its name.</summary>
        /// <returns>The name, or <see langword="null"/> when nothing was said.</returns>
        public string? GetName()
        {
            return owner.Styles.GetName(AutomaticStyleFamily.Chart, new AutomaticStyleSpec(properties: _properties, attributes: _attributes));
        }
    }
}
