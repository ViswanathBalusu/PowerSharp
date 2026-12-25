// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Conformance.Corpora;

/// <summary>The values of the enumerations of ECMA-376 Part 1 (20.1.10) that the decks of the feature corpora go through. <see cref="FeatureCorpus.AssertComplete"/> compares them with the schemas.</summary>
internal static class DrawingValues
{
    /// <summary>The preset geometries.</summary>
    public static readonly string[] Shapes = ("line lineInv triangle rtTriangle rect diamond parallelogram trapezoid nonIsoscelesTrapezoid pentagon hexagon heptagon octagon decagon dodecagon star4 star5 star6 star7 "
        + "star8 star10 star12 star16 star24 star32 roundRect round1Rect round2SameRect round2DiagRect snipRoundRect snip1Rect snip2SameRect snip2DiagRect plaque ellipse teardrop "
        + "homePlate chevron pieWedge pie blockArc donut noSmoking rightArrow leftArrow upArrow downArrow stripedRightArrow notchedRightArrow bentUpArrow leftRightArrow upDownArrow "
        + "leftUpArrow leftRightUpArrow quadArrow leftArrowCallout rightArrowCallout upArrowCallout downArrowCallout leftRightArrowCallout upDownArrowCallout quadArrowCallout "
        + "bentArrow uturnArrow circularArrow leftCircularArrow leftRightCircularArrow curvedRightArrow curvedLeftArrow curvedUpArrow curvedDownArrow swooshArrow cube can "
        + "lightningBolt heart sun moon smileyFace irregularSeal1 irregularSeal2 foldedCorner bevel frame halfFrame corner diagStripe chord arc leftBracket rightBracket leftBrace "
        + "rightBrace bracketPair bracePair straightConnector1 bentConnector2 bentConnector3 bentConnector4 bentConnector5 curvedConnector2 curvedConnector3 curvedConnector4 "
        + "curvedConnector5 callout1 callout2 callout3 accentCallout1 accentCallout2 accentCallout3 borderCallout1 borderCallout2 borderCallout3 accentBorderCallout1 "
        + "accentBorderCallout2 accentBorderCallout3 wedgeRectCallout wedgeRoundRectCallout wedgeEllipseCallout cloudCallout cloud ribbon ribbon2 ellipseRibbon ellipseRibbon2 "
        + "leftRightRibbon verticalScroll horizontalScroll wave doubleWave plus flowChartProcess flowChartDecision flowChartInputOutput flowChartPredefinedProcess "
        + "flowChartInternalStorage flowChartDocument flowChartMultidocument flowChartTerminator flowChartPreparation flowChartManualInput flowChartManualOperation "
        + "flowChartConnector flowChartPunchedCard flowChartPunchedTape flowChartSummingJunction flowChartOr flowChartCollate flowChartSort flowChartExtract flowChartMerge "
        + "flowChartOfflineStorage flowChartOnlineStorage flowChartMagneticTape flowChartMagneticDisk flowChartMagneticDrum flowChartDisplay flowChartDelay flowChartAlternateProcess "
        + "flowChartOffpageConnector actionButtonBlank actionButtonHome actionButtonHelp actionButtonInformation actionButtonForwardNext actionButtonBackPrevious actionButtonEnd "
        + "actionButtonBeginning actionButtonReturn actionButtonDocument actionButtonSound actionButtonMovie gear6 gear9 funnel mathPlus mathMinus mathMultiply mathDivide mathEqual "
        + "mathNotEqual cornerTabs squareTabs plaqueTabs chartX chartStar chartPlus").Split(' ');

