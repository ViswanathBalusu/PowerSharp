// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;
using TableSet = PowerSharp.Graphics.Resources.DisplayListResources<PowerSharp.Graphics.Paths.Path, PowerSharp.Graphics.Paints.Paint, PowerSharp.Graphics.Paths.StrokeStyle, object, object, PowerSharp.Graphics.SubList, object, object>;

namespace PowerSharp.Rendering.Tests.Raster.Execution;

/// <summary>The check of a display list before the rasterizer draws it (T25.08.02, FR-RAS-004).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-004")]
public sealed class DisplayListValidatorTests
{
    private static readonly ConstructorInfo s_subListConstructor = typeof(SubList).GetConstructor(
        BindingFlags.Instance | BindingFlags.NonPublic,
        [typeof(Command[]), typeof(CommandPayloads), typeof(int)])!;

    private static readonly Path s_square = new PathBuilder()
        .MoveTo(new Vector2(0f, 0f))
        .LineTo(new Vector2(10f, 0f))
        .LineTo(new Vector2(10f, 10f))
        .LineTo(new Vector2(0f, 10f))
        .Close()
        .ToPath();

    private static readonly SolidPaint s_red = new(new ColorF(1f, 0f, 0f, 1f));

    // A raw command is written as the 16 bytes of its layout (spec 03 section 4.1: opcode byte, flags byte, two bytes of padding, three
    // 32-bit operands), the way a decoder reads it; the commands cannot be created by name outside the graphics assembly.
    private static Command Raw(Opcode opcode, int operand0 = 0, int operand1 = 0, int operand2 = 0, byte flags = 0)
    {
        byte[] bytes = new byte[16];
        bytes[0] = (byte)opcode;
        bytes[1] = flags;
        BitConverter.TryWriteBytes(bytes.AsSpan(4, 4), operand0);
        BitConverter.TryWriteBytes(bytes.AsSpan(8, 4), operand1);
        BitConverter.TryWriteBytes(bytes.AsSpan(12, 4), operand2);
        return MemoryMarshal.Read<Command>(bytes);
    }

    private static TableSet Tables(
        int paths = 0,
        int paints = 0,
        int strokes = 0,
        int images = 0,
        int glyphRuns = 0,
        SubList[]? subLists = null,
        int links = 0,
        int tags = 0,
        Paint[]? paintTable = null)
    {
        var pathValues = new Path[paths];
        Array.Fill(pathValues, s_square);
        Paint[] paintValues = paintTable ?? new Paint[paints];
        if (paintTable is null)
        {
            Array.Fill(paintValues, s_red);
        }

        var strokeValues = new StrokeStyle[strokes];
        Array.Fill(strokeValues, new StrokeStyle(1f));
        return new TableSet(
            ResourceTable.Create<PathId, Path>(pathValues),
            ResourceTable.Create<PaintId, Paint>(paintValues),
            ResourceTable.Create<StrokeId, StrokeStyle>(strokeValues),
            ResourceTable.Create<ImageId, object>(NewObjects(images)),
            ResourceTable.Create<GlyphRunId, object>(NewObjects(glyphRuns)),
            ResourceTable.Create<SubListId, SubList>(subLists ?? []),
            ResourceTable.Create<LinkId, object>(NewObjects(links)),
            ResourceTable.Create<TagId, object>(NewObjects(tags)));
    }

    private static object[] NewObjects(int count)
    {
        object[] values = new object[count];
        for (int i = 0; i < count; i++)
        {
            values[i] = new object();
        }

        return values;
    }

    private static SubList NewSubList(CommandPayloads payloads, params Command[] commands)
    {
        return (SubList)s_subListConstructor.Invoke([commands, payloads, 1]);
    }

