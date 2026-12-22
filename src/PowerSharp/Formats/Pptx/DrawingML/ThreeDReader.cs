// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>What <see cref="ThreeDReader.ReadScene"/> reads: the scene and what its records cannot hold.</summary>
/// <param name="Scene">The scene.</param>
/// <param name="Details">What the scene records cannot hold, which the owner keeps for the writer; <see cref="ThreeDReadDetails.Empty"/> when there is nothing.</param>
internal readonly record struct ThreeDSceneReadResult(Scene3D Scene, ThreeDReadDetails Details);

/// <summary>What <see cref="ThreeDReader.ReadShape"/> reads: the 3D format of a shape and what its records cannot hold.</summary>
/// <param name="Shape">The 3D format.</param>
/// <param name="Details">What the shape records cannot hold, which the owner keeps for the writer; <see cref="ThreeDReadDetails.Empty"/> when there is nothing.</param>
internal readonly record struct ThreeDShapeReadResult(Shape3D Shape, ThreeDReadDetails Details);

/// <summary>
/// What an <c>a:scene3d</c> or an <c>a:sp3d</c> holds that the immutable 3D records cannot (spec 10 section 5.9, SR-FMT-100 to SR-FMT-105, SR-FMT-111): which required children
/// the file left out (the records need a camera, a light rig, and a backdrop with all three members), which color elements had no color, and the elements that no record maps,
/// among them the extension lists. The records are shared between owners and hold no preserved content, so the owner of the 3D slot keeps this object next to the record and
/// gives it back to <see cref="ThreeDWriter"/>, as the effect slots keep <see cref="EffectListReadDetails"/>.
/// </summary>
/// <remarks>
/// The object is immutable. The parent of a preserved element is the path of the element that held it from the scene or shape element down (<c>scene3d</c>, <c>camera</c>,
/// <c>camera/rot</c>, <c>lightRig/rot</c>, <c>backdrop</c>, <c>anchor</c>, <c>sp3d</c>, <c>bevelT</c>, <c>extrusionClr</c>, and so on), or <c>after:</c> and the path of a child for a
/// second occurrence of that child, which the schema does not allow and which is written right behind the first, so that the children stay in schema order.
/// </remarks>
internal sealed class ThreeDReadDetails
{
    /// <summary>The prefix of <see cref="FillPreservedElement.Parent"/> for a repeated child, which goes back right behind the child of the same path.</summary>
    internal const string AfterPrefix = "after:";

    private ThreeDReadDetails(ImmutableArray<string> absentChildren, ImmutableArray<string> absentColors, ImmutableArray<FillPreservedElement> preservedElements)
    {
        AbsentChildren = absentChildren;
        AbsentColors = absentColors;
        PreservedElements = preservedElements;
    }

    /// <summary>Gets the details of a 3D element that the records hold completely.</summary>
    public static ThreeDReadDetails Empty { get; } = new([], [], []);

    /// <summary>Gets the required children that the file left out (<c>camera</c>, <c>lightRig</c>, <c>anchor</c>, <c>norm</c>, <c>up</c>), which read as their implied values.</summary>
    public ImmutableArray<string> AbsentChildren { get; }

    /// <summary>Gets the local names of the color elements that had no color child (<c>extrusionClr</c>, <c>contourClr</c>), which read as <see cref="ThreeDReader.ImpliedColor"/>.</summary>
    public ImmutableArray<string> AbsentColors { get; }

    /// <summary>Gets the elements that no record maps, in document order.</summary>
    public ImmutableArray<FillPreservedElement> PreservedElements { get; }

    /// <summary>Gives the details for a write, with the kept elements bound to the part that is written.</summary>
    /// <param name="host">The part, or <see langword="null"/> when the caller has none.</param>
    /// <returns>The details; this object when no kept element names a relationship.</returns>
    public ThreeDReadDetails Bind(IBlipWriteHost? host)
    {
        ImmutableArray<FillPreservedElement> bound = KeptElements.Bind(PreservedElements, host);
        return bound == PreservedElements ? this : new ThreeDReadDetails(AbsentChildren, AbsentColors, bound);
    }

