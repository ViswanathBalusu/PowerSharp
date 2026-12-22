// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The reader and writer of Office Math, <see cref="MathReader"/> and <see cref="MathWriter"/> (T19.22.02, FR-MTH-233, TR-MTH-009): the input is what stands in a paragraph, usually one <c>a14:m</c> element.
/// The equations that are read are marked as edited, so that they are written from the model and not as they were read. The target judges that the written part is XML that the reader accepts, that it has as
/// many equations, that writing what is read from it gives the same part, and that the text of the fallback holds no <c>a14:m</c>. Input that is not XML, or exceeds a limit, ends the run as the API ends it.
/// </summary>
internal sealed class OmmlTarget : IFuzzTarget
{
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string PartText = "/ppt/slides/slide1.xml";
    private const string RootStart =
        "<a:txBody xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\""
        + " xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:a14=\"" + A14 + "\" xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\""
        + " xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:x=\"urn:fuzz:x\"><a:txBody><a:bodyPr/><a:lstStyle/><a:p>";

    private const string RootEnd = "</a:p></a:txBody></a:txBody>";
    private const string Run1 = "<m:r><m:rPr><m:sty m:val=\"bi\"/></m:rPr><a:rPr lang=\"en-US\" i=\"1\"><a:latin typeface=\"Cambria Math\"/></a:rPr><m:t>x</m:t></m:r>";
    private const string Control = "<m:ctrlPr><a:rPr lang=\"en-US\" i=\"1\"/></m:ctrlPr>";

