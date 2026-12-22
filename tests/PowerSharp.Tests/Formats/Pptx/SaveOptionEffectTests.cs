// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Formats.Pptx;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests that the save options have an effect (T21.22.05, FR-PPTX-009, FR-PPTX-063, FR-PPTX-221): a save of a part of the slides, the naming policy, and that the library reads every option.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SaveOptionEffectTests
{
    private const string Secret = "Omitted";

    // Options that nothing reads yet, with the reason. The test fails when one of them is read, so that it leaves this list.
    private static readonly Dictionary<string, string> s_unread = new(StringComparer.Ordinal)
    {
        ["SaveOptions.Fonts"] = "the writer calls no layout service yet (spec 21, open question 15)",
    };

    private static readonly byte[] s_thumbnail = [0xFF, 0xD8, 0xFF, 0xD9];

    [TestMethod]
    [Requirement("FR-PPTX-221")]
    public void Options_EveryMember_IsReadOutsideTheOptions()
    {
        Type[] options = [typeof(SaveOptions), typeof(PptxSaveOptions)];
        Dictionary<int, List<MethodBase>> callers = FindCallers(typeof(SaveOptions).Assembly);
        var unread = new List<string>();
        foreach (Type type in options)
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!IsRead(property.GetMethod!, []))
                {
                    unread.Add(type.Name + "." + property.Name);
                }
            }
        }

        CollectionAssert.AreEquivalent(s_unread.Keys, unread);

        // The settings of a save pass options on; that alone is not a use.
        bool IsRead(MethodBase getter, HashSet<int> seen)
        {
            return seen.Add(getter.MetadataToken)
                && callers.GetValueOrDefault(getter.MetadataToken) is { } list
                && list.Any(caller => !options.Contains(caller.DeclaringType)
                    && (caller.DeclaringType != typeof(PptxSaveSettings) || !caller.Name.StartsWith("get_", StringComparison.Ordinal) || IsRead(caller, seen)));
        }
    }

    [TestMethod]
    [Requirement("FR-PPTX-009")]
    [DataRow(false, DisplayName = "new presentation")]
    [DataRow(true, DisplayName = "loaded presentation")]
    public void Save_SelectedSlides_HoldsNothingOfAnOmittedSlide(bool isLoaded)
    {
        using Presentation presentation = Deck(isLoaded);
        long version = presentation.Version;

        byte[] saved = Save(presentation, new SaveOptions { Slides = [presentation.Slides[1], presentation.Slides[2]], Statistics = StatisticsPolicy.Preserve });

        Assert.AreEqual(version, presentation.Version);
        foreach ((string name, string text) in Texts(saved))
        {
            Assert.DoesNotContain(Secret, text, name);
        }

        string[] names = Names(saved);
        Assert.HasCount(2, names.Where(static name => name.StartsWith("ppt/slides/slide", StringComparison.Ordinal)));
        Assert.HasCount(1, names.Where(static name => name.StartsWith("ppt/notesSlides/notesSlide", StringComparison.Ordinal)));
        Assert.HasCount(1, names.Where(static name => name.StartsWith("ppt/comments/", StringComparison.Ordinal)));
        Assert.IsFalse(names.Any(static name => name.Contains("thumbnail", StringComparison.Ordinal)));

        using Presentation again = Load(saved);
        Assert.HasCount(2, again.Slides);
        Assert.AreEqual("Kept 1", TextOf(again.Slides[0]));
        Assert.AreEqual("Kept 2", TextOf(again.Slides[1]));
        Assert.IsNull(again.Slides[0].Shapes.Shapes[1].ClickAction?.TargetSlide);
        Assert.AreSame(again.Slides[1], again.Slides[0].Shapes.Shapes[2].ClickAction!.TargetSlide);
        Assert.AreEqual("Last", again.Sections.Single().Name);
        Assert.AreEqual("Both", again.CustomShows.Single().Name);
        Assert.HasCount(1, again.CustomShows.Single().Slides);
        Assert.AreEqual(SlideShowRange.FromSlides(1, 2), again.SlideShow.Range);
    }

    [TestMethod]
    [Requirement("FR-PPTX-009")]
    public void Save_SelectedSlidesWithTheFirstOne_KeepsTheThumbnail()
    {
        using Presentation presentation = Deck(isLoaded: true);

        byte[] saved = Save(presentation, new SaveOptions { Slides = [presentation.Slides[0]] });

        CollectionAssert.Contains(Names(saved), "docProps/thumbnail.jpeg");
        using Presentation again = Load(saved);
        Assert.AreEqual(Secret, TextOf(again.Slides.Single()));
    }

    [TestMethod]
    [Requirement("FR-ARC-070")]
    [DataRow("new")]
    [DataRow("loaded")]
    [DataRow("default template")]
    [DataRow("modern comments and handouts")]
    public void Save_WithAnyOption_LeavesTheVersionOfThePresentation(string deck)
    {
        SaveOptions[] options =
        [
            new SaveOptions(),
            new SaveOptions { Statistics = StatisticsPolicy.Always },
            new SaveOptions { Statistics = StatisticsPolicy.UpdateIfModified },
            new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } },
            new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } },
            new SaveOptions { Pptx = new PptxSaveOptions { PartNaming = PartNamingPolicy.Normalize } },
        ];
        for (int i = 0; i < options.Length; i++)
        {
            using Presentation presentation = deck == "default template" ? Presentation.Create() : Deck(deck == "loaded");
            if (deck == "modern comments and handouts")
            {
                // Converting comments of the other storage is a change that a save has to make (FR-DOM-170).
                presentation.CommentStorage = CommentStorage.Modern;
                _ = CommentStorageConverter.Convert(presentation, CommentStorage.Modern);
                _ = presentation.SetHandoutMaster(new HandoutMaster(presentation));
            }

            long version = presentation.Version;
            var changes = new List<string>();
            presentation.VersionStamp.Changed += change => changes.Add(change + Environment.StackTrace);

            _ = Save(presentation, options[i]);

            Assert.AreEqual(version, presentation.Version, i + ": " + string.Join('\n', changes));
        }
    }

    [TestMethod]
    [Requirement("FR-PPTX-063")]
    public void Save_Normalize_NumbersEveryFamilyInDocumentOrder()
    {
        byte[] package = Renumber(DeckBytes());
        using Presentation presentation = Load(package);
        presentation.Slides.Move(presentation.Slides[2], 0);
        string[] expected = [.. presentation.Slides.Select(TextOf)];

        byte[] preserved = Save(presentation, new SaveOptions());
        byte[] saved = Save(presentation, new SaveOptions { Pptx = new PptxSaveOptions { PartNaming = PartNamingPolicy.Normalize } });

        CollectionAssert.Contains(Names(preserved), "ppt/slides/slide17.xml");
        string[] names = Names(saved);
        foreach (string family in new[] { "ppt/slides/slide", "ppt/notesSlides/notesSlide", "ppt/slideLayouts/slideLayout", "ppt/slideMasters/slideMaster", "ppt/theme/theme", "ppt/comments/comment" })
        {
            int[] numbers = [.. names.Select(name => Regex.Match(name, "^" + family + "([0-9]+)\\.xml$")).Where(static match => match.Success).Select(static match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).Order()];
            Assert.AreNotEqual(0, numbers.Length, family + " in " + string.Join(" ", names));
            CollectionAssert.AreEqual(Enumerable.Range(1, numbers.Length).ToArray(), numbers, family);
        }

        // The number of a slide is its position, and everything still leads to the right part.
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Contains(">" + expected[i] + "<", Texts(saved)[FormattableString.Invariant($"ppt/slides/slide{i + 1}.xml")]);
        }

        using Presentation again = Load(saved);
        CollectionAssert.AreEqual(expected, again.Slides.Select(TextOf).ToArray());
        CollectionAssert.AreEqual(presentation.Slides.Select(static slide => slide.Comments.Count).ToArray(), again.Slides.Select(static slide => slide.Comments.Count).ToArray());
        CollectionAssert.AreEqual(presentation.Slides.Select(static slide => slide.Notes is not null).ToArray(), again.Slides.Select(static slide => slide.Notes is not null).ToArray());
        CollectionAssert.AreEqual(names, Names(Save(again, new SaveOptions { Pptx = new PptxSaveOptions { PartNaming = PartNamingPolicy.Normalize } })));
    }

    // ---- the deck -----------------------------------------------------------------------------------------------------------------------------------------------------

    // Three slides, of which the first is the one that the tests leave out: with notes, a comment, a section and a custom show of its own, a link to it, and a thumbnail of it.
    private static Presentation Deck(bool isLoaded)
    {
        return isLoaded ? Load(DeckBytes()) : NewDeck();
    }

    internal static byte[] DeckBytes()
    {
        using Presentation presentation = NewDeck();
        return AddThumbnail(Save(presentation, new SaveOptions { Statistics = StatisticsPolicy.Always }));
    }

    private static Presentation NewDeck()
    {
        Presentation presentation = RefFixtures.NewPresentation();
        SlideLayout layout = presentation.Masters.Count > 0 ? presentation.Masters[0].Layouts[0] : RefFixtures.AddMasterAndLayout(presentation).Layout;
        if (presentation.NotesMaster is null)
        {
            _ = presentation.SetNotesMaster(new NotesMaster(presentation));
        }

        presentation.CommentStorage = CommentStorage.Legacy;
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        string[] texts = [Secret, "Kept 1", "Kept 2"];
        foreach (string text in texts)
        {
            Slide slide = RefFixtures.AddSlide(presentation);
            slide.Layout = layout;
            AddBox(slide, text);
            if (text != "Kept 2")
            {
                var notes = new NotesSlide(presentation);
                slide.Notes = notes;
                AddBox(notes, text + " note");
                _ = slide.Comments.Add(author, text + " comment", new CommentOptions { Storage = CommentStorage.Legacy });
            }
        }

        SlideCollection slides = presentation.Slides;
        AddBox(slides[1], "to 1").ClickAction = Hyperlink.ToSlide(slides[0]);
        AddBox(slides[1], "to 3").ClickAction = Hyperlink.ToSlide(slides[2]);
        CustomShow alone = presentation.CustomShows.Add(Secret + " show", [slides[0]]);
        _ = presentation.CustomShows.Add("Both", [slides[0], slides[2]]);
        AddBox(slides[2], "to show").ClickAction = Hyperlink.ToCustomShow(alone, returnAfter: false);
        _ = presentation.Sections.Add(Secret + " section", slides[0]);
        _ = presentation.Sections.Add("Last", slides[1]);
        presentation.SlideShow.Range = SlideShowRange.FromSlides(2, 3);
        return presentation;
    }

    private static AutoShape AddBox(SlideBase page, string text)
    {
        var box = new AutoShape { Name = "Box", IsTextBox = true };
        page.Shapes.Shapes.Add(box);
        _ = box.EnsureTextBody().Paragraphs[0].AppendRun(text);
        return box;
    }

    private static string TextOf(Slide slide)
    {
        return string.Concat(((AutoShape)slide.Shapes.Shapes[0]).TextBody!.Paragraphs[0].Runs.Select(static run => run.Text));
    }

    // ---- packages -----------------------------------------------------------------------------------------------------------------------------------------------------

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    private static byte[] Save(Presentation presentation, SaveOptions options)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, options);
        return output.ToArray();
    }

    private static string[] Names(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        return [.. zip.Entries.Select(static entry => entry.FullName).Order(StringComparer.Ordinal)];
    }

    private static Dictionary<string, string> Texts(byte[] package)
    {
        return Rewrite(package, static (name, text) => (name, text), []).Texts;
    }

    private static byte[] AddThumbnail(byte[] package)
    {
        const string Relationship = "<Relationship Id=\"rIdT\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail\" Target=\"docProps/thumbnail.jpeg\"/></Relationships>";
        return Rewrite(
            package,
            static (name, text) => (name, name switch
            {
                "_rels/.rels" => text.Replace("</Relationships>", Relationship, StringComparison.Ordinal),
                "[Content_Types].xml" => Regex.Replace(text, "(<Types[^>]*>)", "$1<Default Extension=\"jpeg\" ContentType=\"image/jpeg\"/>"),
                _ => text,
            }),
            [("docProps/thumbnail.jpeg", s_thumbnail)]).Package;
    }

    // Gives the slides and their notes, layouts and comments other numbers, everywhere where their names are written.
    private static byte[] Renumber(byte[] package)
    {
        return Rewrite(package, static (name, text) => (Change(name), Change(text)), []).Package;

        static string Change(string text)
        {
            return Regex.Replace(text, "(slides/slide|notesSlides/notesSlide|slideLayouts/slideLayout|comments/comment|theme/theme|slides/_rels/slide|notesSlides/_rels/notesSlide|slideLayouts/_rels/slideLayout)([0-9]+)(\\.xml)",
                static match => match.Groups[1].Value + (int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) + 14).ToString(CultureInfo.InvariantCulture) + match.Groups[3].Value);
        }
    }

    private static (byte[] Package, Dictionary<string, string> Texts) Rewrite(byte[] package, Func<string, string, (string Name, string Text)> change, (string Name, byte[] Content)[] added)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(package)))
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using var copy = new MemoryStream();
                using (Stream content = entry.Open())
                {
                    content.CopyTo(copy);
                }

                bool isXml = entry.FullName.EndsWith(".xml", StringComparison.Ordinal) || entry.FullName.EndsWith(".rels", StringComparison.Ordinal);
                (string name, string text) = change(entry.FullName, Encoding.UTF8.GetString(copy.ToArray()));
                texts.Add(name, text);
                Write(target, name, isXml ? Encoding.UTF8.GetBytes(text) : copy.ToArray());
            }

            foreach ((string name, byte[] content) in added)
            {
                Write(target, name, content);
            }
        }

        return (output.ToArray(), texts);

        static void Write(ZipArchive target, string name, byte[] content)
        {
            using Stream stream = target.CreateEntry(name).Open();
            stream.Write(content);
        }
    }

    // The methods that call each getter, by its token: a call instruction is the byte 28 or 6F with the token behind it (ECMA-335, III.3.19 and III.4.2).
    private static Dictionary<int, List<MethodBase>> FindCallers(Assembly assembly)
    {
        var callers = new Dictionary<int, List<MethodBase>>();
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (Type type in assembly.GetTypes())
        {
            foreach (MethodBase method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
            {
                byte[] code = method.GetMethodBody()?.GetILAsByteArray() ?? [];
                for (int i = 0; i + 4 < code.Length; i++)
                {
                    if (code[i] is 0x28 or 0x6F && code[i + 4] == 0x06)
                    {
                        int token = BitConverter.ToInt32(code, i + 1);
                        if (!callers.TryGetValue(token, out List<MethodBase>? list))
                        {
                            callers.Add(token, list = []);
                        }

                        list.Add(method);
                    }
                }
            }
        }

        return callers;
    }
}