    /// <summary>Gets a value indicating whether the records hold the element completely.</summary>
    public bool IsEmpty => AbsentChildren.IsEmpty && AbsentColors.IsEmpty && PreservedElements.IsEmpty;

    /// <summary>Tells whether the file left out a required child.</summary>
    /// <param name="child">The local name of the child, for example <c>camera</c>.</param>
    /// <returns><see langword="true"/> when the child was missing.</returns>
    public bool IsChildAbsent(string child)
    {
        return Contains(AbsentChildren, child);
    }

    /// <summary>Tells whether a color element had no color child in the file.</summary>
    /// <param name="element">The local name of the element, for example <c>extrusionClr</c>.</param>
    /// <returns><see langword="true"/> when the element had no color.</returns>
    public bool IsColorAbsent(string element)
    {
        return Contains(AbsentColors, element);
    }

    private static bool Contains(ImmutableArray<string> items, string key)
    {
        foreach (string item in items)
        {
            if (string.Equals(item, key, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Collects the details while a 3D element is read.</summary>
    internal sealed class Builder
    {
        private ImmutableArray<string>.Builder? _absentChildren;
        private ImmutableArray<string>.Builder? _absentColors;
        private ImmutableArray<FillPreservedElement>.Builder? _preserved;

        /// <summary>Gets the part that is read, or <see langword="null"/> when the caller has none.</summary>
        public IBlipReadHost? Host { get; init; }

        /// <summary>Records that a required child was missing.</summary>
        /// <param name="child">The local name of the child.</param>
        public void AddAbsentChild(string child)
        {
            (_absentChildren ??= ImmutableArray.CreateBuilder<string>()).Add(child);
        }

        /// <summary>Records that a color element had no color child.</summary>
        /// <param name="element">The local name of the element.</param>
        public void AddAbsentColor(string element)
        {
            (_absentColors ??= ImmutableArray.CreateBuilder<string>()).Add(element);
        }

        /// <summary>Records an element that no record maps.</summary>
        /// <param name="parent">Where the element goes back (see <see cref="ThreeDReadDetails"/>).</param>
        /// <param name="xml">The element as raw XML.</param>
        public void Preserve(string parent, string xml)
        {
            (_preserved ??= ImmutableArray.CreateBuilder<FillPreservedElement>()).Add(new FillPreservedElement(parent, xml));
        }

        /// <summary>Gives the details collected so far.</summary>
        /// <returns><see cref="Empty"/> when nothing was collected.</returns>
        public ThreeDReadDetails Build()
        {
            if (_absentChildren is null && _absentColors is null && _preserved is null)
            {
                return Empty;
            }

            return new ThreeDReadDetails(_absentChildren?.ToImmutable() ?? [], _absentColors?.ToImmutable() ?? [], KeptElements.Capture(_preserved, Host));
        }
    }
}

/// <summary>
/// Reads the 3D elements of DrawingML, <c>a:scene3d</c> into a <see cref="Scene3D"/> and <c>a:sp3d</c> into a <see cref="Shape3D"/> (spec 10 section 5.9, SR-FMT-100 to
/// SR-FMT-105). One reader serves every container that holds them (<c>p:spPr</c>, <c>p:grpSpPr</c> for the scene, <c>a:bodyPr</c> and the theme effect styles, SR-FMT-105): the
/// container's reader calls <see cref="IsScene3D"/> or <see cref="IsShape3D"/> on its children and <see cref="ReadScene"/> or <see cref="ReadShape"/> on the one that matches.
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> Both methods are called with the reader on the start tag of the element and return with the reader on its end tag, or on its start tag when the element is
/// empty, as <see cref="EffectListReader"/> does.
/// </para>
/// <para>
/// <b>Mapping.</b> <c>a:scene3d</c> maps <c>a:camera</c>, <c>a:lightRig</c> and <c>a:backdrop</c> (SR-FMT-100). <c>a:camera</c> maps <c>prst</c> (required), <c>fov</c>
/// (<c>ST_FOVAngle</c>), <c>zoom</c> (<c>ST_PositivePercentage</c>; absent stays absent, which resolves to 100,000) and the child <c>a:rot</c> (SR-FMT-101). <c>a:lightRig</c> maps
/// <c>rig</c> and <c>dir</c> (both required) and <c>a:rot</c> (SR-FMT-102). <c>a:rot</c> maps <c>lat</c>, <c>lon</c> and <c>rev</c> (required, <c>ST_PositiveFixedAngle</c>).
/// <c>a:backdrop</c> maps <c>a:anchor</c> (<c>x</c>, <c>y</c>, <c>z</c>), <c>a:norm</c> and <c>a:up</c> (<c>dx</c>, <c>dy</c>, <c>dz</c>), all <c>ST_Coordinate</c> and required (SR-FMT-103).
/// <c>a:sp3d</c> maps <c>z</c> (<c>ST_Coordinate</c>), <c>extrusionH</c> and <c>contourW</c> (<c>ST_PositiveCoordinate</c>), <c>prstMaterial</c>, <c>a:bevelT</c> and <c>a:bevelB</c>
/// (<c>w</c> and <c>h</c>, <c>ST_PositiveCoordinate</c>; <c>prst</c>), <c>a:extrusionClr</c> and <c>a:contourClr</c> (SR-FMT-104). An optional attribute that the file does not write
/// stays <see langword="null"/> in the record, so that the writer leaves it out and the schema default (0, <c>warmMatte</c>, 76,200, <c>circle</c>) applies; one that is written
/// is kept, even when it holds the default. An optional attribute whose text is not a value of its type reads as absent, with the diagnostic of the value reader. A value outside
/// the range of its type is clamped by the value reader with PS0411.
/// </para>
/// <para>
/// <b>Faults.</b> A missing required attribute is reported with PS0410 and reads as 0, or, for <c>prst</c>, <c>rig</c> and <c>dir</c>, as the <c>Unknown</c> member without a raw
/// token, which the writer leaves out again. A token outside its simple type is reported with PS1002, reads as the <c>Unknown</c> member, and is kept in the record
/// (<see cref="Camera3D.RawPresetToken"/>, <see cref="LightRig3D.RawRigToken"/>, <see cref="LightRig3D.RawDirectionToken"/>, <see cref="Shape3D.RawMaterialToken"/>,
/// <see cref="Bevel3D.RawPresetToken"/>).
/// </para>
/// <para>
/// <b>Absent children.</b> The records need a camera, a light rig and the three members of a backdrop, while the file may leave them out. A missing child is reported with PS0410
/// and reads as <see cref="ImpliedCamera"/>, <see cref="ImpliedLightRig"/> or the member of <see cref="ImpliedBackdrop"/>, and
/// <see cref="ThreeDReadDetails.AbsentChildren"/> records it so that the writer leaves it out again while the record still holds the implied value. A color element without a
/// color reads as <see cref="ImpliedColor"/> without a diagnostic and is recorded in <see cref="ThreeDReadDetails.AbsentColors"/>.
/// </para>
/// <para>
/// <b>What is kept beside the records.</b> The extension lists (<c>a:extLst</c>), elements that the content model does not have, in any namespace, every color choice after the
/// first (PS0406) and a second occurrence of a child, which the schema does not allow, are kept as raw XML in <see cref="ThreeDReadDetails.PreservedElements"/> (SR-FMT-111).
/// Attributes outside the schema are not read. Content in an ignorable namespace is left out of the processed view and goes to the preservation sink of the part, which belongs to
/// the owner of the element.
/// </para>
/// </remarks>
internal static class ThreeDReader
{
    internal const string SceneName = "scene3d";
    internal const string CameraName = "camera";
    internal const string LightRigName = "lightRig";
    internal const string BackdropName = "backdrop";
    internal const string AnchorName = "anchor";
    internal const string NormalName = "norm";
    internal const string UpName = "up";
    internal const string RotationName = "rot";
    internal const string ShapeName = "sp3d";
    internal const string TopBevelName = "bevelT";
    internal const string BottomBevelName = "bevelB";
    internal const string ExtrusionColorName = "extrusionClr";
    internal const string ContourColorName = "contourClr";

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares it the same way.
    private static readonly DiagnosticDescriptor s_missingValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    /// <summary>Gets the camera that a scene without <c>a:camera</c> reads as: the orthographic front preset, which looks straight at the shape and has no other setting.</summary>
    internal static Camera3D ImpliedCamera { get; } = new(PresetCamera.OrthographicFront, null, null, null);

    /// <summary>Gets the light rig that a scene without <c>a:lightRig</c> reads as: the three-point rig from the top, the rig that PowerPoint writes for a shape without 3D formatting.</summary>
    internal static LightRig3D ImpliedLightRig { get; } = new(LightRigType.ThreePoint, LightRigDirection.Top, null);

    /// <summary>Gets the backdrop that a backdrop without members reads as: the anchor at the origin, the normal on the z axis and the up vector on the y axis, in units of 1 EMU.</summary>
    internal static Backdrop3D ImpliedBackdrop { get; } = new(ImpliedAnchor, ImpliedNormal, ImpliedUp);

    /// <summary>Gets the anchor that a backdrop without <c>a:anchor</c> reads as: the origin.</summary>
    internal static Point3D ImpliedAnchor { get; } = new(Length.Zero, Length.Zero, Length.Zero);

    /// <summary>Gets the normal that a backdrop without <c>a:norm</c> reads as: the z axis.</summary>
    internal static Vector3D ImpliedNormal { get; } = new(Length.Zero, Length.Zero, new Length(1));

    /// <summary>Gets the up vector that a backdrop without <c>a:up</c> reads as: the y axis.</summary>
    internal static Vector3D ImpliedUp { get; } = new(Length.Zero, new Length(1), Length.Zero);

    /// <summary>Gets the color that a color element without a color child reads as: sRGB black, as <see cref="EffectListReader.ImpliedColor"/>.</summary>
    internal static ColorSpec ImpliedColor => EffectListReader.ImpliedColor;

    /// <summary>Tells whether the reader is on <c>a:scene3d</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the current node is the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsScene3D(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element && TextReadSupport.IsDrawingMl(reader, SceneName);
    }

    /// <summary>Tells whether the reader is on <c>a:sp3d</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> when the current node is the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsShape3D(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element && TextReadSupport.IsDrawingMl(reader, ShapeName);
    }

    /// <summary>Reads the <c>a:scene3d</c> element that the reader is on (SR-FMT-100 to SR-FMT-103, SR-FMT-105).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:scene3d</c>. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="blipHost">The part that holds the element, for the relationships in what the element keeps as raw XML, or <see langword="null"/> when the caller has none.</param>
    /// <returns>The scene and what its records cannot hold.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of <c>a:scene3d</c>.</exception>
    public static ThreeDSceneReadResult ReadScene(PptxReadContext context, PptxPartReader reader, IBlipReadHost? blipHost = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.MoveToElement();
        if (!IsElement(reader, SceneName))
        {
            throw new ArgumentException("The reader must be on the start tag of a:scene3d.", nameof(reader));
        }

        var details = new ThreeDReadDetails.Builder { Host = blipHost };
        DiagnosticLocation location = reader.CurrentLocation();
        Camera3D? camera = null;
        LightRig3D? lightRig = null;
        Backdrop3D? backdrop = null;
        if (!reader.IsEmptyElement)
        {
            var values = new PptxValueReader(context, reader);
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (!TextReadSupport.IsDrawingMl(reader))
                {
                    Preserve(reader, details, SceneName);
                    continue;
                }

                switch (reader.LocalName)
                {
                    case CameraName when camera is null:
                        camera = ReadCamera(context, reader, values, details);
                        break;
                    case LightRigName when lightRig is null:
                        lightRig = ReadLightRig(context, reader, values, details);
                        break;
                    case BackdropName when backdrop is null:
                        backdrop = ReadBackdrop(context, reader, values, details);
                        break;
                    case CameraName or LightRigName or BackdropName:
                        // A second occurrence: kept, and written right behind the first so that the children stay in schema order.
                        Preserve(reader, details, ThreeDReadDetails.AfterPrefix + reader.LocalName);
                        break;
                    default:
                        Preserve(reader, details, SceneName);
                        break;
                }
            }
        }

        if (camera is null)
        {
            context.Scope.Diagnostics.Report(s_missingValue, location, default, "scene3d:camera");
            details.AddAbsentChild(CameraName);
        }

        if (lightRig is null)
        {
            context.Scope.Diagnostics.Report(s_missingValue, location, default, "scene3d:lightRig");
            details.AddAbsentChild(LightRigName);
        }

        return new ThreeDSceneReadResult(new Scene3D(camera ?? ImpliedCamera, lightRig ?? ImpliedLightRig, backdrop), details.Build());
    }

    // The diagram definitions have the two elements in their own namespace, with the content of DrawingML (SR-SMA-091, SR-SMA-092).
    private static bool IsElement(PptxPartReader reader, string localName)
    {
        return reader.NodeType == XmlNodeType.Element
            && string.Equals(reader.LocalName, localName, StringComparison.Ordinal)
            && (TextReadSupport.IsDrawingMl(reader) || string.Equals(reader.NamespaceURI, DefinitionElementReader.DiagramNamespace, StringComparison.Ordinal));
    }

    /// <summary>Reads the <c>a:sp3d</c> element that the reader is on (SR-FMT-104, SR-FMT-105).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:sp3d</c>. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="blipHost">The part that holds the element, for the relationships in what the element keeps as raw XML, or <see langword="null"/> when the caller has none.</param>
    /// <returns>The 3D format and what its records cannot hold.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of <c>a:sp3d</c>.</exception>
    public static ThreeDShapeReadResult ReadShape(PptxReadContext context, PptxPartReader reader, IBlipReadHost? blipHost = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.MoveToElement();
        if (!IsElement(reader, ShapeName))
        {
            throw new ArgumentException("The reader must be on the start tag of a:sp3d.", nameof(reader));
        }

        var details = new ThreeDReadDetails.Builder { Host = blipHost };
        var values = new PptxValueReader(context, reader);
        Length? z = ReadOptionalCoordinate(reader, values, "z", CoordinateType.Coordinate);
        Length? extrusionHeight = ReadOptionalCoordinate(reader, values, "extrusionH", CoordinateType.PositiveCoordinate);
        Length? contourWidth = ReadOptionalCoordinate(reader, values, "contourW", CoordinateType.PositiveCoordinate);
        PresetMaterial? material = null;
        string? rawMaterial = null;
        if (reader.GetAttribute("prstMaterial") is { Length: > 0 } token)
        {
            PresetMaterial known = PresetMaterialTokens.GetPresetMaterial(token.AsSpan());
            material = known;
            if (known == PresetMaterial.Unknown)
            {
                rawMaterial = token;
                FillReader.ReportUnknownToken(context, reader, "prstMaterial");
            }
        }

        Bevel3D? top = null;
        Bevel3D? bottom = null;
        ColorSpec? extrusionColor = null;
        ColorSpec? contourColor = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (!TextReadSupport.IsDrawingMl(reader))
                {
                    Preserve(reader, details, ShapeName);
                    continue;
                }

                switch (reader.LocalName)
                {
                    case TopBevelName when top is null:
                        top = ReadBevel(context, reader, values, details);
                        break;
                    case BottomBevelName when bottom is null:
                        bottom = ReadBevel(context, reader, values, details);
                        break;
                    case ExtrusionColorName when extrusionColor is null:
                        extrusionColor = ReadColor(reader, values, details);
                        break;
                    case ContourColorName when contourColor is null:
                        contourColor = ReadColor(reader, values, details);
                        break;
                    case TopBevelName or BottomBevelName or ExtrusionColorName or ContourColorName:
                        Preserve(reader, details, ThreeDReadDetails.AfterPrefix + reader.LocalName);
                        break;
                    default:
                        Preserve(reader, details, ShapeName);
                        break;
                }
            }
        }

