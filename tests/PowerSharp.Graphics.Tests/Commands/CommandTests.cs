// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DLS-001")]
[Requirement("IR-DLS-004")]
public sealed class CommandTests
{
    private static readonly Matrix3x2 s_rotateAndMove = new(0.5f, 0.25f, -0.25f, 0.5f, 10.5f, -3f);
    private static readonly Matrix3x2 s_scale = Matrix3x2.CreateScale(2f, 3f);

    private static readonly (Opcode Opcode, byte Value)[] s_expectedOpcodes =
    [
        (Opcode.None, 0),
        (Opcode.PushTransform, 1),
        (Opcode.PopTransform, 2),
        (Opcode.PushClip, 3),
        (Opcode.PushClipGlyphs, 4),
        (Opcode.PopClip, 5),
        (Opcode.PushLayer, 6),
        (Opcode.PopLayer, 7),
        (Opcode.FillPath, 8),
        (Opcode.StrokePath, 9),
        (Opcode.DrawImage, 10),
        (Opcode.DrawGlyphRun, 11),
        (Opcode.DrawList, 12),
        (Opcode.BeginTag, 13),
        (Opcode.EndTag, 14),
        (Opcode.BeginArtifact, 15),
        (Opcode.EndArtifact, 16),
        (Opcode.Link, 17),
        (Opcode.BeginElement, 18),
        (Opcode.EndElement, 19),
    ];

    [TestMethod]
    public void Command_IsUnmanagedAndAtMost16Bytes()
    {
        Assert.IsFalse(RuntimeHelpers.IsReferenceOrContainsReferences<Command>());
        Assert.IsTrue(Unsafe.SizeOf<Command>() <= 16, $"Command is {Unsafe.SizeOf<Command>()} bytes");
        Assert.AreEqual(16, Unsafe.SizeOf<Command>());
        Assert.AreEqual(16, Marshal.SizeOf<Command>());
        Assert.IsFalse(RuntimeHelpers.IsReferenceOrContainsReferences<ImageDrawPayload>());
        Assert.IsFalse(RuntimeHelpers.IsReferenceOrContainsReferences<GlyphRunDrawPayload>());
        Assert.AreEqual(48, Unsafe.SizeOf<ImageDrawPayload>());
        Assert.AreEqual(12, Unsafe.SizeOf<GlyphRunDrawPayload>());
    }

    [TestMethod]
    public void Opcode_ListsEveryCommandOfSection41AndElementAnnotations_WithStableByteValues()
    {
        Assert.AreEqual(typeof(byte), Enum.GetUnderlyingType(typeof(Opcode)));
        Opcode[] values = Enum.GetValues<Opcode>();
        Assert.AreEqual(s_expectedOpcodes.Length, values.Length);
        for (int i = 0; i < s_expectedOpcodes.Length; i++)
        {
            Assert.AreEqual(s_expectedOpcodes[i].Opcode, values[i]);
            Assert.AreEqual(s_expectedOpcodes[i].Value, (byte)values[i], values[i].ToString());
        }

        Assert.AreEqual(Command.MaxOpcode, values[^1]);
    }

