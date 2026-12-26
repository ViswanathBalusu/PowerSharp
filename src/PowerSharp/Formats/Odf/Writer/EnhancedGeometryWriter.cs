// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>What a written <c>draw:enhanced-geometry</c> cannot say.</summary>
[Flags]
internal enum EnhancedGeometryLoss
{
    /// <summary>Everything was written.</summary>
    None = 0,

    /// <summary>Paths of custom geometry with a lighter or darker fill, or that have no extrusion, are like the others.</summary>
    PathShading = 1,

    /// <summary>The geometry has more formulas than a reader takes, so its outline is that of the present size and has no adjust values.</summary>
    Formulas = 2,

    /// <summary>Handles that move a guide, not a point, cannot be used.</summary>
    Handles = 4,

    /// <summary>The text warp has no fontwork type of its own.</summary>
    Warp = 8,
}

/// <summary>
/// Writes the geometry of a shape as <c>draw:enhanced-geometry</c> (FR-ODP-378): a preset as <c>ooxml-</c> and its token with the adjust values as modifiers and
/// the whole definition as path, equations, handles, text area and glue points; custom geometry as <c>non-primitive</c>; a text warp as fontwork.
/// </summary>
/// <remarks>
/// <para>
/// The guides of a definition become equations, one for one and only those that something uses, so that the shape changes with its modifiers and its size in another
/// application as it does here. Presets have an empty view box, which means 1/100 mm in the shape: all that presets compute is in proportion to the size. The
/// paths of custom geometry have a view box when they agree on one; its formulas may have numbers in EMU, so they count in EMU.
/// </para>
/// <para>
/// An arc of the model starts at the current point and has angles; the one of ODF has a box and two points on rays. The box and the points are equations too. A
/// full circle has the same point twice, so arcs that go round for more than 5/6 of it are written in two halves.
/// </para>
/// </remarks>
internal static class EnhancedGeometryWriter
{
    /// <summary>The most equations that are written; the default limit of the reader is 1,000 (<see cref="OdpLimits.MaxEquationsPerShape"/>).</summary>
    internal const int MaxEquations = 1_000;

    private const double HalfTurnUnits = 10_800_000;
    private const double SplitAngle = 18_000_000;
    private const string HandlePosition = "handle-position";

    /// <summary>Writes the geometry of a shape.</summary>
    /// <param name="xml">The writer, inside the <c>draw:custom-shape</c>.</param>
    /// <param name="geometry">The geometry.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="flipHorizontal">Whether the shape is mirrored from left to right.</param>
    /// <param name="flipVertical">Whether the shape is mirrored from top to bottom.</param>
    /// <param name="textRotation">The turn of the text in the shape, clockwise.</param>
    /// <param name="version">The version of the document.</param>
    /// <returns>What was lost.</returns>
    public static EnhancedGeometryLoss Write(XmlWriter xml, ShapeGeometry geometry, Length width, Length height, bool flipHorizontal, bool flipVertical, Angle textRotation = default, OdfVersion version = OdfVersion.Odf13)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(geometry);
        Compilation compilation;
        string type;
        EnhancedGeometryLoss loss = EnhancedGeometryLoss.None;
        if (geometry is PresetGeometry preset)
        {
            // Nobody knows what an unknown preset looks like; it is drawn as a rectangle, and so it is written.
            PresetShape shape = preset.Preset == PresetShape.Unknown ? PresetShape.Rectangle : preset.Preset;
            compilation = new Compilation(GuideProgram.ForPreset(shape), GeometryBody.ForPreset(shape), preset.Adjustments, width, height, isPreset: true);
            type = "ooxml-" + PresetShapeTokens.ToToken(shape);
        }
        else
        {
            var custom = (CustomGeometry)geometry;
            var program = GuideProgram.ForCustom(custom.AdjustValues, custom.Guides);
            compilation = new Compilation(program, CustomGeometryCompiler.Compile(custom, program), null, width, height, isPreset: false);
            type = "non-primitive";
            loss = LossOf(custom);
        }

        if (!compilation.TryRun())
        {
            compilation.RunLiterally();
            loss |= EnhancedGeometryLoss.Formulas;
        }

