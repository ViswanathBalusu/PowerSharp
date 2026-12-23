// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>What a value of <c>MSOSPT</c> becomes.</summary>
internal enum MsosptKind : byte
{
    /// <summary>A preset geometry of the model.</summary>
    Preset = 0,

    /// <summary>A connector with a preset geometry.</summary>
    Connector = 1,

    /// <summary>The geometry of the file (<c>msosptNotPrimitive</c>).</summary>
    Custom = 2,

    /// <summary>A shape of the binary format whose outline no preset has: <see cref="Geometry.LegacyPresetGeometry"/> draws it.</summary>
    Legacy = 3,

    /// <summary>A text shape, with a text warp for the values 136 to 175.</summary>
    WordArt = 4,

    /// <summary>A picture.</summary>
    Picture = 5,

    /// <summary>A control.</summary>
    Control = 6,

    /// <summary>A text box.</summary>
    TextBox = 7,
}

/// <summary>One row of table 5.4 of spec chapter 22.</summary>
/// <param name="Value">The value of <c>MSOSPT</c> ([MS-ODRAW] 2.4.24).</param>
/// <param name="Name">The name of the value without the <c>msospt</c> prefix.</param>
/// <param name="Kind">What the shape becomes.</param>
/// <param name="Preset">The preset geometry; for <see cref="MsosptKind.Legacy"/> the nearest one, which is not used to draw the shape.</param>
/// <param name="Warp">The text warp, or <see langword="null"/>.</param>
/// <param name="IsExact">Whether the row holds in both directions; an approximate row is never used to write (SR-PPT-041).</param>
internal readonly record struct MsosptEntry(ushort Value, string Name, MsosptKind Kind, PresetShape? Preset, TextWarpPreset? Warp, bool IsExact);

/// <summary>
/// The shape types of the binary format with their counterparts in the model (table 5.4 of spec chapter 22, FR-PPT-135, SR-PPT-041, T22.10.01).
/// The presets and warps are the ones that PowerPoint writes when it converts a shape of each type to PPTX.
/// </summary>
internal static class MsosptMap
{
    /// <summary>The number of values that [MS-ODRAW] defines.</summary>
    internal const int Count = 203;

    /// <summary>The corpus deck with one shape for each value.</summary>
    internal const string EvidenceDeck = "ppt-shape-types.ppt";

