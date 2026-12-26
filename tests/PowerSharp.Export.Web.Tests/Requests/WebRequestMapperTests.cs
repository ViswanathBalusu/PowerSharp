// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Reflection;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Requests;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Requests;

/// <summary>The members <c>html</c>, <c>html5</c>, <c>markdown</c>, <c>xaml</c>, <c>gif</c> and <c>frames</c> of an export request (T30.25.01, spec 30 section 12.1).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-340")]
public sealed class WebRequestMapperTests
{
    // What a request does not have on purpose: code (hooks and policies), and what the export request itself or the host has.
    private static readonly string[] s_notInRequests = ["Pages", "Rendering", "Runtime", "ResourcePolicy", "ResourceUrl", "Hooks", "ImageSaving", "Content"];

    // One value for every member that differs from the default.
    private const string Fonts = """ "fonts":{"embedding":"woff","excludedFamilies":["Arial"],"subset":false} """;
    private const string Images = """ "images":{"jpegQuality":60,"sufficientResolution":300,"deleteCroppedAreas":false} """;
    private const string Html = """
        {
          "layout":"slideShow","slideImages":{"bitmap":{"scale":2,"format":"jpeg"}},"slideEmbedding":"external","semanticLayer":"visible","responsive":false,"showSlideTitles":false,
          "openExternalLinksInNewTab":true,"language":"de-CH","notes":"below","comments":"aside","commentsWithoutAuthor":false,
          "media":{"mode":"posters","files":"embed","maxEmbeddedBytes":1000,"baseUri":"https://example.com/m/","captions":false},"css":"p { color: red }","templates":{"html-foot":"<footer>x</footer>"},
        """ + Fonts + "," + Images + "}";

    private const string Html5 = """
        {
          "animateTransitions":false,"animateShapes":false,"resources":"link",
          "player":{"controls":false,"keyboard":false,"hashNavigation":false,"autoPlay":true,"loop":true,"respectReducedMotion":false,"externalScript":true},
          "semanticLayer":"none","notes":"aside","comments":"below","commentsWithoutAuthor":false,
          "media":{"mode":"omit","maxEmbeddedBytes":1000,"baseUri":"https://example.com/m/","captions":false},"templates":{"html5-foot":"<footer>x</footer>"},
        """ + Fonts + "," + Images + "}";

    private const string Markdown = """
        {
          "flavor":"github","profile":"llmFriendly","exportType":"visual","fileName":"a/b.md","imagesFolder":"pictures","baseUrl":"https://example.com/","newLine":"crlf",
          "repeatedSpaces":"alternateToNbsp","removeEmptyLines":true,"includeHiddenSlides":true,"includeNotes":false,"includeComments":true,"showSlideNumbers":true,"includeRefs":true,
          "slideNumberFormat":"{0} of {1}","visualImages":"svg"
        }
        """;

    private const string Xaml = """{"includeHiddenSlides":true,"text":"outlines","fileNamePattern":"p{0}.xaml"}""";

    private const string Gif = """
        {
          "frameSize":{"width":320,"height":180},"includeHiddenSlides":true,"animateShapes":true,"optimizeFrames":false,"transitionFramesPerSecond":10,"defaultSlideDurationMs":1500,
          "clickStepDurationMs":500,"loopCount":3,"palette":"global","dither":"none"
        }
        """;

    private const string Frames = """
        {
          "framesPerSecond":12.5,"frameSize":{"width":320,"height":180},"includeTransitions":false,"animateShapes":false,"includeHiddenSlides":true,"reducedMotion":true,
          "defaultSlideDurationMs":1500,"clickStepDurationMs":500,"maxFrames":10
        }
        """;

    [TestMethod]
    [DataRow("html", Html)]
    [DataRow("html5", Html5)]
    [DataRow("markdown", Markdown)]
    [DataRow("xaml", Xaml)]
    [DataRow("gif", Gif)]
    [DataRow("frames", Frames)]
    public void EveryOption_HasAMemberInTheRequest_ThatSetsIt(string format, string json)
    {
        object made = Map(format, json, out List<OpError> errors);
        Assert.IsEmpty(errors, string.Join('\n', errors));
        Validate(made);
        var missing = new List<string>();

        // Html5 leaves where media are to its member resources.
        Compare(made, Map(format, null, out _), string.Empty, missing, format == "html5" ? ["Media.Files"] : []);
        Assert.IsEmpty(missing, "An option without a member in the request, or one that the mapper leaves out: " + string.Join(", ", missing));
    }

