// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>The names of the effects (FR-ANI-171). They are for finding a preset with <see cref="EffectPresets.Resolve"/>; what a file has, and what identifies a preset, is the <see cref="EffectPresetKey"/>.</summary>
public enum EffectType
{
    /// <summary>An effect without a preset.</summary>
    Custom = 0,

    /// <summary>Appear: an entrance or an exit.</summary>
    Appear = 1,

    /// <summary>Curve Up Down: an entrance or an exit.</summary>
    CurveUpDown = 2,

    /// <summary>Ascend: an entrance or an exit.</summary>
    Ascend = 3,

    /// <summary>Another name of <see cref="Ascend"/>.</summary>
    FloatUp = Ascend,

    /// <summary>Blast: an emphasis.</summary>
    Blast = 4,

    /// <summary>Blinds: an entrance or an exit.</summary>
    Blinds = 5,

    /// <summary>Blink: an emphasis.</summary>
    Blink = 6,

    /// <summary>Bold Flash: an emphasis.</summary>
    BoldFlash = 7,

    /// <summary>Bold Reveal: an emphasis.</summary>
    BoldReveal = 8,

    /// <summary>Boomerang: an entrance or an exit.</summary>
    Boomerang = 9,

    /// <summary>Bounce: an entrance or an exit.</summary>
    Bounce = 10,

    /// <summary>Box: an entrance or an exit.</summary>
    Box = 11,

    /// <summary>Brush On Color: an emphasis.</summary>
    BrushOnColor = 12,

    /// <summary>Brush On Underline: an emphasis.</summary>
    BrushOnUnderline = 13,

    /// <summary>Center Revolve: an entrance or an exit.</summary>
    CenterRevolve = 14,

    /// <summary>Change Fill Color: an emphasis.</summary>
    ChangeFillColor = 15,

    /// <summary>Change Font: an emphasis.</summary>
    ChangeFont = 16,

    /// <summary>Change Font Color: an emphasis.</summary>
    ChangeFontColor = 17,

    /// <summary>Change Font Size: an emphasis.</summary>
    ChangeFontSize = 18,

    /// <summary>Change Font Style: an emphasis.</summary>
    ChangeFontStyle = 19,

    /// <summary>Change Line Color: an emphasis.</summary>
    ChangeLineColor = 20,

    /// <summary>Checkerboard: an entrance or an exit.</summary>
    Checkerboard = 21,

    /// <summary>Circle: an entrance or an exit.</summary>
    Circle = 22,

    /// <summary>Color Blend: an emphasis.</summary>
    ColorBlend = 23,

    /// <summary>Color Typewriter: an entrance or an exit.</summary>
    ColorTypewriter = 24,

    /// <summary>Color Wave: an emphasis.</summary>
    ColorWave = 25,

    /// <summary>Complementary Color: an emphasis.</summary>
    ComplementaryColor = 26,

    /// <summary>Complementary Color 2: an emphasis.</summary>
    ComplementaryColor2 = 27,

    /// <summary>Compress: an entrance or an exit.</summary>
    Compress = 28,

    /// <summary>Contrasting Color: an emphasis.</summary>
    ContrastingColor = 29,

    /// <summary>Crawl: an entrance or an exit.</summary>
    Crawl = 30,

    /// <summary>Credits: an entrance or an exit.</summary>
    Credits = 31,

    /// <summary>Darken: an emphasis.</summary>
    Darken = 32,

    /// <summary>Desaturate: an emphasis.</summary>
    Desaturate = 33,

    /// <summary>Descend: an entrance or an exit.</summary>
    Descend = 34,

    /// <summary>Another name of <see cref="Descend"/>.</summary>
    FloatDown = Descend,

    /// <summary>Diamond: an entrance or an exit.</summary>
    Diamond = 35,

    /// <summary>Dissolve: an entrance or an exit.</summary>
    Dissolve = 36,

    /// <summary>Ease In Out: an entrance or an exit.</summary>
    EaseInOut = 37,

    /// <summary>Expand: an entrance or an exit.</summary>
    Expand = 38,

    /// <summary>Fade: an entrance or an exit.</summary>
    Fade = 39,

    /// <summary>Faded Swivel: an entrance or an exit.</summary>
    FadedSwivel = 40,

    /// <summary>Faded Zoom: an entrance or an exit.</summary>
    FadedZoom = 41,

    /// <summary>Pulse: an emphasis.</summary>
    FlashBulb = 42,

    /// <summary>Flash Once: an entrance or an exit.</summary>
    FlashOnce = 43,

    /// <summary>Color Pulse: an emphasis.</summary>
    Flicker = 44,

    /// <summary>Flip: an entrance or an exit.</summary>
    Flip = 45,

    /// <summary>Float: an entrance or an exit.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The name that spec 20 section 3.6 gives the effect; it is not the type.")]
    Float = 46,

    /// <summary>Fly In: an entrance or an exit.</summary>
    Fly = 47,

