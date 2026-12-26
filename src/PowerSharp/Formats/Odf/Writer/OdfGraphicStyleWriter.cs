// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Turns the fill, the line, the effects and the text area of a shape into the graphic properties of a style (FR-ODP-373, FR-ODP-401 to FR-ODP-403), and writes the
/// gradients, opacities, pictures, dashes and markers that the properties name to <c>office:styles</c>.
/// </summary>
/// <remarks>
/// Every property is declared, also those that say "none", so that a shape does not take one from the defaults of the application that reads it. Resources with
/// one content are written once, and are named by their first use.
/// </remarks>
internal sealed class OdfGraphicStyleWriter
{
    private const int Whole = Ratio.UnitsPerWhole;
    private const int PatternPixels = 8;

    // LibreOffice scales the heads of thinner lines as if they were 0.7 mm wide.
    private static readonly Length s_leastHeadLine = Length.FromHundredthsOfMillimeter(70);

    private readonly OdfTargetProfile _profile;
    private readonly Func<ImageReference, PresentationImage?> _findImage;
    private readonly Func<IBlobSource, string> _addPicture;
    private readonly Dictionary<string, Resource> _byContent = new(StringComparer.Ordinal);
    private readonly List<Resource> _resources = [];
    private readonly int[] _counts = new int[(int)ResourceKind.Dash + 1];