    [TestMethod]
    [DataRow("html", """{"fonts":{},"media":{},"images":{},"templates":{}}""")]
    [DataRow("html5", """{"player":{},"fonts":{},"media":{},"images":{},"templates":{}}""")]
    [DataRow("markdown", "{}")]
    [DataRow("xaml", "{}")]
    [DataRow("gif", """{"frameSize":null}""")]
    [DataRow("frames", """{"frameSize":null}""")]
    public void MissingMembers_KeepTheDefaults(string format, string json)
    {
        object made = Map(format, json, out List<OpError> errors);
        Assert.IsEmpty(errors, string.Join('\n', errors));
        Validate(made);
        object standard = format switch
        {
            "html" => new HtmlExportOptions(),
            "html5" => new Html5ExportOptions(),
            "markdown" => new MarkdownExportOptions(),
            "xaml" => new XamlExportOptions(),
            "gif" => new GifExportOptions(),
            _ => new FrameGenerationOptions { MaxFrames = 20_000 },
        };
        foreach (object options in new[] { made, Map(format, null, out _) })
        {
            foreach (PropertyInfo property in options.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                Assert.IsTrue(AreSame(property.GetValue(options), property.GetValue(standard)), property.Name);
            }
        }
    }

    [TestMethod]
    [DataRow("html", """{"slideImages":{"bitmap":{"scale":0.05}}}""", "/slideImages/bitmap/scale")]
    [DataRow("html", """{"slideImages":{"bitmap":{"scale":10.5}}}""", "/slideImages/bitmap/scale")]
    [DataRow("html", """{"images":{"jpegQuality":0}}""", "/images/jpegQuality")]
    [DataRow("html", """{"images":{"jpegQuality":101}}""", "/images/jpegQuality")]
    [DataRow("html", """{"images":{"sufficientResolution":35}}""", "/images/sufficientResolution")]
    [DataRow("html", """{"media":{"maxEmbeddedBytes":-1}}""", "/media/maxEmbeddedBytes")]
    [DataRow("html", """{"media":{"maxEmbeddedBytes":2147483649}}""", "/media/maxEmbeddedBytes")]
    [DataRow("html5", """{"images":{"sufficientResolution":2401}}""", "/images/sufficientResolution")]
    [DataRow("html5", """{"media":{"maxEmbeddedBytes":-1}}""", "/media/maxEmbeddedBytes")]
    [DataRow("markdown", """{"slideNumberFormat":"01234567890123456789012345678901234567890123456789012345678901234"}""", "/slideNumberFormat")]
    [DataRow("markdown", """{"visualImages":{"bitmap":{"scale":0}}}""", "/visualImages/bitmap/scale")]
    [DataRow("gif", """{"frameSize":{"width":15,"height":16}}""", "/frameSize/width")]
    [DataRow("gif", """{"frameSize":{"width":16,"height":4097}}""", "/frameSize/height")]
    [DataRow("gif", """{"transitionFramesPerSecond":51}""", "/transitionFramesPerSecond")]
    [DataRow("gif", """{"defaultSlideDurationMs":0}""", "/defaultSlideDurationMs")]
    [DataRow("gif", """{"clickStepDurationMs":600001}""", "/clickStepDurationMs")]
    [DataRow("gif", """{"loopCount":65536}""", "/loopCount")]
    [DataRow("frames", """{"framesPerSecond":0.5}""", "/framesPerSecond")]
    [DataRow("frames", """{"maxFrames":1000001}""", "/maxFrames")]
    [DataRow("frames", """{"maxFrames":0}""", "/maxFrames")]
    public void ValueOutsideItsRange_IsRefusedWithItsPlace(string format, string json, string place)
    {
        _ = Map(format, json, out List<OpError> errors);
        AssertError(errors, PsaCodes.ValueOutOfRange, "/" + format + place);
    }

