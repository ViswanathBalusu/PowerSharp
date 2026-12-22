// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>
/// The effect element of every kind with every option value, written down from the schemas and from the decks that PowerPoint 16.0 (build 20625) saved (corpus/animation/transitions/README.md), not from the code under test.
/// </summary>
internal static class TransitionCases
{
    private static readonly (string Token, EightDirection Value)[] s_eight =
    [
        ("l", EightDirection.Left), ("u", EightDirection.Up), ("r", EightDirection.Right), ("d", EightDirection.Down),
        ("lu", EightDirection.LeftUp), ("ru", EightDirection.RightUp), ("ld", EightDirection.LeftDown), ("rd", EightDirection.RightDown),
    ];

    private static readonly (string Token, SideDirection Value)[] s_sides = [("l", SideDirection.Left), ("u", SideDirection.Up), ("r", SideDirection.Right), ("d", SideDirection.Down)];
    private static readonly (string Token, LeftRightDirection Value)[] s_leftRight = [("l", LeftRightDirection.Left), ("r", LeftRightDirection.Right)];

    /// <summary>The kinds of ECMA-376.</summary>
    public static List<(string Xml, TransitionKind Kind, TransitionOptions Options)> Ecma()
    {
        var cases = new List<(string, TransitionKind, TransitionOptions)>();
        foreach ((string name, TransitionKind kind) in new[] { ("blinds", TransitionKind.Blinds), ("checker", TransitionKind.Checker), ("comb", TransitionKind.Comb), ("randomBar", TransitionKind.RandomBar) })
        {
            cases.Add(("<p:" + name + "/>", kind, new OrientationOptions(TransitionOrientation.Horizontal)));
            cases.Add(("<p:" + name + " dir=\"vert\"/>", kind, new OrientationOptions(TransitionOrientation.Vertical)));
        }

        foreach ((string name, TransitionKind kind) in new[]
        {
            ("circle", TransitionKind.Circle), ("diamond", TransitionKind.Diamond), ("dissolve", TransitionKind.Dissolve), ("newsflash", TransitionKind.Newsflash), ("plus", TransitionKind.Plus),
            ("random", TransitionKind.Random), ("wedge", TransitionKind.Wedge),
        })
        {
            cases.Add(("<p:" + name + "/>", kind, new NoTransitionOptions()));
        }

        foreach ((string name, TransitionKind kind) in new[] { ("cover", TransitionKind.Cover), ("pull", TransitionKind.Pull) })
        {
            cases.AddRange(s_eight.Select(d => ("<p:" + name + Dir(d.Token, "l") + "/>", kind, (TransitionOptions)new EightDirectionOptions(d.Value))));
        }

        foreach ((string name, TransitionKind kind) in new[] { ("cut", TransitionKind.Cut), ("fade", TransitionKind.Fade) })
        {
            cases.Add(("<p:" + name + "/>", kind, new ThroughBlackOptions(false)));
            cases.Add(("<p:" + name + " thruBlk=\"1\"/>", kind, new ThroughBlackOptions(true)));
        }

        foreach ((string name, TransitionKind kind) in new[] { ("push", TransitionKind.Push), ("wipe", TransitionKind.Wipe) })
        {
            cases.AddRange(s_sides.Select(d => ("<p:" + name + Dir(d.Token, "l") + "/>", kind, (TransitionOptions)new SideDirectionOptions(d.Value))));
        }

        cases.Add(("<p:split/>", TransitionKind.Split, new SplitOptions(TransitionOrientation.Horizontal, InOutDirection.Out)));
        cases.Add(("<p:split dir=\"in\"/>", TransitionKind.Split, new SplitOptions(TransitionOrientation.Horizontal, InOutDirection.In)));
        cases.Add(("<p:split orient=\"vert\"/>", TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out)));
        cases.Add(("<p:split orient=\"vert\" dir=\"in\"/>", TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.In)));
        cases.Add(("<p:strips/>", TransitionKind.Strips, new CornerDirectionOptions(CornerDirection.LeftUp)));
        cases.Add(("<p:strips dir=\"ru\"/>", TransitionKind.Strips, new CornerDirectionOptions(CornerDirection.RightUp)));
        cases.Add(("<p:strips dir=\"ld\"/>", TransitionKind.Strips, new CornerDirectionOptions(CornerDirection.LeftDown)));
        cases.Add(("<p:strips dir=\"rd\"/>", TransitionKind.Strips, new CornerDirectionOptions(CornerDirection.RightDown)));
        cases.Add(("<p:wheel/>", TransitionKind.Wheel, new WheelOptions(4)));
        cases.Add(("<p:wheel spokes=\"1\"/>", TransitionKind.Wheel, new WheelOptions(1)));
        cases.Add(("<p:wheel spokes=\"8\"/>", TransitionKind.Wheel, new WheelOptions(8)));
        cases.Add(("<p:zoom/>", TransitionKind.Zoom, new InOutOptions(InOutDirection.Out)));
        cases.Add(("<p:zoom dir=\"in\"/>", TransitionKind.Zoom, new InOutOptions(InOutDirection.In)));
        return cases;
    }

    /// <summary>The kinds of PowerPoint 2010.</summary>
    public static List<(string Xml, TransitionKind Kind, TransitionOptions Options)> PowerPoint2010()
    {
        var cases = new List<(string, TransitionKind, TransitionOptions)>();
        foreach ((string start, string end, TransitionKind kind) in new[]
        {
            ("vortex", string.Empty, TransitionKind.Vortex), ("pan", string.Empty, TransitionKind.Pan), ("prism", string.Empty, TransitionKind.Cube), ("prism", " isInverted=\"1\"", TransitionKind.Box),
            ("prism", " isContent=\"1\"", TransitionKind.Rotate), ("prism", " isContent=\"1\" isInverted=\"1\"", TransitionKind.Orbit),
        })
        {
            cases.AddRange(s_sides.Select(d => ("<p14:" + start + Dir(d.Token, "l") + end + "/>", kind, (TransitionOptions)new SideDirectionOptions(d.Value))));
        }

        foreach ((string name, TransitionKind kind) in new[]
        {
            ("switch", TransitionKind.Switch), ("flip", TransitionKind.Flip), ("ferris", TransitionKind.Ferris), ("gallery", TransitionKind.Gallery), ("conveyor", TransitionKind.Conveyor),
        })
        {
            // PowerPoint does not open a file without this attribute.
            cases.AddRange(s_leftRight.Select(d => ("<p14:" + name + " dir=\"" + d.Token + "\"/>", kind, (TransitionOptions)new LeftRightOptions(d.Value))));
        }

        foreach ((string token, RippleOrigin origin) in new[]
        {
            ("center", RippleOrigin.Center), ("lu", RippleOrigin.LeftUp), ("ru", RippleOrigin.RightUp), ("ld", RippleOrigin.LeftDown), ("rd", RippleOrigin.RightDown),
        })
        {
            cases.Add(("<p14:ripple" + Dir(token, "center") + "/>", TransitionKind.Ripple, new RippleOptions(origin)));
        }

        foreach ((string name, TransitionKind kind) in new[] { ("doors", TransitionKind.Doors), ("window", TransitionKind.Window) })
        {
            cases.Add(("<p14:" + name + "/>", kind, new OrientationOptions(TransitionOrientation.Horizontal)));
            cases.Add(("<p14:" + name + " dir=\"vert\"/>", kind, new OrientationOptions(TransitionOrientation.Vertical)));
        }

        foreach ((string token, SideDirection side) in s_sides)
        {
            cases.Add(("<p14:glitter" + Dir(token, "l") + "/>", TransitionKind.Glitter, new GlitterOptions(side, GlitterPattern.Diamond)));
            cases.Add(("<p14:glitter" + Dir(token, "l") + " pattern=\"hexagon\"/>", TransitionKind.Glitter, new GlitterOptions(side, GlitterPattern.Hexagon)));
        }

        cases.Add(("<p14:shred/>", TransitionKind.Shred, new ShredOptions(InOutDirection.In, ShredPattern.Strip)));
        cases.Add(("<p14:shred dir=\"out\"/>", TransitionKind.Shred, new ShredOptions(InOutDirection.Out, ShredPattern.Strip)));
        cases.Add(("<p14:shred pattern=\"rectangle\"/>", TransitionKind.Shred, new ShredOptions(InOutDirection.In, ShredPattern.Rectangle)));
        cases.Add(("<p14:shred pattern=\"rectangle\" dir=\"out\"/>", TransitionKind.Shred, new ShredOptions(InOutDirection.Out, ShredPattern.Rectangle)));
        cases.Add(("<p14:warp/>", TransitionKind.Warp, new InOutOptions(InOutDirection.Out)));
        cases.Add(("<p14:warp dir=\"in\"/>", TransitionKind.Warp, new InOutOptions(InOutDirection.In)));
        cases.Add(("<p14:flythrough/>", TransitionKind.Flythrough, new FlyThroughOptions(InOutDirection.In, false)));
        cases.Add(("<p14:flythrough dir=\"out\"/>", TransitionKind.Flythrough, new FlyThroughOptions(InOutDirection.Out, false)));
        cases.Add(("<p14:flythrough hasBounce=\"1\"/>", TransitionKind.Flythrough, new FlyThroughOptions(InOutDirection.In, true)));
        cases.Add(("<p14:flythrough dir=\"out\" hasBounce=\"1\"/>", TransitionKind.Flythrough, new FlyThroughOptions(InOutDirection.Out, true)));
        cases.Add(("<p14:reveal/>", TransitionKind.Reveal, new RevealOptions(LeftRightDirection.Left, false)));
        cases.Add(("<p14:reveal dir=\"r\"/>", TransitionKind.Reveal, new RevealOptions(LeftRightDirection.Right, false)));
        cases.Add(("<p14:reveal thruBlk=\"1\"/>", TransitionKind.Reveal, new RevealOptions(LeftRightDirection.Left, true)));
        cases.Add(("<p14:reveal thruBlk=\"1\" dir=\"r\"/>", TransitionKind.Reveal, new RevealOptions(LeftRightDirection.Right, true)));
        cases.Add(("<p14:honeycomb/>", TransitionKind.Honeycomb, new NoTransitionOptions()));
        cases.Add(("<p14:flash/>", TransitionKind.Flash, new NoTransitionOptions()));
        cases.Add(("<p14:wheelReverse/>", TransitionKind.WheelReverse, new WheelOptions(4)));
        cases.Add(("<p14:wheelReverse spokes=\"1\"/>", TransitionKind.WheelReverse, new WheelOptions(1)));
        return cases;
    }

    /// <summary>The presets of PowerPoint 2013.</summary>
    public static List<(string Xml, TransitionKind Kind, TransitionOptions Options)> PowerPoint2012()
    {
        var cases = new List<(string, TransitionKind, TransitionOptions)>();
        foreach ((string preset, TransitionKind kind) in new[]
        {
            ("fallOver", TransitionKind.FallOver), ("drape", TransitionKind.Drape), ("curtains", TransitionKind.Curtains), ("wind", TransitionKind.Wind), ("prestige", TransitionKind.Prestige),
            ("fracture", TransitionKind.Fracture), ("crush", TransitionKind.Crush), ("peelOff", TransitionKind.PeelOff), ("pageCurlDouble", TransitionKind.PageCurlDouble),
            ("pageCurlSingle", TransitionKind.PageCurlSingle), ("airplane", TransitionKind.Airplane), ("origami", TransitionKind.Origami),
        })
        {
            cases.Add(("<p15:prstTrans prst=\"" + preset + "\"/>", kind, new PresetTransitionOptions(false, false)));
            cases.Add(("<p15:prstTrans prst=\"" + preset + "\" invX=\"1\"/>", kind, new PresetTransitionOptions(true, false)));
            cases.Add(("<p15:prstTrans prst=\"" + preset + "\" invY=\"1\"/>", kind, new PresetTransitionOptions(false, true)));
            cases.Add(("<p15:prstTrans prst=\"" + preset + "\" invX=\"1\" invY=\"1\"/>", kind, new PresetTransitionOptions(true, true)));
        }

        return cases;
    }

    /// <summary>Morph.</summary>
    public static List<(string Xml, TransitionKind Kind, TransitionOptions Options)> Morph()
    {
        return
        [
            ("<p159:morph option=\"byObject\"/>", TransitionKind.Morph, new MorphOptions(MorphGranularity.ByObject)),
            ("<p159:morph option=\"byWord\"/>", TransitionKind.Morph, new MorphOptions(MorphGranularity.ByWord)),
            ("<p159:morph option=\"byChar\"/>", TransitionKind.Morph, new MorphOptions(MorphGranularity.ByCharacter)),
        ];
    }

    private static string Dir(string token, string absent)
    {
        return token == absent ? string.Empty : " dir=\"" + token + "\"";
    }
}
