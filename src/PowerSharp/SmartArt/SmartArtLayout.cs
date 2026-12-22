// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>The layouts that are built into PowerPoint, by the title in its gallery (spec 18 section 3.9). <see cref="SmartArtLibrary.Layouts"/> tells which of them PowerSharp can create.</summary>
public enum SmartArtLayout
{
    /// <summary>A definition whose identifier is not one of the built-in layouts.</summary>
    Custom = 0,

    /// <summary>Accent Process.</summary>
    AccentProcess = 1,

    /// <summary>Accented Picture.</summary>
    AccentedPicture = 2,

    /// <summary>Alternating Flow.</summary>
    AlternatingFlow = 3,

    /// <summary>Alternating Hexagons.</summary>
    AlternatingHexagons = 4,

    /// <summary>Alternating Picture Blocks.</summary>
    AlternatingPictureBlocks = 5,

    /// <summary>Alternating Picture Circles.</summary>
    AlternatingPictureCircles = 6,

    /// <summary>Arrow Ribbon.</summary>
    ArrowRibbon = 7,

    /// <summary>Ascending Picture Accent Process.</summary>
    AscendingPictureAccentProcess = 8,

    /// <summary>Balance.</summary>
    Balance = 9,

    /// <summary>Basic Bending Process.</summary>
    BasicBendingProcess = 10,

    /// <summary>Basic Block List.</summary>
    BasicBlockList = 11,

    /// <summary>Basic Chevron Process.</summary>
    BasicChevronProcess = 12,

    /// <summary>Basic Cycle.</summary>
    BasicCycle = 13,

    /// <summary>Basic Matrix.</summary>
    BasicMatrix = 14,

    /// <summary>Basic Pie.</summary>
    BasicPie = 15,

    /// <summary>Basic Process.</summary>
    BasicProcess = 16,

    /// <summary>Basic Pyramid.</summary>
    BasicPyramid = 17,

    /// <summary>Basic Radial.</summary>
    BasicRadial = 18,

    /// <summary>Basic Target.</summary>
    BasicTarget = 19,

    /// <summary>Basic Timeline.</summary>
    BasicTimeline = 20,

    /// <summary>Basic Venn.</summary>
    BasicVenn = 21,

    /// <summary>Bending Picture Accent List.</summary>
    BendingPictureAccentList = 22,

    /// <summary>Bending Picture Blocks.</summary>
    BendingPictureBlocks = 23,

    /// <summary>Bending Picture Caption.</summary>
    BendingPictureCaption = 24,

    /// <summary>Bending Picture Caption List.</summary>
    BendingPictureCaptionList = 25,

    /// <summary>Bending Picture Semi-Transparent Text.</summary>
    BendingPictureSemiTransparentText = 26,

    /// <summary>Block Cycle.</summary>
    BlockCycle = 27,

    /// <summary>Bubble Picture List.</summary>
    BubblePictureList = 28,

    /// <summary>Captioned Pictures.</summary>
    CaptionedPictures = 29,

    /// <summary>Chevron List.</summary>
    ChevronList = 30,

    /// <summary>Circle Accent Timeline.</summary>
    CircleAccentTimeline = 31,

    /// <summary>Circle Arrow Process.</summary>
    CircleArrowProcess = 32,

    /// <summary>Circle Picture Hierarchy.</summary>
    CirclePictureHierarchy = 33,

    /// <summary>Circle Relationship.</summary>
    CircleRelationship = 34,

    /// <summary>Circular Bending Process.</summary>
    CircularBendingProcess = 35,

    /// <summary>Circular Picture Callout.</summary>
    CircularPictureCallout = 36,

    /// <summary>Closed Chevron Process.</summary>
    ClosedChevronProcess = 37,

    /// <summary>Continuous Arrow Process.</summary>
    ContinuousArrowProcess = 38,

    /// <summary>Continuous Block Process.</summary>
    ContinuousBlockProcess = 39,

    /// <summary>Continuous Cycle.</summary>
    ContinuousCycle = 40,

    /// <summary>Continuous Picture List.</summary>
    ContinuousPictureList = 41,