    [TestMethod]
    [DataRow("html", """{"layout":"pages"}""", "/layout")]
    [DataRow("html", """{"title":"x"}""", "/title")]
    [DataRow("html", """{"fonts":{"embedding":"ttf"}}""", "/fonts/embedding")]
    [DataRow("html", """{"fonts":{"excludedFamilies":["Arial"," "]}}""", "/fonts/excludedFamilies/1")]
    [DataRow("html", """{"slideImages":"png"}""", "/slideImages")]
    [DataRow("html", """{"slideImages":{}}""", "/slideImages")]
    [DataRow("html", """{"slideImages":{"bitmap":{"format":"gif"}}}""", "/slideImages/bitmap/format")]
    [DataRow("html", """{"language":"not a tag"}""", "/language")]
    [DataRow("html", """{"media":{"baseUri":"javascript:x"}}""", "/media/baseUri")]
    [DataRow("html", """{"media":{"baseUri":"https://example.com/?a"}}""", "/media/baseUri")]
    [DataRow("html5", """{"media":{"files":"embed"}}""", "/media/files")]
    [DataRow("html5", """{"player":{"speed":2}}""", "/player/speed")]
    [DataRow("markdown", """{"flavor":"best"}""", "/flavor")]
    [DataRow("markdown", """{"newLine":"crLf"}""", "/newLine")]
    [DataRow("markdown", """{"fileName":"../a.md"}""", "/fileName")]
    [DataRow("markdown", """{"imagesFolder":"/tmp"}""", "/imagesFolder")]
    [DataRow("markdown", """{"slideNumberFormat":"{2}"}""", "/slideNumberFormat")]
    [DataRow("xaml", """{"fileNamePattern":"page.xaml"}""", "/fileNamePattern")]
    [DataRow("xaml", """{"fileNamePattern":"page{0}.html"}""", "/fileNamePattern")]
    [DataRow("gif", """{"palette":"none"}""", "/palette")]
    [DataRow("frames", """{"content":"displayLists"}""", "/content")]
    public void WrongValue_IsRefusedWithItsPlace(string format, string json, string place)
    {
        _ = Map(format, json, out List<OpError> errors);
        AssertError(errors, PsaCodes.SchemaViolation, "/" + format + place);
    }

    [TestMethod]
    public void LongTextsAndLists_AreRefusedWithTheirLengthOnly()
    {
        _ = Map("html", "{\"css\":\"" + new string('q', (1024 * 1024) + 1) + "\"}", out List<OpError> errors);
        AssertError(errors, PsaCodes.ValueOutOfRange, "/html/css");
        Assert.DoesNotContain("qqqq", errors[0].ToString());
        _ = Map("html", "{\"templates\":{\"html-foot\":\"" + new string('q', (256 * 1024) + 1) + "\"}}", out errors);
        AssertError(errors, PsaCodes.ValueOutOfRange, "/html/templates/html-foot");
        _ = Map("html5", "{\"templates\":{" + string.Join(',', Enumerable.Range(0, 65).Select(static i => "\"t" + i + "\":\"x\"")) + "}}", out errors);
        AssertError(errors, PsaCodes.ValueOutOfRange, "/html5/templates");
        _ = Map("html", "{\"fonts\":{\"excludedFamilies\":[" + string.Join(',', Enumerable.Repeat("\"A\"", 65)) + "]}}", out errors);
        AssertError(errors, PsaCodes.ValueOutOfRange, "/html/fonts/excludedFamilies");
    }

    [TestMethod]
    public void TemplateThatDoesNotCompile_IsRefusedWithItsKeyAndItsLine()
    {
        _ = Map("html", """{"templates":{"html-foot":"a\n{{"}}""", out List<OpError> errors);
        AssertError(errors, "PSA3001", "/html/templates/html-foot");
        Assert.Contains("line 2", errors[0].ToString());
    }

    [TestMethod]
    public void NullResolution_KeepsEveryPixel()
    {
        Assert.IsNull(((HtmlExportOptions)Map("html", """{"images":{"sufficientResolution":null}}""", out _)).Images.SufficientResolution);
        Assert.IsNull(((Html5ExportOptions)Map("html5", """{"images":{"sufficientResolution":null}}""", out _)).Images.SufficientResolution);
    }

