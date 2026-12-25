// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects;

/// <summary>Linked objects (T15.07.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-092")]
public sealed class LinkedOleTests
{
    private const string OleType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject";

    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly byte[] s_data = [1, 2, 3];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("file:///D:/data/My%20book.xlsx!Sheet1!R1C1:R2C2", true)]
    [DataRow("book.xlsx", false)]
    [DataRow("https://EXAMPLE.com/book.xlsx", false)]
    public void ANewLink_RoundTrips(string target, bool updates)
    {
        using var presentation = Presentation.Create();
        OleObjectWriterTests.Add(presentation, new LinkedOle(new Uri(target, UriKind.RelativeOrAbsolute), updates)).ProgId = "Excel.Sheet.12";

        byte[] saved = ObjectDecks.Save(presentation);

        XElement element = OleObjectWriterTests.Objects(saved).Single();
        Assert.AreEqual((OleType, target, "External"), OleObjectWriterTests.Relationship(saved, element));
        Assert.IsNull(element.Element(s_p + "embed"));
        Assert.AreEqual(updates ? "1" : null, element.Element(s_p + "link")!.Attribute("updateAutomatic")?.Value);
        var link = (LinkedOle)OleObjectWriterTests.Frames(ObjectDecks.Load(saved)).Single().Source;
        Assert.AreEqual((target, updates), (link.Target.OriginalString, link.UpdateAutomatically));
    }

    [TestMethod]
    public void ChangeToLink_LeavesTheEmbeddedDataOut()
    {
        Presentation presentation = ObjectDecks.Load(OleObjectReaderTests.Deck());
        OleObjectFrame frame = OleObjectWriterTests.Frames(presentation).Single();

        frame.ChangeToLink(new Uri("book.xlsx", UriKind.Relative), updateAutomatically: true);

        Assert.IsNotNull(frame.Preview);
        byte[] saved = ObjectDecks.Save(presentation);
        XElement[] objects = [.. OleObjectWriterTests.Objects(saved)];
        Assert.HasCount(2, objects);
        foreach (XElement element in objects)
        {
            Assert.AreEqual((OleType, "book.xlsx", "External"), OleObjectWriterTests.Relationship(saved, element));
            Assert.IsNull(element.Element(s_p + "embed"));
            Assert.AreEqual("1", element.Element(s_p + "link")!.Attribute("updateAutomatic")!.Value);
        }

        Assert.IsEmpty(ObjectDecks.PartNames(saved).Where(static name => name.StartsWith("ppt/embeddings/", StringComparison.Ordinal)));
        Assert.IsInstanceOfType<LinkedOle>(OleObjectWriterTests.Frames(ObjectDecks.Load(saved)).Single().Source);
    }

    [TestMethod]
    public void ChangeToLink_OfALink_ChangesOnlyWhatDiffers()
    {
        Presentation presentation = ObjectDecks.Load(OleObjectReaderTests.Deck("<p:link/>", link: "file:///D:/book.xlsx#a"));
        OleObjectFrame frame = OleObjectWriterTests.Frames(presentation).Single();
        long version = presentation.Version;

        frame.ChangeToLink(new Uri("file:///D:/book.xlsx#a"), updateAutomatically: false);
        Assert.AreEqual(version, presentation.Version);

        frame.ChangeToLink(new Uri("file:///D:/book.xlsx#b"), updateAutomatically: false);
        Assert.AreEqual(version + 1, presentation.Version);
        byte[] saved = ObjectDecks.Save(presentation);
        Assert.AreEqual("file:///D:/book.xlsx#b", OleObjectWriterTests.Relationship(saved, OleObjectWriterTests.Objects(saved).First()).Target);
        Assert.DoesNotContain("book.xlsx#a", ObjectDecks.Text(saved, ObjectDecks.Slide1Relationships));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => frame.ChangeToLink(null!, false));
    }

    [TestMethod]
    public async Task ResolveLink_AsksTheResolverAlone()
    {
        using var presentation = Presentation.Create();
        OleObjectFrame frame = OleObjectWriterTests.Add(presentation, new LinkedOle(new Uri("https://example.com/book.xlsx"), false));
        var resolver = new Resolver(static _ => new ResourceResolution.Provided(ResourceContent.FromBytes(s_data, "application/octet-stream")));

        LinkedOleResult result = (await frame.ResolveLinkAsync(resolver, cancellationToken: TestContext.CancellationToken))!;

        Assert.IsTrue(result.IsResolved);
        Assert.AreEqual(BlobId.Compute(s_data), result.Data);
        Assert.IsNull(result.Diagnostic);
        Assert.AreEqual(ResourceKind.OleObject, resolver.Requests.Single().Kind);
        Assert.IsInstanceOfType<LinkedOle>(frame.Source);
    }

    [TestMethod]
    public async Task ResolveLink_ReportsATargetThatIsNotFound()
    {
        using var presentation = Presentation.Create();
        OleObjectFrame frame = OleObjectWriterTests.Add(presentation, new LinkedOle(new Uri("https://example.com/book.xlsx"), false));

        LinkedOleResult result = (await frame.ResolveLinkAsync(new Resolver(static _ => new ResourceResolution.NotFound()), cancellationToken: TestContext.CancellationToken))!;

        Assert.IsFalse(result.IsResolved);
        Assert.AreEqual("PS1512", result.Diagnostic!.Code.ToString());
        Assert.IsNull(await OleObjectWriterTests.Add(presentation, s_data, OleDataKind.Unknown).ResolveLinkAsync(new Resolver(static _ => new ResourceResolution.NotFound()), cancellationToken: TestContext.CancellationToken));
    }

    private sealed class Resolver(Func<ResourceRequest, ResourceResolution> answer) : IResourceResolver
    {
        public List<ResourceRequest> Requests { get; } = [];

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return ValueTask.FromResult(answer(request));
        }
    }
}