    /// <inheritdoc />
    public string Name => "omml";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        Math("<m:f><m:fPr><m:type m:val=\"skw\"/>" + Control + "</m:fPr><m:num>" + Run1 + "</m:num><m:den>" + Run1 + "</m:den></m:f>"),
        "<a14:m><m:oMathPara><m:oMathParaPr><m:jc m:val=\"left\"/></m:oMathParaPr><m:oMath>" + Run1 + "</m:oMath><m:oMath><m:r><m:rPr><m:nor/></m:rPr><m:t xml:space=\"preserve\"> if </m:t></m:r></m:oMath></m:oMathPara></a14:m>",
        Math("<m:nary><m:naryPr><m:chr m:val=\"\u2211\"/><m:limLoc m:val=\"undOvr\"/><m:grow m:val=\"on\"/><m:subHide m:val=\"0\"/><m:supHide m:val=\"1\"/></m:naryPr><m:sub>" + Run1 + "</m:sub><m:sup/><m:e>" + Run1 + "</m:e></m:nary>"),
        Math("<m:m><m:mPr><m:baseJc m:val=\"center\"/><m:plcHide m:val=\"1\"/><m:cGpRule m:val=\"3\"/><m:cGp m:val=\"360\"/><m:mcs><m:mc><m:mcPr><m:count m:val=\"2\"/><m:mcJc m:val=\"right\"/></m:mcPr></m:mc></m:mcs></m:mPr><m:mr><m:e>" + Run1 + "</m:e><m:e/></m:mr><m:mr><m:e/><m:e>" + Run1 + "</m:e></m:mr></m:m>"),
        Math("<m:d><m:dPr><m:begChr m:val=\"[\"/><m:sepChr m:val=\"\"/><m:endChr m:val=\"]\"/><m:grow m:val=\"0\"/><m:shp m:val=\"match\"/></m:dPr><m:e>" + Run1 + "</m:e><m:e>" + Run1 + "</m:e></m:d>"),
        Math("<m:eqArr><m:eqArrPr><m:baseJc m:val=\"top\"/><m:maxDist m:val=\"1\"/><m:rSpRule m:val=\"3\"/><m:rSp m:val=\"120\"/></m:eqArrPr><m:e>" + Run1 + "</m:e><m:e/></m:eqArr>"),
        Math("<m:sPre><m:sub>" + Run1 + "</m:sub><m:sup>" + Run1 + "</m:sup><m:e><m:argPr><m:argSz m:val=\"-1\"/></m:argPr>" + Run1 + Control + "</m:e></m:sPre><m:sSubSup><m:sSubSupPr><m:alnScr m:val=\"1\"/></m:sSubSupPr><m:e/><m:sub/><m:sup/></m:sSubSup>"),
        Math("<m:rad><m:radPr><m:degHide m:val=\"1\"/></m:radPr><m:deg/><m:e><m:acc><m:accPr><m:chr m:val=\"\u0303\"/></m:accPr><m:e>" + Run1 + "</m:e></m:acc></m:e></m:rad><m:bar><m:barPr><m:pos m:val=\"top\"/></m:barPr><m:e>" + Run1 + "</m:e></m:bar>"),
        Math("<m:borderBox><m:borderBoxPr><m:hideTop m:val=\"1\"/><m:strikeBLTR/><m:strikeTLBR m:val=\"off\"/></m:borderBoxPr><m:e>" + Run1 + "</m:e></m:borderBox><m:box><m:boxPr><m:opEmu/><m:brk m:alnAt=\"2\"/><m:aln/></m:boxPr><m:e/></m:box>"),
        Math("<m:groupChr><m:groupChrPr><m:chr m:val=\"\u23DE\"/><m:pos m:val=\"top\"/><m:vertJc m:val=\"bot\"/></m:groupChrPr><m:e>" + Run1 + "</m:e></m:groupChr><m:phant><m:phantPr><m:show m:val=\"0\"/><m:zeroWid/><m:transp/></m:phantPr><m:e>" + Run1 + "</m:e></m:phant>"),
        Math("<m:func><m:fName><m:limLow><m:e>" + Run1 + "</m:e><m:lim>" + Run1 + "</m:lim></m:limLow></m:fName><m:e>" + Run1 + "</m:e></m:func><m:limUpp><m:e/><m:lim/></m:limUpp>"),
        Math("<w:ins w:id=\"1\" w:author=\"A\"><m:r><w:rPr><w:b/></w:rPr><w:t>y</w:t></m:r></w:ins><m:future m:val=\"1\"/><m:r x:attr=\"1\"><m:rPr><m:lit/><m:scr m:val=\"script\"/><m:sty m:val=\"p\"/><m:brk m:alnAt=\"300\"/><m:aln/></m:rPr><m:t>a&amp;b</m:t></m:r>"),
        Math("<mc:AlternateContent><mc:Choice Requires=\"x\">" + Run1 + "</mc:Choice><mc:Fallback><m:r><m:t>f</m:t></m:r></mc:Fallback></mc:AlternateContent>") + "<a:r><a:t>text</a:t></a:r><a14:m/>");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<a14:m>", "</a14:m>", "<m:oMath>", "</m:oMath>", "<m:oMathPara>", "</m:oMathPara>", "<m:r>", "</m:r>", "<m:t>", "</m:t>", "<m:rPr>", "</m:rPr>", "<m:e>", "</m:e>", "<m:e/>", "<m:sub>", "</m:sub>", "<m:sup>",
        "</m:sup>", "<m:num>", "</m:num>", "<m:den>", "</m:den>", "<m:deg/>", "<m:lim>", "</m:lim>", "<m:fName>", "</m:fName>", "<m:mr>", "</m:mr>", "<m:ctrlPr>", "</m:ctrlPr>", "<m:argPr>", "</m:argPr>",
        "<m:argSz m:val=\"2\"/>", "<m:nor/>", "<m:aln/>", "<m:brk/>", "<m:mcs>", "<m:count m:val=\"", "m:val=\"on\"", "m:val=\"off\"", "m:val=\"-1\"", "m:val=\"255\"", "m:val=\"99999999999\"", "m:val=\"\"",
        "m:alnAt=\"1\"", "<m:chr m:val=\"", "<x:unknown>", "</x:unknown>", "x:attr=\"1\"", "<w:ins>", "</w:ins>", "<w:t>", "</w:t>", "xml:space=\"preserve\"", "<a:rPr/>", "<mc:AlternateContent>",
        "&#xD835;", "&#x1D44E;", "&#0;", "&#xFFFE;", "&#x2061;", "&#13;", "<![CDATA[", "]]>", "<!--", "-->", "/>",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] part = [.. Encoding.UTF8.GetBytes(RootStart), .. input, .. Encoding.UTF8.GetBytes(RootEnd)];
        TextBody? first;
        TextBodyReadResult firstDetails;
        try
        {
            first = TextBodyTarget.ReadPart(scope, part, ConformanceClass.Transitional, TextBodyTarget.NewHost(TextBodyTarget.SourceRelationships()), out firstDetails, out _);
        }
        catch (XmlException)
        {
            return new FuzzRunResult(0, "xml-error");
        }

        if (first is null)
        {
            return new FuzzRunResult(0, "empty");
        }

        int count = MarkEdited(first);
        byte[] written = Write(scope, first, firstDetails, out RelationshipCollection relationships);
        (TextBody second, TextBodyReadResult secondDetails, int again) = ReadWritten(scope, written, relationships, count);
        if (again > count)
        {
            // An a14:m that the reader could not take, for example because mc:Ignorable names a prefix that is not declared, is written as it was. It is an equation once the writer has declared the prefix at the
            // root. The written part is then the input: from there on the number has to stay, so that an equation that is written twice is still found.
            (first, firstDetails, count) = (second, secondDetails, again);
            written = Write(scope, first, firstDetails, out relationships);
            (second, secondDetails, again) = ReadWritten(scope, written, relationships, count);
        }

        if (again != count)
        {
            throw EquationsLost(count, again, written);
        }

        byte[] rewritten = Write(scope, second, secondDetails, out _);
        string form = BodyForm(written);
        if (!string.Equals(form, BodyForm(rewritten), StringComparison.Ordinal))
        {
            throw WriteDiffers(written, rewritten);
        }

        byte[] linear = TextBodyTarget.WritePart(scope, first, firstDetails, TextBodyTarget.NewHost(new RelationshipCollection(PartName.Parse(PartText))), OoxmlConformance.Transitional, "a", isLinearMath: true);
        if (HasDirectMath(linear, scope))
        {
            throw MathInTheFallback(linear);
        }

        return new FuzzRunResult(count, TextInput.Ok, ZipFuzz.HashOf(form));
    }

    private static string Math(string nodes)
    {
        return "<a14:m><m:oMath>" + nodes + "</m:oMath></a14:m>";
    }

    private static byte[] Write(OperationScope scope, TextBody body, TextBodyReadResult details, out RelationshipCollection relationships)
    {
        relationships = new RelationshipCollection(PartName.Parse(PartText));
        return TextBodyTarget.WritePart(scope, body, details, TextBodyTarget.NewHost(relationships), OoxmlConformance.Transitional, "a");
    }

    // Reads what the writer wrote, and marks its equations as edited.
    private static (TextBody Body, TextBodyReadResult Details, int Count) ReadWritten(OperationScope scope, byte[] written, RelationshipCollection relationships, int count)
    {
        try
        {
            TextBody? body = TextBodyTarget.ReadPart(scope, written, ConformanceClass.Transitional, TextBodyTarget.NewHost(relationships), out TextBodyReadResult details, out _);
            return body is null ? throw EquationsLost(count, 0, written) : (body, details, MarkEdited(body));
        }
        catch (XmlException exception)
        {
            throw NotXml(exception, written);
        }
    }

    // The infoset below the start tag of the root. The root names the ignorable namespaces of all that was read, and the next write leaves out one that nothing in the part uses.
    private static string BodyForm(byte[] part)
    {
        string form = TextBodyTarget.Canonical(part);
        return form[(form.IndexOf('>', StringComparison.Ordinal) + 1)..];
    }

    private static int MarkEdited(TextBody body)
    {
        int count = 0;
        foreach (MathItem item in body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<MathItem>())
        {
            item.MarkContentEdited();
            count++;
        }

        return count;
    }

    // Whether the text that was written as linear text still has an equation as an item of a paragraph; one inside other preserved content stays there.
    private static bool HasDirectMath(byte[] part, OperationScope scope)
    {
        TextBody? body = TextBodyTarget.ReadPart(scope, part, ConformanceClass.Transitional, TextBodyTarget.NewHost(TextBodyTarget.SourceRelationships()), out _, out _);
        return body is not null && body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<MathItem>().Any();
    }

    // Each way in which an invariant fails has a method of its own, so that the stack signature of a finding (FR-TST-214) tells the invariants apart.
    private static NotXmlException NotXml(XmlException exception, byte[] written)
    {
        return new NotXmlException("The part that the writer wrote is not XML that the reader accepts: " + exception.Message + " The part: " + TextBodyTarget.Show(written), exception);
    }

    private static EquationsLostException EquationsLost(int count, int again, byte[] written)
    {
        return new EquationsLostException(ZipFuzz.Invariant($"The part that the writer wrote has {again} equations instead of {count}: {TextBodyTarget.Show(written)}"));
    }

    private static WriteDiffersException WriteDiffers(byte[] written, byte[] rewritten)
    {
        return new WriteDiffersException("Writing the equations that were read from the written part gives another part.\nFirst write: " + TextBodyTarget.Show(written) + "\nSecond write: " + TextBodyTarget.Show(rewritten));
    }

    private static MathInTheFallbackException MathInTheFallback(byte[] linear)
    {
        return new MathInTheFallbackException("The linear text has an equation: " + TextBodyTarget.Show(linear));
    }

    private sealed class NotXmlException(string message, Exception inner) : InvalidOperationException(message, inner);

    private sealed class EquationsLostException(string message) : InvalidOperationException(message);

    private sealed class WriteDiffersException(string message) : InvalidOperationException(message);

    private sealed class MathInTheFallbackException(string message) : InvalidOperationException(message);
}
