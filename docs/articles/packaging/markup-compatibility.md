# Markup compatibility

Status: draft · Task: [T06.15.02](../../backlog/E06-packaging.md) · Spec: [06 §3.4, §4.10 to §4.13, §6.7 to §6.9](../../spec/06-packaging.md) · Requirement: IR-PKG-002

A part can carry markup from a vocabulary that a reader does not know. ECMA-376-3 (markup compatibility and extensibility) lets the writer mark such content as ignorable, or offer alternative branches, so that each consumer uses the branch it understands. PowerSharp applies these rules in two places. `MceXmlReader` (namespace `PowerSharp.Packaging.Mce`) wraps the XML reader of a part, presents the processed view, and hands the content it leaves out to a preservation sink. `MceWriter` writes the markup-compatibility attributes and the `mc:AlternateContent` blocks of a part back out.

This article covers the reader and the writer as the code in `src/PowerSharp.Packaging/Mce` implements them, the understood-namespace set, and Strict files. It does not cover the package layer, which the [packaging overview](overview.md) describes, or compound files.

The code blocks of this article are one program. Each section continues from the previous one, and the first block holds every `using` directive. The program is compiled and run by `MarkupCompatibilityArticleTests` in `tests/PowerSharp.Packaging.Tests/Docs`, and its output is compared with the text shown under the last block. The sink type of section 2 is a type, not a statement: the test declares it beside the program, because a class cannot be declared inside a method.

<!-- compile: markup-compatibility-usings -->
```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
```

## 1. The processed view

The reader is an `XmlReader`. Its constructor takes the reader of the part, the `MceOptions`, the preservation sink, the operation scope and the part name:

- `MceOptions.Understood` is the set of namespaces the reader understands. The default is `UnderstoodNamespaces.Default` (section 4).
- `MceOptions.NonIgnorableUnknown` says what happens to content in a namespace that is neither understood nor declared ignorable. The default keeps it and reports PS0653. `Error` fails the load.
- `MceOptions.TreatMustUnderstandAsIgnorable` is for recovery only. It turns a failing `mc:MustUnderstand` into a warning.

The reader's processed view follows these rules:

- An element in a namespace that is declared ignorable (`mc:Ignorable`) and is not understood is left out, with all its content.
- An `mc:AlternateContent` block shows only the children of its selected branch. The reader selects the first `mc:Choice` whose `Requires` prefixes are all understood. Otherwise it selects `mc:Fallback`, and otherwise nothing.
- Attributes in the markup-compatibility namespace are not shown.

Every other node reads as it is in the input. The reader records the `mc:Ignorable` values it sees in `PartContext`, so that a writer can write them again (section 3).

## 2. Preservation through the sink

Content that the processed view leaves out is not lost. The reader calls `IMcePreservationSink` while it reads, in document order, before it returns the node that follows:

- `OnIgnoredElement(rawXml, childIndex)` receives an element that was left out, as XML.
- `OnAlternateContent(record, childIndex)` receives every `mc:AlternateContent` block as an `AlternateContentRecord`: its raw XML with all branches, the index of the selected `mc:Choice` (`-1` for the fallback, `-2` for none), and the namespace declarations in scope.
- `OnIgnoredAttribute` and `OnProcessContentWrapper` receive an ignored attribute and the start tag of an element that `mc:ProcessContent` names.

The child index counts the children that the processed view has shown before the content. A writer puts the content back at that position.

The next block is the sink of this example. It keeps what it receives.

<!-- compile: markup-compatibility-sink -->
```csharp
internal sealed class PreservedContent : IMcePreservationSink
{
    public List<(int Index, string RawXml)> Elements { get; } = [];

    public List<(int Index, AlternateContentRecord Record)> Blocks { get; } = [];

    public void OnIgnoredElement(string rawXml, int childIndex)
    {
        Elements.Add((childIndex, rawXml));
    }

    public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
    {
    }

    public void OnAlternateContent(AlternateContentRecord record, int childIndex)
    {
        Blocks.Add((childIndex, record));
    }

    public void OnProcessContentWrapper(string rawStartTag, int childIndex)
    {
    }
}
```

