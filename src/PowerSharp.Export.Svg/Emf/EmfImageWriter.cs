// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Images;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>Draws pictures (spec 29 FR-SVG-126, SR-SVG-043).</summary>
internal static class EmfImageWriter
{
    /// <summary>Makes an EMF+ image object of a PNG or JPEG file ([MS-EMFPLUS] sections 2.2.1.4 and 2.2.2.2).</summary>
    public static byte[] ToObject(ReadOnlySpan<byte> file)
    {
        const uint Bitmap = 1;
        const uint Compressed = 1;
        var data = new EmfBuffer(file.Length + 32);
        data.U32(EmfPlusCommentWriter.Version);
        data.U32(Bitmap);

        // The size, the stride and the format of the pixels are in the file.
        for (int i = 0; i < 4; i++)
        {
            data.U32(0);
        }

        data.U32(Compressed);
        data.Bytes(file);
        data.Align();
        return data.Written.ToArray();
    }

    /// <summary>Gets the EMF+ interpolation mode of an image ([MS-EMFPLUS] section 2.1.1.16; FR-SVG-132).</summary>
    public static byte Mode(ImageInterpolation interpolation)
    {
        return interpolation switch { ImageInterpolation.Nearest => 5, ImageInterpolation.Bilinear => 3, _ => 7 };
    }

    /// <summary>Draws an image in the EMF+ records.</summary>
    /// <param name="canvas">The canvas.</param>
    /// <param name="image">The image object.</param>
    /// <param name="width">Its width in pixels.</param>
    /// <param name="height">Its height in pixels.</param>
    /// <param name="placement">The matrix from the unit square to the destination in the current space.</param>
    /// <param name="interpolation">The interpolation.</param>
    public static void DrawPlus(EmfCanvas canvas, ReadOnlySpan<byte> image, int width, int height, Matrix3x2 placement, ImageInterpolation interpolation)
    {
        const uint UnitPixel = 2;
        canvas.State.SetInterpolation(Mode(interpolation));
        canvas.State.SetPixelOffset(half: true);
        ushort attributes = canvas.Use(EmfPlusObjectType.ImageAttributes, s_attributes);
        ushort index = canvas.Use(EmfPlusObjectType.Image, image);
        EmfBuffer data = canvas.Plus!.Begin(EmfPlusRecordType.DrawImagePoints, index);
        data.U32(attributes);
        data.U32(UnitPixel);
        data.F32(0f);
        data.F32(0f);
        data.F32(width);
        data.F32(height);

        // The upper left, upper right and lower left corners.
        data.U32(3);
        data.Point(new Vector2(placement.M31, placement.M32));
        data.Point(new Vector2(placement.M31 + placement.M11, placement.M32 + placement.M12));
        data.Point(new Vector2(placement.M31 + placement.M21, placement.M32 + placement.M22));
        canvas.Plus.End();
    }

    /// <summary>Draws a picture in the GDI records, under a matrix that takes its pixels to the destination.</summary>
    public static void DrawGdi(EmfCanvas canvas, EmfPicture picture, Matrix3x2 placement)
    {
        uint fillMode = canvas.State.FillMode;
        canvas.State.BeginGdi();
        DrawBits(canvas, picture, placement);
        canvas.State.EndGdi(fillMode);
    }

    /// <summary>Does what <see cref="DrawGdi"/> does in a state that the caller saved.</summary>
    public static void DrawBits(EmfCanvas canvas, EmfPicture picture, Matrix3x2 placement)
    {
        const int InfoBytes = 40;
        canvas.State.ModifyWorld(EmfStateWriter.Scaled(
            new Matrix3x2(placement.M11 / picture.Width, placement.M12 / picture.Width, placement.M21 / picture.Height, placement.M22 / picture.Height, placement.M31, placement.M32),
            1,
            canvas.State.Units));
        EmfRecordWriter records = canvas.Records;
        EmfBuffer data = records.Begin(picture.IsOpaque ? EmfRecordType.StretchDibits : EmfRecordType.AlphaBlend);
        records.EmptyBounds();
        data.I32(0);
        data.I32(0);
        if (picture.IsOpaque)
        {
            const uint SourceCopy = 0x00CC0020;
            const int HeaderBytes = 80;
            data.I32(0);
            data.I32(0);
            data.I32(picture.Width);
            data.I32(picture.Height);
            data.U32(HeaderBytes);
            data.U32(InfoBytes);
            data.U32(HeaderBytes + InfoBytes);
            data.U32((uint)picture.BitsLength);
            data.U32(0);
            data.U32(SourceCopy);
            data.I32(picture.Width);
            data.I32(picture.Height);
        }
        else
        {
            const int HeaderBytes = 108;
            data.I32(picture.Width);
            data.I32(picture.Height);

            // Source over, the constant alpha 1 and the alpha of the pixels, which the colors are multiplied by.
            data.U8(0);
            data.U8(0);
            data.U8(byte.MaxValue);
            data.U8(1);
            data.I32(0);
            data.I32(0);
            data.Matrix(Matrix3x2.Identity);
            data.U32(0x00FFFFFF);
            data.U32(0);
            data.U32(HeaderBytes);
            data.U32(InfoBytes);
            data.U32(HeaderBytes + InfoBytes);
            data.U32((uint)picture.BitsLength);
            data.I32(picture.Width);
            data.I32(picture.Height);
        }

        picture.WriteInfo(data);
        picture.WriteBits(data);
        records.End();
    }

    // The pixels at the edges are blended with their mirror images and not with nothing, so that a picture is opaque up to its edges.
    private static byte[] CreateAttributes()
    {
        var data = new EmfBuffer();
        data.U32(EmfPlusCommentWriter.Version);
        data.U32(0);
        data.U32((uint)EmfWrapMode.TileFlipXY);
        data.U32(0);
        data.U32(0);
        data.U32(0);
        return data.Written.ToArray();
    }

    private static readonly byte[] s_attributes = CreateAttributes();
}