    private static readonly MsosptEntry[] s_entries =
    [
        new(0, "NotPrimitive", MsosptKind.Custom, null, null, false),
        new(1, "Rectangle", MsosptKind.Preset, PresetShape.Rectangle, null, true),
        new(2, "RoundRectangle", MsosptKind.Preset, PresetShape.RoundRectangle, null, true),
        new(3, "Ellipse", MsosptKind.Preset, PresetShape.Ellipse, null, true),
        new(4, "Diamond", MsosptKind.Preset, PresetShape.Diamond, null, true),
        new(5, "IsocelesTriangle", MsosptKind.Preset, PresetShape.Triangle, null, true),
        new(6, "RightTriangle", MsosptKind.Preset, PresetShape.RightTriangle, null, true),
        new(7, "Parallelogram", MsosptKind.Preset, PresetShape.Parallelogram, null, true),
        new(8, "Trapezoid", MsosptKind.Legacy, PresetShape.Trapezoid, null, false),
        new(9, "Hexagon", MsosptKind.Preset, PresetShape.Hexagon, null, true),
        new(10, "Octagon", MsosptKind.Preset, PresetShape.Octagon, null, true),
        new(11, "Plus", MsosptKind.Preset, PresetShape.Plus, null, true),
        new(12, "Star", MsosptKind.Preset, PresetShape.Star5, null, true),
        new(13, "Arrow", MsosptKind.Preset, PresetShape.RightArrow, null, true),
        new(14, "ThickArrow", MsosptKind.Preset, PresetShape.RightArrow, null, false),
        new(15, "HomePlate", MsosptKind.Preset, PresetShape.HomePlate, null, true),
        new(16, "Cube", MsosptKind.Preset, PresetShape.Cube, null, true),
        new(17, "Balloon", MsosptKind.Preset, PresetShape.WedgeRoundRectangleCallout, null, false),
        new(18, "Seal", MsosptKind.Preset, PresetShape.Star16, null, false),
        new(19, "Arc", MsosptKind.Legacy, PresetShape.Arc, null, false),
        new(20, "Line", MsosptKind.Connector, PresetShape.Line, null, true),
        new(21, "Plaque", MsosptKind.Preset, PresetShape.Plaque, null, true),
        new(22, "Can", MsosptKind.Preset, PresetShape.Can, null, true),
        new(23, "Donut", MsosptKind.Legacy, PresetShape.Donut, null, false),
        new(24, "TextSimple", MsosptKind.WordArt, PresetShape.Rectangle, null, false),
        new(25, "TextOctagon", MsosptKind.WordArt, PresetShape.Rectangle, null, false),
        new(26, "TextHexagon", MsosptKind.WordArt, PresetShape.Rectangle, null, false),
        new(27, "TextCurve", MsosptKind.WordArt, PresetShape.Rectangle, null, false),
        new(28, "TextWave", MsosptKind.WordArt, PresetShape.Rectangle, null, false),
        new(29, "TextRing", MsosptKind.WordArt, PresetShape.Rectangle, null, false),
        new(30, "TextOnCurve", MsosptKind.WordArt, PresetShape.Rectangle, null, false),
        new(31, "TextOnRing", MsosptKind.WordArt, PresetShape.Rectangle, null, false),
        new(32, "StraightConnector1", MsosptKind.Connector, PresetShape.StraightConnector1, null, true),
        new(33, "BentConnector2", MsosptKind.Connector, PresetShape.BentConnector2, null, true),
        new(34, "BentConnector3", MsosptKind.Connector, PresetShape.BentConnector3, null, true),
        new(35, "BentConnector4", MsosptKind.Connector, PresetShape.BentConnector4, null, true),
        new(36, "BentConnector5", MsosptKind.Connector, PresetShape.BentConnector5, null, true),
        new(37, "CurvedConnector2", MsosptKind.Connector, PresetShape.CurvedConnector2, null, true),
        new(38, "CurvedConnector3", MsosptKind.Connector, PresetShape.CurvedConnector3, null, true),
        new(39, "CurvedConnector4", MsosptKind.Connector, PresetShape.CurvedConnector4, null, true),
        new(40, "CurvedConnector5", MsosptKind.Connector, PresetShape.CurvedConnector5, null, true),
        new(41, "Callout1", MsosptKind.Preset, PresetShape.Callout1, null, true),
        new(42, "Callout2", MsosptKind.Preset, PresetShape.Callout2, null, true),
        new(43, "Callout3", MsosptKind.Preset, PresetShape.Callout3, null, true),
        new(44, "AccentCallout1", MsosptKind.Preset, PresetShape.AccentCallout1, null, true),
        new(45, "AccentCallout2", MsosptKind.Preset, PresetShape.AccentCallout2, null, true),
        new(46, "AccentCallout3", MsosptKind.Preset, PresetShape.AccentCallout3, null, true),
        new(47, "BorderCallout1", MsosptKind.Preset, PresetShape.BorderCallout1, null, true),
        new(48, "BorderCallout2", MsosptKind.Preset, PresetShape.BorderCallout2, null, true),
        new(49, "BorderCallout3", MsosptKind.Preset, PresetShape.BorderCallout3, null, true),
        new(50, "AccentBorderCallout1", MsosptKind.Preset, PresetShape.AccentBorderCallout1, null, true),
        new(51, "AccentBorderCallout2", MsosptKind.Preset, PresetShape.AccentBorderCallout2, null, true),
        new(52, "AccentBorderCallout3", MsosptKind.Preset, PresetShape.AccentBorderCallout3, null, true),
        new(53, "Ribbon", MsosptKind.Preset, PresetShape.Ribbon, null, true),
        new(54, "Ribbon2", MsosptKind.Preset, PresetShape.Ribbon2, null, true),
        new(55, "Chevron", MsosptKind.Preset, PresetShape.Chevron, null, true),
        new(56, "Pentagon", MsosptKind.Preset, PresetShape.Pentagon, null, true),
        new(57, "NoSmoking", MsosptKind.Legacy, PresetShape.NoSmoking, null, false),
        new(58, "Seal8", MsosptKind.Preset, PresetShape.Star8, null, true),
        new(59, "Seal16", MsosptKind.Preset, PresetShape.Star16, null, true),
        new(60, "Seal32", MsosptKind.Preset, PresetShape.Star32, null, true),
        new(61, "WedgeRectCallout", MsosptKind.Preset, PresetShape.WedgeRectangleCallout, null, true),
        new(62, "WedgeRRectCallout", MsosptKind.Preset, PresetShape.WedgeRoundRectangleCallout, null, true),
        new(63, "WedgeEllipseCallout", MsosptKind.Preset, PresetShape.WedgeEllipseCallout, null, true),
        new(64, "Wave", MsosptKind.Preset, PresetShape.Wave, null, true),
        new(65, "FoldedCorner", MsosptKind.Preset, PresetShape.FoldedCorner, null, true),
        new(66, "LeftArrow", MsosptKind.Preset, PresetShape.LeftArrow, null, true),
        new(67, "DownArrow", MsosptKind.Preset, PresetShape.DownArrow, null, true),
        new(68, "UpArrow", MsosptKind.Preset, PresetShape.UpArrow, null, true),
        new(69, "LeftRightArrow", MsosptKind.Preset, PresetShape.LeftRightArrow, null, true),
        new(70, "UpDownArrow", MsosptKind.Preset, PresetShape.UpDownArrow, null, true),
        new(71, "IrregularSeal1", MsosptKind.Preset, PresetShape.IrregularSeal1, null, true),
        new(72, "IrregularSeal2", MsosptKind.Preset, PresetShape.IrregularSeal2, null, true),
        new(73, "LightningBolt", MsosptKind.Preset, PresetShape.LightningBolt, null, true),
        new(74, "Heart", MsosptKind.Legacy, PresetShape.Heart, null, false),
        new(75, "PictureFrame", MsosptKind.Picture, PresetShape.Rectangle, null, false),
        new(76, "QuadArrow", MsosptKind.Legacy, PresetShape.QuadArrow, null, false),
        new(77, "LeftArrowCallout", MsosptKind.Preset, PresetShape.LeftArrowCallout, null, true),
        new(78, "RightArrowCallout", MsosptKind.Preset, PresetShape.RightArrowCallout, null, true),
        new(79, "UpArrowCallout", MsosptKind.Preset, PresetShape.UpArrowCallout, null, true),
        new(80, "DownArrowCallout", MsosptKind.Preset, PresetShape.DownArrowCallout, null, true),
        new(81, "LeftRightArrowCallout", MsosptKind.Preset, PresetShape.LeftRightArrowCallout, null, true),
        new(82, "UpDownArrowCallout", MsosptKind.Preset, PresetShape.UpDownArrowCallout, null, true),
        new(83, "QuadArrowCallout", MsosptKind.Legacy, PresetShape.QuadArrowCallout, null, false),
        new(84, "Bevel", MsosptKind.Preset, PresetShape.Bevel, null, true),
        new(85, "LeftBracket", MsosptKind.Preset, PresetShape.LeftBracket, null, true),
        new(86, "RightBracket", MsosptKind.Preset, PresetShape.RightBracket, null, true),
        new(87, "LeftBrace", MsosptKind.Preset, PresetShape.LeftBrace, null, true),
        new(88, "RightBrace", MsosptKind.Preset, PresetShape.RightBrace, null, true),
        new(89, "LeftUpArrow", MsosptKind.Legacy, PresetShape.LeftUpArrow, null, false),
        new(90, "BentUpArrow", MsosptKind.Legacy, PresetShape.BentUpArrow, null, false),
        new(91, "BentArrow", MsosptKind.Legacy, PresetShape.BentArrow, null, false),
        new(92, "Seal24", MsosptKind.Preset, PresetShape.Star24, null, true),
        new(93, "StripedRightArrow", MsosptKind.Legacy, PresetShape.StripedRightArrow, null, false),
        new(94, "NotchedRightArrow", MsosptKind.Preset, PresetShape.NotchedRightArrow, null, true),
        new(95, "BlockArc", MsosptKind.Legacy, PresetShape.BlockArc, null, false),
        new(96, "SmileyFace", MsosptKind.Preset, PresetShape.SmileyFace, null, true),
        new(97, "VerticalScroll", MsosptKind.Preset, PresetShape.VerticalScroll, null, true),
        new(98, "HorizontalScroll", MsosptKind.Preset, PresetShape.HorizontalScroll, null, true),
        new(99, "CircularArrow", MsosptKind.Legacy, PresetShape.CircularArrow, null, false),
        new(100, "NotchedCircularArrow", MsosptKind.Legacy, PresetShape.CircularArrow, null, false),
        new(101, "UturnArrow", MsosptKind.Legacy, PresetShape.UTurnArrow, null, false),
        new(102, "CurvedRightArrow", MsosptKind.Preset, PresetShape.CurvedRightArrow, null, true),
        new(103, "CurvedLeftArrow", MsosptKind.Preset, PresetShape.CurvedLeftArrow, null, true),
        new(104, "CurvedUpArrow", MsosptKind.Preset, PresetShape.CurvedUpArrow, null, true),
        new(105, "CurvedDownArrow", MsosptKind.Preset, PresetShape.CurvedDownArrow, null, true),
        new(106, "CloudCallout", MsosptKind.Preset, PresetShape.CloudCallout, null, true),
        new(107, "EllipseRibbon", MsosptKind.Preset, PresetShape.EllipseRibbon, null, true),
        new(108, "EllipseRibbon2", MsosptKind.Preset, PresetShape.EllipseRibbon2, null, true),
        new(109, "FlowChartProcess", MsosptKind.Preset, PresetShape.FlowChartProcess, null, true),
        new(110, "FlowChartDecision", MsosptKind.Preset, PresetShape.FlowChartDecision, null, true),
        new(111, "FlowChartInputOutput", MsosptKind.Preset, PresetShape.FlowChartInputOutput, null, true),
        new(112, "FlowChartPredefinedProcess", MsosptKind.Preset, PresetShape.FlowChartPredefinedProcess, null, true),
        new(113, "FlowChartInternalStorage", MsosptKind.Preset, PresetShape.FlowChartInternalStorage, null, true),
        new(114, "FlowChartDocument", MsosptKind.Preset, PresetShape.FlowChartDocument, null, true),
        new(115, "FlowChartMultidocument", MsosptKind.Preset, PresetShape.FlowChartMultidocument, null, true),
        new(116, "FlowChartTerminator", MsosptKind.Preset, PresetShape.FlowChartTerminator, null, true),
        new(117, "FlowChartPreparation", MsosptKind.Preset, PresetShape.FlowChartPreparation, null, true),
        new(118, "FlowChartManualInput", MsosptKind.Preset, PresetShape.FlowChartManualInput, null, true),
        new(119, "FlowChartManualOperation", MsosptKind.Preset, PresetShape.FlowChartManualOperation, null, true),
        new(120, "FlowChartConnector", MsosptKind.Preset, PresetShape.FlowChartConnector, null, true),
        new(121, "FlowChartPunchedCard", MsosptKind.Preset, PresetShape.FlowChartPunchedCard, null, true),
        new(122, "FlowChartPunchedTape", MsosptKind.Preset, PresetShape.FlowChartPunchedTape, null, true),
        new(123, "FlowChartSummingJunction", MsosptKind.Preset, PresetShape.FlowChartSummingJunction, null, true),
        new(124, "FlowChartOr", MsosptKind.Preset, PresetShape.FlowChartOr, null, true),
        new(125, "FlowChartCollate", MsosptKind.Preset, PresetShape.FlowChartCollate, null, true),
        new(126, "FlowChartSort", MsosptKind.Preset, PresetShape.FlowChartSort, null, true),
        new(127, "FlowChartExtract", MsosptKind.Preset, PresetShape.FlowChartExtract, null, true),
        new(128, "FlowChartMerge", MsosptKind.Preset, PresetShape.FlowChartMerge, null, true),
        new(129, "FlowChartOfflineStorage", MsosptKind.Preset, PresetShape.FlowChartOfflineStorage, null, true),
        new(130, "FlowChartOnlineStorage", MsosptKind.Preset, PresetShape.FlowChartOnlineStorage, null, true),
        new(131, "FlowChartMagneticTape", MsosptKind.Preset, PresetShape.FlowChartMagneticTape, null, true),
        new(132, "FlowChartMagneticDisk", MsosptKind.Preset, PresetShape.FlowChartMagneticDisk, null, true),
        new(133, "FlowChartMagneticDrum", MsosptKind.Preset, PresetShape.FlowChartMagneticDrum, null, true),
        new(134, "FlowChartDisplay", MsosptKind.Preset, PresetShape.FlowChartDisplay, null, true),
        new(135, "FlowChartDelay", MsosptKind.Preset, PresetShape.FlowChartDelay, null, true),
        new(136, "TextPlainText", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Plain, true),
        new(137, "TextStop", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Stop, true),
        new(138, "TextTriangle", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Triangle, true),
        new(139, "TextTriangleInverted", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.TriangleInverted, true),
        new(140, "TextChevron", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Chevron, true),
        new(141, "TextChevronInverted", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.ChevronInverted, true),
        new(142, "TextRingInside", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.RingInside, true),
        new(143, "TextRingOutside", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.RingOutside, true),
        new(144, "TextArchUpCurve", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.ArchUp, true),
        new(145, "TextArchDownCurve", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.ArchDown, true),
        new(146, "TextCircleCurve", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Circle, true),
        new(147, "TextButtonCurve", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Button, true),
        new(148, "TextArchUpPour", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.ArchUpPour, true),
        new(149, "TextArchDownPour", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.ArchDownPour, true),
        new(150, "TextCirclePour", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.CirclePour, true),
        new(151, "TextButtonPour", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.ButtonPour, true),
        new(152, "TextCurveUp", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.CurveUp, true),
        new(153, "TextCurveDown", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.CurveDown, true),
        new(154, "TextCascadeUp", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.CascadeUp, true),
        new(155, "TextCascadeDown", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.CascadeDown, true),
        new(156, "TextWave1", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Wave1, true),
        new(157, "TextWave2", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Wave2, true),
        new(158, "TextWave3", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.DoubleWave1, true),
        new(159, "TextWave4", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Wave4, true),
        new(160, "TextInflate", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Inflate, true),
        new(161, "TextDeflate", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.Deflate, true),
        new(162, "TextInflateBottom", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.InflateBottom, true),
        new(163, "TextDeflateBottom", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.DeflateBottom, true),
        new(164, "TextInflateTop", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.InflateTop, true),
        new(165, "TextDeflateTop", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.DeflateTop, true),
        new(166, "TextDeflateInflate", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.DeflateInflate, true),
        new(167, "TextDeflateInflateDeflate", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.DeflateInflateDeflate, true),
        new(168, "TextFadeRight", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.FadeRight, true),
        new(169, "TextFadeLeft", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.FadeLeft, true),
        new(170, "TextFadeUp", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.FadeUp, true),
        new(171, "TextFadeDown", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.FadeDown, true),
        new(172, "TextSlantUp", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.SlantUp, true),
        new(173, "TextSlantDown", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.SlantDown, true),
        new(174, "TextCanUp", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.CanUp, true),
        new(175, "TextCanDown", MsosptKind.WordArt, PresetShape.Rectangle, TextWarpPreset.CanDown, true),
        new(176, "FlowChartAlternateProcess", MsosptKind.Preset, PresetShape.FlowChartAlternateProcess, null, true),
        new(177, "FlowChartOffpageConnector", MsosptKind.Preset, PresetShape.FlowChartOffpageConnector, null, true),
        new(178, "Callout90", MsosptKind.Preset, PresetShape.Callout1, null, false),
        new(179, "AccentCallout90", MsosptKind.Preset, PresetShape.Callout1, null, false),
        new(180, "BorderCallout90", MsosptKind.Preset, PresetShape.BorderCallout1, null, false),
        new(181, "AccentBorderCallout90", MsosptKind.Preset, PresetShape.BorderCallout1, null, false),
        new(182, "LeftRightUpArrow", MsosptKind.Legacy, PresetShape.LeftRightUpArrow, null, false),
        new(183, "Sun", MsosptKind.Preset, PresetShape.Sun, null, true),
        new(184, "Moon", MsosptKind.Preset, PresetShape.Moon, null, true),
        new(185, "BracketPair", MsosptKind.Preset, PresetShape.BracketPair, null, true),
        new(186, "BracePair", MsosptKind.Preset, PresetShape.BracePair, null, true),
        new(187, "Seal4", MsosptKind.Preset, PresetShape.Star4, null, true),
        new(188, "DoubleWave", MsosptKind.Preset, PresetShape.DoubleWave, null, true),
        new(189, "ActionButtonBlank", MsosptKind.Preset, PresetShape.ActionButtonBlank, null, true),
        new(190, "ActionButtonHome", MsosptKind.Preset, PresetShape.ActionButtonHome, null, true),
        new(191, "ActionButtonHelp", MsosptKind.Preset, PresetShape.ActionButtonHelp, null, true),
        new(192, "ActionButtonInformation", MsosptKind.Preset, PresetShape.ActionButtonInformation, null, true),
        new(193, "ActionButtonForwardNext", MsosptKind.Preset, PresetShape.ActionButtonForwardNext, null, true),
        new(194, "ActionButtonBackPrevious", MsosptKind.Preset, PresetShape.ActionButtonBackPrevious, null, true),
        new(195, "ActionButtonEnd", MsosptKind.Preset, PresetShape.ActionButtonEnd, null, true),
        new(196, "ActionButtonBeginning", MsosptKind.Preset, PresetShape.ActionButtonBeginning, null, true),
        new(197, "ActionButtonReturn", MsosptKind.Preset, PresetShape.ActionButtonReturn, null, true),
        new(198, "ActionButtonDocument", MsosptKind.Preset, PresetShape.ActionButtonDocument, null, true),
        new(199, "ActionButtonSound", MsosptKind.Preset, PresetShape.ActionButtonSound, null, true),
        new(200, "ActionButtonMovie", MsosptKind.Preset, PresetShape.ActionButtonMovie, null, true),
        new(201, "HostControl", MsosptKind.Control, PresetShape.Rectangle, null, false),
        new(202, "TextBox", MsosptKind.TextBox, PresetShape.Rectangle, null, true),
    ];