The next block reads a part. The part has an ignorable extension element, a block whose first branch is understood, and a block whose branch requires a namespace that this release does not understand. The `p14` namespace is listed in section 4 as pending.

<!-- compile: markup-compatibility-read -->
```csharp
const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
const string Badge = "urn:example:badge";
const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
const string PartPath = "/ppt/slides/slide1.xml";
const string Part =
    "<p:sld xmlns:mc=\"" + Mc + "\" xmlns:p=\"" + P + "\" xmlns:bd=\"" + Badge + "\" xmlns:a16=\"" + A16
    + "\" xmlns:p14=\"" + P14 + "\" mc:Ignorable=\"bd\">"
    + "<p:cSld>"
    + "<bd:Badge kind=\"new\"><bd:Label>New</bd:Label></bd:Badge>"
    + "<mc:AlternateContent><mc:Choice Requires=\"a16\"><a16:creationId id=\"7\"/></mc:Choice>"
    + "<mc:Fallback><p:note>old</p:note></mc:Fallback></mc:AlternateContent>"
    + "<mc:AlternateContent><mc:Choice Requires=\"p14\"><p14:ext uri=\"x\"/></mc:Choice>"
    + "<mc:Fallback><p:note>fallback</p:note></mc:Fallback></mc:AlternateContent>"
    + "</p:cSld></p:sld>";

var diagnostics = new CollectingDiagnosticsSink();
using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(diagnostics));
var preserved = new PreservedContent();
using var source = new MemoryStream(Encoding.UTF8.GetBytes(Part));
using var reader = new MceXmlReader(
    SafeXml.CreateReader(source, new SafeXmlReaderOptions(), scope, PartPath),
    new MceOptions { Understood = UnderstoodNamespaces.Default },
    preserved,
    scope,
    PartPath);

var names = new List<string>();
while (reader.Read())
{
    if (reader.NodeType == XmlNodeType.Element)
    {
        names.Add(reader.Name);
    }
}

Console.WriteLine($"view {string.Join(' ', names)}");
foreach (KeyValuePair<string, string> token in reader.PartContext.Ignorable)
{
    Console.WriteLine($"ignorable {token.Key} {token.Value}");
}

foreach ((int index, string rawXml) in preserved.Elements)
{
    Console.WriteLine($"element {index} {rawXml}");
}

foreach ((int index, AlternateContentRecord record) in preserved.Blocks)
{
    Console.WriteLine($"block {index} choice {record.SelectedChoice} {record.RawXml}");
}
```

The reader leaves out the `bd:Badge` element, because `bd` is ignorable and not understood, and delivers it with the child index 0. The first block selects its `mc:Choice`, because `a16` is understood, so the processed view shows `a16:creationId`. The second block selects its fallback, because `p14` is not understood.

## 3. Writing the markup back

`MceWriter` takes the operation scope, the `McePartContext` that the reader kept, and the part name. The format writer names the namespaces that the part makes ignorable with `UseIgnorable`, before the root is written. The context gives the order of the tokens that were read; it does not make a namespace ignorable by itself.

A part's root is written in two steps. The writer declares `mc` and every prefix its tokens use, then writes the `mc` attributes. `WriteRootDeclarations` does both for the root's start tag, and the caller writes the other attributes after it.

Each `mc:AlternateContent` block that did not change goes back byte for byte: `MceWriter.WriteAlternateContent` writes `AlternateContentRecord.RawXml` unchanged, so the content inside the block is not written a second time. When a block's content changed, `WriteEditedAlternateContent` writes the block around the new content. Its `AlternateContentWritePolicy` decides what becomes of the other branches. `Regenerate` drops the other `mc:Choice` elements and writes the fallback again from the edited model. `Keep` writes the fallback and the other branches as read. `Drop` leaves them all out. A branch that is dropped is reported with PS0654.

New extension content is written with `WriteNewAlternateContent`, which wraps it in an `mc:AlternateContent` block whose `mc:Choice` requires the extension prefix, with an optional `mc:Fallback`. Content in a namespace that the root lists as ignorable goes through `WriteIgnorable`, which refuses a namespace that is not ignorable in the part.

