// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Objects;
using PowerSharp.Objects.Forms;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The binary part of an ActiveX control (spec 15 section 6.8): the property blocks of the Forms controls. The first byte of the input selects
/// the class, the rest is the content of the part. The XML part of a control is read by the PPTX reader, which has its own target.
/// </summary>
internal sealed class ActiveXTarget : IFuzzTarget
{
    // Command button, text box, check box, label, scroll bar, spin button and image.
    private static readonly Guid[] s_classes =
    [
        new("d7053240-ce69-11cd-a777-00dd01143c57"), new("8bd21d10-ec42-11ce-9e0d-00aa006002f3"), new("8bd21d40-ec42-11ce-9e0d-00aa006002f3"),
        new("978c9e23-d4b0-11ce-bf2d-00aa003f40d0"), new("dfd181e0-5e2f-11ce-a449-00aa004a803d"), new("79176fb0-b7f2-11ce-97ef-00aa006d2776"),
        new("4c599241-6926-101b-9992-00000b65c6f9"),
    ];

    public string Name => "activex";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [Seed(0, 0x08), Seed(1, 0x01), Seed(4, 0x04)];

    public IReadOnlyList<string> Dictionary { get; } = ["\x02\x00", "\x00\x02"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.IsEmpty)
        {
            return new FuzzRunResult(0, "empty", "-");
        }

        Guid classId = s_classes[input[0] % s_classes.Length];
        int count = 0;
        foreach (ActiveXPersistence persistence in (ActiveXPersistence[])[ActiveXPersistence.StreamInit, ActiveXPersistence.Storage])
        {
            using var stream = new MemoryStream(input[1..].ToArray(), writable: false);
            System.Collections.Immutable.ImmutableArray<ActiveXProperty> properties = FormsControlDecoder.Decode(classId, persistence, stream);
            count += properties.IsDefault ? 0 : properties.Length;
        }

        return new FuzzRunResult(count, count > 0 ? TextInput.Ok : "none", count.ToString(CultureInfo.InvariantCulture));
    }

    // A version 2.0 control with one property mask.
    private static byte[] Seed(byte classIndex, uint mask)
    {
        byte[] seed = new byte[29];
        seed[0] = classIndex;
        seed[2] = 2;
        BinaryPrimitives.WriteUInt16LittleEndian(seed.AsSpan(3), 24);
        BinaryPrimitives.WriteUInt32LittleEndian(seed.AsSpan(5), mask);
        return seed;
    }
}
