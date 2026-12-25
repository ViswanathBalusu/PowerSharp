// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering.Models;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The meshes of a binary glTF 2.0 model (spec 15 FR-MED-207): <c>GltfMeshLoader</c> reads the triangles that the description points to, and <c>MeshRasterizer</c> draws them. The first byte chooses the
/// turn of the model.
/// </summary>
internal sealed class GltfMeshTarget : IFuzzTarget
{
    private const int Size = 24;

    private static readonly GltfMeshLimits s_limits = new(MaxVertices: 50_000, MaxTriangles: 20_000);

    private static readonly MeshLight[] s_lights =
    [
        new(new Model3DLight(Model3DLightKind.Ambient, true, null, 0.5), 1, 1, 1),
        new(new Model3DLight(Model3DLightKind.Point, true, null, 9, new Point3D(new Length(36_000_000), new Length(72_000_000), new Length(36_000_000))), 1, 0.7, 0.5),
    ];

    public string Name => "gltf-mesh";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed(4, "\"scale\":[2,1,-1]"),
        Seed(5, "\"matrix\":[1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1]"),
        Seed(6, "\"rotation\":[0,0,0.7071,0.7071]"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\"byteOffset\"", "\"byteStride\"", "\"byteLength\"", "\"count\"", "\"mode\"", "\"NORMAL\"", "\"indices\"", "\"skin\"", "\"sparse\"", "\"normalized\":true", "\"doubleSided\":true",
        "5120", "5121", "5122", "5123", "5125", "5126", "4294967295", "\"KHR_mesh_quantization\"",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.IsEmpty)
        {
            return new FuzzRunResult(0, "empty", string.Empty);
        }

        using var stream = new MemoryStream(input[1..].ToArray(), writable: false);
        if (GltfMeshLoader.Load(stream, out GltfMeshError error, s_limits) is not { } scene)
        {
            return new FuzzRunResult(0, error.ToString(), string.Empty);
        }

        var view = new Model3DView(
            new Point3D(default, default, new Length(108_000_000)), new Vector3D(default, new Length(1), default), default, (input[0] & 1) == 0 ? Angle.FromDegrees(45) : null,
            new Rotation3D(Angle.FromDegrees(input[0]), Angle.FromDegrees(input[0] * 2), default), Scale3D.Identity, default, default, 1);
        using RasterImage? image = MeshRasterizer.Render(scene, view, s_lights, Size, Size, Size);
        var pixels = new StringBuilder();
        for (int y = 0; image is not null && y < Size; y++)
        {
            _ = pixels.Append(Convert.ToHexString(image.GetRowSpan(y)));
        }

        return new FuzzRunResult(scene.Instances.Count, image is null ? "nothing" : TextInput.Ok, pixels.ToString());
    }

    // A tetrahedron with normals and indices, once in each way to list triangles.
    private static byte[] Seed(int mode, string transform)
    {
        float[] numbers = [0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 0, 1, 0, 0, 0, 1];
        byte[] order = [0, 2, 1, 0, 1, 3, 0, 3, 2, 1, 2, 3];
        byte[] binary = [.. numbers.SelectMany(BitConverter.GetBytes), .. order];
        string json = "{\"asset\":{\"version\":\"2.0\"},\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{" + transform + ",\"children\":[1]},{\"mesh\":0}],"
            + "\"materials\":[{\"pbrMetallicRoughness\":{\"baseColorFactor\":[1,0.5,0,1]},\"alphaMode\":\"MASK\",\"alphaCutoff\":0.5}],"
            + "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0,\"NORMAL\":1},\"indices\":2,\"material\":0,\"mode\":" + mode + "}]}],"
            + "\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":4,\"type\":\"VEC3\"},{\"bufferView\":0,\"byteOffset\":48,\"componentType\":5126,\"count\":4,\"type\":\"VEC3\"},"
            + "{\"bufferView\":1,\"componentType\":5121,\"count\":12,\"type\":\"SCALAR\"}],"
            + "\"bufferViews\":[{\"buffer\":0,\"byteLength\":96},{\"buffer\":0,\"byteOffset\":96,\"byteLength\":12}],\"buffers\":[{\"byteLength\":108}]}";
        byte[] text = Encoding.ASCII.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        return
        [
            20, .. "glTF"u8, .. BitConverter.GetBytes(2), .. BitConverter.GetBytes(28 + text.Length + binary.Length),
            .. BitConverter.GetBytes(text.Length), .. "JSON"u8, .. text, .. BitConverter.GetBytes(binary.Length), .. "BIN\0"u8, .. binary,
        ];
    }
}