    [TestMethod]
    public void Default_HasOpcodeNoneAndNoView()
    {
        Command command = default;
        CommandPayloads payloads = new CommandPayloadWriter().Build();

        Assert.AreEqual(Opcode.None, command.Opcode);
        Assert.ThrowsExactly<InvalidOperationException>(() => command.AsFillPath());
        Assert.ThrowsExactly<InvalidOperationException>(() => command.AsPushTransform(payloads));
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void FillPath_ViewReturnsStoredFields(FillRule fillRule)
    {
        var command = Command.FillPath(new PathId(7), new PaintId(int.MaxValue), fillRule);

        Assert.AreEqual(Opcode.FillPath, command.Opcode);
        FillPathView view = command.AsFillPath();
        Assert.AreEqual(new PathId(7), view.Path);
        Assert.AreEqual(new PaintId(int.MaxValue), view.Paint);
        Assert.AreEqual(fillRule, view.FillRule);
    }

    [TestMethod]
    public void StrokePath_ViewReturnsStoredFields()
    {
        StrokePathView view = Command.StrokePath(new PathId(1), new StrokeId(2), new PaintId(3)).AsStrokePath();

        Assert.AreEqual(new PathId(1), view.Path);
        Assert.AreEqual(new StrokeId(2), view.Stroke);
        Assert.AreEqual(new PaintId(3), view.Paint);
    }

    [TestMethod]
    [DataRow(FillRule.NonZero, false)]
    [DataRow(FillRule.NonZero, true)]
    [DataRow(FillRule.EvenOdd, false)]
    [DataRow(FillRule.EvenOdd, true)]
    public void PushClip_ViewReturnsStoredFields(FillRule fillRule, bool antialias)
    {
        PushClipView view = Command.PushClip(new PathId(42), fillRule, antialias).AsPushClip();

        Assert.AreEqual(new PathId(42), view.Path);
        Assert.AreEqual(fillRule, view.FillRule);
        Assert.AreEqual(antialias, view.Antialias);
    }

    [TestMethod]
    public void InlineScopeViews_ReturnStoredFields()
    {
        Assert.AreEqual(new GlyphRunId(9), Command.PushClipGlyphs(new GlyphRunId(9)).AsPushClipGlyphs().GlyphRun);
        Assert.AreEqual(new TagId(4), Command.BeginTag(new TagId(4)).AsBeginTag().Tag);

        LinkView link = Command.Link(new PathId(5), new LinkId(6)).AsLink();
        Assert.AreEqual(new PathId(5), link.Region);
        Assert.AreEqual(new LinkId(6), link.Target);

        foreach (ArtifactKind kind in Enum.GetValues<ArtifactKind>())
        {
            Assert.AreEqual(kind, Command.BeginArtifact(kind).AsBeginArtifact().Kind);
        }
    }

    [TestMethod]
    public void FieldlessCommands_HaveTheirOpcodeAndZeroOperands()
    {
        (Command Command, Opcode Opcode)[] cases =
        [
            (Command.PopTransform(), Opcode.PopTransform),
            (Command.PopClip(), Opcode.PopClip),
            (Command.PopLayer(), Opcode.PopLayer),
            (Command.EndTag(), Opcode.EndTag),
            (Command.EndArtifact(), Opcode.EndArtifact),
            (Command.EndElement(), Opcode.EndElement),
        ];

        foreach ((Command command, Opcode opcode) in cases)
        {
            Assert.AreEqual(opcode, command.Opcode);
            Assert.AreEqual(0, command.Flags | command.Operand0 | command.Operand1 | command.Operand2, opcode.ToString());
        }
    }

    [TestMethod]
    public void PushTransformAndDrawList_ViewsReturnStoredMatrices()
    {
        var writer = new CommandPayloadWriter();
        Command push = writer.PushTransform(s_rotateAndMove);
        Command draw = writer.DrawList(new SubListId(3), s_scale);
        CommandPayloads payloads = writer.Build();

        Assert.AreEqual(s_rotateAndMove, push.AsPushTransform(payloads).Transform);
        DrawListView view = draw.AsDrawList(payloads);
        Assert.AreEqual(new SubListId(3), view.SubList);
        Assert.AreEqual(s_scale, view.Transform);
        Assert.AreEqual(2, payloads.MatrixCount);
    }

    [TestMethod]
    public void PushLayer_ViewReturnsStoredParameters()
    {
        var writer = new CommandPayloadWriter();
        Command first = writer.PushLayer(new LayerParams(0.5f));
        Command second = writer.PushLayer(new LayerParams(1f, BlendMode.Multiply, isolated: true));
        CommandPayloads payloads = writer.Build();

        Assert.AreEqual(new LayerParams(0.5f), first.AsPushLayer(payloads).Parameters);
        Assert.AreEqual(new LayerParams(1f, BlendMode.Multiply, isolated: true), second.AsPushLayer(payloads).Parameters);
        Assert.AreEqual(2, payloads.LayerCount);
    }

    [TestMethod]
    [DataRow(ImageInterpolation.Bilinear)]
    [DataRow(ImageInterpolation.Nearest)]
    [DataRow(ImageInterpolation.Bicubic)]
    [DataRow(ImageInterpolation.HighQuality)]
    public void DrawImage_ViewReturnsStoredFields(ImageInterpolation interpolation)
    {
        var writer = new CommandPayloadWriter();
        var source = new RectangleF(-0.25f, 0.125f, 1.5f, 0.75f);
        Command command = writer.DrawImage(new ImageId(11), s_rotateAndMove, source, interpolation, 0.375f);
        CommandPayloads payloads = writer.Build();

        DrawImageView view = command.AsDrawImage(payloads);

        Assert.AreEqual(new ImageId(11), view.Image);
        Assert.AreEqual(s_rotateAndMove, view.Transform);
        Assert.AreEqual(source, view.SourceRect);
        Assert.AreEqual(interpolation, view.Interpolation);
        Assert.AreEqual(0.375f, view.Opacity);
        Assert.AreEqual(1, payloads.ImageDrawCount);
    }

    [TestMethod]
    public void DrawGlyphRun_ViewReturnsFillAndStrokeOrNone()
    {
        var writer = new CommandPayloadWriter();
        Command fillOnly = writer.DrawGlyphRun(new GlyphRunId(1), new PaintId(2), null, null);
        Command strokeOnly = writer.DrawGlyphRun(new GlyphRunId(3), null, new StrokeId(4), new PaintId(5));
        Command both = writer.DrawGlyphRun(new GlyphRunId(6), new PaintId(0), new StrokeId(0), new PaintId(7));
        Command neither = writer.DrawGlyphRun(new GlyphRunId(8), null, null, null);
        CommandPayloads payloads = writer.Build();

        DrawGlyphRunView view = fillOnly.AsDrawGlyphRun(payloads);
        Assert.AreEqual(new GlyphRunId(1), view.GlyphRun);
        Assert.AreEqual(new PaintId(2), view.FillPaint);
        Assert.IsNull(view.Stroke);
        Assert.IsNull(view.StrokePaint);
        Assert.IsTrue(view.HasFill);
        Assert.IsFalse(view.HasStroke);

        view = strokeOnly.AsDrawGlyphRun(payloads);
        Assert.AreEqual(new GlyphRunId(3), view.GlyphRun);
        Assert.IsNull(view.FillPaint);
        Assert.AreEqual(new StrokeId(4), view.Stroke);
        Assert.AreEqual(new PaintId(5), view.StrokePaint);
        Assert.IsFalse(view.HasFill);
        Assert.IsTrue(view.HasStroke);

        view = both.AsDrawGlyphRun(payloads);
        Assert.AreEqual(new PaintId(0), view.FillPaint);
        Assert.AreEqual(new StrokeId(0), view.Stroke);
        Assert.AreEqual(new PaintId(7), view.StrokePaint);

        view = neither.AsDrawGlyphRun(payloads);
        Assert.AreEqual(new GlyphRunId(8), view.GlyphRun);
        Assert.IsFalse(view.HasFill || view.HasStroke);
        Assert.AreEqual(4, payloads.GlyphRunDrawCount);
    }

    [TestMethod]
    public void BeginElement_ViewReturnsStoredRef()
    {
        var writer = new CommandPayloadWriter();
        Command group = writer.BeginElement("slide[2]/sp[@id=4]");
        Command child = writer.BeginElement("slide[2]/sp[@id=4]/sp[@id=7]");
        CommandPayloads payloads = writer.Build();

        Assert.AreEqual("slide[2]/sp[@id=4]", group.AsBeginElement(payloads).ElementRef);
        Assert.AreEqual("slide[2]/sp[@id=4]/sp[@id=7]", child.AsBeginElement(payloads).ElementRef);
        Assert.AreEqual(2, payloads.ElementRefCount);
    }

    [TestMethod]
    public void Views_OnAnotherOpcode_ThrowInvalidOperationExceptionNamingBoth()
    {
        CommandPayloads payloads = new CommandPayloadWriter().Build();
        var fill = Command.FillPath(new PathId(0), new PaintId(0), FillRule.NonZero);
        var pop = Command.PopClip();

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => pop.AsFillPath());
        StringAssert.Contains(exception.Message, "PopClip");
        StringAssert.Contains(exception.Message, "FillPath");

        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsStrokePath());
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsPushClip());
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsPushClipGlyphs());
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsBeginTag());
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsBeginArtifact());
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsLink());
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsPushTransform(payloads));
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsPushLayer(payloads));
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsDrawImage(payloads));
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsDrawGlyphRun(payloads));
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsDrawList(payloads));
        Assert.ThrowsExactly<InvalidOperationException>(() => fill.AsBeginElement(payloads));
    }

    [TestMethod]
    public void SideTableViews_WithTablesOfAnotherList_ThrowArgumentException()
    {
        var writer = new CommandPayloadWriter();
        writer.PushTransform(Matrix3x2.Identity);
        Command second = writer.PushTransform(s_scale);
        Command image = writer.DrawImage(new ImageId(0), Matrix3x2.Identity, new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, 1f);
        Command run = writer.DrawGlyphRun(new GlyphRunId(0), new PaintId(0), null, null);
        Command layer = writer.PushLayer(LayerParams.Default);
        Command element = writer.BeginElement("e");
        CommandPayloads other = new CommandPayloadWriter().Build();

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => second.AsPushTransform(other));
        Assert.AreEqual("payloads", exception.ParamName);
        StringAssert.Contains(exception.Message, "matrix 1");
        Assert.ThrowsExactly<ArgumentException>(() => image.AsDrawImage(other));
        Assert.ThrowsExactly<ArgumentException>(() => run.AsDrawGlyphRun(other));
        Assert.ThrowsExactly<ArgumentException>(() => layer.AsPushLayer(other));
        Assert.ThrowsExactly<ArgumentException>(() => element.AsBeginElement(other));
        Assert.ThrowsExactly<ArgumentNullException>(() => second.AsPushTransform(null!));
    }

    [TestMethod]
    public void Factories_RejectNegativeIdsAndUndefinedValues()
    {
        var writer = new CommandPayloadWriter();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Command.FillPath(new PathId(-1), new PaintId(0), FillRule.NonZero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Command.FillPath(new PathId(0), new PaintId(0), (FillRule)2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Command.StrokePath(new PathId(0), new StrokeId(-5), new PaintId(0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Command.PushClip(new PathId(0), (FillRule)16, true));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Command.Link(new PathId(0), new LinkId(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Command.BeginArtifact((ArtifactKind)3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.DrawImage(new ImageId(0), Matrix3x2.Identity, default, (ImageInterpolation)4, 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.DrawGlyphRun(new GlyphRunId(0), new PaintId(-1), null, null));
        Assert.ThrowsExactly<ArgumentException>(() => writer.DrawGlyphRun(new GlyphRunId(0), null, new StrokeId(0), null));
        Assert.ThrowsExactly<ArgumentException>(() => writer.DrawGlyphRun(new GlyphRunId(0), null, null, new PaintId(0)));
        Assert.ThrowsExactly<ArgumentException>(() => writer.BeginElement(string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => writer.BeginElement(null!));
        Assert.AreEqual(0, writer.Build().ImageDrawCount + writer.Build().GlyphRunDrawCount + writer.Build().ElementRefCount);
    }

    [TestMethod]
    public void Equality_ComparesOpcodeAndAllOperands()
    {
        var a = Command.StrokePath(new PathId(1), new StrokeId(2), new PaintId(3));
        var same = Command.StrokePath(new PathId(1), new StrokeId(2), new PaintId(3));

        Assert.AreEqual(a, same);
        Assert.IsTrue(a == same);
        Assert.AreEqual(a.GetHashCode(), same.GetHashCode());
        Assert.IsTrue(a.Equals((object)same));
        Assert.AreNotEqual(a, Command.StrokePath(new PathId(1), new StrokeId(2), new PaintId(4)));
        Assert.IsTrue(a != Command.FillPath(new PathId(1), new PaintId(2), FillRule.NonZero));
        Assert.AreNotEqual(Command.PushClip(new PathId(1), FillRule.NonZero, true), Command.PushClip(new PathId(1), FillRule.NonZero, false));
        Assert.AreNotEqual(Command.FillPath(new PathId(1), new PaintId(2), FillRule.EvenOdd), Command.FillPath(new PathId(1), new PaintId(2), FillRule.NonZero));
        Assert.IsFalse(a.Equals("StrokePath"));
    }

    [TestMethod]
    public void Writer_Build_FreezesACopy()
    {
        var writer = new CommandPayloadWriter();
        Assert.AreSame(writer.Build(), new CommandPayloadWriter().Build(), "empty tables are shared");

        Command push = writer.PushTransform(s_scale);
        Command element = writer.BeginElement("first");
        CommandPayloads frozen = writer.Build();

        writer.PushTransform(Matrix3x2.Identity);
        writer.Clear();
        Command reused = writer.PushTransform(s_rotateAndMove);
        writer.BeginElement("second");

        Assert.AreEqual(1, frozen.MatrixCount);
        Assert.AreEqual(s_scale, push.AsPushTransform(frozen).Transform);
        Assert.AreEqual("first", element.AsBeginElement(frozen).ElementRef);
        Assert.AreEqual(push, reused, "the same index refers to another table after Clear");
        Assert.AreEqual(s_rotateAndMove, reused.AsPushTransform(writer.Build()).Transform);
    }

    [TestMethod]
    public void Enumerating_CommandsAndViews_DoesNotAllocate()
    {
        (Command[] commands, CommandPayloads payloads) = BuildSample();
        float checksum = Walk(commands, payloads);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < 100; round++)
        {
            checksum += Walk(commands, payloads);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0L, allocated);
        Assert.IsTrue(checksum > 0f);
    }

    [TestMethod]
    public void Commands_ReadFromEightThreads_GiveIdenticalResults()
    {
        (Command[] commands, CommandPayloads payloads) = BuildSample();
        string expected = Describe(commands, payloads);

        string[] results = new string[8];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            string last = string.Empty;
            for (int round = 0; round < 100; round++)
            {
                last = Describe(commands, payloads);
            }

            results[i] = last;
        });

        foreach (string result in results)
        {
            Assert.AreEqual(expected, result);
        }
    }

    [TestMethod]
    public void ToString_IsCultureInvariant()
    {
        var writer = new CommandPayloadWriter();
        Command image = writer.DrawImage(new ImageId(2), s_rotateAndMove, new RectangleF(0f, 0f, 0.5f, 1f), ImageInterpolation.Bicubic, 0.5f);
        Command list = writer.DrawList(new SubListId(1), s_rotateAndMove);
        Command push = writer.PushTransform(s_rotateAndMove);
        CommandPayloads payloads = writer.Build();

        CultureInfo original = CultureInfo.CurrentCulture;
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        comma.NumberFormat.NegativeSign = "~";
        try
        {
            CultureInfo.CurrentCulture = comma;
            Assert.AreEqual(
                "DrawImage img 2 [0.5 0.25; -0.25 0.5; 10.5 -3] src (0 0 0.5 1) Bicubic opacity 0.5",
                image.AsDrawImage(payloads).ToString());
            Assert.AreEqual("DrawList sub 1 [0.5 0.25; -0.25 0.5; 10.5 -3]", list.AsDrawList(payloads).ToString());
            Assert.AreEqual("PushTransform [0.5 0.25; -0.25 0.5; 10.5 -3]", push.AsPushTransform(payloads).ToString());
            Assert.AreEqual("FillPath(flags 1, 3, 4, 0)", Command.FillPath(new PathId(3), new PaintId(4), FillRule.EvenOdd).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static (Command[] Commands, CommandPayloads Payloads) BuildSample()
    {
        var writer = new CommandPayloadWriter();
        Command[] commands =
        [
            writer.BeginElement("slide[1]/sp[@id=2]"),
            writer.PushTransform(s_rotateAndMove),
            Command.PushClip(new PathId(0), FillRule.EvenOdd, true),
            writer.PushLayer(new LayerParams(0.25f, BlendMode.Screen)),
            Command.FillPath(new PathId(1), new PaintId(0), FillRule.NonZero),
            Command.StrokePath(new PathId(1), new StrokeId(0), new PaintId(1)),
            writer.DrawImage(new ImageId(0), s_scale, new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.HighQuality, 0.75f),
            writer.DrawGlyphRun(new GlyphRunId(0), new PaintId(0), new StrokeId(0), new PaintId(1)),
            writer.DrawList(new SubListId(0), s_scale),
            Command.BeginTag(new TagId(0)),
            Command.Link(new PathId(2), new LinkId(0)),
            Command.EndTag(),
            Command.BeginArtifact(ArtifactKind.Pagination),
            Command.EndArtifact(),
            Command.PopLayer(),
            Command.PopClip(),
            Command.PushClipGlyphs(new GlyphRunId(0)),
            Command.PopClip(),
            Command.PopTransform(),
            Command.EndElement(),
        ];
        return (commands, writer.Build());
    }

    // Reads every field of every command through its view; returns a number so the reads cannot be removed.
    private static float Walk(ReadOnlySpan<Command> commands, CommandPayloads payloads)
    {
        float sum = 0f;
        foreach (ref readonly Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    sum += command.AsPushTransform(payloads).Transform.M31;
                    break;
                case Opcode.PushClip:
                    PushClipView clip = command.AsPushClip();
                    sum += clip.Path.Index + (int)clip.FillRule + (clip.Antialias ? 1 : 0);
                    break;
                case Opcode.PushClipGlyphs:
                    sum += command.AsPushClipGlyphs().GlyphRun.Index;
                    break;
                case Opcode.PushLayer:
                    sum += command.AsPushLayer(payloads).Parameters.Opacity + (int)command.AsPushLayer(payloads).Parameters.Blend;
                    break;
                case Opcode.FillPath:
                    FillPathView fill = command.AsFillPath();
                    sum += fill.Path.Index + fill.Paint.Index + (int)fill.FillRule;
                    break;
                case Opcode.StrokePath:
                    StrokePathView stroke = command.AsStrokePath();
                    sum += stroke.Path.Index + stroke.Stroke.Index + stroke.Paint.Index;
                    break;
                case Opcode.DrawImage:
                    DrawImageView image = command.AsDrawImage(payloads);
                    sum += image.Image.Index + image.Opacity + image.Transform.M11 + image.SourceRect.Width + (int)image.Interpolation;
                    break;
                case Opcode.DrawGlyphRun:
                    DrawGlyphRunView run = command.AsDrawGlyphRun(payloads);
                    sum += run.GlyphRun.Index + (run.FillPaint?.Index ?? 0) + (run.Stroke?.Index ?? 0) + (run.StrokePaint?.Index ?? 0);
                    break;
                case Opcode.DrawList:
                    DrawListView list = command.AsDrawList(payloads);
                    sum += list.SubList.Index + list.Transform.M22;
                    break;
                case Opcode.BeginTag:
                    sum += command.AsBeginTag().Tag.Index;
                    break;
                case Opcode.BeginArtifact:
                    sum += (int)command.AsBeginArtifact().Kind;
                    break;
                case Opcode.Link:
                    LinkView link = command.AsLink();
                    sum += link.Region.Index + link.Target.Index;
                    break;
                case Opcode.BeginElement:
                    sum += command.AsBeginElement(payloads).ElementRef.Length;
                    break;
                default:
                    sum += 1f;
                    break;
            }
        }

        return sum;
    }

    private static string Describe(Command[] commands, CommandPayloads payloads)
    {
        return string.Join(
            "\n",
            Array.ConvertAll(commands, c => c.Opcode switch
            {
                Opcode.PushTransform => c.AsPushTransform(payloads).ToString(),
                Opcode.PushLayer => c.AsPushLayer(payloads).ToString(),
                Opcode.DrawImage => c.AsDrawImage(payloads).ToString(),
                Opcode.DrawGlyphRun => c.AsDrawGlyphRun(payloads).ToString(),
                Opcode.DrawList => c.AsDrawList(payloads).ToString(),
                Opcode.BeginElement => c.AsBeginElement(payloads).ToString(),
                _ => c.ToString(),
            }));
    }
}
