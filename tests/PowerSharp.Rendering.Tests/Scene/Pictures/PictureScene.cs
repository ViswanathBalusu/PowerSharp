// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>What the tests of pictures share.</summary>
internal static class PictureScene
{
    /// <summary>Adds the header of a PNG file, from which the scene takes the size and the resolution.</summary>
    /// <param name="scene">The deck.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="pixelsPerMeter">The resolution of the file, or 0 for none, which counts as 96 DPI.</param>
    public static ImageReference AddImage(TestSceneEnvironment scene, int width = 100, int height = 100, int pixelsPerMeter = 0)
    {
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 6;
        byte[] resolution = new byte[9];
        BinaryPrimitives.WriteInt32BigEndian(resolution, pixelsPerMeter);
        BinaryPrimitives.WriteInt32BigEndian(resolution.AsSpan(4), pixelsPerMeter);
        resolution[8] = 1;
        byte[] png =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            .. Chunk("IHDR"u8, header),
            .. pixelsPerMeter > 0 ? Chunk("pHYs"u8, resolution) : [],
            .. Chunk("IEND"u8, []),
        ];
        return scene.Presentation.Images.Add(png).Reference;
    }

    public static PictureFrame AddPicture(TestSceneEnvironment scene, PictureFill fill, double x = 20, double y = 30, double width = 200, double height = 100)
    {
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", x, y, width, height);
        var picture = new PictureFrame { Transform = box.Transform, Fill = fill };
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        _ = shapes.Remove(box);
        shapes.Add(picture);
        return picture;
    }

    public static RelativeRect Percent(int left, int top, int right, int bottom)
    {
        return new RelativeRect(new Ratio(left * 1000), new Ratio(top * 1000), new Ratio(right * 1000), new Ratio(bottom * 1000));
    }

    /// <summary>Gets the matrix from the unit square to the page of the only image draw.</summary>
    public static Matrix3x2 ImageToPage(ScenePage page)
    {
        Command[] commands = page.DisplayList.Commands.ToArray();
        int draw = Array.FindIndex(commands, static command => command.Opcode == Opcode.DrawImage);
        Matrix3x2 matrix = commands[draw].AsDrawImage(page.DisplayList.Payloads).Transform;
        Command push = commands[..draw].Last(static command => command.Opcode == Opcode.PushTransform);
        return matrix * push.AsPushTransform(page.DisplayList.Payloads).Transform;
    }

    public static string Order(ScenePage page)
    {
        return string.Join(' ', page.DisplayList.Commands.ToArray().Select(static command => command.Opcode)
            .Where(static opcode => opcode is not (Opcode.BeginElement or Opcode.EndElement or Opcode.PushTransform or Opcode.PopTransform or Opcode.BeginTag or Opcode.EndTag)));
    }

    private static byte[] Chunk(ReadOnlySpan<byte> type, byte[] data)
    {
        byte[] chunk = new byte[data.Length + 12];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        type.CopyTo(chunk.AsSpan(4));
        data.CopyTo(chunk, 8);
        return chunk;
    }
}