        Start(xml, "enhanced-geometry");
        WriteCommon(xml, compilation, type, flipHorizontal, flipVertical, textRotation);
        WriteChildren(xml, compilation, version);
        xml.WriteEndElement();
        return loss;
    }

    /// <summary>Writes the text warp of a shape as fontwork, whose text follows the path.</summary>
    /// <param name="xml">The writer, inside the <c>draw:custom-shape</c>.</param>
    /// <param name="warp">The warp.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="flipHorizontal">Whether the shape is mirrored from left to right.</param>
    /// <param name="flipVertical">Whether the shape is mirrored from top to bottom.</param>
    /// <param name="sameHeights">Whether all letters have one height.</param>
    /// <param name="version">The version of the document.</param>
    /// <returns>What was lost.</returns>
    public static EnhancedGeometryLoss WriteFontwork(XmlWriter xml, TextWarp warp, Length width, Length height, bool flipHorizontal, bool flipVertical, bool sameHeights, OdfVersion version = OdfVersion.Odf13)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(warp);
        EnhancedGeometryLoss loss = EnhancedGeometryLoss.None;

        // The two enumerations have the same members with the same numbers.
        var preset = (PresetTextWarp)(int)warp.Preset;
        var program = GuideProgram.ForTextWarp(preset);
        var compilation = new Compilation(program, GeometryBody.ForTextWarp(preset), warp.Adjustments, width, height, isPreset: true);
        if (!compilation.TryRun())
        {
            compilation.RunLiterally();
        }

        if (!TryFindFontwork(warp, compilation, width, height, out string? type, out List<string>? modifiers))
        {
            // Another warp or its adjust values have no name in ODF. The path is that of the warp, so the text looks the same.
            type = "non-primitive";
            loss = EnhancedGeometryLoss.Warp;
        }
        else if (modifiers is not null)
        {
            // The modifiers of the type are not the adjust values, so the path has the values in it.
            compilation = new Compilation(program, GeometryBody.ForTextWarp(preset), warp.Adjustments, width, height, isPreset: true);
            compilation.RunLiterally();
            compilation.Modifiers.AddRange(modifiers);
        }

        Start(xml, "enhanced-geometry");
        WriteCommon(xml, compilation, type, flipHorizontal, flipVertical, Angle.Zero);
        Attribute(xml, "text-path", "true");
        Attribute(xml, "text-path-mode", "shape");
        Attribute(xml, "text-path-scale", "path");
        Attribute(xml, "text-path-same-letter-heights", sameHeights ? "true" : "false");
        WriteChildren(xml, compilation, version);
        xml.WriteEndElement();
        return loss;
    }

    private static bool TryFindFontwork(TextWarp warp, Compilation values, Length width, Length height, out string? type, out List<string>? modifiers)
    {
        type = null;
        modifiers = null;
        foreach (OdfPresetRow row in OdfPresetTable.Rows)
        {
            if (row.Warp != warp.Preset)
            {
                continue;
            }

            if (!AdjustValueMap.TryInvert(row.ShapeType, name => (long)Math.Round(values.AdjustValue(name)), width.Emu, height.Emu, out int?[] found))
            {
                return false;
            }

            modifiers = [];
            AdjustValueMap.TryGet(row.ShapeType, out AdjustRow? defaults);
            for (int i = 0; i < found.Length; i++)
            {
                // The angles of the arches are degrees here and 16.16 numbers in the binary format, which the table is of.
                double value = found[i] ?? defaults!.Defaults[i];
                modifiers.Add(OdfNumber.Format(i == 0 && row.ShapeType is >= 144 and <= 151 ? value / 65536 : value));
            }

            type = row.Name;
            return true;
        }

        return false;
    }

    private static EnhancedGeometryLoss LossOf(CustomGeometry geometry)
    {
        EnhancedGeometryLoss loss = EnhancedGeometryLoss.None;
        foreach (GeometryPath path in geometry.Paths)
        {
            if (path.Fill is not (PathFillMode.None or PathFillMode.Normal) || !path.ExtrusionOk)
            {
                loss |= EnhancedGeometryLoss.PathShading;
            }
        }

        foreach (AdjustHandle handle in geometry.Handles)
        {
            if (handle is not XYHandle xy || !IsDirect(xy.GuideX, xy.Position.X) || !IsDirect(xy.GuideY, xy.Position.Y))
            {
                loss |= EnhancedGeometryLoss.Handles;
            }
        }

        return loss;

        static bool IsDirect(string? guide, GeometryValue place)
        {
            return guide is null || place.GuideName == guide;
        }
    }

    private static void WriteCommon(XmlWriter xml, Compilation geometry, string? type, bool flipHorizontal, bool flipVertical, Angle textRotation)
    {
        MasterPageWriter.Attribute(xml, OdfNamespace.Svg, "viewBox", geometry.ViewBox);
        if (geometry.TextAreas is { } areas)
        {
            Attribute(xml, "text-areas", areas);
        }

        if (geometry.GluePoints.Length > 0)
        {
            Attribute(xml, "glue-points", geometry.GluePoints);
            Attribute(xml, "glue-point-leaving-directions", geometry.GlueDirections);
        }

        if (textRotation != Angle.Zero)
        {
            Attribute(xml, "text-rotate-angle", OdfNumber.Format(-textRotation.Degrees));
        }

        if (flipHorizontal)
        {
            Attribute(xml, "mirror-horizontal", "true");
        }

        if (flipVertical)
        {
            Attribute(xml, "mirror-vertical", "true");
        }

        Attribute(xml, "type", type!);
        if (geometry.Modifiers.Count > 0)
        {
            Attribute(xml, "modifiers", string.Join(' ', geometry.Modifiers));
        }

        Attribute(xml, "enhanced-path", geometry.Path);
    }

    private static void WriteChildren(XmlWriter xml, Compilation geometry, OdfVersion version)
    {
        foreach ((string name, string formula) in geometry.Equations)
        {
            Start(xml, "equation");
            Attribute(xml, "name", name);
            Attribute(xml, "formula", formula);
            xml.WriteEndElement();
        }

        foreach (List<(string Name, string Value)> handle in geometry.Handles)
        {
            Start(xml, "handle");
            foreach ((string name, string value) in handle)
            {
                // ODF 1.4 has an attribute for each axis, which it requires; the one that has both stays for readers of older versions.
                if (name == HandlePosition && version >= OdfVersion.Odf14)
                {
                    int gap = value.IndexOf(' ', StringComparison.Ordinal);
                    Attribute(xml, "handle-position-x", value[..gap]);
                    Attribute(xml, "handle-position-y", value[(gap + 1)..]);
                }

                Attribute(xml, name, value);
            }

            xml.WriteEndElement();
        }
    }

    private static void Start(XmlWriter xml, string localName)
    {
        MasterPageWriter.Start(xml, OdfNamespace.Draw, localName);
    }

    private static void Attribute(XmlWriter xml, string localName, string value)
    {
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, localName, value);
    }

    /// <summary>Turns a compiled definition into the texts of the attributes.</summary>
    private sealed class Compilation
    {
        private readonly GuideProgram _program;
        private readonly GeometryBody _body;
        private readonly double[] _slots;
        private readonly double _width;
        private readonly double _height;
        private readonly bool _isPreset;
        private readonly string?[] _references;
        private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
        private readonly StringBuilder _path = new();

        // The extent of the view box, or zero without one.
        private readonly long _boxWidth;
        private readonly long _boxHeight;

        // The space of the path that is being written.
        private long _pathWidth;
        private long _pathHeight;

        public Compilation(GuideProgram program, GeometryBody body, IReadOnlyList<GeometryGuide>? adjustments, Length width, Length height, bool isPreset)
        {
            _program = program;
            _body = body;
            _width = Math.Max(width.Emu, 1);
            _height = Math.Max(height.Emu, 1);
            _isPreset = isPreset;
            _slots = new double[program.SlotCount];
            _references = new string?[program.SlotCount];
            GeometryEvaluator.EvaluateGuides(program, _slots, _width, _height, adjustments, default);
            if (!isPreset)
            {
                (_boxWidth, _boxHeight) = CommonBox(body);
            }
        }

        public string ViewBox { get; private set; } = "0 0 0 0";

        public List<string> Modifiers { get; } = [];

        public List<(string Name, string Formula)> Equations { get; } = [];

        public List<List<(string Name, string Value)>> Handles { get; } = [];

        public string Path => _path.Length == 0 ? "N" : _path.ToString();

        public string? TextAreas { get; private set; }

        public string GluePoints { get; private set; } = string.Empty;

        public string GlueDirections { get; private set; } = string.Empty;

        /// <summary>Gets the present value of an adjust value.</summary>
        public double AdjustValue(string name)
        {
            return _program.TryGetSlot(name, out int slot) ? _slots[slot] : 0;
        }

        /// <summary>Writes the definition with its formulas.</summary>
        /// <returns><see langword="false"/> when there are too many.</returns>
        public bool TryRun()
        {
            if (!TryNameGuides())
            {
                return false;
            }

            if (_boxWidth > 0)
            {
                ViewBox = string.Create(CultureInfo.InvariantCulture, $"0 0 {_boxWidth} {_boxHeight}");
            }

            foreach (CompiledPath path in _body.Paths)
            {
                WritePath(path);
                if (Equations.Count > MaxEquations)
                {
                    return false;
                }
            }

            if (_body.TextRect is { } rectangle)
            {
                TextAreas = string.Join(
                    ' ', ShapeCoordinate(rectangle[0], true), ShapeCoordinate(rectangle[1], false), ShapeCoordinate(rectangle[2], true), ShapeCoordinate(rectangle[3], false));
            }

            var points = new StringBuilder();
            foreach (CompiledSite site in _body.Sites)
            {
                Append(points, ShapeCoordinate(site.X, true));
                Append(points, ShapeCoordinate(site.Y, false));
            }

            GluePoints = points.ToString();
            SetDirections();
            foreach (CompiledHandle handle in _body.Handles)
            {
                AddHandle(handle);
            }

            return Equations.Count <= MaxEquations;
        }

        /// <summary>Writes the outline that the definition has now, without formulas.</summary>
        public void RunLiterally()
        {
            Modifiers.Clear();
            Equations.Clear();
            Handles.Clear();
            _path.Clear();
            ViewBox = string.Create(CultureInfo.InvariantCulture, $"0 0 {(long)_width} {(long)_height}");
            foreach (CompiledPath path in _body.Paths)
            {
                BeginPath(path);
                foreach (EvaluatedSegment segment in PathEvaluator.EvaluatePath(path, _slots, _width, _height))
                {
                    switch (segment.Kind)
                    {
                        case SegmentKind.MoveTo:
                            Command("M", Number(segment.X1), Number(segment.Y1));
                            break;
                        case SegmentKind.LineTo:
                            Command("L", Number(segment.X1), Number(segment.Y1));
                            break;
                        case SegmentKind.QuadTo:
                            Command("Q", Number(segment.X1), Number(segment.Y1), Number(segment.X2), Number(segment.Y2));
                            break;
                        case SegmentKind.CubicTo:
                            Command("C", Number(segment.X1), Number(segment.Y1), Number(segment.X2), Number(segment.Y2), Number(segment.X3), Number(segment.Y3));
                            break;
                        default:
                            Command("Z");
                            break;
                    }
                }

                Command("N");
            }

            if (_body.TextRect is { } rectangle)
            {
                TextAreas = string.Join(' ', Number(Value(rectangle[0])), Number(Value(rectangle[1])), Number(Value(rectangle[2])), Number(Value(rectangle[3])));
            }

            var points = new StringBuilder();
            foreach (CompiledSite site in _body.Sites)
            {
                Append(points, Number(Value(site.X)));
                Append(points, Number(Value(site.Y)));
            }

            GluePoints = points.ToString();
            SetDirections();
        }

        private static (long Width, long Height) CommonBox(GeometryBody body)
        {
            (long Width, long Height) box = default;
            for (int i = 0; i < body.Paths.Length; i++)
            {
                CompiledPath path = body.Paths[i];
                if (path.Width <= 0 || path.Height <= 0 || (i > 0 && (path.Width, path.Height) != box))
                {
                    return default;
                }

                box = (path.Width, path.Height);
            }

            return box;
        }

        private static string Number(double value)
        {
            return OdfNumber.Format(double.IsFinite(value) ? value : 0);
        }

        // A number as an operand of a formula.
        private static string Operand(double value)
        {
            return value < 0 ? "(" + Number(value) + ")" : Number(value);
        }

        private static void Append(StringBuilder text, string token)
        {
            if (text.Length > 0)
            {
                text.Append(' ');
            }

            text.Append(token);
        }

        private double Value(GuideOperand operand)
        {
            return operand.Slot < 0 ? operand.Literal : _slots[operand.Slot];
        }

        private string Reference(GuideOperand operand)
        {
            return operand.Slot < 0 ? Operand(operand.Literal) : _references[operand.Slot]!;
        }

        // An equation for a formula, which the same formula shares.
        private string Equation(string formula)
        {
            if (!_names.TryGetValue(formula, out string? reference))
            {
                string name = "f" + Equations.Count.ToString(CultureInfo.InvariantCulture);
                reference = "?" + name;
                _names.Add(formula, reference);
                Equations.Add((name, formula));
            }

            return reference;
        }

        private bool TryNameGuides()
        {
            bool[] used = new bool[_program.SlotCount];
            foreach (CompiledPath path in _body.Paths)
            {
                Mark(used, path.Operands);
            }

            Mark(used, _body.TextRect);
            foreach (CompiledSite site in _body.Sites)
            {
                Mark(used, site.X, site.Y);
            }

            foreach (CompiledHandle handle in _body.Handles)
            {
                Mark(used, handle.X, handle.Y, handle.Minimum1 ?? default, handle.Maximum1 ?? default, handle.Minimum2 ?? default, handle.Maximum2 ?? default);
            }

            // A formula refers to earlier ones only.
            int count = 0;
            for (int i = _program.FormulaCount - 1; i >= 0; i--)
            {
                int slot = BuiltInGuides.Count + i;
                if (used[slot] && _program.GetOperator(i) is { } op && (i >= _program.AdjustCount || !IsModifier(i)))
                {
                    count++;
                    Mark(used, _program.GetOperands(i)[..GuideFormula.OperandCountOf(op)]);
                }
            }

            if (count > MaxEquations)
            {
                return false;
            }

            for (int slot = 0; slot < BuiltInGuides.Count; slot++)
            {
                if (used[slot])
                {
                    _references[slot] = BuiltIn(slot);
                }
            }

            for (int i = 0; i < _program.FormulaCount; i++)
            {
                int slot = BuiltInGuides.Count + i;
                if (i < _program.AdjustCount && IsModifier(i))
                {
                    _references[slot] = "$" + Modifiers.Count.ToString(CultureInfo.InvariantCulture);
                    Modifiers.Add(Number(_slots[slot]));
                }
                else if (used[slot])
                {
                    _references[slot] = _program.GetOperator(i) is { } op ? Formula(op, _program.GetOperands(i)) : "0";
                }
            }

            return true;
        }

        // The adjust values of presets are numbers whatever they were computed from; so are those of custom geometry that do not follow the size.
        private bool IsModifier(int index)
        {
            return _isPreset || (_program.GetOperator(index) == GuideOperator.Value && _program.GetOperands(index)[0].Slot < 0);
        }

        private static void Mark(bool[] used, params ReadOnlySpan<GuideOperand> operands)
        {
            foreach (GuideOperand operand in operands)
            {
                if (operand.Slot >= 0)
                {
                    used[operand.Slot] = true;
                }
            }
        }

        private string BuiltIn(int slot)
        {
            if (slot >= BuiltInGuides.FirstAngle)
            {
                return Number(_slots[slot]);
            }

            if (slot is BuiltInGuides.Left or BuiltInGuides.Top)
            {
                return "0";
            }

            string width = Equation(_isPreset ? "logwidth" : "logwidth*360");
            string height = Equation(_isPreset ? "logheight" : "logheight*360");
            string name = BuiltInGuides.GetName(slot);
            int divided = name.IndexOf('d', StringComparison.Ordinal);
            string side = (divided > 0 ? name[..divided] : name) switch
            {
                "r" or "w" or "hc" => width,
                "b" or "h" or "vc" => height,
                "ls" => Equation("max(" + width + "," + height + ")"),
                _ => Equation("min(" + width + "," + height + ")"),
            };
            return slot is 6 or 7 ? Equation(side + "/2") : divided > 0 ? Equation(side + "/" + name[(divided + 1)..]) : side;
        }

        private string Formula(GuideOperator op, ReadOnlySpan<GuideOperand> operands)
        {
            string x = Reference(operands[0]);
            string y = GuideFormula.OperandCountOf(op) > 1 ? Reference(operands[1]) : string.Empty;
            string z = GuideFormula.OperandCountOf(op) > 2 ? Reference(operands[2]) : string.Empty;
            switch (op)
            {
                case GuideOperator.Value:
                    return x;
                case GuideOperator.MultiplyDivide:
                    return z == "0" ? "0" : z == "1" ? Equation(x + "*" + y) : Equation(x + "*" + y + "/" + z);
                case GuideOperator.AddSubtract:
                    return Equation((y == "0" ? x : x + "+" + y) + (z == "0" ? string.Empty : "-" + z));
                case GuideOperator.AddDivide:
                    return z == "0" ? "0" : Equation("(" + x + "+" + y + ")/" + z);
                case GuideOperator.IfElse:
                    return Equation("if(" + x + "," + y + "," + z + ")");
                case GuideOperator.Absolute:
                    return Equation("abs(" + x + ")");
                case GuideOperator.SquareRoot:
                    return Equation("sqrt(" + x + ")");
                case GuideOperator.Maximum:
                    return Equation("max(" + x + "," + y + ")");
                case GuideOperator.Minimum:
                    return Equation("min(" + x + "," + y + ")");
                case GuideOperator.ArcTan2:
                    return Equation("atan2(" + y + "," + x + ")*10800000/pi");
                case GuideOperator.CosArcTan2:
                    return Equation(x + "*cos(atan2(" + z + "," + y + "))");
                case GuideOperator.SinArcTan2:
                    return Equation(x + "*sin(atan2(" + z + "," + y + "))");
                case GuideOperator.Cosine:
                    return Equation(x + "*cos(" + y + "*pi/10800000)");
                case GuideOperator.Sine:
                    return Equation(x + "*sin(" + y + "*pi/10800000)");
                case GuideOperator.Tangent:
                    return Equation(x + "*tan(" + y + "*pi/10800000)");
                case GuideOperator.Modulus:
                    return Equation("sqrt(" + x + "*" + x + "+" + y + "*" + y + "+" + z + "*" + z + ")");
                default:
                    // The lower bound is used first, also when it is above the upper one.
                    return Equation("if(" + x + "-" + y + "," + x + ",if(" + y + "-" + z + "," + z + "," + y + "))");
            }
        }

        // A place in the shape, in the coordinates of the path.
        private string ShapeCoordinate(GuideOperand operand, bool horizontal)
        {
            if (operand.Slot < 0 && operand.Literal == 0)
            {
                return "0";
            }

            string value = Reference(operand);
            string side = horizontal ? "logwidth" : "logheight";
            if (_boxWidth > 0)
            {
                string extent = Number(horizontal ? _boxWidth : _boxHeight);
                return operand.Slot == (horizontal ? BuiltInGuides.Right : BuiltInGuides.Bottom) || operand.Slot == (horizontal ? BuiltInGuides.Width : BuiltInGuides.Height)
                    ? extent
                    : value == "0" ? "0" : Equation(value + "*" + extent + "/(" + side + "*360)");
            }

            return ToLogical(operand, value);
        }

        private string ToLogical(GuideOperand operand, string value)
        {
            return operand.Slot < 0 ? Number(operand.Literal / OdfGeometrySpace.EmuPerLogicalUnit) : _isPreset || value == "0" ? value : Equation(value + "/360");
        }

        // A value of a path command, in the coordinates that the path is written in.
        private string PathCoordinate(string value, bool horizontal)
        {
            long extent = horizontal ? _pathWidth : _pathHeight;
            return _boxWidth > 0 || value == "0"
                ? value
                : extent > 0
                    ? Equation(value + (horizontal ? "*logwidth/" : "*logheight/") + Number(extent))
                    : _isPreset ? value : Equation(value + "/360");
        }

        private string PathCoordinate(GuideOperand operand, bool horizontal)
        {
            return operand.Slot < 0 && _boxWidth == 0 && (horizontal ? _pathWidth : _pathHeight) <= 0
                ? Number(operand.Literal / OdfGeometrySpace.EmuPerLogicalUnit)
                : operand.Slot < 0 && _boxWidth > 0
                    ? Number(operand.Literal)
                    : PathCoordinate(Reference(operand), horizontal);
        }

        private void BeginPath(CompiledPath path)
        {
            if (path.Fill == PathFillMode.None)
            {
                Command("F");
            }

            if (!path.Stroke)
            {
                Command("S");
            }
        }

        private void WritePath(CompiledPath path)
        {
            _pathWidth = path.Width;
            _pathHeight = path.Height;
            BeginPath(path);
            ReadOnlySpan<GuideOperand> operands = path.Operands;
            (string X, string Y) start = ("0", "0");
            (string X, string Y) current = start;
            bool open = false;
            foreach (PathCommandKind command in path.Commands)
            {
                ReadOnlySpan<GuideOperand> values = operands[..CompiledPath.OperandCountOf(command)];
                operands = operands[values.Length..];
                if (!open && command is not (PathCommandKind.MoveTo or PathCommandKind.Close))
                {
                    // After a figure was closed the next one starts where that one did.
                    Command("M", current.X, current.Y);
                    start = current;
                    open = true;
                }

                switch (command)
                {
                    case PathCommandKind.MoveTo:
                        start = current = Point(values, 0);
                        Command("M", current.X, current.Y);
                        open = true;
                        break;
                    case PathCommandKind.LineTo:
                        current = Point(values, 0);
                        Command("L", current.X, current.Y);
                        break;
                    case PathCommandKind.QuadraticBezierTo:
                        {
                            (string X, string Y) control = Point(values, 0);
                            current = Point(values, 2);
                            Command("Q", control.X, control.Y, current.X, current.Y);
                            break;
                        }

                    case PathCommandKind.CubicBezierTo:
                        {
                            (string X, string Y) first = Point(values, 0);
                            (string X, string Y) second = Point(values, 2);
                            current = Point(values, 4);
                            Command("C", first.X, first.Y, second.X, second.Y, current.X, current.Y);
                            break;
                        }

                    case PathCommandKind.ArcTo:
                        current = WriteArc(values, current);
                        break;
                    default:
                        if (open)
                        {
                            Command("Z");
                            current = start;
                            open = false;
                        }

                        break;
                }
            }

            Command("N");
        }

        private (string X, string Y) Point(ReadOnlySpan<GuideOperand> values, int first)
        {
            return (PathCoordinate(values[first], true), PathCoordinate(values[first + 1], false));
        }

        private (string X, string Y) WriteArc(ReadOnlySpan<GuideOperand> values, (string X, string Y) current)
        {
            double swing = Math.Clamp(Value(values[3]), -2 * HalfTurnUnits, 2 * HalfTurnUnits);
            double radiusX = Value(values[0]);
            double radiusY = Value(values[1]);
            if (swing == 0 || (radiusX == 0 && radiusY == 0))
            {
                return current;
            }

            string wide = Reference(values[0]);
            string high = Reference(values[1]);
            bool turns = values[3].Slot < 0 || values[3].Slot >= BuiltInGuides.FirstAngle && values[3].Slot < BuiltInGuides.Count;
            string sweep = turns ? Operand(swing) : Reference(values[3]);
            Direction from = DirectionOf(values[2], Reference(values[2]), wide, high);
            (string X, string Y) center = (Minus(current.X, wide, from.X, true), Minus(current.Y, high, from.Y, false));
            string scaledX = PathCoordinate(values[0], true);
            string scaledY = PathCoordinate(values[1], false);
            string[] box =
            [
                Equation(center.X + "-" + scaledX),
                Equation(center.Y + "-" + scaledY),
                Equation(center.X + "+" + scaledX),
                Equation(center.Y + "+" + scaledY),
            ];
            bool halves = Math.Abs(swing) > SplitAngle;
            for (int i = halves ? 1 : 2; i <= 2; i++)
            {
                double? angle = turns && IsConstant(values[2]) ? Value(values[2]) + (swing * i / 2) : null;
                string text = Reference(values[2]) + "+" + sweep + (i == 1 ? "/2" : string.Empty);
                Direction to = DirectionOf(angle, text, wide, high);
                (string X, string Y) end = (Plus(center.X, wide, to.X, true), Plus(center.Y, high, to.Y, false));
                if (radiusX == 0 || radiusY == 0)
                {
                    Command("L", end.X, end.Y);
                }
                else
                {
                    // W goes clockwise and A counterclockwise, each from the point on the first ray to that on the second.
                    Command(swing > 0 ? "W" : "A", box[0], box[1], box[2], box[3], current.X, current.Y, end.X, end.Y);
                }

                current = end;
            }

            return current;
        }

        private static bool IsConstant(GuideOperand operand)
        {
            return operand.Slot is < 0 or (>= BuiltInGuides.FirstAngle and < BuiltInGuides.Count);
        }

        private Direction DirectionOf(GuideOperand angle, string text, string wide, string high)
        {
            double? known = IsConstant(angle) ? Value(angle) : null;
            return DirectionOf(known, text, wide, high);
        }

        // The cosine and the sine of the parameter of the ellipse for an angle that is seen from its center.
        private Direction DirectionOf(double? angle, string text, string wide, string high)
        {
            if (angle is { } known)
            {
                double quarters = known / (HalfTurnUnits / 2);
                if (quarters == Math.Round(quarters))
                {
                    return ((((int)quarters % 4) + 4) % 4) switch
                    {
                        0 => new Direction("1", "0"),
                        1 => new Direction("0", "1"),
                        2 => new Direction("-1", "0"),
                        _ => new Direction("0", "-1"),
                    };
                }

                text = Number(known);
            }

            string radians = Equation("(" + text + ")*pi/10800000");
            string parameter = Equation("atan2(" + wide + "*sin(" + radians + ")," + high + "*cos(" + radians + "))");
            return new Direction("cos(" + parameter + ")", "sin(" + parameter + ")");
        }

        private string Minus(string place, string radius, string factor, bool horizontal)
        {
            return Offset(place, radius, factor, horizontal, "-", "+");
        }

        private string Plus(string place, string radius, string factor, bool horizontal)
        {
            return Offset(place, radius, factor, horizontal, "+", "-");
        }

        private string Offset(string place, string radius, string factor, bool horizontal, string sign, string opposite)
        {
            // A number may be written in EMU only where the path has a box.
            string scaled = radius.StartsWith('?') || radius.StartsWith('$') || _boxWidth > 0 || (horizontal ? _pathWidth : _pathHeight) > 0
                ? PathCoordinate(radius, horizontal)
                : Equation(radius + "/360");
            return factor switch
            {
                "0" => place,
                "1" => Equation(place + sign + scaled),
                "-1" => Equation(place + opposite + scaled),
                _ => Equation(place + sign + scaled + "*" + factor),
            };
        }

        private void Command(string letter, params ReadOnlySpan<string> parameters)
        {
            Append(_path, letter);
            foreach (string parameter in parameters)
            {
                _path.Append(' ').Append(parameter.StartsWith('(') ? parameter[1..^1] : parameter);
            }
        }

        private void SetDirections()
        {
            var directions = new StringBuilder();
            foreach (CompiledSite site in _body.Sites)
            {
                double quarters = Math.Round(Value(site.Angle) / (HalfTurnUnits / 2));
                if (directions.Length > 0)
                {
                    directions.Append(',');
                }

                directions.Append((((int)(quarters % 4) + 4) % 4) switch
                {
                    0 => "right",
                    1 => "down",
                    2 => "left",
                    _ => "up",
                });
            }

            GlueDirections = directions.ToString();
        }

        private void AddHandle(CompiledHandle handle)
        {
            // The place is the modifier itself where it is one, for a reader moves the modifier that the place names.
            var attributes = new List<(string Name, string Value)>
            {
                (HandlePosition, HandlePlace(handle.X, handle.Polar ? -1 : handle.Reference1, true) + " " + HandlePlace(handle.Y, handle.Polar ? -1 : handle.Reference2, false)),
            };
            if (!handle.Polar)
            {
                Range("handle-range-x-minimum", handle.Minimum1);
                Range("handle-range-x-maximum", handle.Maximum1);
                Range("handle-range-y-minimum", handle.Minimum2);
                Range("handle-range-y-maximum", handle.Maximum2);
            }

            Handles.Add(attributes);

            void Range(string name, GuideOperand? value)
            {
                if (value is { } bound)
                {
                    attributes.Add((name, bound.Slot < 0 ? Number(bound.Literal) : Reference(bound)));
                }
            }
        }

        private string HandlePlace(GuideOperand place, int adjust, bool horizontal)
        {
            return adjust >= 0 && place.Slot == GuideProgram.AdjustSlot(adjust) ? Reference(place) : ShapeCoordinate(place, horizontal);
        }

        private readonly record struct Direction(string X, string Y);
    }
}