    /// <summary>Fold: an entrance or an exit.</summary>
    Fold = 48,

    /// <summary>Glide: an entrance or an exit.</summary>
    Glide = 49,

    /// <summary>Grow And Turn: an entrance or an exit.</summary>
    GrowAndTurn = 50,

    /// <summary>Grow Shrink: an emphasis.</summary>
    GrowShrink = 51,

    /// <summary>Grow With Color: an emphasis.</summary>
    GrowWithColor = 52,

    /// <summary>Lighten: an emphasis.</summary>
    Lighten = 53,

    /// <summary>Light Speed: an entrance or an exit.</summary>
    LightSpeed = 54,

    /// <summary>Media Pause: a media command.</summary>
    MediaPause = 55,

    /// <summary>Media Play: a media command.</summary>
    MediaPlay = 56,

    /// <summary>Media Stop: a media command.</summary>
    MediaStop = 57,

    /// <summary>4 Point Star: a motion path.</summary>
    Path4PointStar = 58,

    /// <summary>5 Point Star: a motion path.</summary>
    Path5PointStar = 59,

    /// <summary>6 Point Star: a motion path.</summary>
    Path6PointStar = 60,

    /// <summary>8 Point Star: a motion path.</summary>
    Path8PointStar = 61,

    /// <summary>Arc Down: a motion path.</summary>
    PathArcDown = 62,

    /// <summary>Arc Left: a motion path.</summary>
    PathArcLeft = 63,

    /// <summary>Arc Right: a motion path.</summary>
    PathArcRight = 64,

    /// <summary>Arc Up: a motion path.</summary>
    PathArcUp = 65,

    /// <summary>Bean: a motion path.</summary>
    PathBean = 66,

    /// <summary>Bounce Left: a motion path.</summary>
    PathBounceLeft = 67,

    /// <summary>Bounce Right: a motion path.</summary>
    PathBounceRight = 68,

    /// <summary>Buzzsaw: a motion path.</summary>
    PathBuzzsaw = 69,

    /// <summary>Circle: a motion path.</summary>
    PathCircle = 70,

    /// <summary>Crescent Moon: a motion path.</summary>
    PathCrescentMoon = 71,

    /// <summary>Curved Square: a motion path.</summary>
    PathCurvedSquare = 72,

    /// <summary>Curved X: a motion path.</summary>
    PathCurvedX = 73,

    /// <summary>Curvy Left: a motion path.</summary>
    PathCurvyLeft = 74,

    /// <summary>Curvy Right: a motion path.</summary>
    PathCurvyRight = 75,

    /// <summary>Curvy Star: a motion path.</summary>
    PathCurvyStar = 76,

    /// <summary>Decaying Wave: a motion path.</summary>
    PathDecayingWave = 77,

    /// <summary>Diagonal Down Right: a motion path.</summary>
    PathDiagonalDownRight = 78,

    /// <summary>Diagonal Up Right: a motion path.</summary>
    PathDiagonalUpRight = 79,

    /// <summary>Diamond: a motion path.</summary>
    PathDiamond = 80,

    /// <summary>Down: a motion path.</summary>
    PathDown = 81,

    /// <summary>Equal Triangle: a motion path.</summary>
    PathEqualTriangle = 82,

    /// <summary>Figure 8 Four: a motion path.</summary>
    PathFigure8Four = 83,

    /// <summary>Football: a motion path.</summary>
    PathFootball = 84,

    /// <summary>Funnel: a motion path.</summary>
    PathFunnel = 85,

    /// <summary>Heart: a motion path.</summary>
    PathHeart = 86,

    /// <summary>Heartbeat: a motion path.</summary>
    PathHeartbeat = 87,

    /// <summary>Hexagon: a motion path.</summary>
    PathHexagon = 88,

    /// <summary>Horizontal Figure 8: a motion path.</summary>
    PathHorizontalFigure8 = 89,

    /// <summary>Inverted Square: a motion path.</summary>
    PathInvertedSquare = 90,

    /// <summary>Inverted Triangle: a motion path.</summary>
    PathInvertedTriangle = 91,

    /// <summary>Left: a motion path.</summary>
    PathLeft = 92,

    /// <summary>Loopde Loop: a motion path.</summary>
    PathLoopdeLoop = 93,

    /// <summary>Neutron: a motion path.</summary>
    PathNeutron = 94,

    /// <summary>Octagon: a motion path.</summary>
    PathOctagon = 95,

    /// <summary>Parallelogram: a motion path.</summary>
    PathParallelogram = 96,

    /// <summary>Peanut: a motion path.</summary>
    PathPeanut = 97,

    /// <summary>Pentagon: a motion path.</summary>
    PathPentagon = 98,

    /// <summary>Plus: a motion path.</summary>
    PathPlus = 99,

    /// <summary>Pointy Star: a motion path.</summary>
    PathPointyStar = 100,