    [TestMethod]
    public void NotesOfTheLayout_StayUnlessTheMemberSaysOtherwise()
    {
        var notes = new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.Aside, CommentsWithoutAuthor: false);
        var errors = new List<OpError>();
        Assert.AreEqual(notes, WebRequestMapper.MapHtml(JsonElement.Parse("{}"), notes, out _, errors).Notes);
        Assert.AreEqual(notes with { Notes = HtmlSidePlacement.None }, WebRequestMapper.MapHtml(JsonElement.Parse("""{"notes":"none"}"""), notes, out _, errors).Notes);
        Assert.AreEqual(notes with { Comments = HtmlSidePlacement.None }, WebRequestMapper.MapHtml5(JsonElement.Parse("""{"comments":"none"}"""), notes, out _, errors).Notes);
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    [DataRow("html", "{}", false)]
    [DataRow("html", """{"layout":"slideShow","slideEmbedding":"inline","media":{"files":"embed"}}""", false)]
    [DataRow("html", """{"layout":"slidePerFile"}""", true)]
    [DataRow("html", """{"slideEmbedding":"external"}""", true)]
    [DataRow("html", """{"fonts":{"embedding":"link"}}""", true)]
    [DataRow("html", """{"media":{"files":"link"}}""", true)]
    [DataRow("html5", "{}", false)]
    [DataRow("html5", """{"resources":"link"}""", true)]
    [DataRow("html5", """{"player":{"externalScript":true}}""", true)]
    [DataRow("html5", """{"fonts":{"embedding":"link"}}""", true)]
    public void FilesBesideThePage_AreTold(string format, string json, bool expected)
    {
        var errors = new List<OpError>();
        bool needsFiles;
        _ = format == "html"
            ? (object)WebRequestMapper.MapHtml(JsonElement.Parse(json), new HtmlNotesOptions(), out needsFiles, errors)
            : WebRequestMapper.MapHtml5(JsonElement.Parse(json), new HtmlNotesOptions(), out needsFiles, errors);
        Assert.IsEmpty(errors);
        Assert.AreEqual(expected, needsFiles);
    }

    [TestMethod]
    public void EveryFlavor_HasItsName()
    {
        foreach (MarkdownFlavor flavor in Enum.GetValues<MarkdownFlavor>())
        {
            string name = JsonNamingPolicy.CamelCase.ConvertName(flavor.ToString());
            Assert.AreEqual(flavor, ((MarkdownExportOptions)Map("markdown", "{\"flavor\":\"" + name + "\"}", out _)).Flavor);
        }
    }

    [TestMethod]
    public void SeveralErrors_AreToldTogether()
    {
        _ = Map("gif", """{"loopCount":-1,"transitionFramesPerSecond":0}""", out List<OpError> errors);
        Assert.HasCount(2, errors);
    }

    private static object Map(string format, string? json, out List<OpError> errors)
    {
        errors = [];
        JsonElement? element = json is null ? null : JsonElement.Parse(json);
        return format switch
        {
            "html" => WebRequestMapper.MapHtml(element, new HtmlNotesOptions(), out _, errors),
            "html5" => WebRequestMapper.MapHtml5(element, new HtmlNotesOptions(), out _, errors),
            "markdown" => WebRequestMapper.MapMarkdown(element, errors),
            "xaml" => WebRequestMapper.MapXaml(element, out _, errors),
            "gif" => WebRequestMapper.MapGif(element, errors),
            _ => WebRequestMapper.MapFrames(element, 20_000, errors),
        };
    }

    private static void Validate(object options)
    {
        MethodInfo validate = options.GetType().GetMethod("Validate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, [])!;
        _ = validate.Invoke(options, null);
    }

    private static void AssertError(List<OpError> errors, string code, string place)
    {
        Assert.HasCount(1, errors, string.Join('\n', errors));
        Assert.AreEqual(code, errors[0].Code, errors[0].ToString());
        Assert.AreEqual(place, errors[0].JsonPointer);
    }

    // Goes into the records of the options, so that an option that a later change adds to one of them is found too.
    private static void Compare(object made, object standard, string prefix, List<string> missing, string[] elsewhere)
    {
        foreach (PropertyInfo property in made.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            string name = prefix + property.Name;
            if (s_notInRequests.Contains(name) || elsewhere.Contains(name))
            {
                continue;
            }

            object? value = property.GetValue(made);
            if (value is HtmlFontOptions or HtmlMediaOptions or HtmlImageOptions or HtmlNotesOptions or Html5PlayerOptions)
            {
                Compare(value, property.GetValue(standard)!, name + ".", missing, elsewhere);
            }
            else if (AreSame(value, property.GetValue(standard)))
            {
                missing.Add(name);
            }
        }
    }

    private static bool AreSame(object? made, object? standard)
    {
        return made is HtmlFontOptions fonts && standard is HtmlFontOptions other
            ? fonts.Embedding == other.Embedding && fonts.Subset == other.Subset && fonts.ExcludedFamilies.SequenceEqual(other.ExcludedFamilies)
            : made is IEnumerable list and not string && standard is IEnumerable second ? list.Cast<object>().SequenceEqual(second.Cast<object>()) : Equals(made, standard);
    }
}
