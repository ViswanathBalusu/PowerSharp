// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Imaging.Metafiles.EmfPlus;

namespace PowerSharp.Imaging.Metafiles.Emf;

/// <summary>Dispatches the comment records (FR-IMG-406): EMF+ data and embedded metafiles.</summary>
internal static class EmfComments
{
    internal const uint RecordType = 70;
    internal const uint EmfPlusIdentifier = 0x2B464D45;

    private const uint PublicIdentifier = 0x43494447;
    private const uint WindowsMetafile = 0x80000001;
    private const uint MultiFormats = 0x40000004;

    /// <summary>Tells whether the comments of a metafile hold EMF+ records that are to be drawn, and reads them.</summary>
    /// <param name="player">The player.</param>
    /// <param name="data">The metafile.</param>
    /// <param name="hasDrawing">Receives whether the metafile has drawing records of its own.</param>
    /// <returns>The player of the EMF+ records, or <see langword="null"/> when the EMF records are drawn.</returns>
    internal static EmfPlusPlayer? StartEmfPlus(GdiPlayer player, ReadOnlySpan<byte> data, out bool hasDrawing)
    {
        hasDrawing = false;
        MetafileSession session = player.Session;
        var reader = new EmfRecordReader(data);
        EmfPlusReader? plus = null;
        long records = 0;
        while (reader.Read() is EmfReadResult.Record or EmfReadResult.Skipped && reader.Type != EmfRecordReader.EndOfFile
            && ++records <= session.Limits.MaxMetafileRecords)
        {
            if ((records & 0xFFF) == 0)
            {
                session.CancellationToken.ThrowIfCancellationRequested();
            }

            if (reader.Type == RecordType)
            {
                var cursor = new MetafileCursor(reader.Record, 8);
                uint size = cursor.U32();
                if (cursor.U32() == EmfPlusIdentifier && !cursor.Failed && size >= 4)
                {
                    plus ??= new EmfPlusReader(session);
                    plus.Read(reader.Record, cursor.Position, (int)Math.Min(size - 4, (uint)cursor.Remaining), reader.Offset);
                }
            }
            else
            {
                hasDrawing |= IsDrawing(reader.Type);
            }
        }

        if (plus is not { HasHeader: true })
        {
            return null;
        }

        if (plus.IsDual)
        {
            if (session.Preference == MetafileRecordPreference.Emf)
            {
                return null;
            }

            if (plus.IsDamaged)
            {
                session.Reporter.Report(Diagnostics.DiagnosticDescriptors.EmfPlusFallbackToEmf);
                return null;
            }
        }

        return new EmfPlusPlayer(player, plus);
    }

    /// <summary>Plays a comment.</summary>
    internal static bool Play(GdiPlayer player, EmfPlusPlayer? plus, bool hasDrawing, ref MetafileCursor cursor, int offset)
    {
        cursor.Skip(4);
        int start = cursor.Position;
        uint identifier = cursor.U32();
        if (cursor.Failed)
        {
            // A comment may be empty.
            return start >= 12;
        }

        if (identifier == EmfPlusIdentifier)
        {
            plus?.Play(offset);
            return true;
        }

        if (identifier != PublicIdentifier || cursor.Remaining < 4)
        {
            return true;
        }

        return cursor.U32() switch
        {
            MultiFormats => PlayFormats(player, ref cursor, start),
            WindowsMetafile => PlayWindowsMetafile(player, plus is not null || hasDrawing, ref cursor),
            _ => true,
        };
    }

    // The formats are in order of preference; only an enhanced metafile can be drawn.
    private static bool PlayFormats(GdiPlayer player, ref MetafileCursor cursor, int start)
    {
        GdiBox output = cursor.BoxL();
        uint count = cursor.U32();
        if (cursor.Failed || count > (uint)cursor.Remaining / 16)
        {
            return false;
        }

        for (uint i = 0; i < count; i++)
        {
            uint signature = cursor.U32();
            cursor.Skip(4);
            uint size = cursor.U32();
            uint offset = cursor.U32();
            if (signature != EmfHeader.Signature)
            {
                continue;
            }

            ReadOnlySpan<byte> data = offset <= int.MaxValue ? cursor.At((uint)start + offset, size) : default;
            if (data.IsEmpty)
            {
                return false;
            }

            if (!player.IsMuted)
            {
                player.BeginDrawing();
                Matrix3x2 place = new Matrix3x2(output.Width, 0, 0, output.Height, output.Left, output.Top) * player.LogicalToDevice;
                return MetafileInterpreter.PlayNested(player.Canvas, data, place);
            }

            return true;
        }

        return true;
    }

    // Converters keep the Windows metafile that they started from beside the records they made of it. It is the image only when there are none.
    private static bool PlayWindowsMetafile(GdiPlayer player, bool hasOther, ref MetafileCursor cursor)
    {
        cursor.Skip(12);
        uint size = cursor.U32();
        ReadOnlySpan<byte> data = cursor.Take(size);
        if (cursor.Failed)
        {
            return false;
        }

        if (hasOther || player.Frame.IsEmpty)
        {
            return true;
        }

        player.BeginDrawing();
        return MetafileInterpreter.PlayNested(player.Canvas, data, new Matrix3x2(player.Frame.Width, 0, 0, player.Frame.Height, player.Frame.X, player.Frame.Y));
    }

    private static bool IsDrawing(uint type)
    {
        return type is (>= 2 and <= 8) or 15 or (>= 41 and <= 47) or (>= 54 and <= 56) or (>= 62 and <= 64) or (>= 71 and <= 74)
            or (>= 76 and <= 81) or (>= 83 and <= 92) or 96 or 97 or 108 or 114 or 116 or 118;
    }
}
