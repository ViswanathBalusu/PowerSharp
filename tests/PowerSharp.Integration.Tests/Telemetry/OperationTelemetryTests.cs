// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Integration.Tests.Telemetry;

/// <summary>T35.16.06: a load, a save, a decryption and a font resolution have a span, a duration and their bytes.</summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-ARC-085")]
[Requirement("NFR-NFR-271")]
public sealed class OperationTelemetryTests
{
    private const string BytesRead = PowerSharpTelemetry.InstrumentNames.BytesRead;
    private const string BytesWritten = PowerSharpTelemetry.InstrumentNames.BytesWritten;

    [TestMethod]
    public void Load_Path_HasASpanADurationAndTheBytes()
    {
        using var directory = new TestTempDirectory();
        byte[] deck = MinimalPptx.Transitional();
        string path = directory.WriteAllBytes("deck.pptx", deck);
        using var recorder = new TelemetryRecorder();

        using var presentation = Presentation.Load(path);

        AssertLoaded(recorder, deck);
    }

    [TestMethod]
    public void Load_StreamAndMemory_HaveOneSpanEach()
    {
        byte[] deck = MinimalPptx.Transitional();
        using var recorder = new TelemetryRecorder();

        using (var stream = new MemoryStream(deck))
        using (Presentation.Load(stream))
        {
        }

        using (Presentation.Load(new ReadOnlyMemory<byte>(deck)))
        {
        }

        Assert.AreSequenceEqual(["powersharp.load pptx", "powersharp.load pptx"], recorder.Durations());
        Assert.HasCount(2, recorder.Spans.Where(static span => span.OperationName == "powersharp.load"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task LoadAsync_HasASpanAndGivesTheCallerItsActivityBack(bool seekable)
    {
        byte[] deck = MinimalPptx.Transitional();
        using var recorder = new TelemetryRecorder();
        using Activity caller = new Activity("caller").Start();
        await using var stream = new MemoryStream(deck);
        await using Stream source = seekable ? stream : TestStreams.NonSeekable(stream);

        ValueTask<Presentation> loading = Presentation.LoadAsync(source);

        Assert.AreSame(caller, Activity.Current);
        await using Presentation presentation = await loading;
        Assert.AreSame(caller, Activity.Current);
        AssertLoaded(recorder, deck);
        Assert.AreEqual(caller.SpanId, recorder.Spans.Single(static span => span.OperationName == "powersharp.load").ParentSpanId);
    }

    [TestMethod]
    [DataRow("stream")]
    [DataRow("forward-only")]
    [DataRow("async")]
    [DataRow("async-forward-only")]
    [DataRow("path")]
    public async Task Save_HasASpanADurationAndTheBytes(string how)
    {
        using var directory = new TestTempDirectory();
        string path = directory.GetPath("saved.pptx");
        using var presentation = Presentation.Load(new ReadOnlyMemory<byte>(MinimalPptx.Transitional()));
        await using var output = new MemoryStream();
        await using Stream target = how.EndsWith("forward-only", StringComparison.Ordinal) ? TestStreams.NonSeekable(output) : output;

        // What was there before is not counted.
        output.Write([1, 2, 3]);
        using var recorder = new TelemetryRecorder();

        if (how == "path")
        {
            presentation.Save(path);
        }
        else if (how.StartsWith("async", StringComparison.Ordinal))
        {
            await presentation.SaveAsync(target, DocumentFormat.Pptx);
        }
        else
        {
            presentation.Save(target, DocumentFormat.Pptx);
        }

        long size = how == "path" ? new FileInfo(path).Length : output.Length - 3;
        Activity span = recorder.Spans.Single(static span => span.OperationName == "powersharp.save");
        Assert.AreEqual("pptx", span.GetTagItem(PowerSharpTelemetry.TagNames.Format));
        Assert.AreEqual(1, span.GetTagItem(PowerSharpTelemetry.TagNames.PageCount));
        Assert.AreEqual(ActivityStatusCode.Unset, span.Status);
        Assert.AreEqual((double)size, recorder.Sum(BytesWritten));
        Assert.AreSequenceEqual(["powersharp.save pptx"], recorder.Durations());
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx, "pptx")]
    [DataRow(DocumentFormat.Odp, "odp")]
    [DataRow(DocumentFormat.Ppt, "ppt")]
    public void EncryptedFile_HasADecryptionInsideTheLoad(DocumentFormat format, string token)
    {
        byte[] encrypted = Encrypted(format);
        using var recorder = new TelemetryRecorder();
        using var password = SecretValue.FromChars("right");

        using (Presentation.Load(new ReadOnlyMemory<byte>(encrypted), new LoadOptions { Password = password }))
        {
        }

        Activity load = recorder.Spans.Single(static span => span.OperationName == "powersharp.load");
        Activity decryption = recorder.Spans.Single(static span => span.OperationName == "powersharp.decrypt");
        Assert.AreEqual(load.SpanId, decryption.ParentSpanId);
        Assert.AreEqual(token, decryption.GetTagItem(PowerSharpTelemetry.TagNames.Format));
        Assert.AreEqual(ActivityStatusCode.Unset, load.Status);
        Assert.AreEqual(ActivityStatusCode.Unset, decryption.Status);
        Assert.AreSequenceEqual([$"powersharp.decrypt {token}", $"powersharp.load {token}"], recorder.Durations());
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Ppt)]
    public void WrongPassword_IsAFailureOfBothSpansAndHasNoDuration(DocumentFormat format)
    {
        byte[] encrypted = Encrypted(format);
        using var recorder = new TelemetryRecorder();
        using var password = SecretValue.FromChars("wrong");

        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => Presentation.Load(new ReadOnlyMemory<byte>(encrypted), new LoadOptions { Password = password }));

        foreach (string name in (string[])["powersharp.load", "powersharp.decrypt"])
        {
            Activity span = recorder.Spans.Single(span => span.OperationName == name);
            Assert.AreEqual(ActivityStatusCode.Error, span.Status, name);
            Assert.AreEqual(typeof(InvalidPasswordException).FullName, span.GetTagItem("error.type"), name);
            Assert.HasCount(1, span.Events.Where(static happened => happened.Name == "exception"), name);
        }

        Assert.IsEmpty(recorder.Durations());
    }

