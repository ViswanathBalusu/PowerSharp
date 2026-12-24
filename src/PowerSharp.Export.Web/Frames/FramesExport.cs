// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>The result of <see cref="FramesExport.SaveAsFrames"/>.</summary>
/// <param name="Summary">The number of frames as pages, the bytes and the diagnostics.</param>
/// <param name="Files">The files in the order in which they were created: the pictures, then the manifest.</param>
public sealed record FramesExportResult(ExportSummary Summary, IReadOnlyList<string> Files);

/// <summary>The export of a show as numbered pictures with a list of their times, for an encoder of videos (spec 30 section 4.16, FR-WEB-330).</summary>
/// <remarks>
/// <para>
/// The frames are those of <see cref="FrameGenerator"/>. Each one is the file <c>frames/frame-&lt;index&gt;.png</c>, its index with at least six digits. Numbers are left out where a picture stands for a longer time, so read the times in
/// <c>frames.json</c>.
/// </para>
/// <para>
/// <c>frames.json</c> is an object with <c>version</c> (1), <c>framesPerSecond</c>, <c>width</c>, <c>height</c>, <c>durationMs</c> and <c>frames</c>, a list with the <c>index</c>, <c>file</c>, <c>slide</c> (a ref), <c>slideNumber</c>,
/// <c>timeMs</c>, <c>durationMs</c>, <c>phase</c> (<c>transition</c>, <c>animation</c> or <c>hold</c>) and <c>sameAsPrevious</c> of each frame. It is written last: a folder without it is not complete.
/// </para>
/// </remarks>
public static class FramesExport
{
    private const string Manifest = "frames.json";

    private static readonly JsonWriterOptions s_json = new() { Indented = true, NewLine = "\n" };

    /// <summary>Writes the frames of a show.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="output">The output that takes the files.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults. <see cref="FrameGenerationOptions.Content"/> is not used: the files are pictures.</param>
    /// <param name="ct">The token that cancels the export between two frames and while one is drawn. The files that were written until then stay.</param>
    /// <returns>The summary and the files.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is not valid.</exception>
    /// <exception cref="PowerSharpException">The show has more frames than allowed (<c>PS3020</c>). Nothing was written.</exception>
    /// <exception cref="WebExportException">No slide is selected (<c>PS3021</c>), or the presentation changed during the export (<c>PS3001</c>).</exception>
    /// <exception cref="IOException">The output already holds one of the files, or cannot write it.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static FramesExportResult SaveAsFrames(this Presentation presentation, IExportOutput output, FrameGenerationOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        FrameGenerationOptions given = options ?? new FrameGenerationOptions();
        given.Validate();
        var collected = new CollectingDiagnosticsSink();
        IDiagnosticsSink sink = given.Rendering.Diagnostics is { } own ? DiagnosticsSinks.Composite(collected, own) : collected;
        var reporter = new DiagnosticsReporter(sink);
        FrameGenerationOptions used = given with { Content = FrameContent.Images, Rendering = given.Rendering with { Diagnostics = sink } };

        var files = new List<string>();
        long bytes = 0;
        using var manifest = new MemoryStream();
        using (var json = new Utf8JsonWriter(manifest, s_json))
        {
            TimeSpan end = TimeSpan.Zero;
            using IEnumerator<RenderedFrame> frames = FrameGenerator.Generate(presentation, used, ct).GetEnumerator();
            using var picture = new MemoryStream();
            while (MoveNext(frames, reporter))
            {
                using RenderedFrame frame = frames.Current;
                RasterImage image = frame.Image!;
                if (files.Count == 0)
                {
                    json.WriteStartObject();
                    json.WriteNumber("version", 1);
                    json.WriteNumber("framesPerSecond", used.FramesPerSecond);
                    json.WriteNumber("width", image.Width);
                    json.WriteNumber("height", image.Height);
                    json.WriteStartArray("frames");
                }

                // The picture of a frame that looks the same is not encoded again.
                if (files.Count == 0 || !frame.SameAsPrevious)
                {
                    picture.SetLength(0);
                    image.Encode(picture, new PngEncoderOptions(), ct);
                }

                string path = string.Create(CultureInfo.InvariantCulture, $"frames/frame-{frame.Index:D6}.png");
                bytes += Write(output, path, "image/png", picture);
                files.Add(path);
                Write(json, frame, path);
                end = frame.Time + frame.Duration;
            }

            if (files.Count == 0)
            {
                WebExportException.Throw(reporter, DiagnosticDescriptors.SelectionProducesNoPages4, "The presentation has no slide to export.");
            }

            json.WriteEndArray();
            json.WriteNumber("durationMs", Milliseconds(end));
            json.WriteEndObject();
        }

        manifest.WriteByte((byte)'\n');
        bytes += Write(output, Manifest, "application/json", manifest);
        int count = files.Count;
        files.Add(Manifest);
        return new FramesExportResult(new ExportSummary("frames", count, bytes, [.. collected.Diagnostics]), files);
    }

    internal static bool MoveNext(IEnumerator<RenderedFrame> frames, DiagnosticsReporter reporter)
    {
        try
        {
            return frames.MoveNext();
        }
        catch (InvalidOperationException exception) when (exception is not ObjectDisposedException)
        {
            WebExportException.Throw(reporter, DiagnosticDescriptors.PresentationChangedDuringExport2, "The export was abandoned.", innerException: exception);
            return false;
        }
    }

    private static long Write(IExportOutput output, string path, string mediaType, MemoryStream content)
    {
        using Stream stream = output.CreateFile(path, mediaType);
        content.WriteTo(stream);
        return content.Length;
    }

    private static void Write(Utf8JsonWriter json, RenderedFrame frame, string path)
    {
        json.WriteStartObject();
        json.WriteNumber("index", frame.Index);
        json.WriteString("file", path);
        json.WriteString("slide", frame.Slide.ToString());
        json.WriteNumber("slideNumber", frame.SlideNumber);
        json.WriteNumber("timeMs", Milliseconds(frame.Time));
        json.WriteNumber("durationMs", Milliseconds(frame.Duration));
        json.WriteString("phase", frame.Phase switch { FramePhase.Transition => "transition", FramePhase.Animation => "animation", _ => "hold" });
        json.WriteBoolean("sameAsPrevious", frame.SameAsPrevious);
        json.WriteEndObject();
    }

    // Exact: a tick is a ten thousandth of a millisecond.
    private static decimal Milliseconds(TimeSpan time)
    {
        return time.Ticks / (decimal)TimeSpan.TicksPerMillisecond;
    }
}
