// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;

namespace PowerSharp.Benchmarks.Media;

/// <summary>The media and object paths against NFR-MED-001 to 006 (T15.22.04), through the public API.</summary>
public static class MediaObjectBenchmarks
{
    private static Rect2D Bounds => new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));

    /// <summary>Loads a deck from a file that holds one video; the media bytes are not read, so the memory does not grow with them.</summary>
    /// <param name="mediaBytes">The size of the video; NFR-MED-001 speaks of 1 GiB.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result; the bytes are those allocated by the load, against 1 MiB over a deck of this size.</returns>
    public static BudgetResult LoadWithMedia(int mediaBytes = 1 << 30, int runs = 3)
    {
        string small = Deck(1024);
        string large = Deck(mediaBytes);
        try
        {
            (_, long baseBytes) = Load(small, runs);
            (double time, long bytes) = Load(large, runs);
            return new BudgetResult("NFR-MED-001 load with " + mediaBytes.ToString(CultureInfo.InvariantCulture) + " bytes of media", time, Math.Max(bytes - baseBytes, 0), 0, 1 << 20);
        }
        finally
        {
            File.Delete(small);
            File.Delete(large);
        }
    }

    /// <summary>Adds a media asset, which probes it.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Probe(int runs = 20)
    {
        byte[] media = Video(4 * 1024 * 1024);
        (double time, long bytes) = BudgetResult.Best(runs, static () => Presentation.Create(), presentation => _ = presentation.Media.Add(media, "video/mp4"));
        return new BudgetResult("NFR-MED-002 add and probe one media asset", time, bytes, 10, 0);
    }

    /// <summary>Reads the ink of a saved deck with 100,000 points.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result; the time holds the load of the deck.</returns>
    public static BudgetResult InkParsing(int runs = 5)
    {
        byte[] deck = InkDeck();
        (double time, long bytes) = BudgetResult.Best(
            runs,
            () => new MemoryStream(deck),
            static stream =>
            {
                using var presentation = Presentation.Load(stream);
                _ = presentation.Slides[presentation.Slides.Count - 1].Shapes.Shapes.OfType<InkShape>().First().Traces.Count;
            });
        return new BudgetResult("NFR-MED-003 load and parse InkML of 100,000 points", time, bytes, 50, 0);
    }

    /// <summary>Builds the scene of the slide with that ink.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult InkScene(int runs = 5)
    {
        using var presentation = Presentation.Load(new MemoryStream(InkDeck()));
        Slide slide = presentation.Slides[presentation.Slides.Count - 1];
        (double time, long bytes) = BudgetResult.Best(
            runs,
            () => slide,
            target =>
            {
                using var session = RenderSession.Create(target.Presentation!);
                _ = session.BuildPage(new PageRef(ScenePageKind.Slide, target.Index, ElementRef.Of(target)));
            },
            dispose: false);
        return new BudgetResult("NFR-MED-003 scene of 100,000 ink points", time, bytes, 20, 0);
    }

    /// <summary>Adds a WebVTT track of one MiB, which parses it.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult WebVtt(int runs = 10)
    {
        var text = new StringBuilder("WEBVTT\n");
        for (int i = 0; text.Length < 1 << 20; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"\n{i / 3600:00}:{i / 60 % 60:00}:{i % 60:00}.000 --> {i / 3600:00}:{i / 60 % 60:00}:{i % 60:00}.900\nThe text of one cue of the track.\n");
        }

        byte[] captions = Encoding.UTF8.GetBytes(text.ToString());
        using var presentation = Presentation.Create();
        VideoFrame video = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddVideo(Video(1024), Bounds, "video/mp4");
        (double time, long bytes) = BudgetResult.Best(runs, () => new MemoryStream(captions), stream => _ = video.Captions.AddWebVtt(stream, "English", "en"));
        return new BudgetResult("NFR-MED-004 add WebVTT captions of 1 MiB", time, bytes, 20, 0);
    }

    /// <summary>Adds a model with a binary chunk of 20 MiB, which validates it and reads its information.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result; the time holds the copy of the model into the presentation.</returns>
    public static BudgetResult Model(int runs = 5)
    {
        byte[] model = Glb(20 * 1024 * 1024);
        (double time, long bytes) = BudgetResult.Best(
            runs,
            static () => Presentation.Create(),
            presentation => _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddModel3D(new MemoryStream(model), Bounds).Info.Meshes);
        return new BudgetResult("NFR-MED-005 add a 20 MiB GLB and read its information", time, bytes, 30, 0);
    }

    /// <summary>Reads the information of an embedded object with 16 MiB of native data.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult OleInfo(int runs = 10)
    {
        byte[] file = new byte[16 * 1024 * 1024];
        (double time, long bytes) = BudgetResult.Best(
            runs,
            () =>
            {
                var presentation = Presentation.Create();
                _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(file, "data.bin"), Bounds);
                return presentation;
            },
            static presentation =>
            {
                OleObjectFrame frame = presentation.Slides[presentation.Slides.Count - 1].Shapes.Shapes.OfType<OleObjectFrame>().First();
                _ = ((EmbeddedOle)frame.Source).Data.FileName;
            });
        return new BudgetResult("NFR-MED-006 read OLE object information", time, bytes, 2, 1 << 20);
    }

    private static (double Milliseconds, long Bytes) Load(string path, int runs)
    {
        return BudgetResult.Best(runs, () => path, static file =>
        {
            using var presentation = Presentation.Load(file);
        });
    }

    private static string Deck(int mediaBytes)
    {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".pptx");
        string media = path + ".mp4";
        try
        {
            using (FileStream stream = File.Create(media))
            {
                stream.Write(Video(16));
                stream.SetLength(mediaBytes);
            }

            using var presentation = Presentation.Create();
            using FileStream content = File.OpenRead(media);
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddVideo(content, Bounds, "video/mp4");
            presentation.Save(path);
            return path;
        }
        finally
        {
            File.Delete(media);
        }
    }

    // The start of an MP4 file, filled with zeros.
    private static byte[] Video(int length)
    {
        byte[] video = new byte[Math.Max(length, 16)];
        "\0\0\0\u0010ftypmp42"u8.CopyTo(video);
        return video;
    }

    private static byte[] InkDeck()
    {
        using var presentation = Presentation.Create();
        var pen = new InkBrush(null, Primitives.Colors.ColorSpec.FromHex("000000"), new Length(18_000), new Length(18_000), InkTip.Ellipse, new Ratio(0), false, false, false, true, InkEffect.None, null);
        var traces = new List<InkTrace>(100);
        for (int t = 0; t < 100; t++)
        {
            var points = new InkPoint[1000];
            for (int p = 0; p < points.Length; p++)
            {
                points[p] = new InkPoint(new Length(p * 1000L), new Length((t * 20_000L) + ((p % 50) * 300L)), null, null);
            }

            traces.Add(new InkTrace(null, pen, points, null, null));
        }

        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddInk(traces);
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        return saved.ToArray();
    }

    private static byte[] Glb(int binaryBytes)
    {
        byte[] json = Encoding.UTF8.GetBytes("{\"asset\":{\"version\":\"2.0\"},\"meshes\":[{\"primitives\":[]}],\"buffers\":[{\"byteLength\":4}]}   ");
        int jsonLength = json.Length / 4 * 4;
        byte[] model = new byte[12 + 8 + jsonLength + 8 + binaryBytes];
        "glTF"u8.CopyTo(model);
        BitConverter.TryWriteBytes(model.AsSpan(4), 2);
        BitConverter.TryWriteBytes(model.AsSpan(8), model.Length);
        BitConverter.TryWriteBytes(model.AsSpan(12), jsonLength);
        "JSON"u8.CopyTo(model.AsSpan(16));
        json.AsSpan(0, jsonLength).CopyTo(model.AsSpan(20));
        BitConverter.TryWriteBytes(model.AsSpan(20 + jsonLength), binaryBytes);
        "BIN\0"u8.CopyTo(model.AsSpan(24 + jsonLength));
        return model;
    }
}