    /// <summary>The cameras.</summary>
    public static readonly string[] Cameras = ("legacyObliqueTopLeft legacyObliqueTop legacyObliqueTopRight legacyObliqueLeft legacyObliqueFront legacyObliqueRight legacyObliqueBottomLeft legacyObliqueBottom "
        + "legacyObliqueBottomRight legacyPerspectiveTopLeft legacyPerspectiveTop legacyPerspectiveTopRight legacyPerspectiveLeft legacyPerspectiveFront legacyPerspectiveRight "
        + "legacyPerspectiveBottomLeft legacyPerspectiveBottom legacyPerspectiveBottomRight orthographicFront isometricTopUp isometricTopDown isometricBottomUp isometricBottomDown "
        + "isometricLeftUp isometricLeftDown isometricRightUp isometricRightDown isometricOffAxis1Left isometricOffAxis1Right isometricOffAxis1Top isometricOffAxis2Left "
        + "isometricOffAxis2Right isometricOffAxis2Top isometricOffAxis3Left isometricOffAxis3Right isometricOffAxis3Bottom isometricOffAxis4Left isometricOffAxis4Right "
        + "isometricOffAxis4Bottom obliqueTopLeft obliqueTop obliqueTopRight obliqueLeft obliqueRight obliqueBottomLeft obliqueBottom obliqueBottomRight perspectiveFront "
        + "perspectiveLeft perspectiveRight perspectiveAbove perspectiveBelow perspectiveAboveLeftFacing perspectiveAboveRightFacing perspectiveContrastingLeftFacing "
        + "perspectiveContrastingRightFacing perspectiveHeroicLeftFacing perspectiveHeroicRightFacing perspectiveHeroicExtremeLeftFacing perspectiveHeroicExtremeRightFacing "
        + "perspectiveRelaxed perspectiveRelaxedModerately").Split(' ');

    /// <summary>The light rigs.</summary>
    public static readonly string[] LightRigs = ("legacyFlat1 legacyFlat2 legacyFlat3 legacyFlat4 legacyNormal1 legacyNormal2 legacyNormal3 legacyNormal4 legacyHarsh1 legacyHarsh2 legacyHarsh3 legacyHarsh4 threePt "
        + "balanced soft harsh flood contrasting morning sunrise sunset chilly freezing flat twoPt glow brightRoom").Split(' ');

    /// <summary>The directions of a light rig.</summary>
    public static readonly string[] LightDirections = "tl t tr l r bl b br".Split(' ');

    /// <summary>The materials.</summary>
    public static readonly string[] Materials = "legacyMatte legacyPlastic legacyMetal legacyWireframe matte plastic metal warmMatte translucentPowder powder dkEdge softEdge clear flat softmetal".Split(' ');

    /// <summary>The bevels.</summary>
    public static readonly string[] Bevels = "relaxedInset circle slope cross angle softRound convex coolSlant divot riblet hardEdge artDeco".Split(' ');

    /// <summary>The patterns.</summary>
    public static readonly string[] Patterns = ("pct5 pct10 pct20 pct25 pct30 pct40 pct50 pct60 pct70 pct75 pct80 pct90 horz vert ltHorz ltVert dkHorz dkVert narHorz narVert dashHorz dashVert cross dnDiag upDiag "
        + "ltDnDiag ltUpDiag dkDnDiag dkUpDiag wdDnDiag wdUpDiag dashDnDiag dashUpDiag diagCross smCheck lgCheck smGrid lgGrid dotGrid smConfetti lgConfetti horzBrick diagBrick "
        + "solidDmnd openDmnd dotDmnd plaid sphere weave divot shingle wave trellis zigZag").Split(' ');

    /// <summary>The modes of a black and white output.</summary>
    public static readonly string[] BlackWhiteModes = "clr auto gray ltGray invGray grayWhite blackGray blackWhite black white hidden".Split(' ');

    /// <summary>The places in a rectangle.</summary>
    public static readonly string[] Alignments = "tl t tr l ctr r bl b br".Split(' ');

    /// <summary>The flips of tiles.</summary>
    public static readonly string[] TileFlips = "none x y xy".Split(' ');

    /// <summary>The compression states of a picture.</summary>
    public static readonly string[] Compressions = "email screen print hqprint none".Split(' ');

    /// <summary>The dashes.</summary>
    public static readonly string[] Dashes = "solid dot dash lgDash dashDot lgDashDot lgDashDotDot sysDash sysDot sysDashDot sysDashDotDot".Split(' ');

    /// <summary>The ends of a line.</summary>
    public static readonly string[] LineEnds = "none triangle stealth diamond oval arrow".Split(' ');
}
