// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Compat;

/// <summary>
/// The fallback-content audit (T35.15.04, NFR-NFR-242): in every package that PowerSharp writes, an element of a namespace newer than
/// Office 2007 stands inside <c>mc:AlternateContent</c> that has an <c>mc:Fallback</c>, or inside an extension list; an attribute of
/// such a namespace may also be declared ignorable.
/// </summary>
/// <remarks>
/// A part whose root element is itself of a newer namespace (a modern comment part, an extended chart) is the newer content: what an
/// older version must be able to skip is the reference to it, which the audit sees in the part that refers. The audit runs over decks
/// authored here and over the cached corpus decks as PowerSharp saves them; the compatibility corpus of T35.15.01 does not exist yet.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("NFR-NFR-242")]
public sealed partial class AlternateContentAuditTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private static readonly string[] s_unguarded =
        ["x: element bare", "x: element child", "x: element notAList", "x: element inFallback", "x: element noFallback", "x: attribute bareAttribute on a"];

    [TestMethod]
    public void Audit_AuthoredDecks_GuardEveryNewerElement()
    {
        byte[] package = Authored();

        // The deck must really hold newer markup, or the audit proves nothing.
        Assert.IsTrue(Parts(package).Any(static part => part.Root.DescendantsAndSelf().Any(static element => IsNewer(element.Name.NamespaceName))));
        List<string> violations = Audit(package, "authored");
        Assert.AreEqual(0, violations.Count, string.Join('\n', violations));
    }

    [TestMethod]
    public void Audit_NewInk_GuardsEveryNewerElement()
    {
        byte[] package = Authored(ink: true);

        // The deck must really hold ink, with its part.
        Assert.IsTrue(Parts(package).Any(static part => part.Root.Descendants().Any(static element => element.Name.LocalName == "contentPart")));
        Assert.IsTrue(Parts(package).Any(static part => part.Root.Name.LocalName == "ink"));
        List<string> violations = Audit(package, "ink");
        Assert.AreEqual(0, violations.Count, string.Join('\n', violations));
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Audit_CorpusDecksAsSaved_GuardEveryNewerElement()
    {
        CorpusFile[] decks = [.. CorpusApi.Query("format:pptx and not malformed and not hostile and not encrypted").Where(static file => file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("The corpus cache holds no PPTX deck. Fill it with: " + CorpusApi.FetchCommand);
        }

        var violations = new List<string>();
        foreach (CorpusFile deck in decks)
        {
            using var presentation = Presentation.Load(new MemoryStream(deck.ReadAllBytes(), writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
            violations.AddRange(Audit(Save(presentation), deck.Id));
        }

        Assert.AreEqual(0, violations.Count, string.Join('\n', violations.Distinct().Take(60)));
    }

    [TestMethod]
    public void Audit_ReportsExactlyTheUnguardedMarkup()
    {
        const string xml = "<p:sld xmlns:p=\"urn:p\" xmlns:mc=\"" + Mc + "\" xmlns:n=\"http://schemas.microsoft.com/office/powerpoint/2010/main\""
            + " xmlns:o=\"http://schemas.microsoft.com/office/2006/metadata\">"
            + "<o:old/><n:bare><n:child/></n:bare>"
            + "<p:extLst><p:ext><n:inExtension/></p:ext></p:extLst><p:ext><n:notAList/></p:ext>"
            + "<mc:AlternateContent><mc:Choice Requires=\"n\"><n:guarded/></mc:Choice><mc:Fallback><n:inFallback/></mc:Fallback></mc:AlternateContent>"
            + "<mc:AlternateContent><mc:Choice Requires=\"n\"><n:noFallback/></mc:Choice></mc:AlternateContent>"
            + "<p:a n:bareAttribute=\"1\"/><p:b mc:Ignorable=\"n\" n:ignorable=\"1\"/>"
            + "</p:sld>";
        var violations = new List<string>();

        Walk(XElement.Parse(xml), "x", violations);

        CollectionAssert.AreEqual(
            s_unguarded, violations);
    }

    // The year in the name of a Microsoft namespace; the namespaces of Office 2007 are the 2006 ones.
    [GeneratedRegex("^http://schemas\\.microsoft\\.com/(office/([a-z]+/)?|ink/)20(0[7-9]|[1-9][0-9])(/|$)", RegexOptions.CultureInvariant)]
    private static partial Regex NewerNamespace();

    private static bool IsNewer(string namespaceName)
    {
        return NewerNamespace().IsMatch(namespaceName);
    }

    private static List<string> Audit(byte[] package, string deck)
    {
        var violations = new List<string>();
        foreach ((string name, XElement root) in Parts(package))
        {
            if (!IsNewer(root.Name.NamespaceName))
            {
                Walk(root, deck + " " + name, violations);
            }
        }

        return violations;
    }

    private static List<(string Name, XElement Root)> Parts(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        var parts = new List<(string, XElement)>();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && entry.FullName.StartsWith("ppt/", StringComparison.Ordinal))
            {
                using Stream stream = entry.Open();
                parts.Add((entry.FullName, XElement.Load(stream)));
            }
        }

        return parts;
    }

    private static void Walk(XElement element, string where, List<string> violations)
    {
        // An extension list: older versions skip every ext they do not know.
        if (element.Name.LocalName == "ext" && element.Parent?.Name.LocalName == "extLst")
        {
            return;
        }

        if (element.Name == XName.Get("AlternateContent", Mc))
        {
            bool fallback = element.Element(XName.Get("Fallback", Mc)) is not null;
            foreach (XElement branch in element.Elements())
            {
                if (branch.Name.LocalName == "Choice" && fallback)
                {
                    continue;
                }

                foreach (XElement child in branch.Elements())
                {
                    Walk(child, where, violations);
                }
            }

            return;
        }

        if (IsNewer(element.Name.NamespaceName))
        {
            violations.Add(where + ": element " + element.Name.LocalName);
        }
        else
        {
            foreach (XAttribute attribute in element.Attributes())
            {
                if (!attribute.IsNamespaceDeclaration && IsNewer(attribute.Name.NamespaceName) && !IsIgnorable(element, attribute.Name.Namespace))
                {
                    violations.Add(where + ": attribute " + attribute.Name.LocalName + " on " + element.Name.LocalName);
                }
            }
        }

        foreach (XElement child in element.Elements())
        {
            Walk(child, where, violations);
        }
    }

    private static bool IsIgnorable(XElement element, XNamespace ns)
    {
        return element.AncestorsAndSelf().Any(scope =>
            scope.Attribute(XName.Get("Ignorable", Mc)) is { } ignorable
            && ignorable.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(prefix => scope.GetNamespaceOfPrefix(prefix) == ns));
    }

    // The newer features that the public API can author: sections, modern comments and zooms, and ink when asked for.
    private static byte[] Authored(bool ink = false)
    {
        using var presentation = Presentation.Create();
        while (presentation.Slides.Count < 2)
        {
            _ = presentation.Slides.Add(presentation.Layouts[0]);
        }

        Slide first = presentation.Slides[0];
        Section section = presentation.Sections.Add("Audit", presentation.Slides[1]);
        var bounds = new Rect2D(new Length(457_200), new Length(457_200), new Length(2_000_000), new Length(1_125_000));
        _ = first.Shapes.Shapes.AddSlideZoom(presentation.Slides[1], bounds);
        _ = first.Shapes.Shapes.AddSectionZoom(section, bounds);
        _ = first.Comments.Add(presentation.CommentAuthors.Add("Audit", "A"), "Comment");
        if (ink)
        {
            var brush = new InkBrush(null, ColorSpec.FromHex("#FF0000"), new Length(18_000), new Length(18_000), default, default, false, false, false, true, default, null);
            InkPoint[] points = [new(new Length(0), new Length(0), null, null), new(new Length(900_000), new Length(900_000), null, null)];
            _ = first.Shapes.Shapes.AddInk([new InkTrace(null, brush, points, null, null)]);
        }

        return Save(presentation);
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }
}
