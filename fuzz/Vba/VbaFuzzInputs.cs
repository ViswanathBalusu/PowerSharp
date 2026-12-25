// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba.Compression;

namespace PowerSharp.Fuzz.Vba;

/// <summary>
/// Turns the inputs of the VBA targets into streams and projects (T33.10.05). The tests of the library also compile this file, to replay the seeds as the targets read
/// them.
/// </summary>
/// <remarks>
/// The compression container and the <c>dir</c> stream are formats in which nearly every change of a byte breaks a length, so a mutated stream ends at the first check. For
/// these the first byte of an input selects how it is read: an even one is followed by the stream itself, an odd one by instructions from which a stream is built whose
/// lengths are right except where an instruction says otherwise.
/// </remarks>
internal static class VbaFuzzInputs
{
    private const int ChunkSize = 4096;

    private static readonly ushort[] s_recordIds =
    [
        0x0001, 0x0002, 0x0003, 0x0004, 0x0005, 0x0006, 0x0007, 0x0008, 0x0009, 0x000C, 0x000D, 0x000E, 0x000F, 0x0010, 0x0013, 0x0014, 0x0016, 0x0019, 0x001A, 0x001C,
        0x001E, 0x0021, 0x0022, 0x0025, 0x0028, 0x002B, 0x002C, 0x002F, 0x0030, 0x0031, 0x0032, 0x0033, 0x003C, 0x003D, 0x003E, 0x0040, 0x0047, 0x0048, 0x004A, 0x7777,
    ];

    /// <summary>Gets the compressed container of an input.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The container.</returns>
    public static byte[] Container(ReadOnlySpan<byte> input)
    {
        if (input.IsEmpty || (input[0] & 1) == 0)
        {
            return input.IsEmpty ? [] : input[1..].ToArray();
        }

        var output = new List<byte> { 0x01 };
        ReadOnlySpan<byte> rest = input[1..];
        while (!rest.IsEmpty)
        {
            // An instruction: the kind of the chunk and how many of the next bytes are its data.
            byte kind = rest[0];
            int take = Math.Min(rest.Length > 1 ? 1 + rest[1] : 0, Math.Max(rest.Length - 2, 0));
            ReadOnlySpan<byte> data = rest.Length > 2 ? rest.Slice(2, take) : [];
            rest = rest[Math.Min(rest.Length, 2 + take)..];
            switch (kind % 8)
            {
                case 0:
                    // A stored chunk of full length, the data repeated.
                    byte[] full = new byte[ChunkSize];
                    for (int i = 0; i < full.Length && !data.IsEmpty; i++)
                    {
                        full[i] = data[i % data.Length];
                    }

                    AddChunk(output, 0x3000, full);
                    break;
                case 1:
                    AddChunk(output, 0x3000, data);
                    break;
                case 2:
                    // A chunk with a wrong signature or a wrong length.
                    AddChunk(output, kind << 8, data);
                    break;
                default:
                    AddChunk(output, 0xB000, data);
                    break;
            }
        }

        return [.. output];
    }

    /// <summary>Gets the decompressed <c>dir</c> stream of an input.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The records.</returns>
    public static byte[] DirRecords(ReadOnlySpan<byte> input)
    {
        if (input.IsEmpty || (input[0] & 1) == 0)
        {
            return input.IsEmpty ? [] : input[1..].ToArray();
        }

        var output = new List<byte>();
        ReadOnlySpan<byte> rest = input[1..];
        while (rest.Length >= 2)
        {
            // An instruction: the record, and in the low seven bits how many of the next bytes are its data. The high bit adds a stated length that is wrong.
            ushort id = s_recordIds[rest[0] % s_recordIds.Length];
            int length = Math.Min(rest[1] & 0x7F, rest.Length - 2);
            uint stated = (rest[1] & 0x80) == 0 ? (uint)length : (uint)length + 1 + ((uint)rest[0] << 20);
            output.Add((byte)id);
            output.Add((byte)(id >> 8));
            AddU32(output, stated);
            output.AddRange(rest.Slice(2, length));
            rest = rest[(2 + length)..];
        }

        return [.. output];
    }

