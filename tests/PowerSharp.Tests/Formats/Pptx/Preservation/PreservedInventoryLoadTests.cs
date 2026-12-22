// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests that the inventory of preserved content is complete after a load (T21.22.06, FR-PPTX-110, FR-PPTX-242): every element of a package gets an attribute in a namespace that nobody
/// knows, and each node of the model that then keeps something must be in the inventory. The nodes are found by walking the fields of the model, independently of the readers.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-110")]
public sealed class PreservedInventoryLoadTests
{
    private const string UnknownNs = "http://example.com/unknown";

    private static readonly XNamespace s_mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private static readonly XNamespace s_unknown = UnknownNs;

    public static IEnumerable<object[]> Areas => AreaDecks.Shapes.Keys.Select(static area => new object[] { area });

    [TestMethod]
    [DynamicData(nameof(Areas))]
    public void Load_AnUnknownAttributeOnEveryElement_ListsEveryNodeThatKeepsOne(string area)
    {
        using Presentation presentation = Load(Inject(AreaDecks.Build(area)));

        AssertComplete(presentation, area);
    }

    [TestMethod]
    public void Load_AnUnknownAttributeInEveryKindOfPart_ListsEveryNodeThatKeepsOne()
    {
        using Presentation presentation = Load(Inject(SaveOptionEffectTests.DeckBytes()));

        AssertComplete(presentation, "deck");
    }

    [TestMethod]
    public void Clone_AShapeWithPreservedContent_ListsTheNodesOfTheClone()
    {
        foreach (string area in AreaDecks.Shapes.Keys)
        {
            using Presentation presentation = Load(Inject(AreaDecks.Build(area)));
            ShapeTree tree = presentation.Slides[0].Shapes;
            foreach (Shape shape in tree.Shapes.ToArray())
            {
                _ = tree.Shapes.InsertClone(tree.Shapes.Count, shape);
            }

            AssertComplete(presentation, area + " cloned");
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus, so it grows with it.
    public void Load_TeamAuthoredDecks_ListEveryNodeThatKeepsContent()
    {
        CorpusFile[] decks = [.. Corpus.Query("format:pptx and not malformed").Where(static file => file.Id.StartsWith("team-authored/", StringComparison.Ordinal) && file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("No team-authored PPTX deck is in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        foreach (CorpusFile deck in decks)
        {
            using Presentation presentation = Load(deck.ReadAllBytes());
            AssertComplete(presentation, deck.Id, mustKeep: false);
        }
    }

    [TestMethod]
    [Requirement("FR-PPTX-242")]
    public void Load_SetsThePreservedPartsAndTheCounts()
    {
        using Presentation presentation = Load(Inject(SaveOptionEffectTests.DeckBytes()));

        Assert.AreEqual(presentation.PreservedContent.Parts.Count, presentation.LoadReport.GetPreservedCount(PreservedContentKind.Part));
        Assert.IsGreaterThan(0, presentation.LoadReport.GetPreservedCount(PreservedContentKind.Attribute));
        Assert.IsGreaterThan(TimeSpan.Zero, presentation.LoadReport.TotalElapsed);
    }

    private static void AssertComplete(Presentation presentation, string name, bool mustKeep = true)
    {
        var listed = new HashSet<ModelNode>(presentation.PreservedContent.Items.Select(static item => item.Owner), ReferenceEqualityComparer.Instance);
        List<ModelNode> keeping = NodesOf(presentation);
        if (mustKeep)
        {
            Assert.AreNotEqual(0, keeping.Count, name);
        }

        string[] missing = [.. keeping.Where(node => !listed.Contains(node)).Select(static node => PathOf(node)).Distinct().Order(StringComparer.Ordinal)];
        Assert.IsEmpty(missing, name + ": " + string.Join(", ", missing));
    }

    private static string PathOf(ModelNode node)
    {
        string path = node.GetType().Name;
        for (ModelNode? parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            path = parent.GetType().Name + "/" + path;
        }

        return path;
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    // Every element of every part of the document gets x:u="<n>", which is ignorable everywhere.
    private static byte[] Inject(byte[] package)
    {
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(package)))
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            int number = 0;
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using var content = new MemoryStream();
                using (Stream stream = entry.Open())
                {
                    stream.CopyTo(content);
                }

                byte[] bytes = content.ToArray();
                if ((entry.FullName.StartsWith("ppt/", StringComparison.Ordinal) || entry.FullName.StartsWith("docProps/", StringComparison.Ordinal)) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
                {
                    var document = XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'), LoadOptionsOfXml);
                    foreach (XElement element in document.Descendants().ToArray())
                    {
                        if (element.Name.Namespace != s_mc)
                        {
                            element.SetAttributeValue(s_unknown + "u", (++number).ToString(CultureInfo.InvariantCulture));
                        }
                    }

                    XElement root = document.Root!;
                    root.SetAttributeValue(XNamespace.Xmlns + "unk", UnknownNs);
                    root.SetAttributeValue(XNamespace.Xmlns + "mc", s_mc.NamespaceName);
                    root.SetAttributeValue(s_mc + "Ignorable", (root.Attribute(s_mc + "Ignorable")?.Value + " unk").Trim());
                    bytes = Encoding.UTF8.GetBytes(document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
                }

                using Stream written = target.CreateEntry(entry.FullName).Open();
                written.Write(bytes);
            }
        }

        return output.ToArray();
    }

    private const System.Xml.Linq.LoadOptions LoadOptionsOfXml = System.Xml.Linq.LoadOptions.PreserveWhitespace;

    // Every node that is reached through the fields of the objects of the library and of the collections it uses, belongs to the presentation and keeps content.
    private static List<ModelNode> NodesOf(Presentation presentation)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance) { presentation };
        var open = new Stack<object>([presentation]);
        var nodes = new List<ModelNode>();
        while (open.TryPop(out object? current))
        {
            if (current is ModelNode { HasPreserved: true } node && ReferenceEquals(node.Presentation, presentation))
            {
                nodes.Add(node);
            }

            if (current is Array array)
            {
                foreach (object? item in array)
                {
                    Push(item);
                }

                continue;
            }

            for (Type? type = current.GetType(); type is not null && type != typeof(object); type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (!field.FieldType.IsPrimitive && !field.FieldType.IsPointer && !field.FieldType.IsByRefLike && !(ReferenceEquals(current, presentation) && field.Name.StartsWith("_preserved", StringComparison.Ordinal)))
                    {
                        Push(field.GetValue(current));
                    }
                }
            }
        }

        return nodes;

        void Push(object? value)
        {
            if (value is null or string or Delegate or MemberInfo or Assembly or Stream or Presentation || value.GetType() is { IsPrimitive: true } or { IsEnum: true })
            {
                return;
            }

            Type type = value.GetType();
            bool isOwn = type.Assembly == typeof(Presentation).Assembly || type.IsArray || type.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) == true
                || type.Namespace?.StartsWith("PowerSharp", StringComparison.Ordinal) == true || typeof(ITuple).IsAssignableFrom(type) || type.Name.StartsWith("Entry", StringComparison.Ordinal);
            if (isOwn && !(type.IsArray && type.GetElementType()!.IsPrimitive) && (type.IsValueType || seen.Add(value)))
            {
                open.Push(value);
            }
        }
    }
}