    /// <summary>Converging Arrows.</summary>
    ConvergingArrows = 42,

    /// <summary>Converging Radial.</summary>
    ConvergingRadial = 43,

    /// <summary>Counterbalance Arrows.</summary>
    CounterbalanceArrows = 44,

    /// <summary>Cycle Matrix.</summary>
    CycleMatrix = 45,

    /// <summary>Descending Block List.</summary>
    DescendingBlockList = 46,

    /// <summary>Descending Process.</summary>
    DescendingProcess = 47,

    /// <summary>Detailed Process.</summary>
    DetailedProcess = 48,

    /// <summary>Diverging Arrows.</summary>
    DivergingArrows = 49,

    /// <summary>Diverging Radial.</summary>
    DivergingRadial = 50,

    /// <summary>Equation.</summary>
    Equation = 51,

    /// <summary>Framed Text Picture.</summary>
    FramedTextPicture = 52,

    /// <summary>Funnel.</summary>
    Funnel = 53,

    /// <summary>Gear.</summary>
    Gear = 54,

    /// <summary>Grid Matrix.</summary>
    GridMatrix = 55,

    /// <summary>Grouped List.</summary>
    GroupedList = 56,

    /// <summary>Half Circle Organization Chart.</summary>
    HalfCircleOrganizationChart = 57,

    /// <summary>Hexagon Cluster.</summary>
    HexagonCluster = 58,

    /// <summary>Hierarchy.</summary>
    Hierarchy = 59,

    /// <summary>Hierarchy List.</summary>
    HierarchyList = 60,

    /// <summary>Horizontal Bullet List.</summary>
    HorizontalBulletList = 61,

    /// <summary>Horizontal Hierarchy.</summary>
    HorizontalHierarchy = 62,

    /// <summary>Horizontal Labeled Hierarchy.</summary>
    HorizontalLabeledHierarchy = 63,

    /// <summary>Horizontal Multi-Level Hierarchy.</summary>
    HorizontalMultiLevelHierarchy = 64,

    /// <summary>Horizontal Organization Chart.</summary>
    HorizontalOrganizationChart = 65,

    /// <summary>Horizontal Picture List.</summary>
    HorizontalPictureList = 66,

    /// <summary>Increasing Arrows Process.</summary>
    IncreasingArrowsProcess = 67,

    /// <summary>Increasing Circle Process.</summary>
    IncreasingCircleProcess = 68,

    /// <summary>Inverted Pyramid.</summary>
    InvertedPyramid = 69,

    /// <summary>Labeled Hierarchy.</summary>
    LabeledHierarchy = 70,

    /// <summary>Linear Venn.</summary>
    LinearVenn = 71,

    /// <summary>Lined List.</summary>
    LinedList = 72,

    /// <summary>Multidirectional Cycle.</summary>
    MultidirectionalCycle = 73,

    /// <summary>Name and Title Organization Chart.</summary>
    NameAndTitleOrganizationChart = 74,

    /// <summary>Nested Target.</summary>
    NestedTarget = 75,

    /// <summary>Nondirectional Cycle.</summary>
    NondirectionalCycle = 76,

    /// <summary>Opposing Arrows.</summary>
    OpposingArrows = 77,

    /// <summary>Opposing Ideas.</summary>
    OpposingIdeas = 78,

    /// <summary>Organization Chart.</summary>
    OrganizationChart = 79,

    /// <summary>Phased Process.</summary>
    PhasedProcess = 80,

    /// <summary>Picture Accent Blocks.</summary>
    PictureAccentBlocks = 81,

    /// <summary>Picture Accent List.</summary>
    PictureAccentList = 82,

    /// <summary>Picture Accent Process.</summary>
    PictureAccentProcess = 83,

    /// <summary>Picture Caption List.</summary>
    PictureCaptionList = 84,

    /// <summary>Picture Grid.</summary>
    PictureGrid = 85,

    /// <summary>Picture Lineup.</summary>
    PictureLineup = 86,

    /// <summary>Picture Organization Chart.</summary>
    PictureOrganizationChart = 87,