    [TestMethod]
    public void MissingFile_IsAFailureOfTheLoad()
    {
        using var directory = new TestTempDirectory();
        using var recorder = new TelemetryRecorder();

        _ = Assert.ThrowsExactly<FileNotFoundException>(() => Presentation.Load(directory.GetPath("missing.pptx")));

        Activity span = recorder.Spans.Single();
        Assert.AreEqual(ActivityStatusCode.Error, span.Status);
        Assert.AreEqual(typeof(FileNotFoundException).FullName, span.GetTagItem("error.type"));
    }

    [TestMethod]
    public void WrongArguments_StartNoSpan()
    {
        using var recorder = new TelemetryRecorder();

        _ = Assert.ThrowsExactly<ArgumentException>(() => Presentation.Load(string.Empty));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => Presentation.Load((Stream)null!));

        Assert.IsEmpty(recorder.Spans);
    }

    [TestMethod]
    public void Create_LoadsNoDocument()
    {
        using var recorder = new TelemetryRecorder();

        using (Presentation.Create())
        {
        }

        Assert.IsEmpty(recorder.Spans);
        Assert.IsEmpty(recorder.Durations());
    }

    [TestMethod]
    public void Render_ResolvesTheFontsInsideThePage()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(1)), "Text");

        // A font that was asked for before comes from a cache without a span, so this family is one that no other test uses.
        box.TextBody!.Paragraphs[0].Runs.First().Properties.Latin = new TextFont("Telemetry Resolution Sans");
        using var recorder = new TelemetryRecorder();

        using RenderedImage image = slide.RenderToImage();

        IReadOnlyList<Activity> spans = recorder.Spans;
        Assert.HasCount(1, spans.Where(static span => span.OperationName == "powersharp.render.page"));
        Activity[] fonts = [.. spans.Where(static span => span.OperationName == "powersharp.font.resolve")];
        Assert.IsNotEmpty(fonts);
        Assert.HasCount(fonts.Length, recorder.Durations().Where(static duration => duration == "powersharp.font.resolve"));
        Assert.HasCount(1, recorder.Durations().Where(static duration => duration == "powersharp.render.page"));
    }

    private static void AssertLoaded(TelemetryRecorder recorder, byte[] deck)
    {
        Activity span = recorder.Spans.Single(static span => span.OperationName == "powersharp.load");
        Assert.AreEqual("pptx", span.GetTagItem(PowerSharpTelemetry.TagNames.Format));
        Assert.AreEqual(1, span.GetTagItem(PowerSharpTelemetry.TagNames.PageCount));
        Assert.AreEqual(ActivityStatusCode.Unset, span.Status);
        Assert.AreSequenceEqual(["powersharp.load pptx"], recorder.Durations());
        Assert.IsGreaterThan(deck.Length / 2.0, recorder.Sum(BytesRead));
    }

    private static byte[] Encrypted(DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        using var password = SecretValue.FromChars("right");
        presentation.Security.SetPassword(password);
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }
}
