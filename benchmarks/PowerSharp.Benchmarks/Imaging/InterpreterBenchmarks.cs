// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Imaging.Svg;

namespace PowerSharp.Benchmarks.Imaging;

/// <summary>Interpreting an enhanced metafile of 100,000 records and an SVG file of 1 MB (T14.28.02, NFR-IMG-006).</summary>
public static class InterpreterBenchmarks
{
    /// <summary>The time that NFR-IMG-006 allows for the metafile, in milliseconds.</summary>
    public const double MetafileMilliseconds = 60;

    /// <summary>The time that NFR-IMG-006 allows for the SVG file, in milliseconds.</summary>
    public const double SvgMilliseconds = 40;

    /// <summary>Makes a metafile like a drawing of a CAD program: pens and brushes that change, lines, rectangles and polylines.</summary>
    /// <param name="records">The records, the header and the end included; at least 10.</param>
    /// <returns>The file.</returns>
    public static byte[] CreateMetafile(int records = 100_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(records, 10);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        // EMR_HEADER ([MS-EMF] 2.3.4.2) of 88 bytes: bounds, frame in 0.01 mm, sizes that are written at the end, and a device of 1000 pixels on 254 mm.
        Write(writer, 1, 0, 0, 999, 999, 0, 0, 25_400, 25_400, 0x464D4520, 0x10000, 0, records, 3, 0, 0, 0, 1000, 1000, 254, 254);
        for (int i = 0; i < records - 2; i++)
        {
            int x = (i * 37) % 960;
            int y = (i * 53) % 960;
            switch (i % 10)
            {
                case 0:
                    // EMR_CREATEPEN: a pen of its own color; the handle is free since the end of the last round.
                    Write(writer, 38, 1, 0, 1 + (i % 3), 0, (i * 7919) & 0xFFFFFF);
                    break;
                case 1:
                    Write(writer, 37, 1);
                    break;
                case 2:
                    Write(writer, 27, x, y);
                    break;
                case 3 or 4 or 5:
                    Write(writer, 54, x + ((i % 10) * 4), y + 30);
                    break;
                case 6:
                    Write(writer, 43, x, y, x + 24, y + 12);
                    break;
                case 7:
                    // EMR_POLYLINE16: bounds, the count and five points of two 16-bit numbers.
                    Write(writer, 87, x, y, x + 40, y + 20, 5, Point(x, y), Point(x + 10, y + 20), Point(x + 20, y), Point(x + 30, y + 20), Point(x + 40, y));
                    break;
                case 8:
                    // The stock pen, so that the own one can be deleted.
                    Write(writer, 37, unchecked((int)0x8000_0007));
                    break;
                default:
                    Write(writer, 40, 1);
                    break;
            }
        }

        Write(writer, 14, 0, 16, 20);
        byte[] data = stream.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(48), data.Length);
        return data;
    }

    /// <summary>Makes an SVG file like an exported map: groups, style rules, gradients, paths and simple shapes, without filters and text.</summary>
    /// <param name="length">The least number of bytes.</param>
    /// <returns>The file.</returns>
    public static byte[] CreateSvg(int length = 1_000_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        var text = new StringBuilder(length + 1024);
        _ = text.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1000\" height=\"1000\" viewBox=\"0 0 1000 1000\"><style>.a{fill:#246;stroke:#fff}.b{fill:none;stroke:#a30;stroke-width:1.5}</style>")
            .Append("<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"#fff\"/><stop offset=\"1\" stop-color=\"#08c\"/></linearGradient></defs>");
        for (int i = 0; text.Length < length; i++)
        {
            int x = (i * 37) % 960;
            int y = (i * 53) % 960;
            _ = text.Append(CultureInfo.InvariantCulture, $"<g transform=\"translate({x} {y}) scale(.9)\">")
                .Append("<path class=\"a\" d=\"M0 0C4.25 8.5 12.75 8.5 17 0S29.75-8.5 34 0L38.125 12.5 30.0625 24.75H4Q-6 12 0 0Z\"/>")
                .Append("<path class=\"b\" d=\"m2 2 6.5 3.25 4.125-1.5 7 9.75a5 5 0 0 1-5 5l-3.5 2.25-8.75-4z\"/>")
                .Append(CultureInfo.InvariantCulture, $"<rect x=\"3\" y=\"5\" width=\"{10 + (i % 9)}\" height=\"8\" rx=\"2\" fill=\"url(#g)\"/>")
                .Append(CultureInfo.InvariantCulture, $"<circle cx=\"20\" cy=\"14\" r=\"{3 + (i % 5)}\" fill=\"#{(i * 7919) & 0xFFFFFF:x6}\" fill-opacity=\".8\"/></g>");
        }

        return Encoding.UTF8.GetBytes(text.Append("</svg>").ToString());
    }

    /// <summary>Plays a metafile.</summary>
    /// <param name="data">The file.</param>
    /// <returns>The commands of the display list.</returns>
    public static int PlayMetafile(byte[] data)
    {
        return MetafileInterpreter.Interpret(data, new MetafileOptions()).Content.CommandCount;
    }

    /// <summary>Loads an SVG file and draws it into a display list.</summary>
    /// <param name="data">The file.</param>
    /// <returns>The commands of the display list.</returns>
    public static int PlaySvg(byte[] data)
    {
        return SvgDocument.Load(data, new SvgLoadOptions()).Interpret(new SvgInterpretOptions()).Content.CommandCount;
    }

    /// <summary>Times both.</summary>
    /// <param name="runs">The timed runs of each, of which the fastest counts.</param>
    /// <returns>The results.</returns>
    public static IReadOnlyList<BudgetResult> Measure(int runs = 20)
    {
        byte[] metafile = CreateMetafile();
        byte[] svg = CreateSvg();
        (double played, long playedBytes) = BudgetResult.Best(runs, () => metafile, static data => _ = PlayMetafile(data));
        (double drawn, long drawnBytes) = BudgetResult.Best(runs, () => svg, static data => _ = PlaySvg(data));
        return
        [
            new BudgetResult("NFR-IMG-006 EMF of 100,000 records", played, playedBytes, MetafileMilliseconds, 0),
            new BudgetResult("NFR-IMG-006 SVG of 1 MB, load and interpret", drawn, drawnBytes, SvgMilliseconds, 0),
        ];
    }

    private static int Point(int x, int y)
    {
        return x | (y << 16);
    }

    private static void Write(BinaryWriter writer, int type, params ReadOnlySpan<int> values)
    {
        writer.Write(type);
        writer.Write(8 + (4 * values.Length));
        foreach (int value in values)
        {
            writer.Write(value);
        }
    }
}