    /// <summary>Initializes a new instance of the <see cref="OdfGraphicStyleWriter"/> class.</summary>
    /// <param name="profile">What the target may contain.</param>
    /// <param name="findImage">Gives an image, or <see langword="null"/> when the presentation does not have it.</param>
    /// <param name="addPicture">Adds an image file to the package and gives its path.</param>
    public OdfGraphicStyleWriter(OdfTargetProfile profile, Func<ImageReference, PresentationImage?> findImage, Func<IBlobSource, string> addPicture)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(findImage);
        ArgumentNullException.ThrowIfNull(addPicture);
        _profile = profile;
        _findImage = findImage;
        _addPicture = addPicture;
    }

    /// <summary>Gets what receives the losses, or <see langword="null"/> when nobody asks.</summary>
    public OdfSaveLosses? Losses { get; init; }

    // In the order of the schema of office:styles.
    private enum ResourceKind
    {
        Gradient,
        Image,
        Opacity,
        Marker,
        Dash,
    }

    /// <summary>Tells whether a gradient has more in it than two colors from end to end, which needs the extension of LibreOffice.</summary>
    /// <param name="fill">The gradient.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool NeedsStops(GradientFill fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        return fill.Stops.Count != 2 || fill.Stops[0].Position != Ratio.Zero || fill.Stops[^1].Position != Ratio.One;
    }

    /// <summary>Adds the properties of a fill.</summary>
    /// <param name="properties">The properties of the style.</param>
    /// <param name="fill">The fill.</param>
    /// <param name="theme">The colors of the page.</param>
    /// <param name="size">The size of the shape.</param>
    /// <param name="group">The property element: that of shapes, or of pages for a background.</param>
    public void AddFill(List<AutomaticStyleProperty> properties, Fill fill, OdfThemeResolver theme, Size2D size, OdfPropertyGroup group = OdfPropertyGroup.Graphic)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(fill);
        ArgumentNullException.ThrowIfNull(theme);
        switch (fill)
        {
            case SolidFill solid:
                AddSolid(solid.Color);
                break;
            case GradientFill { Stops.Count: 1 } single:
                AddSolid(single.Stops[0].Color);
                break;
            case GradientFill { Stops.Count: > 1 } gradient:
                {
                    var stops = new List<Stop>(gradient.Stops.Count);
                    foreach (GradientStop stop in gradient.Stops)
                    {
                        stops.Add(new Stop(stop.Position.Units, theme.ResolveColor(stop.Color), theme.ResolveOpacity(stop.Color)));
                    }

                    stops.Sort(static (left, right) => left.Position.CompareTo(right.Position));
                    ReportGradient(gradient, stops);
                    AddGradient(stops, FormOf(gradient, size));
                    break;
                }

            case PatternFill pattern:
                Losses?.Report(DiagnosticDescriptors.PresetPatternWrittenAsBitmapFill);
                AddPattern(pattern);
                break;
            case PictureFill picture when (picture.Blip.Image ?? picture.Blip.SvgImage) is { } reference && _findImage(reference) is { } image:
                ReportPicture(picture);
                Add("fill", "bitmap");
                Add("fill-image-name", GetName(ResourceKind.Image, Image(_addPicture(SourceOf(image)))));
                AddOpacity(OpacityOf(picture.Blip));
                AddTiling(picture, image.NaturalSize);
                break;
            default:
                if (fill is PictureFill)
                {
                    // The picture is a link, or it is not in the presentation.
                    Losses?.Report(DiagnosticDescriptors.ForeignOrUnmappedContentPreserved, "fill.picture.link");
                }

                Add("fill", "none");
                break;
        }

        void Add(string localName, string value, OdfValueKind kind = OdfValueKind.Text)
        {
            properties.Add(new AutomaticStyleProperty(group, OdfNamespace.Draw, localName, value, kind));
        }

        void AddSolid(ColorSpec color)
        {
            Add("fill", "solid");
            Add("fill-color", OdfColor.Format(theme.ResolveColor(color)), OdfValueKind.Color);
            AddOpacity(theme.ResolveOpacity(color));
        }

        void AddOpacity(Ratio opacity)
        {
            if (opacity != Ratio.One)
            {
                Add("opacity", OdfPercent.Format(opacity));
            }
        }

        void AddGradient(List<Stop> stops, Form form)
        {
            Add("fill", "gradient");

            // For an application without gradients.
            Add("fill-color", OdfColor.Format(stops[0].Color), OdfValueKind.Color);
            Add("fill-gradient-name", GetName(ResourceKind.Gradient, Gradient(stops, form)));
            Add("gradient-step-count", "0");
            Ratio opacity = stops[0].Opacity;
            if (stops.TrueForAll(stop => stop.Opacity == opacity))
            {
                AddOpacity(opacity);
            }
            else
            {
                Add("opacity-name", GetName(ResourceKind.Opacity, Opacity(stops, form)));
            }
        }

        void AddPattern(PatternFill pattern)
        {
            Rgb24 foreground = pattern.Foreground is { } front ? theme.ResolveColor(front) : default;
            Rgb24 background = pattern.Background is { } back ? theme.ResolveColor(back) : new Rgb24(255, 255, 255);
            if (PatternMasks.Find(pattern.Pattern ?? PresetPattern.Percent5) is not { } mask)
            {
                // Nobody knows the cells of an unknown pattern; it is drawn as its background, and so it is written.
                Add("fill", "solid");
                Add("fill-color", OdfColor.Format(background), OdfValueKind.Color);
                AddOpacity(pattern.Background is { } behind ? theme.ResolveOpacity(behind) : Ratio.One);
                return;
            }

            Add("fill", "bitmap");
            Add("fill-image-name", GetName(ResourceKind.Image, Image(_addPicture(new OdfMemoryBlob(PatternTile(mask, foreground, background))))));
            AddOpacity(pattern.Foreground is { } color ? theme.ResolveOpacity(color) : Ratio.One);

            // One pixel is 1/96 inch, as PowerPoint shows it.
            string side = OdfLength.Format(Length.FromPoints(PatternPixels * 0.75));
            properties.Add(new AutomaticStyleProperty(group, OdfNamespace.Style, "repeat", "repeat"));
            Add("fill-image-width", side, OdfValueKind.Length);
            Add("fill-image-height", side, OdfValueKind.Length);
            Add("fill-image-ref-point", "top-left");
        }

        void AddTiling(PictureFill picture, Size2D? size)
        {
            if (picture.Mode is not TileMode tile)
            {
                properties.Add(new AutomaticStyleProperty(group, OdfNamespace.Style, "repeat", "stretch"));
                return;
            }

            properties.Add(new AutomaticStyleProperty(group, OdfNamespace.Style, "repeat", "repeat"));
            if (size is { } natural)
            {
                long width = Scale(natural.Width, tile.ScaleX);
                long height = Scale(natural.Height, tile.ScaleY);
                Add("fill-image-width", OdfLength.Format(new Length(width)), OdfValueKind.Length);
                Add("fill-image-height", OdfLength.Format(new Length(height)), OdfValueKind.Length);
                Add("fill-image-ref-point-x", OdfPercent.Format(Part(tile.OffsetX, width)));
                Add("fill-image-ref-point-y", OdfPercent.Format(Part(tile.OffsetY, height)));
            }

            Add("fill-image-ref-point", tile.Alignment switch
            {
                RectAlignment.Top => "top",
                RectAlignment.TopRight => "top-right",
                RectAlignment.Left => "left",
                RectAlignment.Center => "center",
                RectAlignment.Right => "right",
                RectAlignment.BottomLeft => "bottom-left",
                RectAlignment.Bottom => "bottom",
                RectAlignment.BottomRight => "bottom-right",
                _ => "top-left",
            });
        }
    }

    /// <summary>Adds the properties of a line.</summary>
    /// <param name="properties">The properties of the style.</param>
    /// <param name="line">The line.</param>
    /// <param name="theme">The colors of the page.</param>
    public void AddLine(List<AutomaticStyleProperty> properties, EffectiveLine line, OdfThemeResolver theme)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(theme);
        if (!line.IsVisible || ColorOf(line.Fill.Value) is not { } color)
        {
            Add(OdfNamespace.Draw, "stroke", "none");
            return;
        }

        ReportLine(line);
        Length width = line.Width.Value;
        LineCap cap = line.Cap.Value;
        StyleElement? dash = Dash(line.Dash.Value, cap);
        Add(OdfNamespace.Draw, "stroke", dash is null ? "solid" : "dash");
        if (dash is not null)
        {
            Add(OdfNamespace.Draw, "stroke-dash", GetName(ResourceKind.Dash, dash));
        }

        Add(OdfNamespace.Svg, "stroke-width", OdfLength.Format(width), OdfValueKind.Length);
        Add(OdfNamespace.Svg, "stroke-color", OdfColor.Format(theme.ResolveColor(color)), OdfValueKind.Color);
        Ratio opacity = theme.ResolveOpacity(color);
        if (opacity != Ratio.One)
        {
            Add(OdfNamespace.Svg, "stroke-opacity", OdfPercent.Format(opacity));
        }

        Add(OdfNamespace.Svg, "stroke-linecap", cap switch
        {
            LineCap.Round => "round",
            LineCap.Square => "square",
            _ => "butt",
        });
        Add(OdfNamespace.Draw, "stroke-linejoin", JoinOf(line.Join.Value));
        AddMarker("marker-start", line.Head.Value);
        AddMarker("marker-end", line.Tail.Value);

        void Add(OdfNamespace ns, string localName, string value, OdfValueKind kind = OdfValueKind.Text)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, ns, localName, value, kind));
        }

        void AddMarker(string localName, LineEnd end)
        {
            if (end.Type is not (LineEndType.Triangle or LineEndType.Stealth or LineEndType.Diamond or LineEndType.Oval or LineEndType.Arrow))
            {
                return;
            }

            double limb = end.Type == LineEndType.Arrow ? 0.5 : 0;
            double across = Factor(end.Width) + limb;
            double along = Factor(end.Length) + limb;
            Add(OdfNamespace.Draw, localName, GetName(ResourceKind.Marker, Marker(end.Type, across, along)));
            Add(OdfNamespace.Draw, localName + "-width", OdfLength.Format(new Length((long)Math.Round(across * Math.Max(width.Emu, s_leastHeadLine.Emu)))), OdfValueKind.Length);
            Add(OdfNamespace.Draw, localName + "-center", end.Type is LineEndType.Oval or LineEndType.Diamond ? "true" : "false");
        }
    }

    /// <summary>Adds the properties of the effects: an outer shadow, and with the extensions of LibreOffice a glow and a soft edge.</summary>
    /// <param name="properties">The properties of the style.</param>
    /// <param name="effects">The effects.</param>
    /// <param name="theme">The colors of the page.</param>
    public void AddEffects(List<AutomaticStyleProperty> properties, EffectProperties? effects, OdfThemeResolver theme)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(theme);
        var list = effects as EffectList;
        ReportEffects(effects, list);
        if (list?.OuterShadow is { } shadow)
        {
            (double sin, double cos) = shadow.Direction.SinCos();
            Add(OdfNamespace.Draw, "shadow", "visible");
            Add(OdfNamespace.Draw, "shadow-offset-x", OdfLength.Format(new Length((long)Math.Round(shadow.Distance.Emu * cos, MidpointRounding.AwayFromZero))), OdfValueKind.Length);
            Add(OdfNamespace.Draw, "shadow-offset-y", OdfLength.Format(new Length((long)Math.Round(shadow.Distance.Emu * sin, MidpointRounding.AwayFromZero))), OdfValueKind.Length);
            Add(OdfNamespace.Draw, "shadow-color", OdfColor.Format(theme.ResolveColor(shadow.Color)), OdfValueKind.Color);
            Add(OdfNamespace.Draw, "shadow-opacity", OdfPercent.Format(theme.ResolveOpacity(shadow.Color)));
            if (shadow.BlurRadius > Length.Zero)
            {
                AddExtension("shadow-blur", OdfLength.Format(shadow.BlurRadius), OdfValueKind.Length);
            }
        }
        else
        {
            Add(OdfNamespace.Draw, "shadow", "hidden");
        }

        if (list?.Glow is { } glow && glow.Radius > Length.Zero)
        {
            AddExtension("glow-radius", OdfLength.Format(glow.Radius), OdfValueKind.Length);
            AddExtension("glow-color", OdfColor.Format(theme.ResolveColor(glow.Color)), OdfValueKind.Color);
            AddExtension("glow-transparency", OdfPercent.Format(new Ratio(Whole - theme.ResolveOpacity(glow.Color).Units)));
        }

        if (list?.SoftEdge is { } edge && edge.Radius > Length.Zero)
        {
            AddExtension("softedge-radius", OdfLength.Format(edge.Radius), OdfValueKind.Length);
        }

        void Add(OdfNamespace ns, string localName, string value, OdfValueKind kind = OdfValueKind.Text)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, ns, localName, value, kind));
        }

        void AddExtension(string localName, string value, OdfValueKind kind = OdfValueKind.Text)
        {
            if (_profile.WritesLibreOfficeExtensions)
            {
                Add(OdfNamespace.Loext, localName, value, kind);
            }
        }
    }

    /// <summary>Adds the properties of the text area of a shape.</summary>
    /// <param name="properties">The properties of the style.</param>
    /// <param name="body">The properties of the text body.</param>
    public void AddTextArea(List<AutomaticStyleProperty> properties, EffectiveTextBodyProperties body)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(body);
        Add(OdfNamespace.Draw, "textarea-horizontal-align", body.AnchorCenter ? "center" : "justify");
        Add(OdfNamespace.Draw, "textarea-vertical-align", body.Anchor switch
        {
            TextAnchor.Center => "middle",
            TextAnchor.Bottom => "bottom",
            _ => "top",
        });
        Add(OdfNamespace.Fo, "padding-left", Inset(body.InsetLeft), OdfValueKind.Length);
        Add(OdfNamespace.Fo, "padding-top", Inset(body.InsetTop), OdfValueKind.Length);
        Add(OdfNamespace.Fo, "padding-right", Inset(body.InsetRight), OdfValueKind.Length);
        Add(OdfNamespace.Fo, "padding-bottom", Inset(body.InsetBottom), OdfValueKind.Length);
        bool wraps = body.Wrap != TextWrapping.None;
        Add(OdfNamespace.Fo, "wrap-option", wraps ? "wrap" : "no-wrap");
        bool grows = body.Autofit is Autofit.Shape;
        Add(OdfNamespace.Draw, "auto-grow-height", grows ? "true" : "false", OdfValueKind.Boolean);
        Add(OdfNamespace.Draw, "auto-grow-width", grows && !wraps ? "true" : "false", OdfValueKind.Boolean);

        // draw:fit-to-size stretches the letters. LibreOffice 26.8 reads and writes the two properties so, too; older ones wrote the value shrink-to-fit, which no edition has.
        Add(OdfNamespace.Draw, "fit-to-size", "false", OdfValueKind.Boolean);
        Add(OdfNamespace.Style, "shrink-to-fit", body.Autofit is Autofit.Normal ? "true" : "false", OdfValueKind.Boolean);
        (string mode, string? extension) = body.VerticalType switch
        {
            VerticalTextKind.Horizontal => ("lr-tb", null),
            VerticalTextKind.MongolianVertical => ("tb-lr", null),
            VerticalTextKind.Vertical => ("tb-rl", "tb-rl90"),
            VerticalTextKind.Vertical270 => ("tb-lr", "bt-lr"),
            _ => ("tb-rl", (string?)null),
        };
        Add(OdfNamespace.Style, "writing-mode", mode);
        if (extension is not null && _profile.WritesLibreOfficeExtensions)
        {
            Add(OdfNamespace.Loext, "writing-mode", extension);
        }

        // The schema has no negative padding.
        static string Inset(Length inset)
        {
            return OdfLength.Format(Length.Max(inset, Length.Zero));
        }

        void Add(OdfNamespace ns, string localName, string value, OdfValueKind kind = OdfValueKind.Text)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.Graphic, ns, localName, value, kind));
        }
    }

    /// <summary>Adds the crop, the color mode and the opacity of a picture frame.</summary>
    /// <param name="properties">The properties of the style.</param>
    /// <param name="fill">The picture.</param>
    /// <param name="flipHorizontal">Whether it is mirrored from left to right.</param>
    /// <param name="flipVertical">Whether it is mirrored from top to bottom.</param>
    public void AddPicture(List<AutomaticStyleProperty> properties, PictureFill fill, bool flipHorizontal, bool flipVertical)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(fill);
        foreach (ImageEffect effect in fill.Blip.Effects)
        {
            switch (effect)
            {
                case GrayscaleEffect:
                    Add(OdfNamespace.Draw, "color-mode", "greyscale");
                    break;
                case BiLevelEffect:
                    Add(OdfNamespace.Draw, "color-mode", "mono");
                    break;
                case LuminanceEffect luminance:
                    if (luminance.Brightness < Ratio.Zero && _profile.Version == OdfVersion.Odf12)
                    {
                        // Before ODF 1.3 a picture could only be made brighter.
                        _profile.Omit(OdfTargetProfile.OmissionCode, "picture.darker");
                    }
                    else
                    {
                        Add(OdfNamespace.Draw, "luminance", OdfPercent.Format(luminance.Brightness));
                    }

                    Add(OdfNamespace.Draw, "contrast", OdfPercent.Format(luminance.Contrast));
                    break;
                default:
                    break;
            }
        }

        Ratio opacity = OpacityOf(fill.Blip);
        if (opacity != Ratio.One)
        {
            Add(OdfNamespace.Draw, "image-opacity", OdfPercent.Format(opacity));
        }

        if (fill.SourceRect is { IsNone: false } crop && (fill.Blip.Image ?? fill.Blip.SvgImage) is { } reference && _findImage(reference)?.NaturalSize is { } size)
        {
            Add(
                OdfNamespace.Fo,
                "clip",
                "rect(" + Side(size.Height, crop.Top) + ", " + Side(size.Width, crop.Right) + ", " + Side(size.Height, crop.Bottom) + ", " + Side(size.Width, crop.Left) + ")");
        }

        if (flipHorizontal || flipVertical)
        {
            Add(OdfNamespace.Style, "mirror", flipHorizontal && flipVertical ? "horizontal vertical" : flipHorizontal ? "horizontal" : "vertical");
        }

        // A picture may have two effects for one property, such as gray and then black and white: the later one is on top of the earlier one.
        void Add(OdfNamespace ns, string localName, string value)
        {
            var property = new AutomaticStyleProperty(OdfPropertyGroup.Graphic, ns, localName, value);
            int known = properties.FindIndex(item => item.Group == property.Group && item.Namespace == ns && item.LocalName == localName);
            if (known < 0)
            {
                properties.Add(property);
            }
            else
            {
                properties[known] = property;
            }
        }

        static string Side(Length whole, Ratio part)
        {
            return OdfLength.Format(new Length((long)Math.Round(whole.Emu * part.ToFraction(), MidpointRounding.AwayFromZero)));
        }
    }

    /// <summary>Writes the gradients, pictures, opacities, markers and dashes that were named, as children of <c>office:styles</c>.</summary>
    /// <param name="writer">The writer.</param>
    public void WriteResources(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        for (ResourceKind kind = 0; kind <= ResourceKind.Dash; kind++)
        {
            foreach (Resource resource in _resources)
            {
                if (resource.Kind == kind)
                {
                    Write(writer, resource.Element, resource.Name);
                }
            }
        }
    }

    /// <summary>Gives the file of an image.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The file; that of a PICT from a PPT file has no header of a metafile (FR-PPT-175).</returns>
    internal static IBlobSource SourceOf(PresentationImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return KeptPict.GetFile(image);
    }

    // The color of a line that is drawn with another fill: the first stop, or the foreground.
    internal static ColorSpec? ColorOf(Fill fill)
    {
        return fill switch
        {
            SolidFill solid => solid.Color,
            GradientFill { Stops.Count: > 0 } gradient => gradient.Stops[0].Color,
            PatternFill pattern => pattern.Foreground ?? ColorSpec.FromSrgb(default),
            NoFill => null,
            _ => ColorSpec.FromSrgb(default),
        };
    }

    private static void Write(XmlWriter writer, StyleElement element, string? name)
    {
        MasterPageWriter.Start(writer, element.Namespace, element.LocalName);
        if (name is not null)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Draw, "name", name);
        }

        foreach ((OdfNamespace ns, string localName, string value) in element.Attributes)
        {
            MasterPageWriter.Attribute(writer, ns, localName, value);
        }

        foreach (StyleElement child in element.Children)
        {
            Write(writer, child, null);
        }

        writer.WriteEndElement();
    }

    private static Ratio OpacityOf(Blip blip)
    {
        foreach (ImageEffect effect in blip.Effects)
        {
            if (effect is AlphaModulateFixedEffect alpha)
            {
                return alpha.Amount;
            }
        }

        return Ratio.One;
    }

    private void ReportGradient(GradientFill gradient, List<Stop> stops)
    {
        if (gradient.Shading is PathShading path)
        {
            Losses?.Report(DiagnosticDescriptors.GradientApproximatedOnSave, "fill.gradient.path" + path.Kind);
        }

        if (!_profile.WritesLibreOfficeExtensions && (stops.Count > 2 || stops[0].Position != 0 || stops[^1].Position != Whole))
        {
            Losses?.Report(DiagnosticDescriptors.GradientApproximatedOnSave, "fill.gradient.stops");
        }

        if (gradient.TileRect is { IsNone: false } || gradient.Flip != TileFlip.None)
        {
            Losses?.Report(DiagnosticDescriptors.GradientApproximatedOnSave, "fill.gradient.tile");
        }
    }

    private void ReportPicture(PictureFill picture)
    {
        foreach (ImageEffect effect in picture.Blip.Effects)
        {
            if (effect is not AlphaModulateFixedEffect)
            {
                Losses?.Report(DiagnosticDescriptors.EffectDroppedOrApproximated, "fill.picture." + effect.GetType().Name);
            }
        }

        if (picture.SourceRect is { IsNone: false } || picture.Mode is StretchMode { FillRect: { IsNone: false } })
        {
            Losses?.Report(DiagnosticDescriptors.ForeignOrUnmappedContentPreserved, "fill.picture.crop");
        }

        if (picture.Mode is TileMode { Flip: not TileFlip.None })
        {
            Losses?.Report(DiagnosticDescriptors.FlipDropped, "fill.picture.flip");
        }
    }

    private void ReportLine(EffectiveLine line)
    {
        if (line.Compound.Value != CompoundLine.Single)
        {
            Losses?.Report(DiagnosticDescriptors.LineApproximated2, "line.compound");
        }

        if (line.Fill.Value is not SolidFill)
        {
            Losses?.Report(DiagnosticDescriptors.LineApproximated2, "line.fill");
        }

        if (!IsSimple(line.Dash.Value))
        {
            Losses?.Report(DiagnosticDescriptors.LineApproximated2, "line.dash");
        }

        if (line.Alignment.Value != PenAlignment.Center)
        {
            Losses?.Report(DiagnosticDescriptors.LineApproximated2, "line.alignment");
        }
    }

    // Glow, soft edge and blur without the extensions of LibreOffice, and the forms of an outer shadow that ODF does not have.
    private void ReportEffects(EffectProperties? effects, EffectList? list)
    {
        if (Losses is not { } losses || effects is null)
        {
            return;
        }

        if (list is null)
        {
            if (effects is EffectDag)
            {
                Drop("effect.graph");
            }

            return;
        }

        if (list.InnerShadow is not null)
        {
            Drop("effect.innerShadow");
        }

        if (list.Reflection is not null)
        {
            Drop("effect.reflection");
        }

        if (list.PresetShadow is not null)
        {
            Drop("effect.presetShadow");
        }

        if (list.Blur is not null)
        {
            Drop("effect.blur");
        }

        if (list.FillOverlay is not null)
        {
            Drop("effect.fillOverlay");
        }

        if (list.OuterShadow is { } shadow && (shadow.ScaleX != Ratio.One || shadow.ScaleY != Ratio.One || shadow.SkewX != Angle.Zero || shadow.SkewY != Angle.Zero))
        {
            Drop("effect.shadowPerspective");
        }

        if (!_profile.WritesLibreOfficeExtensions)
        {
            if (list.Glow is { } glow && glow.Radius > Length.Zero)
            {
                Drop("effect.glow");
            }

            if (list.SoftEdge is { } edge && edge.Radius > Length.Zero)
            {
                Drop("effect.softEdge");
            }

            if (list.OuterShadow is { } blurred && blurred.BlurRadius > Length.Zero)
            {
                Drop("effect.shadowBlur");
            }
        }

        void Drop(string feature)
        {
            losses.Report(DiagnosticDescriptors.EffectDroppedOrApproximated, feature);
        }
    }

    private static string JoinOf(LineJoin join)
    {
        return join == LineJoin.Round ? "round" : join == LineJoin.Bevel ? "bevel" : "miter";
    }

    private static double Factor(LineEndSize? size)
    {
        return size switch
        {
            LineEndSize.Small => 2,
            LineEndSize.Large => 5,
            _ => 3,
        };
    }

    private static long Scale(Length size, Ratio scale)
    {
        return Math.Max((long)Math.Round(size.Emu * Math.Abs(scale.ToFraction()), MidpointRounding.AwayFromZero), 1);
    }

    // The offset of the tiles as a part of a tile, which repeats.
    private static Ratio Part(Length offset, long size)
    {
        double part = (double)offset.Emu / size;
        return new Ratio((int)Math.Round((part - Math.Floor(part)) * Whole, MidpointRounding.AwayFromZero));
    }

    private static string Offset(int position)
    {
        return OdfNumber.Format((double)position / Whole);
    }

    private static StyleElement Image(string path)
    {
        var element = new StyleElement(OdfNamespace.Draw, "fill-image");
        element.Attributes.Add((OdfNamespace.Xlink, "href", path));
        element.Attributes.Add((OdfNamespace.Xlink, "type", "simple"));
        element.Attributes.Add((OdfNamespace.Xlink, "show", "embed"));
        element.Attributes.Add((OdfNamespace.Xlink, "actuate", "onLoad"));
        return element;
    }

    // The 8 × 8 pixels of a pattern in its two colors: a PNG of 24 bits without compression.
    private static byte[] PatternTile(PatternMask mask, Rgb24 foreground, Rgb24 background)
    {
        byte[] pixels = new byte[PatternPixels * PatternPixels * 3];
        for (int row = 0; row < PatternPixels; row++)
        {
            for (int column = 0; column < PatternPixels; column++)
            {
                float share = mask.GetCoverage(column, row);
                int at = ((row * PatternPixels) + column) * 3;
                pixels[at] = Mix(foreground.R, background.R, share);
                pixels[at + 1] = Mix(foreground.G, background.G, share);
                pixels[at + 2] = Mix(foreground.B, background.B, share);
            }
        }

        return BlipStoreWriter.CreateColorPng(PatternPixels, pixels);

        static byte Mix(byte front, byte back, float share)
        {
            return (byte)Math.Round((front * share) + (back * (1 - share)), MidpointRounding.AwayFromZero);
        }
    }

    private static Form FormOf(GradientFill gradient, Size2D size)
    {
        if (gradient.Shading is not PathShading path)
        {
            var linear = gradient.Shading as LinearShading;
            Angle angle = linear?.Angle ?? Angle.Zero;
            if (linear?.Scaled == true && size.Width > Length.Zero && size.Height > Length.Zero)
            {
                (double sin, double cos) = angle.SinCos();
                angle = Angle.FromRadians(DeterministicMath.Atan2(sin * size.Height.Emu, cos * size.Width.Emu));
            }

            // The model turns clockwise from "to the right"; ODF counterclockwise from "down".
            return new Form("linear", new Angle((Angle.FullCircleUnits / 4) - angle.Units).Normalize(), new Ratio(Whole / 2), new Ratio(Whole / 2), false);
        }

        RelativeRect focus = path.FocusRect ?? new RelativeRect(new Ratio(Whole / 2), new Ratio(Whole / 2), new Ratio(Whole / 2), new Ratio(Whole / 2));
        return new Form(path.Kind == PathShadeKind.Circle ? "ellipsoid" : "rectangular", Angle.Zero, Middle(focus.Left, focus.Right), Middle(focus.Top, focus.Bottom), true);

        static Ratio Middle(Ratio near, Ratio far)
        {
            return new Ratio(Math.Clamp((int)(((long)near.Units + Whole - far.Units) / 2), 0, Whole));
        }
    }

    // The colors run from the start of ODF to its end; where the center is the end, that is backwards.
    private static List<Stop> InOrder(List<Stop> stops, Form form)
    {
        if (!form.IsPath)
        {
            return stops;
        }

        var reversed = new List<Stop>(stops.Count);
        for (int i = stops.Count - 1; i >= 0; i--)
        {
            reversed.Add(stops[i] with { Position = Whole - stops[i].Position });
        }

        return reversed;
    }

    private static void AddForm(StyleElement element, Form form)
    {
        element.Attributes.Add((OdfNamespace.Draw, "style", form.Style));
        if (form.IsPath)
        {
            element.Attributes.Add((OdfNamespace.Draw, "cx", OdfPercent.Format(form.X)));
            element.Attributes.Add((OdfNamespace.Draw, "cy", OdfPercent.Format(form.Y)));
        }

        element.Attributes.Add((OdfNamespace.Draw, "angle", OdfAngle.FormatDegrees(form.Angle)));
        element.Attributes.Add((OdfNamespace.Draw, "border", "0%"));
    }

    private StyleElement Gradient(List<Stop> stops, Form form)
    {
        List<Stop> ordered = InOrder(stops, form);
        var element = new StyleElement(OdfNamespace.Draw, "gradient");
        AddForm(element, form);
        element.Attributes.Add((OdfNamespace.Draw, "start-color", OdfColor.Format(ordered[0].Color)));
        element.Attributes.Add((OdfNamespace.Draw, "end-color", OdfColor.Format(ordered[^1].Color)));
        element.Attributes.Add((OdfNamespace.Draw, "start-intensity", "100%"));
        element.Attributes.Add((OdfNamespace.Draw, "end-intensity", "100%"));
        if (WritesStops(ordered))
        {
            foreach (Stop stop in ordered)
            {
                var child = new StyleElement(OdfNamespace.Loext, "gradient-stop");
                child.Attributes.Add((OdfNamespace.Svg, "offset", Offset(stop.Position)));
                child.Attributes.Add((OdfNamespace.Loext, "color-type", "rgb"));
                child.Attributes.Add((OdfNamespace.Loext, "color-value", OdfColor.Format(stop.Color)));
                element.Children.Add(child);
            }
        }

        return element;
    }

    private StyleElement Opacity(List<Stop> stops, Form form)
    {
        List<Stop> ordered = InOrder(stops, form);
        var element = new StyleElement(OdfNamespace.Draw, "opacity");
        AddForm(element, form);
        element.Attributes.Add((OdfNamespace.Draw, "start", OdfPercent.Format(ordered[0].Opacity)));
        element.Attributes.Add((OdfNamespace.Draw, "end", OdfPercent.Format(ordered[^1].Opacity)));
        if (WritesStops(ordered))
        {
            foreach (Stop stop in ordered)
            {
                var child = new StyleElement(OdfNamespace.Loext, "opacity-stop");
                child.Attributes.Add((OdfNamespace.Svg, "offset", Offset(stop.Position)));
                child.Attributes.Add((OdfNamespace.Svg, "stop-opacity", Offset(stop.Opacity.Units)));
                element.Children.Add(child);
            }
        }

        return element;
    }

    private bool WritesStops(List<Stop> stops)
    {
        return _profile.WritesLibreOfficeExtensions && (stops.Count > 2 || stops[0].Position != 0 || stops[^1].Position != Whole);
    }

    /// <summary>Tells whether a dash has two kinds of dash at most and one gap, which is what ODF can say.</summary>
    /// <param name="dash">The dash.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal static bool IsSimple(LineDash dash)
    {
        List<(double Dash, double Gap)> parts = PartsOf(dash);
        return parts.Count == 0 || (parts.TrueForAll(part => part.Gap == parts[0].Gap) && RunLength(parts, 0) is var first && first + RunLength(parts, first) == parts.Count);
    }

    private static StyleElement? Dash(LineDash dash, LineCap cap)
    {
        List<(double Dash, double Gap)> parts = PartsOf(dash);
        if (parts.Count == 0)
        {
            return null;
        }

        // The lengths of ODF are without the caps, which are half a line wide at each end.
        double ends = cap is LineCap.Round or LineCap.Square ? 1 : 0;
        int first = RunLength(parts, 0);
        int second = RunLength(parts, first);
        var element = new StyleElement(OdfNamespace.Draw, "stroke-dash");
        element.Attributes.Add((OdfNamespace.Draw, "style", cap == LineCap.Round ? "round" : "rect"));
        element.Attributes.Add((OdfNamespace.Draw, "dots1", first.ToString(CultureInfo.InvariantCulture)));
        element.Attributes.Add((OdfNamespace.Draw, "dots1-length", Percent(parts[0].Dash - ends)));
        if (second > 0)
        {
            element.Attributes.Add((OdfNamespace.Draw, "dots2", second.ToString(CultureInfo.InvariantCulture)));
            element.Attributes.Add((OdfNamespace.Draw, "dots2-length", Percent(parts[first].Dash - ends)));
        }

        element.Attributes.Add((OdfNamespace.Draw, "distance", Percent(parts[0].Gap + ends)));
        return element;

        // A dash without a length would be read as one that is as long as the line is wide.
        static string Percent(double lines)
        {
            return OdfPercent.Format(new Ratio((int)Math.Clamp(Math.Round(lines * Whole, MidpointRounding.AwayFromZero), 1000, int.MaxValue)));
        }
    }

    private static List<(double Dash, double Gap)> PartsOf(LineDash dash)
    {
        var parts = new List<(double Dash, double Gap)>();
        if (dash is PresetDash preset)
        {
            ReadOnlySpan<int> array = PresetDashTable.GetDashArray(preset.Value);
            for (int i = 0; i + 1 < array.Length; i += 2)
            {
                parts.Add((array[i], array[i + 1]));
            }
        }
        else if (dash is CustomDash custom)
        {
            foreach (DashStop stop in custom.Stops)
            {
                parts.Add((stop.Dash.ToFraction(), stop.Space.ToFraction()));
            }
        }

        return parts;
    }

    // How many dashes of one length follow each other.
    private static int RunLength(List<(double Dash, double Gap)> parts, int first)
    {
        int end = first;
        while (end < parts.Count && parts[end].Dash == parts[first].Dash)
        {
            end++;
        }

        return end - first;
    }

    // The tip is at the top. The view box has the proportions of the head: 1,000 units are one width of the line.
    private static StyleElement Marker(LineEndType type, double across, double along)
    {
        int w = (int)Math.Round(across * 1000);
        int h = (int)Math.Round(along * 1000);
        string path = type switch
        {
            LineEndType.Triangle => Path($"M{w / 2} 0 L{w} {h} 0 {h}Z"),
            LineEndType.Stealth => Path($"M{w / 2} 0 L{w} {h} {w / 2} {h * 2 / 3} 0 {h}Z"),
            LineEndType.Diamond => Path($"M{w / 2} 0 L{w} {h / 2} {w / 2} {h} 0 {h / 2}Z"),
            LineEndType.Oval => Oval(w, h),
            _ => Arrow(w, h),
        };
        var element = new StyleElement(OdfNamespace.Draw, "marker");
        element.Attributes.Add((OdfNamespace.Svg, "viewBox", Path($"0 0 {w} {h}")));
        element.Attributes.Add((OdfNamespace.Svg, "d", path));
        return element;
    }

    private static string Path(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    private static string Oval(int w, int h)
    {
        // The control points of a quarter of a circle are 0.5523 of the radius away.
        int x = w / 2;
        int y = h / 2;
        int dx = (int)Math.Round(x * 0.5523);
        int dy = (int)Math.Round(y * 0.5523);
        return Path($"M{x} 0 C{x + dx} 0 {w} {y - dy} {w} {y} C{w} {y + dy} {x + dx} {h} {x} {h} C{x - dx} {h} 0 {y + dy} 0 {y} C0 {y - dy} {x - dx} 0 {x} 0Z");
    }

    // Two barbs and the shaft between them, each as wide as the line, which is 1,000 units.
    private static string Arrow(int w, int h)
    {
        int middle = w / 2;
        double slope = (double)h / middle;
        double limb = 900 * Math.Sqrt(1 + (slope * slope));

        // The inner edge of a barb is the outer one moved down by the height that a level line of the limb has.
        int inner = (int)Math.Min(Math.Round(limb), h * 0.6);
        int foot = (int)Math.Round(inner / slope);
        int shaft = Math.Min(450, Math.Max(middle - foot, 0) / 2);
        int under = (int)Math.Round(inner + (shaft * slope));
        return Path($"M{middle} 0 L{w} {h} {w - foot} {h} {middle + shaft} {Math.Min(under, h)} {middle + shaft} {h} {middle - shaft} {h} {middle - shaft} {Math.Min(under, h)} {foot} {h} 0 {h}Z");
    }

    private string GetName(ResourceKind kind, StyleElement element)
    {
        string key = element.ToKey();
        if (!_byContent.TryGetValue(key, out Resource? resource))
        {
            string prefix = kind switch
            {
                ResourceKind.Gradient => "Gradient_",
                ResourceKind.Image => "Image_",
                ResourceKind.Opacity => "Opacity_",
                ResourceKind.Marker => "Marker_",
                _ => "Dash_",
            };
            resource = new Resource(kind, prefix + (++_counts[(int)kind]).ToString(CultureInfo.InvariantCulture), element);
            _byContent.Add(key, resource);
            _resources.Add(resource);
        }

        return resource.Name;
    }

    private readonly record struct Stop(int Position, Rgb24 Color, Ratio Opacity);

    private readonly record struct Form(string Style, Angle Angle, Ratio X, Ratio Y, bool IsPath);

    private sealed record Resource(ResourceKind Kind, string Name, StyleElement Element);

    private sealed class StyleElement(OdfNamespace ns, string localName)
    {
        public OdfNamespace Namespace { get; } = ns;

        public string LocalName { get; } = localName;

        public List<(OdfNamespace Namespace, string LocalName, string Value)> Attributes { get; } = [];

        public List<StyleElement> Children { get; } = [];

        public string ToKey()
        {
            var parts = new List<string> { LocalName };
            foreach ((OdfNamespace _, string localName, string value) in Attributes)
            {
                parts.Add(localName + "=" + value);
            }

            foreach (StyleElement child in Children)
            {
                parts.Add("(" + child.ToKey() + ")");
            }

            return string.Join('|', parts);
        }
    }
}
