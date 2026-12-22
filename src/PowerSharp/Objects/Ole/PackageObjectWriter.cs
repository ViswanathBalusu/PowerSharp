// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Objects;

/// <summary>
/// Writes the compound file of a <c>Package</c> object for any file (SR-MED-027, FR-MED-115): <c>\1Ole</c> ([MS-OLEDS] section 2.3.3), <c>\1CompObj</c> (section 2.3.8) and <c>\1Ole10Native</c>.
/// The same input gives the same bytes.
/// </summary>
internal static class PackageObjectWriter
{
    /// <summary>The programmatic identifier.</summary>
    internal const string PackageProgId = "Package";

    /// <summary>The class identifier of the root storage.</summary>
    internal static readonly Guid PackageClassId = new("0003000C-0000-0000-C000-000000000046");

    internal static byte[] Write(string fileName, ReadOnlySpan<byte> data)
    {
        using var file = CompoundFile.Create();
        file.Root.ClassId = PackageClassId;

        byte[] ole = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(ole, 0x02000001);
        file.Root.AddStream("\u0001Ole").SetContent(ole);
        file.Root.AddStream(CompObjStream.Name).SetContent(CompObj());
        file.Root.AddStream(Ole10NativeStream.Name).SetContent(Ole10NativeStream.Write(fileName, data));

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)));
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    // Header, user type, clipboard format and ProgID "Package", the marker and the Unicode forms.
    private static byte[] CompObj()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[28]);
        byte[] ansi = Encoding.ASCII.GetBytes(PackageProgId + "\0");
        byte[] unicode = Encoding.Unicode.GetBytes(PackageProgId + "\0");
        for (int i = 0; i < 3; i++)
        {
            writer.Write(ansi.Length);
            writer.Write(ansi);
        }

        writer.Write(0x71B239F4u);

        // The user type counts bytes, the clipboard format characters.
        writer.Write(unicode.Length);
        writer.Write(unicode);
        writer.Write(unicode.Length / 2);
        writer.Write(unicode);
        writer.Write(0);
        writer.Flush();
        return stream.ToArray();
    }
}
