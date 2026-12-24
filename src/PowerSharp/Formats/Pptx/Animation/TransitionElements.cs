// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>The elements of the transition kinds and their attributes, in both directions (SR-ANI-141 to SR-ANI-147, SR-ANI-160 to SR-ANI-165, SR-ANI-180, SR-ANI-181).</summary>
/// <remarks>
/// An attribute with the default of the kind is not written, except where PowerPoint always writes it: it does not open a file whose <c>p14:switch</c>, <c>p14:flip</c>, <c>p14:ferris</c>, <c>p14:gallery</c> or
/// <c>p14:conveyor</c> has no <c>dir</c>, whose <c>p15:prstTrans</c> has no <c>prst</c>, or whose <c>p159:morph</c> has no <c>option</c> (measured with PowerPoint 16.0, build 20625).
/// </remarks>
internal static class TransitionElements
{
    private const string Prism = "prism";
    private const string Preset = "prstTrans";

    private static readonly string[] s_orientations = ["horz", "vert"];
    private static readonly string[] s_sides = ["l", "u", "r", "d"];
    private static readonly string[] s_eight = ["l", "u", "r", "d", "lu", "ru", "ld", "rd"];
    private static readonly string[] s_corners = ["lu", "ru", "ld", "rd"];
    private static readonly string[] s_leftRight = ["l", "r"];
    private static readonly string[] s_inOut = ["in", "out"];
    private static readonly string[] s_origins = ["center", "lu", "ru", "ld", "rd"];
    private static readonly string[] s_glitter = ["diamond", "hexagon"];
    private static readonly string[] s_shred = ["strip", "rectangle"];
    private static readonly string[] s_morph = ["byObject", "byWord", "byChar"];

    // Indexed by kind; the names of the presets are the values of prst.
    private static readonly string[] s_names =
    [
        string.Empty, "blinds", "checker", "comb", "randomBar", "circle", "diamond", "dissolve", "newsflash", "plus", "random", "wedge", "cover", "pull", "cut", "fade", "push", "wipe", "split", "strips", "wheel", "zoom",
        "vortex", "switch", "flip", "ripple", "honeycomb", "flash", Prism, Prism, Prism, Prism, "doors", "window", "ferris", "gallery", "conveyor", "pan", "glitter", "warp", "flythrough", "shred", "reveal", "wheelReverse",
        "fallOver", "drape", "curtains", "wind", "prestige", "fracture", "crush", "peelOff", "pageCurlDouble", "pageCurlSingle", "airplane", "origami", "morph", string.Empty,
    ];

    private static readonly Dictionary<XName, TransitionKind> s_kinds = CreateKinds();

    /// <summary>Gets the namespace of the element of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The namespace.</returns>
    public static string NamespaceOf(TransitionKind kind)
    {
        return kind switch
        {
            <= TransitionKind.Zoom => PptxNames.PresentationMl,
            <= TransitionKind.WheelReverse => AnimationXml.PowerPoint2010,
            <= TransitionKind.Origami => AnimationXml.PowerPoint2012,
            _ => AnimationXml.PowerPoint2015,
        };
    }

    /// <summary>Gets the name of the element of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public static XName NameOf(TransitionKind kind)
    {
        return XName.Get(IsPreset(kind) ? Preset : s_names[(int)kind], NamespaceOf(kind));
    }

