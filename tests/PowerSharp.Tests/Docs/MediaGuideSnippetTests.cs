// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guide/media-and-objects.md</c> (T15.23.02) and checks that the page is in step with it.</summary>
[TestClass]
public sealed partial class MediaGuideSnippetTests
{
    [TestMethod]
    public void GuideProgram_Runs()
    {
        byte[] mp4 = [0, 0, 0, 16, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2', 0, 0, 0, 0];
        byte[] wav = "RIFF$\0\0\0WAVEfmt "u8.ToArray();
        byte[] captions = "WEBVTT\n\n00:00.000 --> 00:01.000\nHello\n"u8.ToArray();
        byte[] workbook = [1, 2, 3, 4];
        byte[] glb = GuideModel();

        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(3.5));
        VideoFrame video = slide.Shapes.Shapes.AddVideo(mp4, bounds, "video/mp4");
        _ = video.Captions.AddWebVtt(new MemoryStream(captions), "English", "en");
        video.Playback = video.Playback with { Loop = true, FullScreen = false };
        video.Trim = new MediaTrim(TimeSpan.FromSeconds(1), TimeSpan.Zero);
        _ = video.AddBookmark("intro", TimeSpan.FromSeconds(2));
        AudioFrame sound = slide.Shapes.Shapes.AddAudio(wav, bounds, "audio/wav");
        OleObjectFrame sheet = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(workbook, "budget.xlsx"), bounds);
        using Stream data = ((EmbeddedOle)sheet.Source).Data.OpenNativeData();
        using var copy = new MemoryStream();
        data.CopyTo(copy);
        ActiveXControl player = slide.Controls.AddWindowsMediaPlayer(bounds, new Uri("media/film.mp4", UriKind.Relative));
        player.Name = "Player";
        Slide target = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        _ = slide.Shapes.Shapes.AddSlideZoom(target, bounds);
        Section section = presentation.Sections.Add("Details", target);
        _ = slide.Shapes.Shapes.AddSectionZoom(section, bounds);
        _ = slide.Shapes.Shapes.AddSummaryZoom([section], bounds);
        var pen = new InkBrush(null, ColorSpec.FromHex("C00000"), new Length(18_000), new Length(18_000), InkTip.Ellipse, new Ratio(0), false, false, false, true, InkEffect.None, null);
        var stroke = new InkTrace(null, pen, [new InkPoint(Length.FromInches(1), Length.FromInches(1), null, null), new InkPoint(Length.FromInches(3), Length.FromInches(2), null, null)], null, null);
        _ = slide.Shapes.Shapes.AddInk([stroke]);
        Model3DFrame model = slide.Shapes.Shapes.AddModel3D(new MemoryStream(glb), bounds);
        int meshes = model.Info.Meshes;

        Assert.AreEqual(4L, copy.Length);
        Assert.IsNotNull(sound);
        Assert.AreEqual(1, meshes);
        Assert.HasCount(1, slide.Controls);
    }

    [TestMethod]
    public void GuideCode_IsTheCodeThatThisTestCompiles()
    {
        var compiled = File.ReadAllLines(RepositoryFiles.Path("tests/PowerSharp.Tests/Docs/MediaGuideSnippetTests.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] blocks = [.. CodeBlock().Matches(File.ReadAllText(RepositoryFiles.Path("docs/guide/media-and-objects.md"))).Select(static match => match.Groups[1].Value)];

        Assert.AreNotEqual(0, blocks.Length);
        foreach (string line in blocks.SelectMany(static block => block.Split('\n')).Select(static line => line.Trim()))
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    // The smallest model with one mesh.
    private static byte[] GuideModel()
    {
        byte[] json = Encoding.UTF8.GetBytes("{\"asset\":{\"version\":\"2.0\"},\"meshes\":[{\"primitives\":[]}]}  ");
        int length = json.Length / 4 * 4;
        byte[] model = new byte[20 + length];
        "glTF"u8.CopyTo(model);
        model[4] = 2;
        model[8] = (byte)model.Length;
        model[12] = (byte)length;
        "JSON"u8.CopyTo(model.AsSpan(16));
        json.AsSpan(0, length).CopyTo(model.AsSpan(20));
        return model;
    }
}
