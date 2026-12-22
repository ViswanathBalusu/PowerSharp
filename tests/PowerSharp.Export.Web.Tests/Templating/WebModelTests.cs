// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Export.Web.Templating;

namespace PowerSharp.Export.Web.Tests.Templating;

[TestClass]
public sealed class WebModelTests
{
    private static WebModelOptions Options => new() { Html = new HtmlExportOptions { Rendering = HtmlDeck.Hermetic() } };

    private static Presentation Create()
    {
        Presentation deck = HtmlDeck.Create(["A"], ["B <&>"]);
        deck.Properties.Core.Title = "Report";
        deck.Properties.Core.Creator = "Author";
        deck.Slides[1].Hidden = false;
        return deck;
    }

    private static string Names(WebValue value)
    {
        return string.Join(' ', value.Members.Select(static member => member.Key));
    }

    private static WebValue Member(WebValue value, string name)
    {
        Assert.IsTrue(value.TryGetMember(name, out WebValue member), name);
        return member;
    }

    private static string Text(WebValue value, string name)
    {
        Assert.IsTrue(Member(value, name).TryGetText(out string text), name);
        return text;
    }

    [TestMethod]
    public void TheModel_HasTheMembersOfTheSpec()
    {
        using Presentation deck = Create();

        WebValue model = WebModel.FromPresentation(deck, Options);

        Assert.AreEqual("deck slides fonts assets options", Names(model));
        WebValue info = Member(model, "deck");
        Assert.AreEqual("title language author slideCount sections", Names(info));
        Assert.AreEqual("Report", Text(info, "title"));
        Assert.AreEqual("Author", Text(info, "author"));
        WebValue slide = Member(model, "slides").Items[1];
        Assert.AreEqual("number id ref title hidden svg image semantic notes comments media links transition timeline", Names(slide));
        Assert.AreEqual("slide:257", Text(slide, "ref"));
        Assert.AreEqual(WebValueKind.TrustedHtml, Member(slide, "svg").Kind);
        Assert.IsTrue(Member(slide, "svg").TryGetTrustedHtml(out TrustedHtml svg));
        Assert.StartsWith("<svg", svg.Html);
        Assert.IsTrue(Member(slide, "semantic").TryGetTrustedHtml(out TrustedHtml semantic));
        Assert.Contains("B &lt;&amp;&gt;", semantic.Html);
        Assert.AreEqual(WebValueKind.Null, Member(slide, "transition").Kind);
        WebValue font = Member(model, "fonts").Items[0];
        Assert.AreEqual("family src format", Names(font));
        Assert.StartsWith("data:font/woff2;base64,", Text(font, "src"));
        Assert.IsTrue(Member(Member(model, "assets"), "css").TryGetTrustedHtml(out TrustedHtml css));
        Assert.Contains("@font-face", css.Html);
    }

    [TestMethod]
    public void Flags_ControlTransitionsAndEmbedding()
    {
        using Presentation deck = Create();
        deck.Slides[0].GetOrCreateTransition().Set(Transitions.TransitionKind.Fade);
        var pipeline = new WebExportPipeline();

        WebValue model = WebModel.FromPresentation(deck, Options with { AnimateTransitions = true, EmbedImages = false, Output = pipeline.Output });

        Assert.AreEqual("Fade", Text(Member(Member(model, "slides").Items[0], "transition"), "type"));
        Assert.StartsWith("fonts/", Text(Member(model, "fonts").Items[0], "src"));
        Assert.IsTrue(pipeline.Output.Contains(Text(Member(model, "fonts").Items[0], "src")));
        _ = Assert.ThrowsExactly<ArgumentException>(() => WebModel.FromPresentation(deck, Options with { EmbedImages = false }));
    }

    [TestMethod]
    public async Task ATemplate_WritesTheModelAsJson()
    {
        using Presentation deck = Create();
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("data", "<script type=\"application/json\">{{json this}}</script><h1>{{deck.title}}</h1>{{#each slides}}<p>{{title}}</p>{{{semantic}}}{{/each}}");
        _ = pipeline.Output.AddTemplate("index.html", "data", WebModel.FromPresentation(deck, Options));
        var sink = new MemorySink();

        await pipeline.SaveAsync(sink, CancellationToken.None);

        string page = Encoding.UTF8.GetString(sink.Content);
        int start = page.IndexOf('>', StringComparison.Ordinal) + 1;
        using var json = JsonDocument.Parse(page[start..page.IndexOf("</script>", StringComparison.Ordinal)]);
        Assert.AreEqual(2, json.RootElement.GetProperty("deck").GetProperty("slideCount").GetInt32());
        Assert.AreEqual(2, json.RootElement.GetProperty("slides").GetArrayLength());
        Assert.Contains("<h1>Report</h1>", page);
    }

    private sealed class MemorySink : IWebOutputSink
    {
        public byte[] Content { get; private set; } = [];

        public async ValueTask SaveAsync(WebOutputFile file, CancellationToken ct)
        {
            using var buffer = new MemoryStream();
            await file.WriteAsync(buffer, ct);
            Content = buffer.ToArray();
        }
    }
}