    /// <summary>Picture Strips.</summary>
    PictureStrips = 88,

    /// <summary>Pie Process.</summary>
    PieProcess = 89,

    /// <summary>Plus and Minus.</summary>
    PlusAndMinus = 90,

    /// <summary>Process Arrows.</summary>
    ProcessArrows = 91,

    /// <summary>Process List.</summary>
    ProcessList = 92,

    /// <summary>Pyramid List.</summary>
    PyramidList = 93,

    /// <summary>Radial Cluster.</summary>
    RadialCluster = 94,

    /// <summary>Radial Cycle.</summary>
    RadialCycle = 95,

    /// <summary>Radial List.</summary>
    RadialList = 96,

    /// <summary>Radial Venn.</summary>
    RadialVenn = 97,

    /// <summary>Random to Result Process.</summary>
    RandomToResultProcess = 98,

    /// <summary>Repeating Bending Process.</summary>
    RepeatingBendingProcess = 99,

    /// <summary>Reverse List.</summary>
    ReverseList = 100,

    /// <summary>Segmented Cycle.</summary>
    SegmentedCycle = 101,

    /// <summary>Segmented Process.</summary>
    SegmentedProcess = 102,

    /// <summary>Segmented Pyramid.</summary>
    SegmentedPyramid = 103,

    /// <summary>Snapshot Picture List.</summary>
    SnapshotPictureList = 104,

    /// <summary>Spiral Picture.</summary>
    SpiralPicture = 105,

    /// <summary>Square Accent List.</summary>
    SquareAccentList = 106,

    /// <summary>Stacked List.</summary>
    StackedList = 107,

    /// <summary>Stacked Venn.</summary>
    StackedVenn = 108,

    /// <summary>Staggered Process.</summary>
    StaggeredProcess = 109,

    /// <summary>Step Down Process.</summary>
    StepDownProcess = 110,

    /// <summary>Step Up Process.</summary>
    StepUpProcess = 111,

    /// <summary>Sub-Step Process.</summary>
    SubStepProcess = 112,

    /// <summary>Table Hierarchy.</summary>
    TableHierarchy = 113,

    /// <summary>Table List.</summary>
    TableList = 114,

    /// <summary>Target List.</summary>
    TargetList = 115,

    /// <summary>Text Cycle.</summary>
    TextCycle = 116,

    /// <summary>Title Picture Lineup.</summary>
    TitlePictureLineup = 117,

    /// <summary>Titled Matrix.</summary>
    TitledMatrix = 118,

    /// <summary>Titled Picture Accent List.</summary>
    TitledPictureAccentList = 119,

    /// <summary>Titled Picture Blocks.</summary>
    TitledPictureBlocks = 120,

    /// <summary>Trapezoid List.</summary>
    TrapezoidList = 121,

    /// <summary>Upward Arrow.</summary>
    UpwardArrow = 122,

    /// <summary>Vertical Accent List.</summary>
    VerticalAccentList = 123,

    /// <summary>Vertical Arrow List.</summary>
    VerticalArrowList = 124,

    /// <summary>Vertical Bending Process.</summary>
    VerticalBendingProcess = 125,

    /// <summary>Vertical Block List.</summary>
    VerticalBlockList = 126,

    /// <summary>Vertical Box List.</summary>
    VerticalBoxList = 127,

    /// <summary>Vertical Bullet List.</summary>
    VerticalBulletList = 128,

    /// <summary>Vertical Chevron List.</summary>
    VerticalChevronList = 129,

    /// <summary>Vertical Circle List.</summary>
    VerticalCircleList = 130,

    /// <summary>Vertical Curved List.</summary>
    VerticalCurvedList = 131,

    /// <summary>Vertical Equation.</summary>
    VerticalEquation = 132,

    /// <summary>Vertical Picture Accent List.</summary>
    VerticalPictureAccentList = 133,

    /// <summary>Vertical Picture List.</summary>
    VerticalPictureList = 134,

    /// <summary>Vertical Process.</summary>
    VerticalProcess = 135,
}