The next block writes the part back. It keeps the ignorable element and the two blocks as they were read, and adds a new block and a new ignorable element.

<!-- compile: markup-compatibility-write -->
```csharp
using var output = new MemoryStream();
using (XmlWriter writer = SafeXml.CreateWriter(output, new SafeXmlWriterOptions(WriteDeclaration: false)))
{
    var mceWriter = new MceWriter(scope, reader.PartContext, PartPath);
    mceWriter.UseIgnorable("bd", Badge);
    writer.WriteStartElement("p", "sld", P);
    var declarations = new NamespaceDeclarations();
    _ = declarations.Add("p", P);
    mceWriter.WriteRootDeclarations(writer, declarations);
    writer.WriteStartElement("p", "cSld", P);
    foreach ((_, string rawXml) in preserved.Elements)
    {
        writer.WriteRaw(rawXml);
    }

    foreach ((_, AlternateContentRecord record) in preserved.Blocks)
    {
        MceWriter.WriteAlternateContent(writer, record);
    }

    MceWriter.WriteNewAlternateContent(
        writer,
        "a16",
        A16,
        choice => choice.WriteElementString("a16", "creationId", A16, "8"),
        fallback => fallback.WriteElementString("p", "note", P, "new"));
    mceWriter.WriteIgnorable(writer, Badge, tag => tag.WriteElementString("bd", "Tag", Badge, "t"));
    writer.WriteEndElement();
    writer.WriteEndElement();
}

Console.WriteLine(Encoding.UTF8.GetString(output.ToArray()));
```

## 4. Understood namespaces by release

`UnderstoodNamespaces` is the set of namespaces the reader understands. A set is immutable. `IsUnderstood` tests a name. `With` and `Without` return a new set, and the markup-compatibility namespace and the XML namespace are always understood. `MceOptions.Understood` takes a set, so a caller can read with a different one, for example to read the fallback branches (FR-PKG-262).

`UnderstoodNamespaces.Default` holds the namespaces whose owning chapters implement their content in the release. Spec 06 section 6.8 lists every namespace with the milestone in which its content is understood. A namespace joins the default set in the release that implements its milestone (FR-PKG-261). Until then its content is preserved through the ignorable or `mc:AlternateContent` path, as section 2 shows. This release's default set holds the milestone M1 namespaces, so `a16` is understood and `a14` (milestone M2) is not.

The next block shows the set. It uses the default set, a copy that adds `a14`, and a copy that removes `a16`.

<!-- compile: markup-compatibility-understood -->
```csharp
const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
UnderstoodNamespaces defaults = UnderstoodNamespaces.Default;
Console.WriteLine($"a16 {defaults.IsUnderstood(A16)} a14 {defaults.IsUnderstood(A14)}");
Console.WriteLine($"a14 added {defaults.With(A14).IsUnderstood(A14)} default {defaults.IsUnderstood(A14)}");
Console.WriteLine($"a16 removed {defaults.Without(A16).IsUnderstood(A16)} mce {defaults.Without(Mc).IsUnderstood(Mc)}");
```

## 5. Strict files

A Strict package uses the Strict namespaces of ECMA-376 (`http://purl.oclc.org/ooxml/…`). The reading side maps them to their Transitional counterparts, so that one format reader serves both conformance classes:

- `ConformanceDetector.Classify` gives `Strict` for a root element in a Strict namespace, or with `conformance="strict"`. `DetectFromMainPart` reads the root of the main part and classifies it (FR-PKG-300).
- `NamespaceNormalizingReader` wraps an `XmlReader` and presents each Strict namespace of the table in spec 06 section 6.9 as its Transitional counterpart. Lookups by namespace accept the Transitional URI and find an attribute that the input wrote with the Strict one (FR-PKG-301).
- `ConformanceDetector.GetValueSyntax` gives the value syntax that the value codecs use for a class.

