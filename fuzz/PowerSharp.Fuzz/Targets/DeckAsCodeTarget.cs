// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.DeckAsCode;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// A deck as code of unknown origin (spec 40 FR-ENH-023, FR-ENH-406): <see cref="DeckAsCodeImporter"/> with the schema, the markup in the documents, the names of parts and media, and the package
/// that is made of them. What an import does not take is a <see cref="PowerSharp.Primitives.Diagnostics.PowerSharpException"/>.
/// </summary>
internal sealed class DeckAsCodeTarget : IFuzzTarget
{
    private const string Namespaces =
        "\"namespaces\":{\"a\":\"http://schemas.openxmlformats.org/drawingml/2006/main\",\"p\":\"http://schemas.openxmlformats.org/presentationml/2006/main\",\"r\":\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"}";

    private const string Relationship = "\"type\":\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    private const string Deck =
        "\"schemaVersion\":1,\"deck\":{\"schemaVersion\":1,\"contentType\":\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"," + Namespaces
        + ",\"markup\":\"<p:presentation><p:sldSz/><p:notesSz cx=\\\"6858000\\\" cy=\\\"9144000\\\"/></p:presentation>\",\"slideWidth\":12192000,\"slideHeight\":6858000,\"slides\":[256],"
        + "\"relationships\":[{\"id\":\"rId1\"," + Relationship + "slide\",\"page\":\"slide:256\"}],\"packageRelationships\":[{\"id\":\"rId1\"," + Relationship + "officeDocument\",\"page\":\"deck\"}]}";

    /// <inheritdoc />
    public string Name => "deck-as-code";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "{" + Deck + ",\"pages\":{\"slides/0001-256.json\":{\"schemaVersion\":1,\"kind\":\"slide\",\"id\":256,\"name\":\"A\"," + Namespaces
            + ",\"markup\":\"<p:sld><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\\\"1\\\" name=\\\"\\\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree></p:cSld></p:sld>\","
            + "\"shapes\":[{\"kind\":\"shape\",\"id\":2,\"name\":\"Box\",\"x\":0,\"y\":0,\"width\":914400,\"height\":914400,\"geometry\":\"rect\",\"fill\":\"#C86432\","
            + "\"text\":[{\"runs\":[{\"text\":\"Hello\",\"bold\":true,\"size\":24,\"color\":\"accent1\"}]}]}]}}}",
        "{" + Deck + ",\"pages\":{\"slides/0001-256.json\":{\"schemaVersion\":1,\"kind\":\"slide\",\"id\":256," + Namespaces + ",\"markup\":\"<p:sld><p:cSld><p:spTree/></p:cSld></p:sld>\","
            + "\"relationships\":[{\"id\":\"rId1\"," + Relationship + "image\",\"part\":{\"contentType\":\"image/png\",\"media\":\"" + "4bf5122f344554c53bde2ebb8cd2b7e3d1600ad631c385a5d7cce23c7785459a" + ".png\"}},"
            + "{\"id\":\"rId2\"," + Relationship + "hyperlink\",\"external\":\"https://example.com/\"}]}},"
            + "\"media\":{\"4bf5122f344554c53bde2ebb8cd2b7e3d1600ad631c385a5d7cce23c7785459a.png\":{\"size\":1,\"data\":\"AQ==\"}}}",
        "{\"schemaVersion\":1}",
        "");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\"schemaVersion\":1", "\"kind\":\"group\"", "\"kind\":\"frame\"", "\"kind\":\"theme\"", "\"shapes\":[", "\"markup\":\"", "\"shared\":", "\"same\":", "\"page\":\"slide:256\"", "\"external\":", "\"media\":",
        "\"partNames\":", "../", "/", "ppt/slides/slide1.xml", "<p:sp>", "</p:sp>", "<!DOCTYPE a>", "&#0;", "xmlns:p=", "r:id=\\\"rId1\\\"", "4294967295", "-1", "1e400", "null",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => false;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using Presentation deck = DeckAsCodeImporter.FromSingleFile(TextInput.Decode(input));
        return new FuzzRunResult(deck.Slides.Sum(static slide => 1 + slide.Shapes.Shapes.Count), TextInput.Ok);
    }
}
