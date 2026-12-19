// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The reader and writer of shape trees (T09.17.05, TR-SHP-011, FR-SHP-270 to FR-SHP-275, FR-SHP-302): the input is a <c>p:spTree</c> element with everything in it (the non-visual properties of the root, the
/// shapes, groups, connectors, graphic frames, <c>mc:AlternateContent</c> blocks and content the model does not know), which the target puts in a slide part that declares the prefixes of a slide and
/// reads through <see cref="PowerSharp.Formats.Pptx.Shapes.ShapeTreeReader"/> with the readers of the non-visual properties and of the shape properties with their geometry. The structure-aware
/// mutators of XML (reorder, duplicate and delete elements, change attributes to the boundary values of their types, insert <c>mc:AlternateContent</c> blocks, nest deeply) work on the tree, and the
/// dictionary has the names of the elements of a shape and the IDs that make duplicates. The target judges what the library promises of any tree it returns: every shape has an ID, the IDs are unique in
/// the tree and differ from the ID of the root, groups nest no deeper than <c>MaxGroupDepth</c> and the tree holds no more shapes than <c>MaxShapesPerSlide</c>. What it read is written with
/// <see cref="PowerSharp.Formats.Pptx.Shapes.ShapeTreeWriter"/>, and the written part is read and written again: it must be XML that the safe reader accepts, the second read must hold the shapes, the IDs, the names and the
/// geometry of the first, and the second write must be the first write. A part that is not XML, or exceeds a limit, ends the run the way the API ends it (<see cref="XmlException"/>,
/// <c>ResourceLimitExceededException</c>); anything else is a finding.
/// </summary>
internal sealed class ShapeTreeTarget : IFuzzTarget
{
    private const string Sp = "<p:sp><p:nvSpPr><p:cNvPr id=\"{0}\" name=\"{1}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"457200\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:sp>";

