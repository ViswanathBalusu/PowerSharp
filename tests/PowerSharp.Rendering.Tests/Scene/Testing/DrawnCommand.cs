// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>A command that draws something, with where it is drawn: what the analytic assertions of the suites compare with the specification.</summary>
/// <param name="Opcode">The kind of the command.</param>
/// <param name="ToPage">The matrix from the space of the command to the page.</param>
/// <param name="Element">The ref of the innermost element around it, or <see langword="null"/> outside of all.</param>
/// <param name="Path">The path of a fill or a stroke, in the space of the command.</param>
/// <param name="Paint">The paint of a fill, a stroke or the glyphs.</param>
/// <param name="Stroke">The style of a stroke.</param>
/// <param name="Run">The glyphs.</param>
/// <param name="Clips">The bounds on the page of the clip paths around the command, the outermost first.</param>
internal sealed record DrawnCommand(
    Opcode Opcode,
    Matrix3x2 ToPage,
    string? Element,
    Graphics.Paths.Path? Path,
    Paint? Paint,
    StrokeStyle? Stroke,
    GlyphRun? Run,
    IReadOnlyList<RectangleF> Clips)
{
    /// <summary>Gets the picture that is drawn or that is the paint.</summary>
    public ImageResource? Image { get; init; }

    /// <summary>Gets the points of the path on the page, or the corners of an image from its top left one clockwise.</summary>
    public Vector2[] Points
    {
        get
        {
            Vector2[] local = Path is { } path ? path.Points.ToArray() : [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
            return [.. local.Select(point => Vector2.Transform(point, ToPage))];
        }
    }

    /// <summary>Gets the box on the page around <see cref="Points"/>, which for curves includes their control points.</summary>
    public RectangleF Bounds => BoundsOf(Points);

    /// <summary>Gets the place on the page where the first glyph of a run stands on the baseline.</summary>
    public Vector2 Origin => Vector2.Transform(new Vector2(Run!.Origin.X, Run.Origin.Y), ToPage);

    /// <summary>Gets the color of a solid paint as RRGGBB.</summary>
    public string Color => Paint is SolidPaint { Color: ColorF color }
        ? string.Concat(new[] { color.R, color.G, color.B }.Select(static part => ((int)MathF.Round(part * 255)).ToString("X2", System.Globalization.CultureInfo.InvariantCulture)))
        : Paint?.GetType().Name ?? "(none)";

    /// <summary>Gets the place on the page of a point of the paint, for example of an end of a gradient.</summary>
    /// <param name="point">The point, in the space of the paint.</param>
    /// <param name="paint">The matrix of the paint.</param>
    public Vector2 PaintToPage(PointF point, Matrix3x2 paint)
    {
        return Vector2.Transform(new Vector2(point.X, point.Y), paint * ToPage);
    }

    /// <summary>Gets the drawing commands of a page in their order; the lists that it draws are replaced by their contents.</summary>
    public static IReadOnlyList<DrawnCommand> Of(ScenePage page)
    {
        var found = new List<DrawnCommand>();
        Visit(page.DisplayList, page.DisplayList.Commands, page.DisplayList.Payloads, Matrix3x2.Identity, null, [], found);
        return found;
    }

    private static void Visit(DisplayList list, ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 matrix, string? element, RectangleF[] clips, List<DrawnCommand> found)
    {
        var matrices = new Stack<Matrix3x2>();
        var elements = new Stack<string?>();
        var allClips = new Stack<RectangleF[]>();
        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    matrices.Push(matrix);
                    matrix = command.AsPushTransform(payloads).Transform * matrix;
                    break;
                case Opcode.PopTransform:
                    matrix = matrices.Pop();
                    break;
                case Opcode.BeginElement:
                    elements.Push(element);
                    element = command.AsBeginElement(payloads).ElementRef;
                    break;
                case Opcode.EndElement:
                    element = elements.Pop();
                    break;
                case Opcode.PushClip:
                    allClips.Push(clips);
                    clips = [.. clips, BoundsOf([.. list.Resources.Paths[command.AsPushClip().Path].Points.ToArray().Select(point => Vector2.Transform(point, matrix))])];
                    break;
                case Opcode.PushClipGlyphs:
                    allClips.Push(clips);
                    break;
                case Opcode.PopClip:
                    clips = allClips.Pop();
                    break;
                case Opcode.FillPath:
                    FillPathView fill = command.AsFillPath();
                    Paint fillPaint = list.Resources.Paints[fill.Paint];
                    found.Add(new DrawnCommand(command.Opcode, matrix, element, list.Resources.Paths[fill.Path], fillPaint, null, null, clips) { Image = fillPaint is ImagePaint tiles ? list.Resources.Images[tiles.Image] as ImageResource : null });
                    break;
                case Opcode.StrokePath:
                    StrokePathView stroke = command.AsStrokePath();
                    found.Add(new DrawnCommand(command.Opcode, matrix, element, list.Resources.Paths[stroke.Path], list.Resources.Paints[stroke.Paint], list.Resources.Strokes[stroke.Stroke], null, clips));
                    break;
                case Opcode.DrawImage:
                    DrawImageView image = command.AsDrawImage(payloads);
                    found.Add(new DrawnCommand(command.Opcode, image.Transform * matrix, element, null, null, null, null, clips) { Image = list.Resources.Images[image.Image] as ImageResource });
                    break;
                case Opcode.DrawGlyphRun:
                    DrawGlyphRunView text = command.AsDrawGlyphRun(payloads);
                    Paint? paint = text.FillPaint is { } id ? list.Resources.Paints[id] : null;
                    found.Add(new DrawnCommand(command.Opcode, matrix, element, null, paint, null, (GlyphRun)list.Resources.GlyphRuns[text.GlyphRun], clips));
                    break;
                case Opcode.DrawList:
                    DrawListView view = command.AsDrawList(payloads);
                    SubList drawn = list.Resources.SubLists[view.SubList];
                    Visit(list, drawn.Commands, drawn.Payloads, view.Transform * matrix, element, clips, found);
                    break;
                default:
                    break;
            }
        }
    }

    private static RectangleF BoundsOf(Vector2[] points)
    {
        return RectangleF.FromEdges(points.Min(static p => p.X), points.Min(static p => p.Y), points.Max(static p => p.X), points.Max(static p => p.Y));
    }
}