    /// <summary>Reads the element of a transition.</summary>
    /// <param name="element">The element.</param>
    /// <param name="onInvalid">Receives each attribute whose value is not valid; its default is used.</param>
    /// <returns>The kind, which is <see cref="TransitionKind.Unknown"/> for an element that is not known, and its options.</returns>
    public static (TransitionKind Kind, TransitionOptions Options) Read(XElement element, Action<XAttribute>? onInvalid)
    {
        TransitionKind kind = TransitionKind.Unknown;
        if (element.Name == XName.Get(Preset, AnimationXml.PowerPoint2012))
        {
            int index = element.Attribute("prst") is { } preset ? Array.IndexOf(s_names, preset.Value, (int)TransitionKind.FallOver, TransitionKind.Origami - TransitionKind.FallOver + 1) : (int)TransitionKind.FallOver;
            kind = index < 0 ? TransitionKind.Unknown : (TransitionKind)index;
        }
        else if (s_kinds.TryGetValue(element.Name, out TransitionKind known))
        {
            kind = known;
        }

        if (kind == TransitionKind.Unknown)
        {
            return (kind, new UnknownTransitionOptions(element.Name.LocalName, element.Name.NamespaceName));
        }

        if (kind == TransitionKind.Cube)
        {
            kind = (Flag("isContent", false), Flag("isInverted", false)) switch
            {
                (false, false) => TransitionKind.Cube,
                (false, true) => TransitionKind.Box,
                (true, false) => TransitionKind.Rotate,
                _ => TransitionKind.Orbit,
            };
        }

        TransitionOptions options = TransitionFamilies.DefaultOf(kind) switch
        {
            OrientationOptions d => new OrientationOptions((TransitionOrientation)Token("dir", s_orientations, (int)d.Orientation)),
            EightDirectionOptions d => new EightDirectionOptions((EightDirection)Token("dir", s_eight, (int)d.Direction)),
            SideDirectionOptions d => new SideDirectionOptions((SideDirection)Token("dir", s_sides, (int)d.Direction)),
            CornerDirectionOptions d => new CornerDirectionOptions((CornerDirection)Token("dir", s_corners, (int)d.Direction)),
            LeftRightOptions d => new LeftRightOptions((LeftRightDirection)Token("dir", s_leftRight, (int)d.Direction)),
            InOutOptions d => new InOutOptions((InOutDirection)Token("dir", s_inOut, (int)d.Direction)),
            SplitOptions d => new SplitOptions((TransitionOrientation)Token("orient", s_orientations, (int)d.Orientation), (InOutDirection)Token("dir", s_inOut, (int)d.Direction)),
            ThroughBlackOptions d => new ThroughBlackOptions(Flag("thruBlk", d.ThroughBlack)),
            WheelOptions d => new WheelOptions(Spokes(d.Spokes)),
            RevealOptions d => new RevealOptions((LeftRightDirection)Token("dir", s_leftRight, (int)d.Direction), Flag("thruBlk", d.ThroughBlack)),
            RippleOptions d => new RippleOptions((RippleOrigin)Token("dir", s_origins, (int)d.Origin)),
            GlitterOptions d => new GlitterOptions((SideDirection)Token("dir", s_sides, (int)d.Direction), (GlitterPattern)Token("pattern", s_glitter, (int)d.Pattern)),
            ShredOptions d => new ShredOptions((InOutDirection)Token("dir", s_inOut, (int)d.Direction), (ShredPattern)Token("pattern", s_shred, (int)d.Pattern)),
            FlyThroughOptions d => new FlyThroughOptions((InOutDirection)Token("dir", s_inOut, (int)d.Direction), Flag("hasBounce", d.Bounce)),
            PresetTransitionOptions => new PresetTransitionOptions(Flag("invX", false), Flag("invY", false)),
            MorphOptions d => new MorphOptions((MorphGranularity)Token("option", s_morph, (int)d.Granularity)),
            _ => TransitionFamilies.None,
        };
        return (kind, options);

        int Token(string name, string[] tokens, int absent)
        {
            if (element.Attribute(name) is not { } attribute)
            {
                return absent;
            }

            int index = Array.IndexOf(tokens, attribute.Value.Trim());
            if (index < 0)
            {
                onInvalid?.Invoke(attribute);
                return absent;
            }

            return index;
        }

        bool Flag(string name, bool absent)
        {
            if (element.Attribute(name) is not { } attribute)
            {
                return absent;
            }

            if (TryParseBoolean(attribute.Value, out bool value))
            {
                return value;
            }

            onInvalid?.Invoke(attribute);
            return absent;
        }

        int Spokes(int absent)
        {
            if (element.Attribute("spokes") is not { } attribute)
            {
                return absent;
            }

            if (int.TryParse(attribute.Value, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int value) && value is >= 1 and <= WheelOptions.MaxSpokes)
            {
                return value;
            }

            onInvalid?.Invoke(attribute);
            return absent;
        }
    }

