// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Objects;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>A binary glTF 2.0 model (spec 15 section 6.12): the container validator and the reader of its scene description.</summary>
internal sealed class GlbTarget : IFuzzTarget
{
    public string Name => "glb";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Model("{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0,\"translation\":[1,2,3],\"children\":[]}],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}],\"accessors\":[{\"min\":[-1,-1,-1],\"max\":[1,1,1]}],\"animations\":[{\"name\":\"a\"}]}"),
    ];

    public IReadOnlyList<string> Dictionary { get; } = ["glTF", "JSON", "\"nodes\"", "\"children\"", "\"meshes\"", "\"accessors\"", "\"matrix\"", "[0]", "1e308", "-1"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        Model3DInfo info = Model3DInfoReader.Read(stream, out GlbValidationResult validation);
        return new FuzzRunResult(validation.IsValid ? 1 : 0, validation.IsValid ? TextInput.Ok : "invalid", info.ToString() ?? string.Empty);
    }

    private static byte[] Model(string json)
    {
        byte[] chunk = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        byte[] model = new byte[20 + chunk.Length];
        "glTF"u8.CopyTo(model);
        BinaryPrimitives.WriteUInt32LittleEndian(model.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(model.AsSpan(8), (uint)model.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(model.AsSpan(12), (uint)chunk.Length);
        "JSON"u8.CopyTo(model.AsSpan(16));
        chunk.CopyTo(model.AsSpan(20));
        return model;
    }
}
