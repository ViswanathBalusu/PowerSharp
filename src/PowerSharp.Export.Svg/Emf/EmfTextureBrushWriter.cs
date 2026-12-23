// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Numerics;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>What a texture brush shows outside of its image ([MS-EMFPLUS] section 2.1.1.33).</summary>
internal enum EmfWrapMode : uint
{
    Tile = 0,
    TileFlipX = 1,
    TileFlipY = 2,
    TileFlipXY = 3,
    Clamp = 4,
}

/// <summary>Makes EMF+ brushes of images: tiled images and patterns, and paints that no brush has, as a picture of the painted area (spec 29 FR-SVG-124).</summary>
internal static class EmfTextureBrushWriter
{
    /// <summary>Gets whether a brush object is a texture brush.</summary>
    public static bool IsTexture(ReadOnlySpan<byte> brush)
    {
        const uint Texture = 2;
        return BinaryPrimitives.ReadUInt32LittleEndian(brush[4..]) == Texture;
    }

    /// <summary>Makes a texture brush ([MS-EMFPLUS] section 2.2.2.45).</summary>
    /// <param name="image">The image object.</param>
    /// <param name="width">The width of the image in pixels.</param>
    /// <param name="height">The height of the image in pixels.</param>
    /// <param name="placement">The matrix from the unit square to the place of the image in the space of the command.</param>
    /// <param name="wrap">What is painted outside of it.</param>
    /// <returns>The object.</returns>
    public static byte[] Create(ReadOnlySpan<byte> image, int width, int height, Matrix3x2 placement, EmfWrapMode wrap)
    {
        const uint HasTransform = 0x2;
        var data = new EmfBuffer(image.Length + 40);
        data.U32(EmfPlusCommentWriter.Version);
        data.U32(2);
        data.U32(HasTransform);
        data.U32((uint)wrap);

        // A pixel of the image is a unit of the brush.
        data.Matrix(new Matrix3x2(placement.M11 / width, placement.M12 / width, placement.M21 / height, placement.M22 / height, placement.M31, placement.M32));
        data.Bytes(image);
        return data.Written.ToArray();
    }
}