    /// <summary>Writes the attributes of a kind into its element; other attributes of the element stay.</summary>
    /// <param name="element">The element, with the name of the kind.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="options">The options.</param>
    public static void Write(XElement element, TransitionKind kind, TransitionOptions options)
    {
        TransitionOptions defaults = TransitionFamilies.DefaultOf(kind);
        switch (options)
        {
            case OrientationOptions o:
                Token("dir", s_orientations, (int)o.Orientation, (int)((OrientationOptions)defaults).Orientation);
                break;
            case EightDirectionOptions o:
                Token("dir", s_eight, (int)o.Direction, (int)((EightDirectionOptions)defaults).Direction);
                break;
            case SideDirectionOptions o:
                Token("dir", s_sides, (int)o.Direction, (int)((SideDirectionOptions)defaults).Direction);
                if (kind is >= TransitionKind.Cube and <= TransitionKind.Orbit)
                {
                    Flag("isContent", kind is TransitionKind.Rotate or TransitionKind.Orbit);
                    Flag("isInverted", kind is TransitionKind.Box or TransitionKind.Orbit);
                }

                break;
            case CornerDirectionOptions o:
                Token("dir", s_corners, (int)o.Direction, (int)((CornerDirectionOptions)defaults).Direction);
                break;
            case LeftRightOptions o:
                Token("dir", s_leftRight, (int)o.Direction, -1);
                break;
            case InOutOptions o:
                Token("dir", s_inOut, (int)o.Direction, (int)((InOutOptions)defaults).Direction);
                break;
            case SplitOptions o:
                Token("orient", s_orientations, (int)o.Orientation, (int)((SplitOptions)defaults).Orientation);
                Token("dir", s_inOut, (int)o.Direction, (int)((SplitOptions)defaults).Direction);
                break;
            case ThroughBlackOptions o:
                Flag("thruBlk", o.ThroughBlack);
                break;
            case WheelOptions o:
                Set("spokes", o == defaults ? null : o.Spokes.ToString(CultureInfo.InvariantCulture));
                break;
            case RevealOptions o:
                Flag("thruBlk", o.ThroughBlack);
                Token("dir", s_leftRight, (int)o.Direction, (int)((RevealOptions)defaults).Direction);
                break;
            case RippleOptions o:
                Token("dir", s_origins, (int)o.Origin, (int)((RippleOptions)defaults).Origin);
                break;
            case GlitterOptions o:
                Token("dir", s_sides, (int)o.Direction, (int)((GlitterOptions)defaults).Direction);
                Token("pattern", s_glitter, (int)o.Pattern, (int)((GlitterOptions)defaults).Pattern);
                break;
            case ShredOptions o:
                Token("pattern", s_shred, (int)o.Pattern, (int)((ShredOptions)defaults).Pattern);
                Token("dir", s_inOut, (int)o.Direction, (int)((ShredOptions)defaults).Direction);
                break;
            case FlyThroughOptions o:
                Token("dir", s_inOut, (int)o.Direction, (int)((FlyThroughOptions)defaults).Direction);
                Flag("hasBounce", o.Bounce);
                break;
            case PresetTransitionOptions o:
                Set("prst", s_names[(int)kind]);
                Flag("invX", o.InvertX);
                Flag("invY", o.InvertY);
                break;
            case MorphOptions o:
                Token("option", s_morph, (int)o.Granularity, -1);
                break;
            default:
                break;
        }

        void Token(string name, string[] tokens, int value, int absent)
        {
            Set(name, value == absent ? null : tokens[value]);
        }

        void Flag(string name, bool value)
        {
            Set(name, value ? "1" : null);
        }

        void Set(string name, string? value)
        {
            element.SetAttributeValue(name, value);
        }
    }

    /// <summary>Parses an <c>xsd:boolean</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the text is one.</returns>
    public static bool TryParseBoolean(ReadOnlySpan<char> text, out bool value)
    {
        ReadOnlySpan<char> trimmed = text.Trim();
        value = trimmed is "1" or "true";
        return value || trimmed is "0" or "false";
    }

    private static bool IsPreset(TransitionKind kind)
    {
        return kind is >= TransitionKind.FallOver and <= TransitionKind.Origami;
    }

    private static Dictionary<XName, TransitionKind> CreateKinds()
    {
        var kinds = new Dictionary<XName, TransitionKind>();
        for (TransitionKind kind = TransitionKind.Blinds; kind <= TransitionKind.Morph; kind++)
        {
            // The first of the prism kinds stands for all four.
            _ = IsPreset(kind) || kinds.TryAdd(NameOf(kind), kind);
        }

        return kinds;
    }
}