    // A real list whose side tables hold one matrix (index 0) and one layer (index 0); its payloads give raw commands something to refer to.
    private static CommandPayloads PayloadsWithMatrixAndLayer(LayerParams? layer = null, int issuedSubLists = 0)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        for (int i = 0; i < issuedSubLists; i++)
        {
            DisplayListBuilder sub = builder.BeginSubList();
            sub.FillPath(sub.AddPath(s_square), sub.AddPaint(s_red));
            _ = sub.EndSubList();
        }
        builder.PushTransform(Matrix3x2.CreateTranslation(1f, 2f));
        builder.PushLayer(layer ?? new LayerParams(0.5f));
        builder.FillPath(path, paint);
        builder.PopLayer();
        builder.PopTransform();
        CommandPayloads payloads = builder.Build().Payloads;
        Assert.AreEqual(1, payloads.MatrixCount);
        Assert.AreEqual(1, payloads.LayerCount);
        return payloads;
    }

    private static ArgumentException Reject(
        Command[] commands,
        CommandPayloads payloads,
        TableSet tables)
    {
        return Assert.ThrowsExactly<ArgumentException>(() => DisplayListValidator.Validate(commands, payloads, tables));
    }

    [TestMethod]
    public void CommandLayout_IsSixteenBytes()
    {
        // The raw commands of these tests rely on the documented layout.
        Assert.AreEqual(16, Unsafe.SizeOf<Command>());
        Command command = Raw(Opcode.FillPath, 3, 4, 5, 1);
        Assert.AreEqual(Opcode.FillPath, command.Opcode);
        Assert.AreEqual(3, command.AsFillPath().Path.Index);
        Assert.AreEqual(4, command.AsFillPath().Paint.Index);
        Assert.AreEqual(FillRule.EvenOdd, command.AsFillPath().FillRule);
    }

    // ------------------------------------------------------------------ valid lists

    [TestMethod]
    public void EmptyStream_Passes()
    {
        DisplayListValidator.Validate([], CommandPayloadsOfEmptyList(), Tables());
    }

    private static CommandPayloads CommandPayloadsOfEmptyList()
    {
        return new DisplayListBuilder(new SizeF(10f, 10f)).Build().Payloads;
    }

    [TestMethod]
    public void BuilderMadeList_WithEveryKindOfScopeAndSubList_Passes()
    {
        var builder = new DisplayListBuilder(new SizeF(200f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId red = builder.AddPaint(s_red);
        StrokeId stroke = builder.AddStroke(new StrokeStyle(2f));

        DisplayListBuilder tile = builder.BeginSubList();
        tile.FillPath(tile.AddPath(s_square), tile.AddPaint(s_red));
        SubListId tileId = tile.EndSubList();

        DisplayListBuilder inner = builder.BeginSubList();
        inner.DrawList(tileId);
        inner.StrokePath(inner.AddPath(s_square), inner.AddStroke(new StrokeStyle(1f)), inner.AddPaint(s_red));
        SubListId innerId = inner.EndSubList();

        PaintId pattern = builder.AddPaint(PatternPaint.FromSubList(tileId, new RectangleF(0f, 0f, 10f, 10f)));
        LayerParams masked = new(0.5f, mask: SoftMask.CreateAlpha(innerId));

        using (builder.Transform(Matrix3x2.CreateScale(2f)))
        using (builder.Clip(path))
        using (builder.Layer(masked))
        using (builder.Element("slide[1]/shape[1]"))
        using (builder.Artifact(ArtifactKind.Background))
        {
            builder.FillPath(path, pattern);
            builder.StrokePath(path, stroke, red);
            builder.DrawList(innerId, Matrix3x2.CreateTranslation(5f, 5f));
            builder.DrawList(innerId);
        }

        DisplayList page = builder.Build();

        Assert.IsGreaterThan(10, page.CommandCount);
        DisplayListValidator.Validate(page);
    }

    [TestMethod]
    public void Validate_NullPage_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DisplayListValidator.Validate(null!));
    }

    [TestMethod]
    public void PushClipGlyphs_IsClosedByPopClip()
    {
        Command[] commands = [Raw(Opcode.PushClipGlyphs, 0), Raw(Opcode.PopClip)];

        DisplayListValidator.Validate(commands, CommandPayloadsOfEmptyList(), Tables(glyphRuns: 1));
    }

    [TestMethod]
    public void Diamond_AndRepeatedReferences_AreNotCycles()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        // 3 is the leaf; 1 and 2 both draw it twice; 0 draws 1 and 2.
        SubList leaf = NewSubList(payloads);
        SubList left = NewSubList(payloads, Raw(Opcode.DrawList, 3, 0), Raw(Opcode.DrawList, 3, 0));
        SubList right = NewSubList(payloads, Raw(Opcode.DrawList, 3, 0), Raw(Opcode.DrawList, 3, 0));
        SubList top = NewSubList(payloads, Raw(Opcode.DrawList, 1, 0), Raw(Opcode.DrawList, 2, 0), Raw(Opcode.DrawList, 1, 0));

        DisplayListValidator.Validate([Raw(Opcode.DrawList, 0, 0), Raw(Opcode.DrawList, 3, 0)], payloads, Tables(subLists: [top, left, right, leaf]));
    }

    [TestMethod]
    public void LongChainOfSubLists_DoesNotExhaustTheStack()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        const int Count = 20_000;
        var chain = new SubList[Count];
        for (int i = 0; i < Count; i++)
        {
            chain[i] = i == Count - 1 ? NewSubList(payloads) : NewSubList(payloads, Raw(Opcode.DrawList, i + 1, 0));
        }

        DisplayListValidator.Validate([Raw(Opcode.DrawList, 0, 0)], payloads, Tables(subLists: chain));

        // The same chain closed into a ring is a cycle.
        chain[Count - 1] = NewSubList(payloads, Raw(Opcode.DrawList, 0, 0));
        ArgumentException exception = Reject([Raw(Opcode.DrawList, 0, 0)], payloads, Tables(subLists: chain));
        StringAssert.Contains(exception.Message, "cycle", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ValidList_AllocatesNothingOnceTheBuffersArePooled()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        SubList leaf = NewSubList(payloads, Raw(Opcode.FillPath, 0, 0), Raw(Opcode.PushTransform, 0), Raw(Opcode.PopTransform));
        SubList top = NewSubList(payloads, Raw(Opcode.DrawList, 1, 0), Raw(Opcode.PushLayer, 0), Raw(Opcode.DrawList, 1, 0), Raw(Opcode.PopLayer));
        Command[] commands =
        [
            Raw(Opcode.PushClip, 0),
            Raw(Opcode.DrawList, 0, 0),
            Raw(Opcode.FillPath, 0, 0),
            Raw(Opcode.StrokePath, 0, 0, 0),
            Raw(Opcode.PopClip),
        ];
        TableSet tables = Tables(paths: 1, paints: 1, strokes: 1, subLists: [top, leaf]);
        for (int i = 0; i < 50; i++)
        {
            DisplayListValidator.Validate(commands, payloads, tables);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            DisplayListValidator.Validate(commands, payloads, tables);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
    }

    // ------------------------------------------------------------------ scopes

    [TestMethod]
    public void PopLayer_WithoutOpenScope_IsRejectedWithCommandAndOpcode()
    {
        Command[] commands = [Raw(Opcode.FillPath, 0, 0), Raw(Opcode.PopLayer)];

        ArgumentException exception = Reject(commands, CommandPayloadsOfEmptyList(), Tables(paths: 1, paints: 1));

        Assert.AreEqual("commands", exception.ParamName);
        StringAssert.Contains(exception.Message, "Command 1 (PopLayer)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "no open scope", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ClosingCommand_OfAnotherKind_IsRejectedNamingBothScopes()
    {
        Command[] commands = [Raw(Opcode.PushTransform, 0), Raw(Opcode.PushLayer, 0), Raw(Opcode.PopTransform), Raw(Opcode.PopLayer)];

        ArgumentException exception = Reject(commands, PayloadsWithMatrixAndLayer(), Tables());

        StringAssert.Contains(exception.Message, "Command 2 (PopTransform)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "innermost open scope PushLayer (command 1)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "PopLayer closes", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ScopeLeftOpen_IsRejectedListingTheOpenScopesInnermostFirst()
    {
        Command[] commands = [Raw(Opcode.PushTransform, 0), Raw(Opcode.BeginArtifact, flags: 1), Raw(Opcode.EndArtifact), Raw(Opcode.PushClip, 0)];

        ArgumentException exception = Reject(commands, PayloadsWithMatrixAndLayer(), Tables(paths: 1));

        StringAssert.Contains(exception.Message, "2 scopes are still open", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "PushClip (command 3), PushTransform (command 0)", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ScopeLeftOpenInASubList_NamesTheSubList()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        SubList broken = NewSubList(payloads, Raw(Opcode.PushTransform, 0));

        ArgumentException exception = Reject([Raw(Opcode.DrawList, 0, 0)], payloads, Tables(subLists: [broken]));

        StringAssert.StartsWith(exception.Message, "Sub-list 0:", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "PushTransform (command 0)", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ClosingCommandsOfEveryKind_AreMatchedToTheirOwnOpeningCommand()
    {
        // Each closing opcode, used against a scope of another kind, is rejected.
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        Command[] openings = [Raw(Opcode.PushTransform, 0), Raw(Opcode.PushClip, 0), Raw(Opcode.PushLayer, 0), Raw(Opcode.BeginTag, 0), Raw(Opcode.BeginArtifact), Raw(Opcode.BeginElement, 0)];
        Opcode[] closings = [Opcode.PopTransform, Opcode.PopClip, Opcode.PopLayer, Opcode.EndTag, Opcode.EndArtifact, Opcode.EndElement];
        TableSet tables = Tables(paths: 1, tags: 1);
        for (int open = 0; open < openings.Length; open++)
        {
            for (int close = 0; close < closings.Length; close++)
            {
                Command[] commands = [openings[open], Raw(closings[close])];
                if (open == close)
                {
                    // A BeginElement needs an element ref, which the payloads of this test do not hold.
                    if (open != 5)
                    {
                        DisplayListValidator.Validate(commands, payloads, tables);
                    }
                }
                else
                {
                    Assert.ThrowsExactly<ArgumentException>(() => DisplayListValidator.Validate(commands, payloads, tables), $"{openings[open].Opcode} closed by {closings[close]}");
                }
            }
        }
    }

    // ------------------------------------------------------------------ resource IDs

    [TestMethod]
    public void DanglingPaint_IsRejectedNamingTheCommandTheOpcodeAndTheId()
    {
        Command[] commands = [Raw(Opcode.FillPath, 0, 0), Raw(Opcode.FillPath, 0, 5)];

        ArgumentException exception = Reject(commands, CommandPayloadsOfEmptyList(), Tables(paths: 1, paints: 1));

        Assert.AreEqual("commands", exception.ParamName);
        StringAssert.Contains(exception.Message, "Command 1 (FillPath)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "paint ID 5", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "has 1 paints", StringComparison.Ordinal);
    }

    [TestMethod]
    public void StrokeIdUsedAsPaint_IsRejected()
    {
        // The stroke table has three entries, so ID 2 is a valid stroke; the paint table has one, so ID 2 is no paint.
        Command[] commands = [Raw(Opcode.StrokePath, 0, 2, 2)];

        ArgumentException exception = Reject(commands, CommandPayloadsOfEmptyList(), Tables(paths: 1, paints: 1, strokes: 3));

        StringAssert.Contains(exception.Message, "Command 0 (StrokePath)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "paint ID 2", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PaintIdUsedAsStroke_IsRejected()
    {
        Command[] commands = [Raw(Opcode.StrokePath, 0, 3, 0)];

        ArgumentException exception = Reject(commands, CommandPayloadsOfEmptyList(), Tables(paths: 1, paints: 5, strokes: 1));

        StringAssert.Contains(exception.Message, "stroke style ID 3", StringComparison.Ordinal);
    }

    [TestMethod]
    public void NegativeId_IsRejected()
    {
        Command[] commands = [Raw(Opcode.FillPath, -1, 0)];

        ArgumentException exception = Reject(commands, CommandPayloadsOfEmptyList(), Tables(paths: 1, paints: 1));

        StringAssert.Contains(exception.Message, "path ID -1", StringComparison.Ordinal);
    }

    [TestMethod]
    public void EmptyTable_RejectsEveryId()
    {
        Command[] commands = [Raw(Opcode.FillPath, 0, 0)];

        ArgumentException exception = Reject(commands, CommandPayloadsOfEmptyList(), Tables());

        StringAssert.Contains(exception.Message, "path ID 0", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "has 0 paths", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow(Opcode.PushClip, "path ID 4")]
    [DataRow(Opcode.PushClipGlyphs, "glyph run ID 4")]
    [DataRow(Opcode.BeginTag, "structure tag ID 4")]
    [DataRow(Opcode.DrawList, "sub-list ID 4")]
    public void DanglingSingleIdCommands_AreRejected(Opcode opcode, string expected)
    {
        // Operand 0 is the ID for these commands; DrawList's operand 1 is a matrix index of the payloads.
        Command[] commands = [Raw(opcode, 4, 0)];

        ArgumentException exception = Reject(commands, PayloadsWithMatrixAndLayer(), Tables(paths: 1, glyphRuns: 1, tags: 1, subLists: [NewSubList(PayloadsWithMatrixAndLayer())]));

        StringAssert.Contains(exception.Message, $"Command 0 ({opcode})", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, expected, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Link_WithDanglingRegionOrTarget_IsRejected()
    {
        CommandPayloads payloads = CommandPayloadsOfEmptyList();

        ArgumentException region = Reject([Raw(Opcode.Link, 2, 0)], payloads, Tables(paths: 2, links: 1));
        ArgumentException target = Reject([Raw(Opcode.Link, 0, 1)], payloads, Tables(paths: 2, links: 1));
        DisplayListValidator.Validate([Raw(Opcode.Link, 1, 0)], payloads, Tables(paths: 2, links: 1));

        StringAssert.Contains(region.Message, "Command 0 (Link): path ID 2", StringComparison.Ordinal);
        StringAssert.Contains(target.Message, "Command 0 (Link): link target ID 1", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Link_AndBeginTag_AreCheckedAgainstTheirOwnTables()
    {
        // A link ID that would be fine as a tag index is still rejected as a link.
        ArgumentException exception = Reject([Raw(Opcode.Link, 0, 1)], CommandPayloadsOfEmptyList(), Tables(paths: 1, links: 1, tags: 9));

        StringAssert.Contains(exception.Message, "link target ID 1", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DrawGlyphRun_WithPayloadIndexOutsideTheTables_IsRejected()
    {
        Command[] commands = [Raw(Opcode.DrawGlyphRun, 0, 3)];

        ArgumentException exception = Reject(commands, CommandPayloadsOfEmptyList(), Tables(glyphRuns: 1));

        StringAssert.Contains(exception.Message, "Command 0 (DrawGlyphRun)", StringComparison.Ordinal);
        Assert.IsNotNull(exception.InnerException);
    }

    // ------------------------------------------------------------------ payload indices and encodings

    [TestMethod]
    public void PayloadIndexOutsideTheSideTables_IsRejectedWithTheRawCommand()
    {
        Command[] commands = [Raw(Opcode.PushTransform, 7), Raw(Opcode.PopTransform)];

        ArgumentException exception = Reject(commands, PayloadsWithMatrixAndLayer(), Tables());

        Assert.AreEqual("commands", exception.ParamName);
        StringAssert.Contains(exception.Message, "Command 0 (PushTransform)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "PushTransform(flags 0, 7, 0, 0)", StringComparison.Ordinal);
        Assert.IsInstanceOfType<ArgumentException>(exception.InnerException);
    }

    [TestMethod]
    [DataRow(Opcode.PushLayer, 3, 0)]
    [DataRow(Opcode.DrawImage, 0, 0)]
    [DataRow(Opcode.DrawList, 0, 4)]
    [DataRow(Opcode.BeginElement, 2, 0)]
    public void PayloadIndexOfEveryPayloadCommand_IsChecked(Opcode opcode, int operand0, int operand1)
    {
        Command[] commands = [Raw(opcode, operand0, operand1)];

        ArgumentException exception = Reject(commands, PayloadsWithMatrixAndLayer(), Tables(images: 1, subLists: [NewSubList(PayloadsWithMatrixAndLayer())]));

        StringAssert.Contains(exception.Message, $"Command 0 ({opcode})", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow(Opcode.None)]
    [DataRow((Opcode)20)]
    [DataRow((Opcode)255)]
    public void UndefinedOpcode_IsRejected(Opcode opcode)
    {
        Command[] commands = [Raw(Opcode.PushTransform, 0), Raw(opcode)];

        ArgumentException exception = Reject(commands, PayloadsWithMatrixAndLayer(), Tables());

        StringAssert.Contains(exception.Message, "Command 1", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, $"opcode {(byte)opcode} is not defined", StringComparison.Ordinal);
    }

    [TestMethod]
    public void UndefinedFillRuleAndArtifactKind_AreRejected()
    {
        CommandPayloads payloads = CommandPayloadsOfEmptyList();
        TableSet tables = Tables(paths: 1, paints: 1);

        ArgumentException fill = Reject([Raw(Opcode.FillPath, 0, 0, flags: 6)], payloads, tables);
        ArgumentException clip = Reject([Raw(Opcode.PushClip, 0, flags: 0x13)], payloads, tables);
        ArgumentException artifact = Reject([Raw(Opcode.BeginArtifact, flags: 9)], payloads, tables);

        StringAssert.Contains(fill.Message, "fill rule 6", StringComparison.Ordinal);
        StringAssert.Contains(clip.Message, "fill rule 3", StringComparison.Ordinal);
        StringAssert.Contains(artifact.Message, "artifact kind 9", StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ IDs reached through payloads and paints

    [TestMethod]
    public void LayerClipPath_ThatTheTablesDoNotHold_IsRejected()
    {
        var builder = new DisplayListBuilder(new SizeF(10f, 10f));
        PathId clip = builder.AddPath(s_square);
        CommandPayloads payloads = PayloadsWithMatrixAndLayer(new LayerParams(0.5f, clipPathId: clip));

        ArgumentException exception = Reject([Raw(Opcode.PushLayer, 0), Raw(Opcode.PopLayer)], payloads, Tables());

        StringAssert.Contains(exception.Message, "Command 0 (PushLayer): path ID 0", StringComparison.Ordinal);
    }

    [TestMethod]
    public void LayerFillOverlayPaint_ThatTheTablesDoNotHold_IsRejected()
    {
        var effects = PowerSharp.Graphics.Effects.EffectStack.Create(new PowerSharp.Graphics.Effects.FillOverlayEffect(new PaintId(0)));
        CommandPayloads payloads = PayloadsWithMatrixAndLayer(new LayerParams(0.5f, effects: effects));

        ArgumentException exception = Reject([Raw(Opcode.PushLayer, 0), Raw(Opcode.PopLayer)], payloads, Tables());
        DisplayListValidator.Validate([Raw(Opcode.PushLayer, 0), Raw(Opcode.PopLayer)], payloads, Tables(paints: 1));

        StringAssert.Contains(exception.Message, "Command 0 (PushLayer): paint ID 0", StringComparison.Ordinal);
    }

    [TestMethod]
    public void LayerSoftMaskSubList_ThatTheTablesDoNotHold_IsRejected()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer(new LayerParams(0.5f, mask: SoftMask.CreateAlpha(new SubListId(2))), issuedSubLists: 3);

        ArgumentException exception = Reject([Raw(Opcode.PushLayer, 0), Raw(Opcode.PopLayer)], payloads, Tables());

        StringAssert.Contains(exception.Message, "Command 0 (PushLayer): sub-list ID 2", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PaintTableEntriesWithDanglingIds_AreRejected()
    {
        CommandPayloads payloads = CommandPayloadsOfEmptyList();
        Paint pattern = PatternPaint.FromSubList(new SubListId(3), new RectangleF(0f, 0f, 1f, 1f));
        Paint patternImage = PatternPaint.FromImage(new ImageId(1), new RectangleF(0f, 0f, 1f, 1f));
        Paint image = new ImagePaint(new ImageId(0));

        ArgumentException a = Reject([], payloads, Tables(paintTable: [s_red, pattern]));
        ArgumentException b = Reject([], payloads, Tables(images: 1, paintTable: [patternImage]));
        ArgumentException c = Reject([], payloads, Tables(paintTable: [s_red, s_red, image]));

        StringAssert.Contains(a.Message, "Paint 1 (Pattern) refers to sub-list ID 3", StringComparison.Ordinal);
        StringAssert.Contains(b.Message, "Paint 0 (Pattern) refers to image ID 1", StringComparison.Ordinal);
        StringAssert.Contains(c.Message, "Paint 2 (Image) refers to image ID 0", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DanglingIdInASubList_NamesTheSubListAndTheCommand()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        SubList good = NewSubList(payloads, Raw(Opcode.FillPath, 0, 0));
        SubList bad = NewSubList(payloads, Raw(Opcode.PushTransform, 0), Raw(Opcode.FillPath, 0, 9), Raw(Opcode.PopTransform));

        ArgumentException exception = Reject([Raw(Opcode.DrawList, 0, 0), Raw(Opcode.DrawList, 1, 0)], payloads, Tables(paths: 1, paints: 1, subLists: [good, bad]));

        StringAssert.Contains(exception.Message, "Sub-list 1, command 1 (FillPath): paint ID 9", StringComparison.Ordinal);
    }

    [TestMethod]
    public void SubListThatNothingReaches_IsNotRead()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        SubList unreachable = NewSubList(payloads, Raw(Opcode.PopLayer));

        DisplayListValidator.Validate([], payloads, Tables(subLists: [unreachable]));
    }

    // ------------------------------------------------------------------ cycles

    [TestMethod]
    public void SubListCycle_IsRejectedNamingTheSubListCommandAndOpcode()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        SubList first = NewSubList(payloads, Raw(Opcode.FillPath, 0, 0), Raw(Opcode.DrawList, 1, 0));
        SubList second = NewSubList(payloads, Raw(Opcode.DrawList, 0, 0));

        ArgumentException exception = Reject([Raw(Opcode.DrawList, 0, 0)], payloads, Tables(paths: 1, paints: 1, subLists: [first, second]));

        Assert.AreEqual("commands", exception.ParamName);
        StringAssert.Contains(exception.Message, "Sub-list 1, command 0 (DrawList)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "sub-list 0 is being drawn already", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "cycle", StringComparison.Ordinal);
    }

    [TestMethod]
    public void SubListThatDrawsItself_IsRejected()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        SubList self = NewSubList(payloads, Raw(Opcode.DrawList, 0, 0));

        ArgumentException exception = Reject([Raw(Opcode.DrawList, 0, 0)], payloads, Tables(subLists: [self]));

        StringAssert.Contains(exception.Message, "Sub-list 0, command 0 (DrawList)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "cycle", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CycleThroughAPatternPaintTile_IsRejected()
    {
        // The tile of the pattern is sub-list 0, and sub-list 0 fills with that pattern.
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        Paint pattern = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 4f, 4f));
        SubList tile = NewSubList(payloads, Raw(Opcode.FillPath, 0, 0));

        ArgumentException exception = Reject([Raw(Opcode.FillPath, 0, 0)], payloads, Tables(paths: 1, paintTable: [pattern], subLists: [tile]));

        StringAssert.Contains(exception.Message, "Sub-list 0, command 0 (FillPath)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "cycle", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CycleThroughASoftMask_IsRejected()
    {
        // Sub-list 0 opens a layer whose soft mask is sub-list 0.
        CommandPayloads payloads = PayloadsWithMatrixAndLayer(new LayerParams(0.5f, mask: SoftMask.CreateAlpha(new SubListId(0))), issuedSubLists: 1);
        SubList mask = NewSubList(payloads, Raw(Opcode.PushLayer, 0), Raw(Opcode.PopLayer));

        ArgumentException exception = Reject([Raw(Opcode.PushLayer, 0), Raw(Opcode.PopLayer)], payloads, Tables(subLists: [mask]));

        StringAssert.Contains(exception.Message, "Sub-list 0, command 0 (PushLayer)", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "cycle", StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ damaged input

    [TestMethod]
    public void RandomStreams_NeverThrowAnythingButArgumentException()
    {
        CommandPayloads payloads = PayloadsWithMatrixAndLayer();
        SubList a = NewSubList(payloads, Raw(Opcode.DrawList, 1, 0), Raw(Opcode.PushClip, 0), Raw(Opcode.PopClip));
        SubList b = NewSubList(payloads, Raw(Opcode.FillPath, 0, 0), Raw(Opcode.DrawList, 0, 0));
        TableSet tables = Tables(paths: 2, paints: 2, strokes: 1, images: 1, glyphRuns: 1, subLists: [a, b], links: 1, tags: 1);
        var random = new Random(20261211);
        int accepted = 0;
        for (int round = 0; round < 3000; round++)
        {
            var commands = new Command[random.Next(0, 12)];
            for (int i = 0; i < commands.Length; i++)
            {
                var opcode = (Opcode)random.Next(0, 22);
                commands[i] = Raw(opcode, random.Next(-1, 4), random.Next(-1, 4), random.Next(-1, 4), (byte)random.Next(0, 24));
            }

            try
            {
                DisplayListValidator.Validate(commands, payloads, tables);
                accepted++;
            }
            catch (ArgumentException)
            {
                // The expected answer for damaged input.
            }
        }

        // The empty stream and the streams of balanced nothing are among the accepted ones; the test would be empty if everything failed.
        Assert.IsGreaterThan(0, accepted);
    }
}
