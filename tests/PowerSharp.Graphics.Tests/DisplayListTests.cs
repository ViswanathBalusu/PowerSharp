// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Threading;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using ClosedPayloads = PowerSharp.Graphics.Commands.CommandPayloads;
using ClosedResources = PowerSharp.Graphics.Resources.DisplayListResources<PowerSharp.Graphics.Paths.Path, PowerSharp.Graphics.Paints.Paint, PowerSharp.Graphics.Paths.StrokeStyle, object, object, PowerSharp.Graphics.SubList, object, object>;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DLS-001")]
[Requirement("IR-DLS-004")]
[Requirement("IR-DLS-006")]
public sealed class DisplayListTests
{
    private const int ThreadCount = 8;

    private static readonly SizeF s_slideSize = new(960f, 540f);
    private static readonly PageInfo s_info = new(PageKind.Slide, 2, "Slide 3", "en-US", "slide:258");
    private static readonly Matrix3x2 s_transform = new(0.5f, 0.25f, -0.25f, 0.5f, 10.5f, -3f);
    private static readonly Opcode[] s_tagOpcodes = [Opcode.BeginTag, Opcode.EndTag];
    private static readonly string[] s_displayListMethods = ["GetCommandBounds", "ToString"];
    private static readonly Path s_path0 = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).Close().ToPath();
    private static readonly Path s_path1 = new PathBuilder().MoveTo(new Vector2(1f, 1f)).QuadTo(new Vector2(5f, 9f), new Vector2(9f, 1f)).ToPath();

    private static ClosedResources CreateResources()
    {
        return new ClosedResources(
            ResourceTable.Create<PathId, Path>([s_path0, s_path1]),
            ResourceTable.Create<PaintId, Paint>([new SolidPaint(new ColorF(1f, 0f, 0f, 1f)), new SolidPaint(new ColorF(0f, 0f, 1f, 1f))]),
            ResourceTable.Create<StrokeId, StrokeStyle>([StrokeStyle.Hairline]),
            ResourceTable.Create<ImageId, object>(["photo"]),
            ResourceTable.Create<GlyphRunId, object>(["Hello"]),
            ResourceTable.Create<SubListId, SubList>([new SubList([], CommandPayloads.EmptyInstance, 1)]),
            ResourceTable.Create<LinkId, object>(["https://example.org/"]),
            ResourceTable.Create<TagId, object>(["P"]));
    }

    // One command of every opcode, balanced, with payloads and bounds; built the way the builder will build it.
    private static DisplayList CreateList(bool withBounds = true)
    {
        var writer = new CommandPayloadWriter();
        Command[] commands =
        [
            writer.BeginElement("slide:258/shape:4"),
            Command.BeginTag(new TagId(0)),
            writer.PushTransform(s_transform),
            Command.PushClip(new PathId(1), FillRule.EvenOdd, antialias: true),
            writer.PushLayer(new LayerParams(0.5f, BlendMode.Multiply)),
            Command.FillPath(new PathId(0), new PaintId(0), FillRule.NonZero),
            Command.StrokePath(new PathId(0), new StrokeId(0), new PaintId(1)),
            writer.DrawImage(new ImageId(0), s_transform, new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bicubic, 0.75f),
            writer.DrawGlyphRun(new GlyphRunId(0), new PaintId(0), new StrokeId(0), new PaintId(1)),
            writer.DrawList(new SubListId(0), Matrix3x2.CreateScale(2f)),
            Command.PopLayer(),
            Command.PushClipGlyphs(new GlyphRunId(0)),
            Command.PopClip(),
            Command.PopClip(),
            Command.PopTransform(),
            Command.EndTag(),
            Command.BeginArtifact(ArtifactKind.Background),
            Command.EndArtifact(),
            Command.Link(new PathId(1), new LinkId(0)),
            Command.EndElement(),
        ];

        RectangleF[] bounds = withBounds
            ? [.. commands.Select((_, i) => new RectangleF(i, 2f * i, 10f + i, 20f))]
            : [];
        return new DisplayList(s_slideSize, new ColorF(1f, 1f, 1f, 1f), s_info, commands, bounds, CreateResources(), writer.Build());
    }

    // Reads every field of every command, every bound and every resource the commands refer to, as text.
    private static string Describe(DisplayList list)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{list.PageSize} {list.Background} {list.Info} {list.CommandCount}\n");
        ClosedPayloads payloads = list.Payloads;
        ClosedResources resources = list.Resources;
        ReadOnlySpan<Command> commands = list.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            Command command = commands[i];
            text.Append(CultureInfo.InvariantCulture, $"{i} {command} {list.GetCommandBounds(i)} ");
            object view = command.Opcode switch
            {
                Opcode.PushTransform => command.AsPushTransform(payloads),
                Opcode.PushClip => command.AsPushClip(),
                Opcode.PushClipGlyphs => command.AsPushClipGlyphs(),
                Opcode.PushLayer => command.AsPushLayer(payloads),
                Opcode.FillPath => $"{command.AsFillPath()} {resources[command.AsFillPath().Path]} {resources[command.AsFillPath().Paint]}",
                Opcode.StrokePath => $"{command.AsStrokePath()} {resources[command.AsStrokePath().Stroke]}",
                Opcode.DrawImage => $"{command.AsDrawImage(payloads)} {resources[command.AsDrawImage(payloads).Image]}",
                Opcode.DrawGlyphRun => $"{command.AsDrawGlyphRun(payloads)} {resources[command.AsDrawGlyphRun(payloads).GlyphRun]}",
                Opcode.DrawList => $"{command.AsDrawList(payloads)} {resources[command.AsDrawList(payloads).SubList]}",
                Opcode.BeginTag => $"{command.AsBeginTag()} {resources[command.AsBeginTag().Tag]}",
                Opcode.BeginArtifact => command.AsBeginArtifact(),
                Opcode.Link => $"{command.AsLink()} {resources[command.AsLink().Target]}",
                Opcode.BeginElement => command.AsBeginElement(payloads),
                _ => "-",
            };
            text.Append(CultureInfo.InvariantCulture, $"{view}\n");
        }

        return text.ToString();
    }

    [TestMethod]
    public void Properties_ReturnWhatTheListWasBuiltWith()
    {
        var writer = new CommandPayloadWriter();
        Command[] commands = [writer.PushTransform(s_transform), Command.FillPath(new PathId(1), new PaintId(0), FillRule.EvenOdd), Command.PopTransform()];
        RectangleF[] bounds = [new(1f, 2f, 3f, 4f), new(5f, 6f, 7f, 8f), new(1f, 2f, 3f, 4f)];
        ClosedResources resources = CreateResources();
        ClosedPayloads payloads = writer.Build();

        var list = new DisplayList(s_slideSize, new ColorF(0.25f, 0.5f, 0.75f, 1f), s_info, commands, bounds, resources, payloads);

        Assert.AreEqual(s_slideSize, list.PageSize);
        Assert.AreEqual(new ColorF(0.25f, 0.5f, 0.75f, 1f), list.Background);
        Assert.AreEqual(s_info, list.Info);
        Assert.AreEqual(3, list.CommandCount);
        CollectionAssert.AreEqual(commands, list.Commands.ToArray());
        Assert.IsTrue(list.HasCommandBounds);
        CollectionAssert.AreEqual(bounds, list.CommandBounds.ToArray());
        Assert.AreEqual(new RectangleF(5f, 6f, 7f, 8f), list.GetCommandBounds(1));
        Assert.AreSame(resources, list.Resources);
        Assert.AreSame(payloads, list.Payloads);
        Assert.AreEqual(s_transform, list.Commands[0].AsPushTransform(list.Payloads).Transform);
        Assert.AreSame(s_path1, list.Resources[list.Commands[1].AsFillPath().Path]);
    }

    [TestMethod]
    public void TransparentPageWithoutCommandsOrBounds_IsValid()
    {
        var list = new DisplayList(new SizeF(0f, 0f), null, default, [], [], CreateResources(), new CommandPayloadWriter().Build());

        Assert.IsNull(list.Background);
        Assert.AreEqual(0, list.CommandCount);
        Assert.IsTrue(list.Commands.IsEmpty);
        Assert.IsFalse(list.HasCommandBounds);
        Assert.IsTrue(list.CommandBounds.IsEmpty);
        Assert.AreEqual(new PageInfo(PageKind.Slide, 0, string.Empty), list.Info);
    }

    [TestMethod]
    public void GetCommandBounds_WithoutBoundsOrOutOfRange_Throws()
    {
        DisplayList withoutBounds = CreateList(withBounds: false);
        DisplayList withBounds = CreateList();

        Assert.ThrowsExactly<InvalidOperationException>(() => withoutBounds.GetCommandBounds(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => withBounds.GetCommandBounds(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => withBounds.GetCommandBounds(withBounds.CommandCount));
    }

    [TestMethod]
    public void Constructor_BoundsCountDifferentFromCommandCount_Throws()
    {
        Command[] commands = [Command.PopClip(), Command.PopClip()];
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(
            () => new DisplayList(s_slideSize, null, s_info, commands, [default], CreateResources(), new CommandPayloadWriter().Build()));

        Assert.AreEqual("commandBounds", error.ParamName);
        StringAssert.Contains(error.Message, "1 command bounds for 2 commands");
    }

    [TestMethod]
    public void Constructor_UndefinedOpcode_Throws()
    {
        Command[] commands = [Command.PopClip(), default];
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(
            () => new DisplayList(s_slideSize, null, s_info, commands, [], CreateResources(), new CommandPayloadWriter().Build()));

        Assert.AreEqual("commands", error.ParamName);
        StringAssert.Contains(error.Message, "Command 1 has the undefined opcode 0");
    }

    [TestMethod]
    [DataRow(float.NaN, 540f)]
    [DataRow(960f, float.PositiveInfinity)]
    [DataRow(-1f, 540f)]
    [DataRow(960f, -0.5f)]
    public void Constructor_InvalidPageSize_Throws(float width, float height)
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new DisplayList(new SizeF(width, height), null, s_info, [], [], CreateResources(), new CommandPayloadWriter().Build()));

        Assert.AreEqual("pageSize", error.ParamName);
    }

    [TestMethod]
    public void Constructor_NonFiniteBackground_Throws()
    {
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new DisplayList(s_slideSize, new ColorF(1f, float.NaN, 0f, 1f), s_info, [], [], CreateResources(), new CommandPayloadWriter().Build()));

        Assert.AreEqual("background", error.ParamName);
    }

    [TestMethod]
    public void Constructor_NullArgument_Throws()
    {
        ClosedResources resources = CreateResources();
        ClosedPayloads payloads = new CommandPayloadWriter().Build();

        Assert.AreEqual("commands", Assert.ThrowsExactly<ArgumentNullException>(() => new DisplayList(s_slideSize, null, s_info, null!, [], resources, payloads)).ParamName);
        Assert.AreEqual("commandBounds", Assert.ThrowsExactly<ArgumentNullException>(() => new DisplayList(s_slideSize, null, s_info, [], null!, resources, payloads)).ParamName);
        Assert.AreEqual("resources", Assert.ThrowsExactly<ArgumentNullException>(() => new DisplayList(s_slideSize, null, s_info, [], [], null!, payloads)).ParamName);
        Assert.AreEqual("payloads", Assert.ThrowsExactly<ArgumentNullException>(() => new DisplayList(s_slideSize, null, s_info, [], [], resources, null!)).ParamName);
    }

    [TestMethod]
    public void Commands_EnumerateWithoutAllocating()
    {
        DisplayList list = CreateList();
        int sum = SumOpcodes(list);

        long before = GC.GetAllocatedBytesForCurrentThread();
        sum += SumOpcodes(list);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.AreEqual(0L, after - before);
        Assert.IsGreaterThan(0, sum);
    }

    [TestMethod]
    public void EightThreads_ReadTheSameList_SeeIdenticalContent()
    {
        DisplayList list = CreateList();
        string expected = Describe(list);
        string[] results = new string[ThreadCount];
        using var start = new Barrier(ThreadCount);
        var threads = new Thread[ThreadCount];
        for (int t = 0; t < ThreadCount; t++)
        {
            int slot = t;
            threads[t] = new Thread(() =>
            {
                start.SignalAndWait();
                string last = string.Empty;
                for (int repeat = 0; repeat < 200; repeat++)
                {
                    last = Describe(list);
                }

                results[slot] = last;
            });
            threads[t].Start();
        }

        foreach (Thread thread in threads)
        {
            Assert.IsTrue(thread.Join(TimeSpan.FromMinutes(1)), "a reader thread did not finish");
        }

        for (int t = 0; t < ThreadCount; t++)
        {
            Assert.AreEqual(expected, results[t], $"thread {t}");
        }

        Assert.AreEqual(expected, Describe(list), "the list changed while it was read");
        StringAssert.Contains(expected, "slide:258/shape:4");
    }

    [TestMethod]
    public void PublicSurface_HasNoSettersOrMutableCollections()
    {
        Type[] types =
        [
            typeof(DisplayList), typeof(PageInfo), typeof(Command), typeof(ClosedResources),
            typeof(ResourceTable<PathId, object>), typeof(ClosedPayloads),
        ];

        foreach (Type type in types)
        {
            ImmutabilityAssert.IsImmutable(type);
        }
    }

    [TestMethod]
    public void PublicSurface_DisplayListHasNoPublicConstructorAndOnlyQueries()
    {
        Assert.IsEmpty(typeof(DisplayList).GetConstructors());
        Assert.IsTrue(typeof(DisplayList).IsSealed);

        string[] methods =
        [
            .. typeof(DisplayList).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName)
                .Select(m => m.Name)
                .Order(StringComparer.Ordinal),
        ];
        CollectionAssert.AreEqual(s_displayListMethods, methods);

        IEnumerable<string> settable = typeof(DisplayList).GetProperties().Where(p => p.SetMethod is not null).Select(p => p.Name);
        Assert.IsFalse(settable.Any(), string.Join(", ", settable));
    }

    [TestMethod]
    public void PublicSurface_ExposesNoSystemDrawingType()
    {
        foreach (Type type in new[] { typeof(DisplayList), typeof(PageInfo), typeof(PageKind) })
        {
            foreach (MemberInfo member in type.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public))
            {
                Type? memberType = member switch
                {
                    PropertyInfo property => property.PropertyType,
                    FieldInfo field => field.FieldType,
                    MethodInfo method => method.ReturnType,
                    _ => null,
                };
                Assert.IsFalse(memberType?.Namespace?.StartsWith("System.Drawing", StringComparison.Ordinal) == true, $"{type.Name}.{member.Name}");
            }
        }
    }

    [TestMethod]
    public void ToString_IsInvariant()
    {
        DisplayList list = new(new SizeF(960.5f, 540f), null, s_info, [Command.PopClip()], [], CreateResources(), new CommandPayloadWriter().Build());
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NumberDecimalSeparator = ",";
            odd.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = odd;

            Assert.AreEqual("Slide 2 \"Slide 3\" lang=en-US ref=slide:258: 960.5 x 540 pt, 1 commands", list.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public void DisplayListAssert_HasOpcodes_PassesOnTheExactSequenceAndNamesTheFirstDifference()
    {
        DisplayList list = new(s_slideSize, null, s_info, [Command.BeginTag(new TagId(0)), Command.EndTag()], [], CreateResources(), new CommandPayloadWriter().Build());

        DisplayListAssert.HasOpcodes(list, Opcode.BeginTag, Opcode.EndTag);
        CollectionAssert.AreEqual(s_tagOpcodes, DisplayListAssert.Opcodes(list));
        AssertFailedException differ = Assert.ThrowsExactly<AssertFailedException>(() => DisplayListAssert.HasOpcodes(list, Opcode.BeginTag, Opcode.PopClip));
        StringAssert.Contains(differ.Message, "differ at index 1");
        StringAssert.Contains(differ.Message, "Actual   (2): BeginTag, EndTag");
        AssertFailedException shorter = Assert.ThrowsExactly<AssertFailedException>(() => DisplayListAssert.HasOpcodes(list, Opcode.BeginTag));
        StringAssert.Contains(shorter.Message, "differ at index 1");
    }

    private static int SumOpcodes(DisplayList list)
    {
        int sum = 0;
        foreach (Command command in list.Commands)
        {
            sum += (int)command.Opcode;
        }

        return sum;
    }
}