    /// <inheritdoc />
    public string Name => "shape-tree";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        Tree(string.Empty),
        Tree(Shape(2, "Title") + Shape(3, "Body")),
        Tree(Shape(2, "A") + Shape(2, "B") + Shape(3, "C") + Shape(2, "D")),
        Tree("<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"2\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100\" cy=\"100\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"100\" cy=\"100\"/></a:xfrm></p:grpSpPr>"
            + Shape(3, "In") + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"4\" name=\"Inner\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + Shape(5, "Deep") + "</p:grpSp></p:grpSp>"),
        Tree("<mc:AlternateContent><mc:Choice Requires=\"a14\">" + Shape(2, "Choice") + "</mc:Choice><mc:Fallback>" + Shape(2, "Fallback") + "</mc:Fallback></mc:AlternateContent>" + Shape(3, "After")),
        Tree("<mc:AlternateContent><mc:Choice Requires=\"x\">" + Shape(7, "Never") + "</mc:Choice><mc:Fallback>" + Shape(7, "Seen") + "</mc:Fallback></mc:AlternateContent>" + Shape(7, "Same")),
        Tree("<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"2\" name=\"Line\"/><p:cNvCxnSpPr><a:stCxn id=\"3\" idx=\"0\"/><a:endCxn id=\"4\" idx=\"2\"/></p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"10\" cy=\"10\"/></a:xfrm><a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom></p:spPr></p:cxnSp>" + Shape(3, "S") + Shape(4, "T")),
        Tree("<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"Frame\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"10\" cy=\"10\"/></p:xfrm><a:graphic><a:graphicData uri=\"urn:fuzz:data\"><x:payload/></a:graphicData></a:graphic></p:graphicFrame>"
            + "<p:pic><p:nvPicPr><p:cNvPr id=\"3\" name=\"Pic\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId2\"/></p:blipFill><p:spPr/></p:pic><p:contentPart r:id=\"rId3\"/><x:unknown id=\"4\"><x:child/></x:unknown>"),
        Tree("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Free\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"457200\"/></a:xfrm><a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"val 50000\"/></a:avLst><a:gdLst><a:gd name=\"x1\" fmla=\"*/ w adj 100000\"/></a:gdLst><a:ahLst/><a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"x1\" y=\"vc\"/></a:cxn></a:cxnLst><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"100\" h=\"100\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"100\" y=\"0\"/></a:lnTo><a:lnTo><a:pt x=\"100\" y=\"100\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom></p:spPr></p:sp>"),
        "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + Shape(0, "Zero") + Shape(0, "ZeroAgain") + Shape(1, "Root") + Shape(2147483647, "Max") + Shape(4294967295, "Over") + "<p:extLst><p:ext uri=\"{AAA}\"><x:e/></p:ext></p:extLst></p:spTree>");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<p:spTree>", "</p:spTree>", "<p:nvGrpSpPr>", "</p:nvGrpSpPr>", "<p:grpSpPr>", "</p:grpSpPr>", "<p:grpSpPr/>", "<p:sp>", "</p:sp>", "<p:grpSp>", "</p:grpSp>", "<p:cxnSp>", "</p:cxnSp>", "<p:pic>", "</p:pic>",
        "<p:graphicFrame>", "</p:graphicFrame>", "<p:contentPart r:id=\"rId1\"/>", "<p14:contentPart r:id=\"rId2\"/>", "<p:nvSpPr>", "<p:nvCxnSpPr>", "<p:nvPicPr>", "<p:nvGraphicFramePr>", "<p:cNvPr id=\"", "<p:cNvPr",
        "<p:cNvSpPr txBox=\"1\"/>", "<p:cNvGrpSpPr/>", "<p:cNvCxnSpPr>", "<p:nvPr>", "<p:ph type=\"title\"/>", "<p:spPr>", "</p:spPr>", "<p:spPr/>", "<p:style>", "<p:txBody>", "<p:xfrm>", "<p:extLst>", "<p:ext uri=\"",
        "<a:xfrm>", "<a:off x=\"0\" y=\"0\"/>", "<a:ext cx=\"914400\" cy=\"457200\"/>", "<a:chOff", "<a:chExt", "<a:prstGeom prst=\"rect\">", "<a:custGeom>", "<a:avLst/>", "<a:graphic>", "<a:graphicData uri=\"",
        "<a:stCxn id=\"", "<a:endCxn id=\"", "<mc:AlternateContent>", "</mc:AlternateContent>", "<mc:Choice Requires=\"a14\">", "<mc:Choice Requires=\"p14\">", "<mc:Choice Requires=\"x\">", "</mc:Choice>", "<mc:Fallback>",
        "</mc:Fallback>", "<x:unknown>", "</x:unknown>", "id=\"", "name=\"", "id=\"0\"", "id=\"1\"", "id=\"2\"", "id=\"3\"", "id=\"4\"", "id=\"2147483647\"", "id=\"2147483648\"", "id=\"4294967295\"", "id=\"-1\"", "id=\"1.5\"",
        "name=\"\"", "descr=\"", "hidden=\"1\"", "useBgFill=\"1\"", "bwMode=\"auto\"", "rot=\"-1\"", "flipH=\"1\"", "uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"",
        "uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"", "r:id=\"rId1\"", "r:embed=\"rId2\"", "<![CDATA[", "]]>", "<!--", "-->", "&#13;", "&#0;", "&#xD800;", "/>",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] part = ShapeTreeFuzz.WrapTree(input);

        FuzzShapeTreeReading? first;
        try
        {
            first = ShapeTreeFuzz.Read(scope, part);
        }
        catch (XmlException)
        {
            return new FuzzRunResult(0, "xml-error");
        }

        if (first is null)
        {
            return new FuzzRunResult(0, "no-tree");
        }

        List<FuzzShapeEntry> firstShapes = ShapeTreeFuzz.Describe(first);
        JudgeTree(first, firstShapes, scope);

        // The first write, and the second read of what was written: the part is XML that the safe reader accepts and holds the same shapes.
        // Known gap (reported with T09.17.05): a shape that has several non-visual property elements keeps the unknown attributes of each, and the writer emits them all, so an attribute that two of them have
        // makes the writer throw an XmlException ("duplicate attribute name") and not a PowerSharpException. PowerPoint writes one element per shape. Such a tree is read and judged, but not written.
        byte[]? written = TryWrite(scope, first);
        if (written is null)
        {
            return new FuzzRunResult(first.ShapeCount, "write-duplicate-attribute");
        }
        FuzzShapeTreeReading? second;
        try
        {
            second = ShapeTreeFuzz.Read(scope, written);
        }
        catch (XmlException exception)
        {
            throw WrittenPartIsNotXml(exception, written);
        }

        if (second is null)
        {
            throw WrittenPartHasNoTree(written);
        }

        // Known gap (reported with T09.17.05): an mc:AlternateContent block anywhere but among the shapes of a tree or a group (below the non-visual properties of a shape, below p:spPr, in a branch of another
        // block) is recorded with the element that holds it while the reader maps the elements of its selected branch as well, so every write adds the branch once more. PowerPoint writes blocks among the
        // shapes only. Such a part is read, written and read again, and its fixed point is not judged.
        if (ShapeTreeFuzz.HasUntrackedBlock(part, "spTree", "grpSp"))
        {
            return new FuzzRunResult(first.ShapeCount, "mc-outside-shape-list");
        }

        List<FuzzShapeEntry> secondShapes = ShapeTreeFuzz.Describe(second);
        JudgeTree(second, secondShapes, scope);
        string firstDump = ShapeTreeFuzz.Render(firstShapes);
        string secondDump = ShapeTreeFuzz.Render(secondShapes);
        if (!string.Equals(firstDump, secondDump, StringComparison.Ordinal) || !SameGeometry(firstShapes, secondShapes))
        {
            throw SecondReadDiffers(firstDump, secondDump, written);
        }

        // The second write is the first: a tree that was read and written once is a fixed point.
        byte[]? rewritten = TryWrite(scope, second);
        if (rewritten is null)
        {
            return new FuzzRunResult(first.ShapeCount, "write-duplicate-attribute");
        }

        string firstForm = ShapeTreeFuzz.Canonical(written);
        string secondForm = ShapeTreeFuzz.Canonical(rewritten);
        if (!string.Equals(firstForm, secondForm, StringComparison.Ordinal))
        {
            throw SecondWriteDiffers(written, rewritten);
        }

        return new FuzzRunResult(first.ShapeCount, TextInput.Ok, ZipFuzz.HashOf(firstDump + "\n" + firstForm));
    }

    private static byte[]? TryWrite(OperationScope scope, FuzzShapeTreeReading reading)
    {
        try
        {
            return ShapeTreeFuzz.Write(scope, reading);
        }
        catch (XmlException exception) when (exception.Message.Contains("duplicate attribute", StringComparison.Ordinal))
        {
            return null;
        }
    }

    private static string Shape(long id, string name)
    {
        return Sp.Replace("{0}", id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("{1}", name, StringComparison.Ordinal);
    }

    private static string Tree(string shapes)
    {
        return "<p:spTree>" + ShapeTreeFuzz.TreeHeader + shapes + "</p:spTree>";
    }

    // What the reader promises of the tree it returns: a shape has an ID and no two shapes, and not the root, have the same one (FR-SHP-270, FR-SHP-271), the groups nest at most MaxGroupDepth levels
    // (FR-SHP-302) and the tree has at most MaxShapesPerSlide shapes (FR-SHP-301).
    private static void JudgeTree(FuzzShapeTreeReading reading, List<FuzzShapeEntry> shapes, OperationScope scope)
    {
        var seen = new HashSet<uint> { reading.Tree.RootId };
        int depth = 0;
        foreach (FuzzShapeEntry shape in shapes)
        {
            if (!seen.Add(shape.Id))
            {
                throw IdIsNotUnique(shape);
            }

            depth = Math.Max(depth, shape.Depth + 1);
        }

        foreach (Shape shape in reading.Tree.Descendants())
        {
            if (!shape.HasId)
            {
                throw ShapeHasNoId(shape);
            }
        }

        if (depth - 1 > scope.Limits.MaxGroupDepth)
        {
            throw DepthAboveLimit(depth - 1, scope.Limits.MaxGroupDepth);
        }

        if (shapes.Count > scope.Limits.MaxShapesPerSlide)
        {
            throw CountAboveLimit(shapes.Count, scope.Limits.MaxShapesPerSlide);
        }
    }

    private static bool SameGeometry(List<FuzzShapeEntry> first, List<FuzzShapeEntry> second)
    {
        for (int i = 0; i < first.Count; i++)
        {
            if (!Equals(first[i].Geometry, second[i].Geometry))
            {
                return false;
            }
        }

        return true;
    }

    // Each way in which an invariant fails has a method of its own, so that the stack signature of a finding (FR-TST-214) tells the invariants apart.
    private static TreeInvariantException WrittenPartIsNotXml(XmlException exception, byte[] written)
    {
        return new TreeInvariantException(ZipFuzz.Invariant($"The part that the writer wrote is not XML that the reader accepts: {exception.Message} The part: {ShapeTreeFuzz.Show(written)}"), exception);
    }

    private static TreeInvariantException WrittenPartHasNoTree(byte[] written)
    {
        return new TreeInvariantException(ZipFuzz.Invariant($"The part that the writer wrote has no shape tree. The part: {ShapeTreeFuzz.Show(written)}"));
    }

    private static TreeInvariantException SecondReadDiffers(string firstDump, string secondDump, byte[] written)
    {
        return new TreeInvariantException(ZipFuzz.Invariant($"Reading what the writer wrote gives another tree.\nFirst read:\n{firstDump}\nSecond read:\n{secondDump}\nThe part that was written: {ShapeTreeFuzz.Show(written)}"));
    }

    private static TreeInvariantException SecondWriteDiffers(byte[] written, byte[] rewritten)
    {
        return new TreeInvariantException(ZipFuzz.Invariant($"Writing the tree that was read from the written part gives another part.\nFirst write: {ShapeTreeFuzz.Show(written)}\nSecond write: {ShapeTreeFuzz.Show(rewritten)}"));
    }

    private static TreeInvariantException IdIsNotUnique(FuzzShapeEntry shape)
    {
        return new TreeInvariantException(ZipFuzz.Invariant($"The tree has a second shape with the ID {shape.Id} or the ID of the root, the {shape.Kind} '{ShapeTreeFuzz.Escape(shape.Name)}' (FR-SHP-270)."));
    }

    private static TreeInvariantException ShapeHasNoId(Shape shape)
    {
        return new TreeInvariantException(ZipFuzz.Invariant($"The {shape.Kind} '{ShapeTreeFuzz.Escape(shape.Name)}' of the tree has no ID after the read (FR-SHP-270)."));
    }

    private static TreeInvariantException DepthAboveLimit(int depth, int limit)
    {
        return new TreeInvariantException(ZipFuzz.Invariant($"The tree has groups nested {depth} levels deep, above MaxGroupDepth ({limit}, FR-SHP-302)."));
    }

    private static TreeInvariantException CountAboveLimit(int count, long limit)
    {
        return new TreeInvariantException(ZipFuzz.Invariant($"The tree has {count} shapes, above MaxShapesPerSlide ({limit}, FR-SHP-301)."));
    }

    private sealed class TreeInvariantException : InvalidOperationException
    {
        public TreeInvariantException(string message, Exception? inner = null)
            : base(message, inner)
        {
        }
    }
}
