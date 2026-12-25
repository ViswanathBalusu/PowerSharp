// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Formats.Pptx.Vml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Objects.Vml;

/// <summary>
/// Converts the VML subset of spec 15 section 6.9 into DrawingML shapes (FR-MED-152): groups, shapes of a type of <see cref="VmlShapeTypeTable"/> or with a path of the commands <c>m l r t c v x e</c>,
/// rectangles, rounded rectangles, ovals, lines, polylines, fill and line colors and widths, and text boxes. What else there is, is left out, and <see cref="IsIncomplete"/> says so.
/// </summary>
/// <remarks>Groups are walked without recursion. Coordinates of children are resolved to slide EMU, so each group has the same child space as its frame.</remarks>
internal sealed class VmlToDrawingMl
{
    private const int MaxParagraphs = 500;
    private const int MaxPoints = 10_000;
    private const double DefaultStrokeEmu = 9_525;

    private static readonly Dictionary<string, string> s_colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = "000000",
        ["silver"] = "C0C0C0",
        ["gray"] = "808080",
        ["white"] = "FFFFFF",
        ["maroon"] = "800000",
        ["red"] = "FF0000",
        ["purple"] = "800080",
        ["fuchsia"] = "FF00FF",
        ["green"] = "008000",
        ["lime"] = "00FF00",
        ["olive"] = "808000",
        ["yellow"] = "FFFF00",
        ["navy"] = "000080",
        ["blue"] = "0000FF",
        ["teal"] = "008080",
        ["aqua"] = "00FFFF",
    };

    private readonly Dictionary<string, string> _shapeTypes;

    private VmlToDrawingMl(Dictionary<string, string> shapeTypes)
    {
        _shapeTypes = shapeTypes;
    }

    /// <summary>Gets whether something of the VML could not be converted.</summary>
    public bool IsIncomplete { get; private set; }

    /// <summary>Fills a group with the converted shapes.</summary>
    /// <param name="diagram">The <c>v:group</c> of the diagram.</param>
    /// <param name="shapeTypes">The <c>o:spt</c> of the shape types by identifier.</param>
    /// <param name="group">The group, which is in a shape collection; its frame is <paramref name="frame"/>.</param>
    /// <param name="frame">The frame of the diagram on the slide.</param>
    /// <returns>The conversion, which says whether it is complete.</returns>
    public static VmlToDrawingMl Convert(VmlElement diagram, Dictionary<string, string> shapeTypes, GroupShape group, Rect2D frame)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(group);
        var converter = new VmlToDrawingMl(shapeTypes);
        SetFrame(group, frame);
        var pending = new Queue<(VmlElement Element, GroupShape Group, Space Space)>();
        pending.Enqueue((diagram, group, Space.Of(diagram, frame)));
        var groups = new List<GroupShape>();
        while (pending.TryDequeue(out (VmlElement Element, GroupShape Group, Space Space) next))
        {
            foreach (VmlElement child in next.Element.Children)
            {
                if (child.Name.Length == 0 || IsInformation(child))
                {
                    continue;
                }

                if (child is { Name: "group", IsOffice: false })
                {
                    if (next.Space.TryMap(VmlValues.ReadStyle(child.Get("style")), out Rect2D inner))
                    {
                        var nested = new GroupShape();
                        next.Group.Shapes.Add(nested);
                        SetFrame(nested, inner);
                        groups.Add(nested);
                        pending.Enqueue((child, nested, Space.Of(child, inner)));
                        continue;
                    }
                }
                else if (converter.TryAdd(child, next.Group.Shapes, next.Space))
                {
                    continue;
                }

                converter.IsIncomplete = true;
            }
        }

        // The innermost groups are last: a group that got nothing goes, and then perhaps the one around it.
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            if (groups[i].Shapes.Count == 0)
            {
                _ = groups[i].ParentCollection!.Remove(groups[i]);
            }
        }

        return converter;
    }

    private static void SetFrame(GroupShape group, Rect2D frame)
    {
        group.Transform = new DeclaredGroupTransform(frame.Location, frame.Size, frame.Location, frame.Size, null, null, null);
    }

    // Elements of a diagram that carry no drawing.
    private static bool IsInformation(VmlElement element)
    {
        return element.Name is "shapetype" or "lock" or "diagram" or "relationtable" or "rel" or "fill" or "stroke" or "path" or "wrap" or "anchorlock" or "textbox";
    }

    private bool TryAdd(VmlElement element, ShapeCollection shapes, Space space)
    {
        if (element.IsOffice)
        {
            return false;
        }

        Dictionary<string, string> style = VmlValues.ReadStyle(element.Get("style"));
        if (element.Name == "line")
        {
            if (!space.TryMapPoint(element.Get("from"), out Point2D from) || !space.TryMapPoint(element.Get("to"), out Point2D to))
            {
                return false;
            }

            Connector line = shapes.AddLine(from, to);
            line.Format.Line = ReadLine(element) ?? new LineProperties { Fill = Fill.None };
            return true;
        }

        if (element.Name == "polyline")
        {
            return TryAddPolyline(element, shapes, space);
        }

        if (element.Name is not ("shape" or "rect" or "roundrect" or "oval") || !space.TryMap(style, out Rect2D bounds))
        {
            return false;
        }

        PresetShape? preset = element.Name switch
        {
            "rect" => PresetShape.Rectangle,
            "roundrect" => PresetShape.RoundRectangle,
            "oval" => PresetShape.Ellipse,
            _ => VmlShapeTypeTable.TryGet(ReadShapeType(element), out PresetShape found) ? found : null,
        };
        CustomGeometry? path = preset is null ? ReadPath(element) : null;
        if (preset is null && path is null)
        {
            return false;
        }

        AutoShape shape = shapes.AddAutoShape(preset ?? PresetShape.Rectangle, bounds);
        if (path is not null)
        {
            shape.DeclaredGeometry = path;
        }

        ApplyTransform(shape, style);
        Paint(element, shape.Format);
        AddText(element, shape);
        if (element.Children.Any(static child => child.Name is "imagedata" or "shadow" or "textpath" or "extrusion"))
        {
            IsIncomplete = true;
        }

        return true;
    }

    private static bool TryAddPolyline(VmlElement element, ShapeCollection shapes, Space space)
    {
        string[] values = (element.Get("points") ?? string.Empty).Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (values.Length < 4 || values.Length % 2 != 0 || values.Length / 2 > MaxPoints)
        {
            return false;
        }

        var points = new (long X, long Y)[values.Length / 2];
        for (int i = 0; i < points.Length; i++)
        {
            if (!space.TryMapPoint(values[2 * i] + "," + values[(2 * i) + 1], out Point2D point))
            {
                return false;
            }

            points[i] = (point.X.Emu, point.Y.Emu);
        }

        long left = points.Min(static point => point.X);
        long top = points.Min(static point => point.Y);
        long width = Math.Max(1, points.Max(static point => point.X) - left);
        long height = Math.Max(1, points.Max(static point => point.Y) - top);
        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder().BeginPath(new Length(width), new Length(height));
        _ = builder.MoveTo(new Length(points[0].X - left), new Length(points[0].Y - top));
        foreach ((long x, long y) in points.Skip(1))
        {
            _ = builder.LineTo(new Length(x - left), new Length(y - top));
        }

        AutoShape shape = shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(new Point2D(new Length(left), new Length(top)), new Size2D(new Length(width), new Length(height))));
        shape.DeclaredGeometry = builder.Build();
        Paint(element, shape.Format);
        return true;
    }

    // The number of the shape type: its own, that of the v:shapetype it refers to, or that in the name of the type (_x0000_t202).
    private int ReadShapeType(VmlElement element)
    {
        string? text = element.Get("o:spt");
        if (text is null && element.Get("type") is { } type)
        {
            string id = type.TrimStart('#');
            text = _shapeTypes.TryGetValue(id, out string? known) ? known
                : id.StartsWith("_x0000_t", StringComparison.Ordinal) ? id["_x0000_t".Length..]
                : null;
        }

        return VmlValues.TryReadNumber(text ?? string.Empty, out double number) && number is >= 0 and <= 65_535 ? (int)number : -1;
    }

    // The path of VML: commands with comma or space separated numbers in the coordinates of the shape; an omitted number is 0.
    private static CustomGeometry? ReadPath(VmlElement element)
    {
        if (element.Get("path") is not { } path)
        {
            return null;
        }

        (double originX, double originY) = ReadPair(element.Get("coordorigin"), 0, 0);
        (double width, double height) = ReadPair(element.Get("coordsize"), 1000, 1000);
        if (width is < 1 or > int.MaxValue || height is < 1 or > int.MaxValue)
        {
            return null;
        }

        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder().BeginPath(new Length((long)width), new Length((long)height));
        var numbers = new List<double>();
        double x = 0;
        double y = 0;
        bool hasPoint = false;
        int commands = 0;
        int i = 0;
        while (i < path.Length)
        {
            char letter = path[i];
            if (!char.IsAsciiLetter(letter))
            {
                if (!char.IsWhiteSpace(letter))
                {
                    return null;
                }

                i++;
                continue;
            }

            // nf and ns switch fill and line off; they draw nothing.
            string command = letter == 'n' && i + 1 < path.Length ? path.Substring(i, 2) : letter.ToString();
            i += command.Length;
            int start = i;
            while (i < path.Length && !char.IsAsciiLetter(path[i]))
            {
                i++;
            }

            numbers.Clear();
            ReadOnlySpan<char> data = path.AsSpan(start, i - start).Trim();
            if (!data.IsEmpty)
            {
                foreach (string part in data.ToString().Split(','))
                {
                    foreach (string item in part.Split(' ', StringSplitOptions.RemoveEmptyEntries).DefaultIfEmpty("0"))
                    {
                        if (!VmlValues.TryReadNumber(item, out double number) || Math.Abs(number) > int.MaxValue)
                        {
                            return null;
                        }

                        numbers.Add(number);
                    }
                }
            }

            commands += 1 + (numbers.Count / 2);
            if (commands > MaxPoints)
            {
                return null;
            }

            switch (command)
            {
                case "m" or "t" or "l" or "r" when numbers.Count >= 2 && numbers.Count % 2 == 0:
                    bool relative = command is "t" or "r";
                    for (int k = 0; k < numbers.Count; k += 2)
                    {
                        x = relative ? x + numbers[k] : numbers[k] - originX;
                        y = relative ? y + numbers[k + 1] : numbers[k + 1] - originY;
                        if (command is "m" or "t" && k == 0)
                        {
                            _ = builder.MoveTo(At(x), At(y));
                            hasPoint = true;
                        }
                        else if (hasPoint)
                        {
                            _ = builder.LineTo(At(x), At(y));
                        }
                        else
                        {
                            return null;
                        }
                    }

                    break;
                case "c" or "v" when hasPoint && numbers.Count >= 6 && numbers.Count % 6 == 0:
                    for (int k = 0; k < numbers.Count; k += 6)
                    {
                        (double baseX, double baseY) = command == "v" ? (x, y) : (-originX, -originY);
                        x = baseX + numbers[k + 4];
                        y = baseY + numbers[k + 5];
                        _ = builder.CubicBezierTo(At(baseX + numbers[k]), At(baseY + numbers[k + 1]), At(baseX + numbers[k + 2]), At(baseY + numbers[k + 3]), At(x), At(y));
                    }

                    break;
                case "x" when hasPoint:
                    _ = builder.Close();
                    break;
                case "e" or "nf" or "ns":
                    break;
                default:
                    return null;
            }
        }

        return hasPoint ? builder.Build() : null;

        static Length At(double value)
        {
            return new Length((long)Math.Round(Math.Clamp(value, -int.MaxValue, int.MaxValue)));
        }
    }

    private static (double X, double Y) ReadPair(string? text, double x, double y)
    {
        string[] parts = (text ?? string.Empty).Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && VmlValues.TryReadNumber(parts[0], out double first) && VmlValues.TryReadNumber(parts[1], out double second) ? (first, second) : (x, y);
    }

    private static void ApplyTransform(Shape shape, Dictionary<string, string> style)
    {
        Angle? rotation = style.TryGetValue("rotation", out string? text) && VmlValues.TryReadNumber(text, out double degrees) ? Angle.FromDegrees(degrees % 360).Normalize() : null;
        string flip = style.GetValueOrDefault("flip", string.Empty);
        bool? horizontal = flip.Contains('x', StringComparison.OrdinalIgnoreCase) ? true : null;
        bool? vertical = flip.Contains('y', StringComparison.OrdinalIgnoreCase) ? true : null;
        if (rotation is not null || horizontal is not null || vertical is not null)
        {
            shape.Transform = new DeclaredTransform(null, null, rotation, horizontal, vertical);
        }
    }

    private static void Paint(VmlElement element, ShapeFormat format)
    {
        format.Fill = IsOff(element.Get("filled")) ? Fill.None : Fill.Solid(ReadColor(element.Get("fillcolor"), "FFFFFF"));
        format.Line = ReadLine(element) ?? new LineProperties { Fill = Fill.None };
    }

    private static LineProperties? ReadLine(VmlElement element)
    {
        if (IsOff(element.Get("stroked")))
        {
            return null;
        }

        double width = VmlValues.TryReadLength(element.Get("strokeweight"), 1, out double emu) ? emu : DefaultStrokeEmu;
        return LineProperties.Solid(ReadColor(element.Get("strokecolor"), "000000"), new Length((long)Math.Clamp(width, 0, LineProperties.MaxWidth.Emu)));
    }

    private static bool IsOff(string? value)
    {
        return value is "f" or "false";
    }

    // A color is #rrggbb, #rgb or a name, and may be followed by a palette index in brackets.
    private static ColorSpec ReadColor(string? text, string fallback)
    {
        string value = (text ?? string.Empty).Trim().Split(' ')[0];
        if (value.StartsWith('#'))
        {
            value = value[1..];
            if (value.Length == 3)
            {
                value = string.Concat(value.Select(static digit => new string(digit, 2)));
            }
        }
        else
        {
            value = s_colors.GetValueOrDefault(value, fallback);
        }

        return ColorSpec.FromHex(value.Length == 6 && value.All(char.IsAsciiHexDigit) ? value : fallback);
    }

    // The text box holds HTML-like elements: div and p are paragraphs, br breaks one, b and i make runs.
    private void AddText(VmlElement element, AutoShape shape)
    {
        VmlElement? box = element.Children.FirstOrDefault(static child => child is { Name: "textbox", IsOffice: false });
        if (box is null || shape.TextBody is not { } body)
        {
            return;
        }

        var paragraphs = new List<(TextAlignment? Alignment, List<(string Text, bool Bold, bool Italic)> Runs)>();
        var pending = new Stack<(VmlElement? Element, bool Bold, bool Italic, TextAlignment? Alignment)>();
        Push(box, false, false, null);
        bool isOpen = false;
        while (pending.TryPop(out (VmlElement? Element, bool Bold, bool Italic, TextAlignment? Alignment) next))
        {
            if (next.Element is not { } node)
            {
                isOpen = false;
                continue;
            }

            if (node.Name.Length == 0)
            {
                string text = Collapse(node.Text);
                if (text.Length == 0 || (!isOpen && string.IsNullOrWhiteSpace(text)) || (!isOpen && !Open(next.Alignment)))
                {
                    continue;
                }

                paragraphs[^1].Runs.Add((text, next.Bold, next.Italic));
                continue;
            }

            TextAlignment? alignment = next.Alignment;
            if (node.Name is "div" or "p")
            {
                alignment = VmlValues.ReadStyle(node.Get("style")).GetValueOrDefault("text-align") switch
                {
                    "center" => TextAlignment.Center,
                    "right" => TextAlignment.Right,
                    "left" => TextAlignment.Left,
                    "justify" => TextAlignment.Justify,
                    _ => alignment,
                };
                isOpen = false;

                // The end of the paragraph.
                pending.Push((null, false, false, null));
                _ = Open(alignment);
            }
            else if (node.Name == "br")
            {
                if (isOpen)
                {
                    isOpen = false;
                }
                else
                {
                    _ = Open(alignment);
                    isOpen = false;
                }

                continue;
            }

            Push(node, next.Bold || node.Name is "b" or "strong", next.Italic || node.Name is "i" or "em", alignment);
        }

        for (int i = 0; i < paragraphs.Count; i++)
        {
            Paragraph paragraph = i == 0 && body.Paragraphs.Count > 0 ? body.Paragraphs[0] : body.AddParagraph();
            if (paragraphs[i].Alignment is { } align)
            {
                paragraph.Properties.Alignment = align;
            }

            foreach ((string text, bool bold, bool italic) in paragraphs[i].Runs)
            {
                Run run = paragraph.AppendRun(text);
                if (bold)
                {
                    run.Properties.Bold = true;
                }

                if (italic)
                {
                    run.Properties.Italic = true;
                }
            }
        }

        void Push(VmlElement parent, bool bold, bool italic, TextAlignment? alignment)
        {
            for (int i = parent.Children.Count - 1; i >= 0; i--)
            {
                pending.Push((parent.Children[i], bold, italic, alignment));
            }
        }

        bool Open(TextAlignment? alignment)
        {
            if (paragraphs.Count >= MaxParagraphs)
            {
                IsIncomplete = true;
                return false;
            }

            paragraphs.Add((alignment, []));
            isOpen = true;
            return true;
        }
    }

    // White space collapses as in HTML.
    private static string Collapse(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is ' ' or '\t' or '\r' or '\n')
            {
                if (result.Length == 0 || result[^1] != ' ')
                {
                    _ = result.Append(' ');
                }
            }
            else if (c >= ' ')
            {
                _ = result.Append(c);
            }
        }

        return result.ToString().Trim() is { Length: > 0 } ? result.ToString() : string.Empty;
    }

    // The coordinate space of a group: coordorigin and coordsize mapped onto its frame.
    private readonly record struct Space(double OriginX, double OriginY, double ScaleX, double ScaleY, double Left, double Top)
    {
        public static Space Of(VmlElement group, Rect2D frame)
        {
            (double x, double y) = ReadPair(group.Get("coordorigin"), 0, 0);
            (double width, double height) = ReadPair(group.Get("coordsize"), 1000, 1000);
            return new Space(x, y, width > 0 ? frame.Width.Emu / width : 0, height > 0 ? frame.Height.Emu / height : 0, frame.X.Emu, frame.Y.Emu);
        }

        public bool TryMap(Dictionary<string, string> style, out Rect2D bounds)
        {
            bounds = default;
            if (!Number("left", "margin-left", out double x) || !Number("top", "margin-top", out double y) || !Number("width", null, out double width) || !Number("height", null, out double height)
                || width < 0 || height < 0)
            {
                return false;
            }

            bounds = new Rect2D(new Point2D(VmlValues.ToLength(X(x)), VmlValues.ToLength(Y(y))), new Size2D(VmlValues.ToLength(width * ScaleX), VmlValues.ToLength(height * ScaleY)));
            return true;

            bool Number(string name, string? other, out double value)
            {
                string? text = style.GetValueOrDefault(name) ?? (other is null ? null : style.GetValueOrDefault(other));
                return VmlValues.TryReadNumber(text ?? string.Empty, out value);
            }
        }

        public bool TryMapPoint(string? pair, out Point2D point)
        {
            point = default;
            (double x, double y) = ReadPair(pair, double.NaN, double.NaN);
            if (double.IsNaN(x))
            {
                return false;
            }

            point = new Point2D(VmlValues.ToLength(X(x)), VmlValues.ToLength(Y(y)));
            return true;
        }

        private double X(double x)
        {
            return Left + ((x - OriginX) * ScaleX);
        }

        private double Y(double y)
        {
            return Top + ((y - OriginY) * ScaleY);
        }
    }
}
