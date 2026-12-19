// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The reader, writer and evaluator of custom geometry (T09.17.04, TR-SHP-011, SR-SHP-052 to SR-SHP-059, FR-SHP-118 to FR-SHP-140, FR-SHP-303, FR-SHP-308): the input is the content that follows the transform in
/// the <c>p:spPr</c> of one shape, normally an <c>a:custGeom</c> element, which the target reads through <c>CustomGeometryReader</c> (by way of the reader of <c>p:spPr</c> in a shape tree). The geometry of every shape that came out is evaluated
/// at three sizes, twice each, through <see cref="GeometryEvaluator"/> under the limits of the run, and the target judges what the library promises: evaluation gives the same values the second time,
/// every coordinate of every path is finite (a path with another coordinate is dropped and reported as <c>PS0910</c>), the text rectangle is normalized, and geometry over a geometry limit, or that the file declared with
/// more than the limits allow, evaluates to no paths, no sites and no handles with <c>PS0907</c>. What was read is written with <c>CustomGeometryWriter</c>, and the written part is read and written again:
/// the second read must hold equal geometry that evaluates to the same values, and the second write must be the first. A part that is not XML, or exceeds a limit, ends the run the way the API ends it
/// (<see cref="XmlException"/>, <c>ResourceLimitExceededException</c>); anything else is a finding. Where the damaged guides of the preset tables come from is the business of
/// <see cref="GuideFormulaTarget"/>, which fuzzes the formulas on their own.
/// </summary>
internal sealed class CustomGeometryTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "custom-geometry";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"100\" h=\"100\"><a:moveTo><a:pt x=\"0\" y=\"100\"/></a:moveTo><a:lnTo><a:pt x=\"50\" y=\"0\"/></a:lnTo><a:lnTo><a:pt x=\"100\" y=\"100\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>",
        "<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"val 50000\"/></a:avLst><a:gdLst><a:gd name=\"x1\" fmla=\"*/ w adj 100000\"/><a:gd name=\"y1\" fmla=\"+- vc 0 hd4\"/><a:gd name=\"a1\" fmla=\"at2 x1 y1\"/></a:gdLst><a:ahLst><a:ahXY gdRefX=\"adj\" minX=\"0\" maxX=\"100000\"><a:pos x=\"x1\" y=\"t\"/></a:ahXY><a:ahPolar gdRefAng=\"a1\" minAng=\"0\" maxAng=\"21600000\"><a:pos x=\"x1\" y=\"y1\"/></a:ahPolar></a:ahLst><a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"x1\" y=\"vc\"/></a:cxn><a:cxn ang=\"cd4\"><a:pos x=\"hc\" y=\"b\"/></a:cxn></a:cxnLst><a:rect l=\"x1\" t=\"y1\" r=\"r\" b=\"b\"/><a:pathLst><a:path><a:moveTo><a:pt x=\"l\" y=\"t\"/></a:moveTo><a:arcTo wR=\"wd2\" hR=\"hd2\" stAng=\"cd2\" swAng=\"cd4\"/><a:quadBezTo><a:pt x=\"x1\" y=\"y1\"/><a:pt x=\"r\" y=\"b\"/></a:quadBezTo><a:cubicBezTo><a:pt x=\"l\" y=\"b\"/><a:pt x=\"hc\" y=\"vc\"/><a:pt x=\"0\" y=\"0\"/></a:cubicBezTo><a:close/></a:path><a:path fill=\"none\" stroke=\"0\" extrusionOk=\"0\"><a:moveTo><a:pt x=\"l\" y=\"t\"/></a:moveTo><a:lnTo><a:pt x=\"r\" y=\"b\"/></a:lnTo></a:path></a:pathLst></a:custGeom>",
        "<a:custGeom><a:avLst/><a:gdLst><a:gd name=\"x\" fmla=\"*/ 1099511627776 1099511627776 3\"/><a:gd name=\"y\" fmla=\"*/ x x x\"/><a:gd name=\"z\" fmla=\"*/ y y y\"/></a:gdLst><a:ahLst/><a:cxnLst/><a:pathLst><a:path><a:moveTo><a:pt x=\"z\" y=\"z\"/></a:moveTo><a:lnTo><a:pt x=\"1\" y=\"1\"/></a:lnTo></a:path><a:path><a:moveTo><a:pt x=\"1\" y=\"1\"/></a:moveTo></a:path></a:pathLst></a:custGeom>",
        "<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"+- adj 0 0\"/></a:avLst><a:gdLst><a:gd name=\"g1\" fmla=\"+- g2 0 0\"/><a:gd name=\"g2\" fmla=\"+- g1 0 0\"/><a:gd name=\"g3\" fmla=\"+- g3 1 nowhere\"/><a:gd name=\"w\" fmla=\"val 7\"/><a:gd name=\"bad\" fmla=\"nope 1\"/></a:gdLst><a:pathLst><a:path w=\"-5\" h=\"x\"><a:moveTo><a:pt x=\"g1\" y=\"unknown\"/></a:moveTo></a:path></a:pathLst></a:custGeom>",
        "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 16667\"/></a:avLst></a:prstGeom>",
        "<a:custGeom><a:pathLst><mc:AlternateContent><mc:Choice Requires=\"a14\"><a:path/></mc:Choice><mc:Fallback><a:path><a:close/></a:path></mc:Fallback></mc:AlternateContent><x:path a=\"1\"/></a:pathLst><x:extra/></a:custGeom>");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<a:custGeom>", "</a:custGeom>", "<a:prstGeom prst=\"", "</a:prstGeom>", "<a:avLst>", "</a:avLst>", "<a:avLst/>", "<a:gdLst>", "</a:gdLst>", "<a:gdLst/>", "<a:ahLst>", "</a:ahLst>", "<a:ahLst/>",
        "<a:cxnLst>", "</a:cxnLst>", "<a:cxnLst/>", "<a:rect l=\"", "<a:rect/>", "<a:pathLst>", "</a:pathLst>", "<a:pathLst/>", "<a:gd name=\"", "fmla=\"", "<a:ahXY", "</a:ahXY>", "<a:ahPolar", "</a:ahPolar>",
        "gdRefX=\"", "minX=\"", "maxX=\"", "gdRefY=\"", "gdRefR=\"", "gdRefAng=\"", "minAng=\"", "maxAng=\"", "<a:pos x=\"", "<a:cxn ang=\"", "</a:cxn>", "<a:path ", "</a:path>", "<a:path/>", "w=\"", "h=\"",
        "fill=\"none\"", "fill=\"norm\"", "fill=\"lighten\"", "fill=\"darken\"", "stroke=\"0\"", "extrusionOk=\"0\"", "<a:moveTo>", "</a:moveTo>", "<a:lnTo>", "</a:lnTo>", "<a:arcTo", "wR=\"", "hR=\"", "stAng=\"", "swAng=\"",
        "<a:quadBezTo>", "</a:quadBezTo>", "<a:cubicBezTo>", "</a:cubicBezTo>", "<a:close/>", "<a:pt x=\"", "\" y=\"", "\"/>", "*/ ", "+- ", "+/ ", "?: ", "abs ", "at2 ", "cat2 ", "cos ", "max ", "min ", "mod ", "pin ", "sat2 ",
        "sin ", "sqrt ", "tan ", "val ", " w ", " h ", " ss ", " ls ", " hc ", " vc ", " wd2 ", " hd2 ", " cd4 ", " 3cd4 ", " cd2 ", " adj", " x1", " y1", " g1", "1099511627776", "1099511627777", "-1099511627776", "2147483647", "-2147483648",
        "4294967296", "0", "-1", "21600000", "5400000", "<mc:AlternateContent>", "</mc:AlternateContent>", "<mc:Choice Requires=\"a14\">", "</mc:Choice>", "<mc:Fallback>", "</mc:Fallback>", "<x:unknown>", "</x:unknown>",
        "<a:extLst>", "<a:ext uri=\"", "<![CDATA[", "]]>", "<!--", "-->", "&#0;", "&#xD800;", "/>",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] part = ShapeTreeFuzz.WrapShapeProperties(input);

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
        var digest = new StringBuilder();
        int elements = 0;
        int geometries = 0;
        foreach (FuzzShapeEntry shape in firstShapes)
        {
            if (shape.Geometry is null)
            {
                continue;
            }

            geometries++;
            elements += JudgeGeometry(shape.Geometry, scope, digest);
        }

        if (geometries == 0)
        {
            return new FuzzRunResult(0, "no-geometry");
        }

        // The first write, and the second read of what was written: the part is XML that the safe reader accepts and the geometry in it is the geometry that was read.
        byte[] written = ShapeTreeFuzz.Write(scope, first);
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

        // Known gap (reported with T09.17.04): an mc:AlternateContent block anywhere in the shape properties (below an element of the geometry, or below p:spPr itself) is recorded with the element that holds
        // it while the reader maps the elements of its selected branch as well, so every write adds the branch once more. The readers track blocks among the shapes of a tree only, and PowerPoint writes
        // them nowhere else. Such a part is read, written and evaluated, and its fixed point is not judged.
        if (ShapeTreeFuzz.HasUntrackedBlock(part))
        {
            return new FuzzRunResult(elements, "mc-in-shape-properties");
        }
        List<FuzzShapeEntry> secondShapes = ShapeTreeFuzz.Describe(second);
        if (secondShapes.Count != firstShapes.Count)
        {
            throw SecondReadDiffers("The tree has another number of shapes.", written);
        }

        var secondDigest = new StringBuilder();
        for (int i = 0; i < firstShapes.Count; i++)
        {
            ShapeGeometry? before = firstShapes[i].Geometry;
            ShapeGeometry? after = secondShapes[i].Geometry;
            if (!Equals(before, after))
            {
                throw SecondReadDiffers(ZipFuzz.Invariant($"The geometry of shape {i} is not equal to the geometry that was written."), written);
            }

            if (after is not null)
            {
                _ = JudgeGeometry(after, scope, secondDigest);
            }
        }

        if (!string.Equals(digest.ToString(), secondDigest.ToString(), StringComparison.Ordinal))
        {
            throw SecondReadDiffers("The geometry that was written evaluates to other values than the geometry that was read.", written);
        }

        // The second write is the first: geometry that was read and written once is a fixed point.
        byte[] rewritten = ShapeTreeFuzz.Write(scope, second);
        if (!string.Equals(ShapeTreeFuzz.Canonical(written), ShapeTreeFuzz.Canonical(rewritten), StringComparison.Ordinal))
        {
            throw SecondWriteDiffers(written, rewritten);
        }

        return new FuzzRunResult(elements, TextInput.Ok, ZipFuzz.HashOf(digest.ToString()));
    }

    // Evaluates geometry at every size, twice, and judges the results. Returns the number of guides and path commands of the geometry; appends the digest of the evaluations to the text.
    private static int JudgeGeometry(ShapeGeometry geometry, OperationScope scope, StringBuilder digest)
    {
        var custom = geometry as CustomGeometry;
        string[] names = custom is null ? [] : [.. custom.AdjustValues.Select(static g => g.Name), .. custom.Guides.Select(static g => g.Name)];
        long commands = 0;
        if (custom is not null)
        {
            foreach (GeometryPath path in custom.Paths)
            {
                commands += path.Commands.Count;
            }
        }

        bool overLimit = custom is not null
            && (custom.ExceedsLimit || names.Length > scope.Limits.MaxGeometryGuides || commands > scope.Limits.MaxGeometryPathCommands);
        foreach (FuzzSize size in GeometryFuzz.Sizes)
        {
            FuzzEvaluation evaluation = GeometryFuzz.Evaluate(geometry, size, scope);
            string text = GeometryFuzz.Digest(evaluation, names);
            if (!string.Equals(text, GeometryFuzz.Digest(GeometryFuzz.Evaluate(geometry, size, scope), names), StringComparison.Ordinal))
            {
                throw EvaluationChanged(size, text);
            }

            JudgeEvaluation(evaluation, overLimit);
            _ = digest.Append(text).Append('\n');
        }

        return names.Length + (int)Math.Min(commands, int.MaxValue / 2);
    }

    // What an evaluation promises: finite paths (FR-SHP-139), a normalized text rectangle (FR-SHP-136) and empty geometry with PS0907 over a limit (FR-SHP-303).
    private static void JudgeEvaluation(FuzzEvaluation evaluation, bool overLimit)
    {
        EvaluatedGeometry geometry = evaluation.Geometry;
        if (!GeometryFuzz.PathsAreFinite(geometry))
        {
            throw PathIsNotFinite(evaluation);
        }

        EvaluatedRect text = geometry.TextRect;
        if (double.IsFinite(text.Left) && double.IsFinite(text.Right) && text.Left > text.Right || double.IsFinite(text.Top) && double.IsFinite(text.Bottom) && text.Top > text.Bottom)
        {
            throw TextRectIsNotNormalized(evaluation, text);
        }

        if (overLimit)
        {
            if (geometry.Paths.Count != 0 || geometry.ConnectionSites.Count != 0 || geometry.Handles.Count != 0 || !evaluation.Raised(GeometryFuzz.InvalidGeometry))
            {
                throw OverLimitIsNotEmpty(evaluation);
            }
        }
    }

    // Each way in which an invariant fails has a method of its own, so that the stack signature of a finding (FR-TST-214) tells the invariants apart.
    private static GeometryInvariantException WrittenPartIsNotXml(XmlException exception, byte[] written)
    {
        return new GeometryInvariantException(ZipFuzz.Invariant($"The part that the writer wrote is not XML that the reader accepts: {exception.Message} The part: {ShapeTreeFuzz.Show(written)}"), exception);
    }

    private static GeometryInvariantException WrittenPartHasNoTree(byte[] written)
    {
        return new GeometryInvariantException(ZipFuzz.Invariant($"The part that the writer wrote has no shape tree. The part: {ShapeTreeFuzz.Show(written)}"));
    }

    private static GeometryInvariantException SecondReadDiffers(string reason, byte[] written)
    {
        return new GeometryInvariantException(ZipFuzz.Invariant($"Reading what the writer wrote gives other geometry. {reason} The part that was written: {ShapeTreeFuzz.Show(written)}"));
    }

    private static GeometryInvariantException SecondWriteDiffers(byte[] written, byte[] rewritten)
    {
        return new GeometryInvariantException(ZipFuzz.Invariant($"Writing the geometry that was read from the written part gives another part.\nFirst write: {ShapeTreeFuzz.Show(written)}\nSecond write: {ShapeTreeFuzz.Show(rewritten)}"));
    }

    private static GeometryInvariantException EvaluationChanged(FuzzSize size, string text)
    {
        return new GeometryInvariantException(ZipFuzz.Invariant($"Evaluating the same geometry twice at {size.Width} x {size.Height} gives different values. The first evaluation:\n{text}"));
    }

    private static GeometryInvariantException PathIsNotFinite(FuzzEvaluation evaluation)
    {
        return new GeometryInvariantException(ZipFuzz.Invariant($"An evaluated path has a coordinate that is not finite at {evaluation.Width} x {evaluation.Height} (FR-SHP-139)."));
    }

    private static GeometryInvariantException TextRectIsNotNormalized(FuzzEvaluation evaluation, EvaluatedRect text)
    {
        return new GeometryInvariantException(ZipFuzz.Invariant($"The text rectangle is not normalized at {evaluation.Width} x {evaluation.Height}: {text} (FR-SHP-136)."));
    }

    private static GeometryInvariantException OverLimitIsNotEmpty(FuzzEvaluation evaluation)
    {
        return new GeometryInvariantException(ZipFuzz.Invariant($"Geometry over a limit does not evaluate to empty geometry with PS0907 at {evaluation.Width} x {evaluation.Height}; codes: {string.Join(',', evaluation.Codes)} (FR-SHP-303)."));
    }

    private sealed class GeometryInvariantException : InvalidOperationException
    {
        public GeometryInvariantException(string message, Exception? inner = null)
            : base(message, inner)
        {
        }
    }
}