The writing side is not in this release. The package save writes the same bytes for either conformance class, as the [packaging overview](overview.md) notes, and the MCE writer does not change namespaces. The mapping functions in `OoxmlNamespaces` are the building blocks that a Strict writer uses: `ToStrict` and `ToStrictRelationshipType` give the Strict name of a Transitional namespace or relationship type. The writer that uses them is scheduled as [T06.08.01](../../backlog/E06-packaging.md).

The next block reads a Strict root element and maps names in both directions.

<!-- compile: markup-compatibility-strict -->
```csharp
const string StrictP = "http://purl.oclc.org/ooxml/presentationml/main";
const string StrictR = "http://purl.oclc.org/ooxml/officeDocument/relationships";
string strictXml = "<p:presentation xmlns:p=\"" + StrictP + "\" xmlns:r=\"" + StrictR + "\" r:id=\"rId1\"/>";
Console.WriteLine($"class {ConformanceDetector.Classify(StrictP, null)}");

using var strictSource = new MemoryStream(Encoding.UTF8.GetBytes(strictXml));
using var strict = new NamespaceNormalizingReader(SafeXml.CreateReader(strictSource, new SafeXmlReaderOptions(), scope, "/ppt/presentation.xml"));
strict.MoveToContent();
Console.WriteLine($"read {strict.Name} {strict.NamespaceURI}");
string? relationshipId = strict.GetAttribute("id", OoxmlNamespaces.RelationshipsTransitional);
Console.WriteLine($"attr {relationshipId}");
Console.WriteLine($"map {OoxmlNamespaces.ToStrict(OoxmlNamespaces.PresentationMlTransitional)}");
Console.WriteLine($"type {OoxmlNamespaces.ToStrictRelationshipType(OoxmlNamespaces.TransitionalRelationshipTypePrefix + "slide")}");
Console.WriteLine($"syntax {ConformanceDetector.GetValueSyntax(ConformanceClass.Strict)}");
```

## 6. What this release does not cover

- The format readers of `src/PowerSharp` attach the reader to the model through an internal adapter. This article uses only the public types.
- Writing Strict packages: the namespace mapping on output, the omission of Transitional-only content, and the mapping of preserved payloads are scheduled under [T06.08](../../backlog/E06-packaging.md) and are not in this release.
- The save of a package does not apply `PackageWriteOptions.Conformance` (section 5 and the packaging overview).

The output of the program, in order:

```text
view p:sld p:cSld a16:creationId p:note
ignorable bd urn:example:badge
element 0 <bd:Badge kind="new" xmlns:bd="urn:example:badge"><bd:Label>New</bd:Label></bd:Badge>
block 0 choice 0 <mc:AlternateContent xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="a16"><a16:creationId id="7" /></mc:Choice><mc:Fallback><p:note>old</p:note></mc:Fallback></mc:AlternateContent>
block 1 choice -1 <mc:AlternateContent xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="p14"><p14:ext uri="x" /></mc:Choice><mc:Fallback><p:note>fallback</p:note></mc:Fallback></mc:AlternateContent>
<p:sld xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" mc:Ignorable="bd"><p:cSld><bd:Badge kind="new" xmlns:bd="urn:example:badge"><bd:Label>New</bd:Label></bd:Badge><mc:AlternateContent xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="a16"><a16:creationId id="7" /></mc:Choice><mc:Fallback><p:note>old</p:note></mc:Fallback></mc:AlternateContent><mc:AlternateContent xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" xmlns:bd="urn:example:badge" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="p14"><p14:ext uri="x" /></mc:Choice><mc:Fallback><p:note>fallback</p:note></mc:Fallback></mc:AlternateContent><mc:AlternateContent><mc:Choice xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" Requires="a16"><a16:creationId>8</a16:creationId></mc:Choice><mc:Fallback><p:note>new</p:note></mc:Fallback></mc:AlternateContent><bd:Tag>t</bd:Tag></p:cSld></p:sld>
a16 True a14 False
a14 added True default False
a16 removed False mce True
class Strict
read p:presentation http://schemas.openxmlformats.org/presentationml/2006/main
attr rId1
map http://purl.oclc.org/ooxml/presentationml/main
type http://purl.oclc.org/ooxml/officeDocument/relationships/slide
syntax Strict
```