    /// <summary>Right: a motion path.</summary>
    PathRight = 101,

    /// <summary>Right Triangle: a motion path.</summary>
    PathRightTriangle = 102,

    /// <summary>SCurve 1: a motion path.</summary>
    PathSCurve1 = 103,

    /// <summary>SCurve 2: a motion path.</summary>
    PathSCurve2 = 104,

    /// <summary>Sine Wave: a motion path.</summary>
    PathSineWave = 105,

    /// <summary>Spiral Left: a motion path.</summary>
    PathSpiralLeft = 106,

    /// <summary>Spiral Right: a motion path.</summary>
    PathSpiralRight = 107,

    /// <summary>Spring: a motion path.</summary>
    PathSpring = 108,

    /// <summary>Square: a motion path.</summary>
    PathSquare = 109,

    /// <summary>Stairs Down: a motion path.</summary>
    PathStairsDown = 110,

    /// <summary>Swoosh: a motion path.</summary>
    PathSwoosh = 111,

    /// <summary>Teardrop: a motion path.</summary>
    PathTeardrop = 112,

    /// <summary>Trapezoid: a motion path.</summary>
    PathTrapezoid = 113,

    /// <summary>Turn Down: a motion path.</summary>
    PathTurnDown = 114,

    /// <summary>Turn Right: a motion path.</summary>
    PathTurnRight = 115,

    /// <summary>Turn Up: a motion path.</summary>
    PathTurnUp = 116,

    /// <summary>Turn Up Right: a motion path.</summary>
    PathTurnUpRight = 117,

    /// <summary>Up: a motion path.</summary>
    PathUp = 118,

    /// <summary>User: a motion path.</summary>
    PathUser = 119,

    /// <summary>Vertical Figure 8: a motion path.</summary>
    PathVerticalFigure8 = 120,

    /// <summary>Wave: a motion path.</summary>
    PathWave = 121,

    /// <summary>Zigzag: a motion path.</summary>
    PathZigzag = 122,

    /// <summary>Peek: an entrance or an exit.</summary>
    Peek = 123,

    /// <summary>Pinwheel: an entrance or an exit.</summary>
    Pinwheel = 124,

    /// <summary>Plus: an entrance or an exit.</summary>
    Plus = 125,

    /// <summary>Random Bars: an entrance or an exit.</summary>
    RandomBars = 126,

    /// <summary>Random Effects: an entrance or an exit.</summary>
    RandomEffects = 127,

    /// <summary>Rise Up: an entrance or an exit.</summary>
    RiseUp = 128,

    /// <summary>Shimmer: an emphasis.</summary>
    Shimmer = 129,

    /// <summary>Sling: an entrance or an exit.</summary>
    Sling = 130,

    /// <summary>Spin: an emphasis.</summary>
    Spin = 131,

    /// <summary>Spinner: an entrance or an exit.</summary>
    Spinner = 132,

    /// <summary>Spiral: an entrance or an exit.</summary>
    Spiral = 133,

    /// <summary>Split: an entrance or an exit.</summary>
    Split = 134,

    /// <summary>Stretch: an entrance or an exit.</summary>
    Stretch = 135,

    /// <summary>Strips: an entrance or an exit.</summary>
    Strips = 136,

    /// <summary>Style Emphasis: an emphasis.</summary>
    StyleEmphasis = 137,

    /// <summary>Swish: an entrance or an exit.</summary>
    Swish = 138,

    /// <summary>Swivel: an entrance or an exit.</summary>
    Swivel = 139,

    /// <summary>Teeter: an emphasis.</summary>
    Teeter = 140,

    /// <summary>Thread: an entrance or an exit.</summary>
    Thread = 141,

    /// <summary>Transparency: an emphasis.</summary>
    Transparency = 142,

    /// <summary>Unfold: an entrance or an exit.</summary>
    Unfold = 143,

    /// <summary>Vertical Grow: an emphasis.</summary>
    VerticalGrow = 144,

    /// <summary>Wave: an emphasis.</summary>
    Wave = 145,

    /// <summary>Wedge: an entrance or an exit.</summary>
    Wedge = 146,

    /// <summary>Wheel: an entrance or an exit.</summary>
    Wheel = 147,

    /// <summary>Whip: an entrance or an exit.</summary>
    Whip = 148,

    /// <summary>Wipe: an entrance or an exit.</summary>
    Wipe = 149,

    /// <summary>Magnify: an entrance or an exit.</summary>
    Magnify = 150,

    /// <summary>Zoom: an entrance or an exit.</summary>
    Zoom = 151,

    /// <summary>An OLE verb that shows the object. It has no preset of its own yet.</summary>
    OLEObjectShow = 152,

    /// <summary>An OLE verb that edits the object. It has no preset of its own yet.</summary>
    OLEObjectEdit = 153,

    /// <summary>An OLE verb that opens the object. It has no preset of its own yet.</summary>
    OLEObjectOpen = 154,
}
