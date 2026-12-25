// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Metafiles.Emf;
using PowerSharp.Imaging.Metafiles.Wmf;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// Tells which of the two ways PowerPoint draws a metafile in (spec 14 section 6.7.3, measured). A file is drawn as GDI does when it has a
/// record that needs GDI: text, a gradient fill, a blended or keyed bitmap, a bitmap whose operation is not a copy, a binary raster operation
/// that is not a copy, or an inverted region. The lines of all other files follow the rules of GDI+: simple pens have mitered joins, pens of
/// the inside-frame style lie on the outline, and the dashes of thin lines are shorter.
/// </summary>
internal static class DrawingStyle
{
    private const byte SourceCopy = 0xCC;

    /// <summary>Looks through the records of an enhanced metafile.</summary>
    internal static bool IsLikeGdi(MetafileSession session, ReadOnlySpan<byte> data)
    {
        var reader = new EmfRecordReader(data);
        for (long i = 0; i < session.Limits.MaxMetafileRecords; i++)
        {
            EmfReadResult result = reader.Read();
            if (result is EmfReadResult.End or EmfReadResult.Damaged || reader.Type == EmfRecordReader.EndOfFile)
            {
                return false;
            }

            if (result != EmfReadResult.Skipped && NeedsGdi(reader.Type, reader.Record))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Looks through the records of a Windows metafile.</summary>
    internal static bool IsLikeGdi(MetafileSession session, ReadOnlySpan<byte> data, int start)
    {
        var reader = new WmfReader(data, start);
        for (long i = 0; i < session.Limits.MaxMetafileRecords && reader.Read(out _); i++)
        {
            var cursor = new MetafileCursor(reader.Parameters);
            bool needsGdi = reader.Function switch
            {
                0x0521 or 0x0A32 or 0x012A => true,
                0x0104 => cursor.U16() != DeviceContext.CopyPen,
                0x0F43 => ChangesSource(cursor.U32()),
                _ => (reader.Function & 0xFF) is 0x22 or 0x23 or 0x40 or 0x41 && reader.Function >> 8 is 0x09 or 0x0B && ChangesSource(cursor.U32()),
            };
            if (needsGdi && !cursor.Failed)
            {
                return true;
            }
        }

        return false;
    }

    private static bool NeedsGdi(uint type, ReadOnlySpan<byte> record)
    {
        const int Operation = 40;
        const int StretchOperation = 68;
        switch (type)
        {
            case 73 or 83 or 84 or 96 or 97 or 108 or 114 or 116 or 118:
                return true;
            case 20:
                var mode = new MetafileCursor(record, 8);
                return mode.U32() != DeviceContext.CopyPen && !mode.Failed;
            case 76 or 77 or 78 or 81:
                var cursor = new MetafileCursor(record, type == 81 ? StretchOperation : Operation);
                return ChangesSource(cursor.U32()) && !cursor.Failed;
            default:
                return false;
        }
    }

    private static bool ChangesSource(uint operation)
    {
        byte code = (byte)(operation >> 16);
        return code != SourceCopy && RasterOperations.UsesSource(code);
    }
}