    private static readonly Dictionary<PresetShape, ushort> s_presets = CreatePresets();
    private static readonly Dictionary<TextWarpPreset, ushort> s_warps = CreateWarps();

    /// <summary>The rows in the order of the values.</summary>
    internal static ReadOnlySpan<MsosptEntry> Entries => s_entries;

    /// <summary>Gets the row of a value. A value that [MS-ODRAW] does not define is a rectangle.</summary>
    /// <param name="value">The value of <c>MSOSPT</c>.</param>
    /// <returns>The row.</returns>
    internal static MsosptEntry Get(ushort value)
    {
        return value < Count ? s_entries[value] : s_entries[1] with { Value = value, IsExact = false };
    }

    /// <summary>Finds the value for a preset geometry, from exact rows only (SR-PPT-041).</summary>
    /// <param name="preset">The preset geometry.</param>
    /// <param name="value">The value of <c>MSOSPT</c>.</param>
    /// <returns><see langword="true"/> when an exact row has the preset.</returns>
    internal static bool TryGetValue(PresetShape preset, out ushort value)
    {
        return s_presets.TryGetValue(preset, out value);
    }

    /// <summary>Finds the value for a text warp, from exact rows only.</summary>
    /// <param name="warp">The text warp.</param>
    /// <param name="value">The value of <c>MSOSPT</c>.</param>
    /// <returns><see langword="true"/> when an exact row has the warp.</returns>
    internal static bool TryGetValue(TextWarpPreset warp, out ushort value)
    {
        return s_warps.TryGetValue(warp, out value);
    }

    private static Dictionary<PresetShape, ushort> CreatePresets()
    {
        var map = new Dictionary<PresetShape, ushort>();
        foreach (MsosptEntry entry in s_entries)
        {
            if (entry is { IsExact: true, Preset: PresetShape preset, Kind: MsosptKind.Preset or MsosptKind.Connector })
            {
                map.Add(preset, entry.Value);
            }
        }

        return map;
    }

    private static Dictionary<TextWarpPreset, ushort> CreateWarps()
    {
        var map = new Dictionary<TextWarpPreset, ushort>();
        foreach (MsosptEntry entry in s_entries)
        {
            if (entry is { IsExact: true, Warp: TextWarpPreset warp })
            {
                map.Add(warp, entry.Value);
            }
        }

        return map;
    }
}