    /// <summary>Makes a <c>dir</c> stream with one record of each kind that Office writes: a registered, a control and a project reference and four modules.</summary>
    /// <returns>The records.</returns>
    public static byte[] SampleDir()
    {
        const string StdOle = "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\System32\\stdole2.tlb#OLE Automation";
        var output = new List<byte>();
        Add(output, 0x0001, [3, 0, 0, 0]);
        Add(output, 0x0002, [9, 4, 0, 0]);
        Add(output, 0x0014, [9, 4, 0, 0]);
        Add(output, 0x0003, [0xE4, 0x04]);
        Add(output, 0x0004, "Sample"u8);
        Add(output, 0x0005, "Text"u8);
        Add(output, 0x0040, Encoding.Unicode.GetBytes("Text"));
        Add(output, 0x0006, []);
        Add(output, 0x003D, []);
        Add(output, 0x0007, [0, 0, 0, 0]);
        Add(output, 0x0008, [0, 0, 0, 0]);
        output.AddRange([0x09, 0x00, 4, 0, 0, 0, 1, 0, 0, 0, 7, 0]);
        Add(output, 0x000C, "Debugging = 1"u8);
        Add(output, 0x003C, Encoding.Unicode.GetBytes("Debugging = 1"));
        Add(output, 0x0016, "stdole"u8);
        Add(output, 0x003E, Encoding.Unicode.GetBytes("stdole"));
        Add(output, 0x000D, [.. U32((uint)StdOle.Length), .. Encoding.ASCII.GetBytes(StdOle), .. new byte[6]]);
        Add(output, 0x0016, "Forms"u8);
        Add(output, 0x003E, Encoding.Unicode.GetBytes("Forms"));
        Add(output, 0x002F, [.. U32(5), .. "*\\G{}"u8, .. new byte[6]]);
        Add(output, 0x0030, [.. U32(5), .. "*\\G{}"u8, .. new byte[6 + 16 + 4]]);
        Add(output, 0x0016, "Other"u8);
        Add(output, 0x000E, [.. U32(9), .. "*\\CC:\\a.b"u8, .. U32(5), .. "*\\Ca."u8, .. U32(1), 0, 0]);
        Add(output, 0x000F, [4, 0]);
        Add(output, 0x0013, [0xFF, 0xFF]);
        AddModule(output, "ThisPresentation", 0x0022);
        AddModule(output, "Module1", 0x0021);
        AddModule(output, "Class1", 0x0022);
        AddModule(output, "UserForm1", 0x0022);
        Add(output, 0x0010, []);
        return [.. output];
    }

    /// <summary>The <c>PROJECT</c> stream of the project of <see cref="SampleDir"/>.</summary>
    public const string SampleProjectText =
        "ID=\"{00000000-0000-0000-0000-000000000000}\"\r\nDocument=ThisPresentation/&H00000005\r\nModule=Module1\r\nClass=Class1\r\nPackage={AC9F2F90-E877-11CE-9F68-00AA00574A4F}\r\n"
        + "BaseClass=UserForm1\r\nName=\"Sample\"\r\nHelpContextID=\"0\"\r\nVersionCompatible32=\"393222000\"\r\nCMG=\"0705D8E3D8EDDCEDDCEDDCED\"\r\nDPB=\"0E0CD1ECDFF4E7F5E7F5E7\"\r\n"
        + "GC=\"1517CAF1D6F9D7F9D706\"\r\n\r\n[Host Extender Info]\r\n&H00000001={3832D640-CF90-11CF-8E43-00A0C911005A};VBE;&H00000000\r\n\r\n[Workspace]\r\n"
        + "ThisPresentation=0, 0, 0, 0, C\r\nModule1=22, 22, 1100, 700, Z\r\n";