        var shape = new Shape3D(z, extrusionHeight, contourWidth, material, top, bottom, extrusionColor, contourColor, rawMaterial);
        return new ThreeDShapeReadResult(shape, details.Build());
    }

    // ---- scene -------------------------------------------------------------------------------------------------------------------------

    // CT_Camera: prst (required), fov, zoom; the child a:rot (SR-FMT-101).
    private static Camera3D ReadCamera(PptxReadContext context, PptxPartReader reader, PptxValueReader values, ThreeDReadDetails.Builder details)
    {
        PresetCamera preset = PresetCamera.Unknown;
        string? rawPreset = null;
        if (reader.GetAttribute("prst") is not { Length: > 0 } token)
        {
            context.Scope.Diagnostics.Report(s_missingValue, reader.CurrentLocation("prst"), default, "camera@prst");
        }
        else
        {
            preset = PresetCameraTokens.GetPresetCamera(token.AsSpan());
            if (preset == PresetCamera.Unknown)
            {
                rawPreset = token;
                FillReader.ReportUnknownToken(context, reader, "prst");
            }
        }

        Angle? fieldOfView = ReadOptionalAngle(reader, values, "fov", AngleType.FovAngle);
        Ratio? zoom = null;
        if (reader.GetAttribute("zoom") is not null && values.TryReadPercentage("zoom", PercentageType.PositivePercentage, out Ratio declaredZoom))
        {
            zoom = declaredZoom;
        }

        Rotation3D? rotation = ReadRotationChild(reader, values, details, CameraName);
        return new Camera3D(preset, fieldOfView, zoom, rotation, rawPreset);
    }

    // CT_LightRig: rig and dir (both required); the child a:rot (SR-FMT-102). Also the a:lightRig of a:cell3D (SR-TBL-022).
    internal static LightRig3D ReadLightRig(PptxReadContext context, PptxPartReader reader, PptxValueReader values, ThreeDReadDetails.Builder details)
    {
        LightRigType rig = LightRigType.Unknown;
        string? rawRig = null;
        if (reader.GetAttribute("rig") is not { Length: > 0 } rigToken)
        {
            context.Scope.Diagnostics.Report(s_missingValue, reader.CurrentLocation("rig"), default, "lightRig@rig");
        }
        else
        {
            rig = LightRigTypeTokens.GetLightRigType(rigToken.AsSpan());
            if (rig == LightRigType.Unknown)
            {
                rawRig = rigToken;
                FillReader.ReportUnknownToken(context, reader, "rig");
            }
        }

        LightRigDirection direction = LightRigDirection.Unknown;
        string? rawDirection = null;
        if (reader.GetAttribute("dir") is not { Length: > 0 } directionToken)
        {
            context.Scope.Diagnostics.Report(s_missingValue, reader.CurrentLocation("dir"), default, "lightRig@dir");
        }
        else
        {
            direction = LightRigDirectionTokens.GetLightRigDirection(directionToken.AsSpan());
            if (direction == LightRigDirection.Unknown)
            {
                rawDirection = directionToken;
                FillReader.ReportUnknownToken(context, reader, "dir");
            }
        }

        Rotation3D? rotation = ReadRotationChild(reader, values, details, LightRigName);
        return new LightRig3D(rig, direction, rotation, rawRig, rawDirection);
    }

    // The children of a camera or a light rig: the first a:rot, a second one right behind it, anything else at the end of the parent.
    private static Rotation3D? ReadRotationChild(PptxPartReader reader, PptxValueReader values, ThreeDReadDetails.Builder details, string parent)
    {
        Rotation3D? rotation = null;
        if (reader.IsEmptyElement)
        {
            return rotation;
        }

        string rotationPath = parent + "/" + RotationName;
        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (TextReadSupport.IsDrawingMl(reader, RotationName))
            {
                if (rotation is null)
                {
                    rotation = ReadRotation(reader, values, details, rotationPath);
                }
                else
                {
                    Preserve(reader, details, ThreeDReadDetails.AfterPrefix + rotationPath);
                }
            }
            else
            {
                Preserve(reader, details, parent);
            }
        }

        return rotation;
    }

    // CT_SphereCoords: lat, lon, rev (ST_PositiveFixedAngle, all required); no children.
    private static Rotation3D ReadRotation(PptxPartReader reader, PptxValueReader values, ThreeDReadDetails.Builder details, string path)
    {
        Angle latitude = ReadRequiredAngle(values, "lat");
        Angle longitude = ReadRequiredAngle(values, "lon");
        Angle revolution = ReadRequiredAngle(values, "rev");
        PreserveChildren(reader, details, path);
        return new Rotation3D(latitude, longitude, revolution);
    }

    // CT_Backdrop: the children a:anchor, a:norm and a:up, all required (SR-FMT-103).
    private static Backdrop3D ReadBackdrop(PptxReadContext context, PptxPartReader reader, PptxValueReader values, ThreeDReadDetails.Builder details)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        Point3D? anchor = null;
        Vector3D? normal = null;
        Vector3D? up = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (!TextReadSupport.IsDrawingMl(reader))
                {
                    Preserve(reader, details, BackdropName);
                    continue;
                }

                switch (reader.LocalName)
                {
                    case AnchorName when anchor is null:
                        anchor = new Point3D(
                            ReadRequiredCoordinate(values, "x"),
                            ReadRequiredCoordinate(values, "y"),
                            ReadRequiredCoordinate(values, "z"));
                        PreserveChildren(reader, details, AnchorName);
                        break;
                    case NormalName when normal is null:
                        normal = ReadVector(reader, values, details, NormalName);
                        break;
                    case UpName when up is null:
                        up = ReadVector(reader, values, details, UpName);
                        break;
                    case AnchorName or NormalName or UpName:
                        Preserve(reader, details, ThreeDReadDetails.AfterPrefix + reader.LocalName);
                        break;
                    default:
                        Preserve(reader, details, BackdropName);
                        break;
                }
            }
        }

        if (anchor is null)
        {
            context.Scope.Diagnostics.Report(s_missingValue, location, default, "backdrop:anchor");
            details.AddAbsentChild(AnchorName);
        }

        if (normal is null)
        {
            context.Scope.Diagnostics.Report(s_missingValue, location, default, "backdrop:norm");
            details.AddAbsentChild(NormalName);
        }

        if (up is null)
        {
            context.Scope.Diagnostics.Report(s_missingValue, location, default, "backdrop:up");
            details.AddAbsentChild(UpName);
        }

        return new Backdrop3D(anchor ?? ImpliedAnchor, normal ?? ImpliedNormal, up ?? ImpliedUp);
    }

    // CT_Vector3D: dx, dy, dz (ST_Coordinate, all required); no children.
    private static Vector3D ReadVector(PptxPartReader reader, PptxValueReader values, ThreeDReadDetails.Builder details, string path)
    {
        var vector = new Vector3D(ReadRequiredCoordinate(values, "dx"), ReadRequiredCoordinate(values, "dy"), ReadRequiredCoordinate(values, "dz"));
        PreserveChildren(reader, details, path);
        return vector;
    }

    // ---- shape -------------------------------------------------------------------------------------------------------------------------

    // CT_Bevel: w and h (ST_PositiveCoordinate), prst (ST_BevelPresetType); no children (SR-FMT-104). The element is a:bevelT, a:bevelB, or the a:bevel of a:cell3D (SR-TBL-022).
    internal static Bevel3D ReadBevel(PptxReadContext context, PptxPartReader reader, PptxValueReader values, ThreeDReadDetails.Builder details)
    {
        Length? width = ReadOptionalCoordinate(reader, values, "w", CoordinateType.PositiveCoordinate);
        Length? height = ReadOptionalCoordinate(reader, values, "h", CoordinateType.PositiveCoordinate);
        BevelPreset? preset = null;
        string? rawPreset = null;
        if (reader.GetAttribute("prst") is { Length: > 0 } token)
        {
            BevelPreset known = BevelPresetTokens.GetBevelPreset(token.AsSpan());
            preset = known;
            if (known == BevelPreset.Unknown)
            {
                rawPreset = token;
                FillReader.ReportUnknownToken(context, reader, "prst");
            }
        }

        PreserveChildren(reader, details, reader.LocalName);
        return new Bevel3D(width, height, preset, rawPreset);
    }

    // CT_Color: at most one color choice. No color reads as ImpliedColor, recorded; the reader ends at the end of the element.
    private static ColorSpec ReadColor(PptxPartReader reader, PptxValueReader values, ThreeDReadDetails.Builder details)
    {
        string element = reader.LocalName;
        ColorSpec? color = DrawingColorReader.ReadChoice(reader, values, new ExtraChoiceCollector(details, element));
        if (color is null)
        {
            details.AddAbsentColor(element);
            return ImpliedColor;
        }

        return color;
    }

    // ---- attributes and children -------------------------------------------------------------------------------------------------------

    // An optional coordinate: absent, or a text that is not one, is null.
    private static Length? ReadOptionalCoordinate(PptxPartReader reader, PptxValueReader values, string attribute, CoordinateType type)
    {
        if (reader.GetAttribute(attribute) is not null && values.TryReadCoordinate(attribute, type, out Length value))
        {
            return value;
        }

        return null;
    }

    private static Angle? ReadOptionalAngle(PptxPartReader reader, PptxValueReader values, string attribute, AngleType type)
    {
        if (reader.GetAttribute(attribute) is not null && values.TryReadAngle(attribute, type, out Angle value))
        {
            return value;
        }

        return null;
    }

    // A required angle: missing or faulty is 0 with PS0410.
    private static Angle ReadRequiredAngle(PptxValueReader values, string attribute)
    {
        return values.TryReadAngle(attribute, AngleType.PositiveFixedAngle, out Angle value, required: true) ? value : Angle.Zero;
    }

    private static Length ReadRequiredCoordinate(PptxValueReader values, string attribute)
    {
        return values.TryReadCoordinate(attribute, CoordinateType.Coordinate, out Length value, required: true) ? value : Length.Zero;
    }

    private static void Preserve(PptxPartReader reader, ThreeDReadDetails.Builder details, string parent)
    {
        details.Preserve(parent, reader.ReadRawElement(out _));
    }

    // Keeps every child of the element that the reader is on, which the schema leaves empty, and returns at its end.
    private static void PreserveChildren(PptxPartReader reader, ThreeDReadDetails.Builder details, string parent)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            Preserve(reader, details, parent);
        }
    }

    // The sink of the color reader for the choices after the first (PS0406): they are kept with the name of the element that holds them.
    private sealed class ExtraChoiceCollector : IMcePreservationSink
    {
        private readonly ThreeDReadDetails.Builder _details;
        private readonly string _parent;

        public ExtraChoiceCollector(ThreeDReadDetails.Builder details, string parent)
        {
            _details = details;
            _parent = parent;
        }

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            _details.Preserve(_parent, rawXml);
        }

        // The color reader hands over elements only.
        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
        }
    }
}
