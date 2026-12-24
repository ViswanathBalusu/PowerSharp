// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Tables;
using PowerSharp.Tests.Formats.Ppt.Document;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Tables;

/// <summary>Makes the groups of shapes that a .ppt file has for a table. All positions are master units, and the table starts at 100, 200.</summary>
internal static class TableRecords
{
    internal const int Left = 100;
    internal const int Top = 200;
    private const uint ChildShape = F.ChildFlag | F.HaveAnchorFlag | F.HaveTypeFlag;

    internal static byte[] Group(int width, int height, int[] rows, params byte[][] shapes)
    {
        (ushort Id, object Value)[] properties = [(0x039F, 1), (0x03A0, F.Array16(rows.Length, 4, F.Numbers(rows)))];
        return PptRecords.Container(
            0xF003,
            0,
            [
                PptRecords.Container(
                    0xF004,
                    0,
                    F.Space(Left, Top, Left + width, Top + height),
                    PptRecords.Record(0xF00A, 2, 0, PptRecords.U32(3000, F.GroupFlag | F.HaveAnchorFlag)),
                    F.Table(0xF122, properties),
                    F.Anchor(Left, Top, Left + width, Top + height)),
                .. shapes,
            ]);
    }

    internal static byte[] Cell(uint id, int left, int top, int right, int bottom, string? text = null, params (ushort Id, object Value)[] properties)
    {
        byte[][] box = text is null ? [] : [PptRecords.Container(0xF00D, 0, PptRecords.Atom(0x0F9F, PptRecords.U32(4)), PptRecords.Atom(0x0FA0, Encoding.Unicode.GetBytes(text)))];
        return F.ShapeRecord(1, id, ChildShape, properties, [F.ChildAnchor(Left + left, Top + top, Left + right, Top + bottom), .. box]);
    }

    internal static byte[] Line(uint id, int left, int top, int right, int bottom, int color, int width = 12700, uint flags = 0)
    {
        return F.ShapeRecord(20, id, ChildShape | flags, [(0x01C0, color), (0x01CB, width), (0x01FF, 0x00080008)], F.ChildAnchor(Left + left, Top + top, Left + right, Top + bottom));
    }

    internal static byte[][] Grid(int[] columns, int[] rows)
    {
        var cells = new List<byte[]>();
        int top = 0;
        for (int row = 0; row < rows.Length; row++)
        {
            int left = 0;
            for (int column = 0; column < columns.Length; column++)
            {
                cells.Add(Cell((uint)(3001 + cells.Count), left, top, left + columns[column], top + rows[row], $"R{row}C{column}"));
                left += columns[column];
            }

            top += rows[row];
        }

        return [.. cells];
    }

    internal static Table Read(byte[] group)
    {
        var fixture = F.Load(group);
        Assert.IsEmpty(fixture.Codes, string.Join(' ', fixture.Codes));
        return (Table)fixture.Shapes.Single();
    }
}