    /// <summary>Makes a source that uses what the scanner and the macro list look at.</summary>
    /// <returns>The source.</returns>
    public static string SampleSource()
    {
        return "Attribute VB_Name = \"Module1\"\r\nOption Explicit\r\nPrivate Declare PtrSafe Function Beep Lib \"kernel32\" (ByVal f As Long) As Long\r\n"
            + "Public Sub Auto_Open() ' starts\r\n    Dim o As Object: Set o = CreateObject(\"Scripting.\" & _\r\n        \"FileSystemObject\")\r\n"
            + "    x = Chr(72) & Chr(105) & \"a\"\"b\"\r\nEnd Sub\r\nFunction Add(a, Optional b = 1)\r\nEnd Function\r\n";
    }

    /// <summary>Makes a whole project around some of its streams.</summary>
    /// <param name="dir">The records of the <c>dir</c> stream.</param>
    /// <param name="projectText">The <c>PROJECT</c> stream.</param>
    /// <param name="signature">The stream of the legacy signature, or <see langword="null"/> for none.</param>
    /// <returns>The compound file.</returns>
    public static byte[] Project(byte[] dir, byte[] projectText, byte[]? signature = null)
    {
        using var file = CompoundFile.Create();
        CfbStorage vba = file.Root.AddStorage("VBA");
        vba.AddStream("dir").SetContent(VbaCompressor.Compress(dir));
        vba.AddStream("_VBA_PROJECT").SetContent((byte[])[0xCC, 0x61, 0xFF, 0xFF, 0x00, 0x00, 0x00]);
        foreach (string module in new[] { "ThisPresentation", "Module1", "Class1", "UserForm1" })
        {
            string source = module == "Module1" ? SampleSource() : "Attribute VB_Name = \"" + module + "\"\r\n";
            vba.AddStream(module).SetContent(VbaCompressor.Compress(Encoding.ASCII.GetBytes(source)));
        }

        file.Root.AddStream("PROJECT").SetContent(projectText);
        file.Root.AddStream("PROJECTwm").SetContent((byte[])[.. "Module1\0"u8, .. Encoding.Unicode.GetBytes("Module1\0"), 0, 0]);
        CfbStorage form = file.Root.AddStorage("UserForm1");
        form.AddStream("f").SetContent((byte[])[0, 4, 0x20, 0]);
        form.AddStream("o").SetContent(ReadOnlyMemory<byte>.Empty);
        if (signature is not null)
        {
            file.Root.AddStream("\u0005DigitalSignature").SetContent(signature);
        }

        using var output = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    /// <summary>Makes a blob source over bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The source.</returns>
    public static IBlobSource Source(byte[] bytes)
    {
        return new Bytes(bytes);
    }

    private static void AddModule(List<byte> output, string name, ushort type)
    {
        Add(output, 0x0019, Encoding.ASCII.GetBytes(name));
        Add(output, 0x0047, Encoding.Unicode.GetBytes(name));
        Add(output, 0x001A, Encoding.ASCII.GetBytes(name));
        Add(output, 0x0032, Encoding.Unicode.GetBytes(name));
        Add(output, 0x001C, []);
        Add(output, 0x0048, []);
        Add(output, 0x0031, [0, 0, 0, 0]);
        Add(output, 0x001E, [0, 0, 0, 0]);
        Add(output, 0x002C, [0xFF, 0xFF]);
        Add(output, type, []);
        Add(output, 0x002B, []);
    }

    private static void Add(List<byte> output, ushort id, ReadOnlySpan<byte> data)
    {
        output.Add((byte)id);
        output.Add((byte)(id >> 8));
        AddU32(output, (uint)data.Length);
        output.AddRange(data);
    }

    // The size field of the header holds the length of the whole chunk minus 3; a chunk without data cannot be written.
    private static void AddChunk(List<byte> output, int flags, ReadOnlySpan<byte> data)
    {
        int header = flags | Math.Max(data.Length - 1, 0);
        output.Add((byte)header);
        output.Add((byte)(header >> 8));
        output.AddRange(data.IsEmpty ? [0] : data);
    }

    private static void AddU32(List<byte> output, uint value)
    {
        output.AddRange(U32(value));
    }

    private static byte[] U32(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private sealed class Bytes(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }
}
