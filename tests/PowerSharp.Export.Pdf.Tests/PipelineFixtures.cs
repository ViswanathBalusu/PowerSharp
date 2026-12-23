// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Export.Pdf.Tests;

/// <summary>What the tests of the page pipeline (S27.20) share.</summary>
internal static class PipelineFixtures
{
    /// <summary>Gets plain options with a fixed clock, so that two exports of one deck are byte-identical.</summary>
    public static PdfExportOptions Options(ExportRuntimeOptions? runtime = null)
    {
        return TestDeck.Plain with { Runtime = (runtime ?? new ExportRuntimeOptions()) with { Time = new FixedClock() } };
    }

    /// <summary>A deck whose slides differ in how long their scene takes: slide n has n mod 5 times 40 extra shapes.</summary>
    public static Presentation UnevenDeck(int slides)
    {
        Presentation deck = TestDeck.Create(slides);
        for (int index = 0; index < slides; index++)
        {
            int extra = (index * 3 % 5) * 40;
            for (int shape = 0; shape < extra; shape++)
            {
                _ = deck.Slides[index].Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, TestDeck.Box(shape % 20 * 20, shape / 20 * 20, 15, 10));
            }
        }

        return deck;
    }

    /// <summary>A deck whose slides have a soft edge, which PDF draws as a raster island.</summary>
    public static Presentation IslandDeck(int slides)
    {
        Presentation deck = TestDeck.Create(slides);
        for (int index = 0; index < slides; index++)
        {
            AutoShape shape = deck.Slides[index].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(200, 200, 100, 80));
            shape.Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(8)));
        }

        return deck;
    }

    internal sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        }
    }

    /// <summary>A report handler that runs on the thread of the export.</summary>
    internal sealed class OnProgress(Action<ExportProgress> handle) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            handle(value);
        }
    }

    /// <summary>A write-only stream that accepts asynchronous writes only and remembers the largest one.</summary>
    internal sealed class AsyncOnlyStream : Stream
    {
        private readonly MemoryStream _data = new();

        public int LargestWrite { get; private set; }

        public int Writes { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public byte[] ToArray()
        {
            return _data.ToArray();
        }

        public override System.Threading.Tasks.ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, System.Threading.CancellationToken cancellationToken = default)
        {
            Writes++;
            LargestWrite = Math.Max(LargestWrite, buffer.Length);
            _data.Write(buffer.Span);
            return default;
        }

        public override void Flush()
        {
            throw new NotSupportedException("A synchronous call.");
        }

        public override System.Threading.Tasks.Task FlushAsync(System.Threading.CancellationToken cancellationToken)
        {
            return System.Threading.Tasks.Task.CompletedTask;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException("A synchronous call.");
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }
    }
}
