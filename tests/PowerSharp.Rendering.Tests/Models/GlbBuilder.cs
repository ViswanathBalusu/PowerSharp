// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.Rendering.Tests.Models;

/// <summary>Writes small binary glTF models for tests.</summary>
internal static class GlbBuilder
{
    /// <summary>Writes a container around a description and binary data.</summary>
    public static byte[] Container(string json, byte[] binary)
    {
        byte[] text = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        byte[] data = [.. binary, .. new byte[(4 - (binary.Length % 4)) % 4]];
        return
        [
            .. "glTF"u8, .. BitConverter.GetBytes(2), .. BitConverter.GetBytes(12 + 8 + text.Length + 8 + data.Length),
            .. BitConverter.GetBytes(text.Length), .. "JSON"u8, .. text, .. BitConverter.GetBytes(data.Length), .. "BIN\0"u8, .. data,
        ];
    }

    /// <summary>Writes a scene of one mesh: positions as floats and, after them, indices of two bytes.</summary>
    /// <param name="positions">Three numbers for a vertex.</param>
    /// <param name="indices">The vertices of the triangles, or nothing to use them in their order.</param>
    /// <param name="nodes">The nodes; the first one is in the scene.</param>
    /// <param name="material">The members of the material.</param>
    /// <param name="primitive">More members of the primitive.</param>
    /// <param name="more">More members of the model.</param>
    /// <param name="accessor">More members of the accessor of the positions.</param>
    public static byte[] Mesh(float[] positions, ushort[] indices, string nodes = "{\"mesh\":0}", string material = "", string primitive = "", string more = "", string accessor = "")
    {
        byte[] places = [.. positions.SelectMany(BitConverter.GetBytes)];
        byte[] order = [.. indices.SelectMany(BitConverter.GetBytes)];
        string json = string.Create(
            CultureInfo.InvariantCulture,
            $"{{\"asset\":{{\"version\":\"2.0\"}},\"scenes\":[{{\"nodes\":[0]}}],\"nodes\":[{nodes}],\"materials\":[{{{material}}}],\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":0}}{(indices.Length > 0 ? ",\"indices\":1" : string.Empty)},\"material\":0{primitive}}}]}}],\"accessors\":[{{\"bufferView\":0,\"componentType\":5126,\"count\":{positions.Length / 3},\"type\":\"VEC3\",\"min\":{Bound(positions, Enumerable.Min)},\"max\":{Bound(positions, Enumerable.Max)}{accessor}}},{{\"bufferView\":1,\"componentType\":5123,\"count\":{indices.Length},\"type\":\"SCALAR\"}}],\"bufferViews\":[{{\"buffer\":0,\"byteLength\":{places.Length}}},{{\"buffer\":0,\"byteOffset\":{places.Length},\"byteLength\":{order.Length}}}],\"buffers\":[{{\"byteLength\":{places.Length + order.Length}}}]{more}}}");
        return Container(json, [.. places, .. order]);
    }

    /// <summary>Writes a cube with sides of one, whose triangles go around counterclockwise seen from outside.</summary>
    public static byte[] Cube(string nodes = "{\"mesh\":0}", string color = "0.2,0.4,0.8", string more = "", string texture = "")
    {
        const float H = 0.5f;
        float[] corners = [-H, -H, -H, H, -H, -H, H, H, -H, -H, H, -H, -H, -H, H, H, -H, H, H, H, H, -H, H, H];
        ushort[] sides = [4, 5, 6, 4, 6, 7, 1, 0, 3, 1, 3, 2, 0, 4, 7, 0, 7, 3, 5, 1, 2, 5, 2, 6, 7, 6, 2, 7, 2, 3, 0, 1, 5, 0, 5, 4];
        return Mesh(corners, sides, nodes, "\"pbrMetallicRoughness\":{\"baseColorFactor\":[" + color + ",1]" + texture + "}", more: more);
    }

    private static string Bound(float[] positions, Func<IEnumerable<float>, float> choose)
    {
        return "[" + string.Join(',', Enumerable.Range(0, 3).Select(axis => choose(positions.Where((_, i) => i % 3 == axis)).ToString("R", CultureInfo.InvariantCulture))) + "]";
    }

    /// <summary>Overwrites four bytes.</summary>
    public static byte[] Patch(byte[] data, int offset, uint value)
    {
        byte[] copy = [.. data];
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(offset), value);
        return copy;
    }
}
