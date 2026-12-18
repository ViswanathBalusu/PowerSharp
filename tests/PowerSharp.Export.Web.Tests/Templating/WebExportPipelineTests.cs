// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Templating;

/// <summary>
/// Tests of the web templating pipeline (T30.13.01, FR-WEB-200, FR-WEB-209, FR-WEB-211, FR-WEB-203, FR-WEB-206): templates that compile when they are
/// added, replaced by key and read as partials; global and local storage that templates can read; custom engines; and <c>SaveAsync</c> that renders
/// one file at a time, in order, hands each file to the sink once and writes nothing for a render that fails. Every expected value is written out by
/// hand from the spec and the templates used.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-200")]
[Requirement("FR-WEB-203")]
[Requirement("FR-WEB-209")]
[Requirement("FR-WEB-211")]
public sealed class WebExportPipelineTests
{
    private static readonly DiagnosticCode s_ps3002 = DiagnosticCode.Parse("PS3002");

    private static readonly DiagnosticCode s_ps3014 = DiagnosticCode.Parse("PS3014");

    private static readonly DiagnosticCode s_ps3015 = DiagnosticCode.Parse("PS3015");

    private static readonly DiagnosticCode s_ps3016 = DiagnosticCode.Parse("PS3016");

    // ------------------------------------------------------------------ helpers

    private static WebValue S(string text)
    {
        return WebValue.From(text);
    }

    private static WebValue Obj(params (string Name, WebValue Value)[] members)
    {
        return WebValue.Object(members.Select(static m => new KeyValuePair<string, WebValue>(m.Name, m.Value)));
    }

    private static string RenderToString(WebExportPipeline pipeline, string key, WebValue? model = null, string path = "index.html", WebStorage? local = null)
    {
        using var writer = new StringWriter();
        pipeline.RenderTemplate(key, model ?? WebValue.Null, path, writer, CancellationToken.None, local);
        return writer.ToString();
    }

    private static WebTemplateException RenderFails(WebExportPipeline pipeline, string key, WebValue? model = null, string path = "index.html")
    {
        return Assert.ThrowsExactly<WebTemplateException>(() => RenderToString(pipeline, key, model, path));
    }

    private static string Utf8(byte[] bytes)
    {
        return new UTF8Encoding(false).GetString(bytes);
    }

    // A template that runs a delegate; the engine counts what it compiled.
    private sealed class DelegateTemplate : IWebTemplate
    {
        private readonly Action<WebTemplateContext, TextWriter> _render;

        public DelegateTemplate(Action<WebTemplateContext, TextWriter> render)
        {
            _render = render;
        }

        public void Render(WebTemplateContext context, TextWriter output)
        {
            _render(context, output);
        }
    }

    private sealed class DelegateEngine : IWebTemplateEngine
    {
        private readonly Func<string, string, IWebTemplate?> _compile;

        public DelegateEngine(Func<string, string, IWebTemplate?> compile)
        {
            _compile = compile;
        }

        public List<(string Key, string Text)> Compiled { get; } = [];

        public IWebTemplate Compile(string key, string templateText)
        {
            Compiled.Add((key, templateText));
            return _compile(key, templateText)!;
        }
    }

    private sealed class RecordingSink : IWebOutputSink
    {
        public RecordingSink(List<string>? log = null)
        {
            Log = log ?? [];
        }

        public List<string> Log { get; }

        public List<(string Path, string MediaType, byte[] Bytes)> Files { get; } = [];

        public MemoryStream? LastDestination { get; private set; }

        public async ValueTask SaveAsync(WebOutputFile file, CancellationToken ct)
        {
            Log.Add("begin " + file.Path);
            var destination = new MemoryStream();
            LastDestination = destination;
            await file.WriteAsync(destination, ct);
            Files.Add((file.Path, file.MediaType, destination.ToArray()));
            Log.Add("end " + file.Path);
        }
    }

    private sealed class CancellingSink : IWebOutputSink
    {
        private readonly CancellationTokenSource _source;

        public CancellingSink(CancellationTokenSource source)
        {
            _source = source;
        }

        public int Count { get; private set; }

        public ValueTask SaveAsync(WebOutputFile file, CancellationToken ct)
        {
            Count++;
            _source.Cancel();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class GrowingSink : IWebOutputSink
    {
        private readonly RecordingSink _inner;

        private readonly Action _grow;

        public GrowingSink(RecordingSink inner, Action grow)
        {
            _inner = inner;
            _grow = grow;
        }

        public ValueTask SaveAsync(WebOutputFile file, CancellationToken ct)
        {
            _grow();
            return _inner.SaveAsync(file, ct);
        }
    }

    // ------------------------------------------------------------------ options and construction

    [TestMethod]
    public void Options_Defaults_AreTheSketchOfSection36()
    {
        var options = new WebPipelineOptions();

        Assert.AreSame(SafeTemplateEngine.Instance, options.Engine);
        Assert.IsFalse(options.EmbedImages);
        Assert.IsTrue(options.AnimateTransitions);
        Assert.IsTrue(options.AnimateShapes);
        Assert.IsFalse(options.Strict);
        Assert.AreEqual(new WebTemplateLimits(), options.Limits);
    }

    [TestMethod]
    public void Options_NullEngineLimitsOrRuntime_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => _ = new WebPipelineOptions { Engine = null! });
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => _ = new WebPipelineOptions { Limits = null! });
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => _ = new WebPipelineOptions { Runtime = null! });
    }

    [TestMethod]
    public void Constructor_LimitOutOfRange_NamesTheProperty()
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => _ = new WebExportPipeline(new WebPipelineOptions { Limits = new WebTemplateLimits { MaxSteps = 0 } }));

        Assert.AreEqual("MaxSteps", error.ParamName);
    }

    [TestMethod]
    public void Constructor_WithoutOptions_UsesTheSafeEngine()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "<p>{{title}}</p>");

        Assert.AreEqual("<p>A &amp; B</p>", RenderToString(pipeline, "page", Obj(("title", S("A & B")))));
        Assert.IsNotNull(pipeline.Global);
    }

    // ------------------------------------------------------------------ template set

    [TestMethod]
    public void Add_CompilesAtOnce_AndContainsTheKey()
    {
        var pipeline = new WebExportPipeline();

        Assert.IsFalse(pipeline.Templates.Contains("page"));
        pipeline.Templates.Add("page", "<p>{{title}}</p>");

        Assert.IsTrue(pipeline.Templates.Contains("page"));
        Assert.IsFalse(pipeline.Templates.Contains("Page"), "Keys are compared ordinally.");
        Assert.AreEqual(1, pipeline.Templates.Count);
    }

    [TestMethod]
    public void Add_TemplateThatDoesNotCompile_ThrowsWithKeyLineAndColumn()
    {
        var pipeline = new WebExportPipeline();

        WebTemplateException error = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("site/a.html", "a\n{{}}"));

        Assert.AreEqual(s_ps3015, error.Code);
        Assert.AreEqual("site/a.html", error.TemplateKey);
        Assert.AreEqual(2, error.Line);
        Assert.AreEqual(3, error.Column);
        Assert.IsNotNull(error.Location);
        Assert.AreEqual("site/a.html", error.Location.PartName);
        Assert.AreEqual(2, error.Location.Line);
        Assert.AreEqual(3, error.Location.Column);
        Assert.Contains("Template 'site/a.html', line 2, column 3: Expected a path but found '}}'.", error.Message);
        Assert.IsFalse(pipeline.Templates.Contains("site/a.html"), "A template that fails to compile is not registered.");
    }

    [TestMethod]
    public void Add_ContextAnalysisError_IsAlsoPs3015()
    {
        var pipeline = new WebExportPipeline();

        // A value in an unquoted attribute is refused at compile time (FR-WEB-202).
        WebTemplateException error = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("page", "<a href={{u}}>x</a>"));

        Assert.AreEqual(s_ps3015, error.Code);
        Assert.AreEqual("page", error.TemplateKey);
        Assert.AreEqual(1, error.Line);
    }

    [TestMethod]
    public void Add_CompileError_IsReportedToTheDiagnosticsSink()
    {
        var sink = new CollectingDiagnosticsSink();
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Runtime = new ExportRuntimeOptions { Diagnostics = sink } });

        _ = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("page", "{{"));

        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual(s_ps3015, sink.Diagnostics[0].Code);
        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics[0].Severity);
        Assert.AreEqual("page", sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    public void Add_NullAndEmptyArguments_AreRefused()
    {
        var pipeline = new WebExportPipeline();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.Templates.Add(null!, "x"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Templates.Add(string.Empty, "x"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.Templates.Add("k", null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.Templates.AddEmbedded("k", null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.Templates.AddEmbedded(string.Empty, WebTemplateSource.FromText("x")));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.Templates.Contains(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => WebTemplateSource.FromText(null!));
    }

    [TestMethod]
    public void Add_TemplateTextOverTheLimit_FailsWithPs3016_AtTheEdge()
    {
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Limits = new WebTemplateLimits { MaxTemplateBytes = 10 } });

        pipeline.Templates.Add("exact", new string('a', 10));
        WebTemplateException ascii = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("long", new string('a', 11)));

        // Six characters of two UTF-8 bytes each are 12 bytes.
        WebTemplateException accents = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("accents", new string('\u00E9', 6)));

        Assert.AreEqual(s_ps3016, ascii.Code);
        Assert.AreEqual(s_ps3016, accents.Code);
        Assert.AreEqual("accents", accents.TemplateKey);
        Assert.IsTrue(pipeline.Templates.Contains("exact"));
        Assert.IsFalse(pipeline.Templates.Contains("long"));
        pipeline.Templates.Add("fiveAccents", new string('\u00E9', 5));
    }

    [TestMethod]
    public void Add_NestingOverTheLimit_FailsWithPs3016()
    {
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Limits = new WebTemplateLimits { MaxNestingDepth = 2 } });

        pipeline.Templates.Add("two", "{{#if a}}{{#if b}}x{{/if}}{{/if}}");
        WebTemplateException error = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("three", "{{#if a}}{{#if b}}{{#if c}}x{{/if}}{{/if}}{{/if}}"));

        Assert.AreEqual(s_ps3016, error.Code);
        Assert.AreEqual("three", error.TemplateKey);
    }

    [TestMethod]
    public void Add_SameKey_ReplacesTheTemplate_AndAPartialChangesEveryTemplateThatIncludesIt()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.AddEmbedded("slide", WebTemplateSource.FromText("built-in:{{name}}"));
        pipeline.Templates.Add("page", "[{{> slide}}]");
        WebValue model = Obj(("name", S("n")));

        Assert.AreEqual("built-in:n", RenderToString(pipeline, "slide", model));
        Assert.AreEqual("[built-in:n]", RenderToString(pipeline, "page", model));

        pipeline.Templates.Add("slide", "custom:{{name}}");

        Assert.AreEqual("custom:n", RenderToString(pipeline, "slide", model));
        Assert.AreEqual("[custom:n]", RenderToString(pipeline, "page", model));
        Assert.AreEqual(2, pipeline.Templates.Count);
    }

    [TestMethod]
    public void Add_ReplacementThatDoesNotCompile_KeepsTheOldTemplate()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("t", "old");

        _ = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("t", "{{#if}}"));

        Assert.AreEqual("old", RenderToString(pipeline, "t"));
    }

    [TestMethod]
    public void AddEmbedded_FromUtf8_DropsTheByteOrderMark_AndRefusesInvalidBytes()
    {
        var pipeline = new WebExportPipeline();

        pipeline.Templates.AddEmbedded("bom", WebTemplateSource.FromUtf8(new byte[] { 0xEF, 0xBB, 0xBF, 0x41, 0xC3, 0xA9 }));
        pipeline.Templates.AddEmbedded("plain", WebTemplateSource.FromUtf8(new byte[] { 0x42 }));

        Assert.AreEqual("A\u00E9", RenderToString(pipeline, "bom"));
        Assert.AreEqual("B", RenderToString(pipeline, "plain"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => WebTemplateSource.FromUtf8(new byte[] { 0xC3, 0x28 }));
        Assert.AreEqual("hello", WebTemplateSource.FromText("hello").Text);
    }

    [TestMethod]
    public void Partial_ThatIsNotRegistered_FailsWithPs3014()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("page", "a\n  {{> missing}}");

        WebTemplateException error = RenderFails(pipeline, "page");

        Assert.AreEqual(s_ps3014, error.Code);
        Assert.AreEqual("page", error.TemplateKey);
        Assert.AreEqual(2, error.Line);
        Assert.AreEqual(3, error.Column);
        Assert.Contains("There is no partial named 'missing'.", error.Message);
    }

    // ------------------------------------------------------------------ storage

    [TestMethod]
    public void Storage_PutTryGetAndContainsKey_RoundTrip()
    {
        var pipeline = new WebExportPipeline();
        WebStorage global = pipeline.Global;

        Assert.IsFalse(global.ContainsKey("a"));
        Assert.IsFalse(global.TryGet("a", out WebValue missing));
        Assert.AreEqual(WebValueKind.Null, missing.Kind);

        global.Put("a", S("one"));
        global.Put("b", WebValue.Null);
        global.Put("a", S("two"));

        Assert.IsTrue(global.ContainsKey("a"));
        Assert.IsTrue(global.ContainsKey("b"), "A null value is an entry.");
        Assert.IsTrue(global.TryGet("a", out WebValue found));
        Assert.IsTrue(found.TryGetText(out string? text));
        Assert.AreEqual("two", text);
        Assert.IsFalse(global.ContainsKey("A"), "Keys are compared ordinally.");
        Assert.AreEqual(2, global.Count);
    }

    [TestMethod]
    public void Storage_NullAndEmptyArguments_AreRefused()
    {
        WebStorage storage = new WebExportPipeline().Global;

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => storage.Put(null!, S("x")));
        _ = Assert.ThrowsExactly<ArgumentException>(() => storage.Put(string.Empty, S("x")));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => storage.Put("k", null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => storage.TryGet(null!, out _));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => storage.ContainsKey(null!));
    }

    [TestMethod]
    public void Templates_ReadGlobalAndLocalStorage()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Global.Put("site", Obj(("title", S("Deck")), ("year", WebValue.From(2026))));
        pipeline.Global.Put("name", S("G"));
        pipeline.Templates.Add("both", "{{@global.name}}-{{@local.page}}-{{@global.site}}|{{json @global.site}}");
        pipeline.Templates.Add("empty", "[{{@local.page}}][{{@global.nothing}}]");
        var local = new WebStorage();
        local.Put("page", S("P<1>"));

        // An object renders as nothing as text; the json helper writes it.
        Assert.AreEqual("G-P&lt;1&gt;-|{\"title\":\"Deck\",\"year\":2026}", RenderToString(pipeline, "both", local: local));
        Assert.AreEqual("[][]", RenderToString(pipeline, "empty"), "The local storage of a render starts empty.");
    }

    [TestMethod]
    public void Templates_CannotReachStorageBelowAName()
    {
        var pipeline = new WebExportPipeline();

        WebTemplateException error = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("page", "{{@global.site.title}}"));

        Assert.AreEqual(s_ps3015, error.Code);
    }

    [TestMethod]
    public void Local_IsEmptyAtTheStartOfEveryRender_AndSharedWithWithModel()
    {
        var seen = new List<string>();
        var engine = new DelegateEngine((_, _) => new DelegateTemplate((context, writer) =>
        {
            seen.Add(context.Local.ContainsKey("n") ? "has" : "empty");
            context.Local.Put("n", WebValue.From(1));
            WebTemplateContext sub = context.WithModel(S("sub"));
            Assert.AreSame(context.Local, sub.Local);
            Assert.AreSame(context.Global, sub.Global);
            Assert.IsTrue(sub.Local.ContainsKey("n"));
            Assert.IsTrue(sub.Model.TryGetText(out string? text));
            writer.Write(text);
        }));
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine });
        pipeline.Templates.Add("t", "x");

        Assert.AreEqual("sub", RenderToString(pipeline, "t"));
        Assert.AreEqual("sub", RenderToString(pipeline, "t"));

        Assert.AreEqual("empty,empty", string.Join(",", seen));
    }

    [TestMethod]
    public void WithModel_NullModel_IsRefused()
    {
        WebTemplateContext? captured = null;
        var engine = new DelegateEngine((_, _) => new DelegateTemplate((context, _) => captured = context));
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine });
        pipeline.Templates.Add("t", "x");
        _ = RenderToString(pipeline, "t", S("m"));

        Assert.IsNotNull(captured);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => captured.WithModel(null!));
        Assert.IsTrue(captured.Model.TryGetText(out string? text));
        Assert.AreEqual("m", text);
    }

    // ------------------------------------------------------------------ custom engines

    [TestMethod]
    public void CustomEngine_IsUsedToCompileAndRender()
    {
        var engine = new DelegateEngine(static (key, text) => new DelegateTemplate((context, writer) =>
        {
            Assert.IsTrue(context.Model.TryGetText(out string? model));
            Assert.IsTrue(context.Global.TryGet("g", out WebValue g));
            Assert.IsTrue(g.TryGetText(out string? global));
            writer.Write(key + ":" + text + ":" + model + ":" + global);
        }));
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine });
        pipeline.Global.Put("g", S("G"));

        pipeline.Templates.Add("k", "text {{ not parsed");

        Assert.AreEqual("k:text {{ not parsed:M:G", RenderToString(pipeline, "k", S("M")));
        CollectionAssert.AreEqual(new[] { ("k", "text {{ not parsed") }, engine.Compiled);
    }

    [TestMethod]
    public void CustomEngine_CompileErrorThatItThrows_PassesThrough()
    {
        var engine = new DelegateEngine(static (key, _) => throw new WebTemplateException(s_ps3015, "bad", key, 4, 2));
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine });

        WebTemplateException error = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("k", "x"));

        Assert.AreEqual(4, error.Line);
        Assert.AreEqual(2, error.Column);
        Assert.IsFalse(pipeline.Templates.Contains("k"));
    }

    [TestMethod]
    public void CustomEngine_ReturningNull_IsRefused()
    {
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = new DelegateEngine(static (_, _) => null) });

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => pipeline.Templates.Add("k", "x"));
        Assert.IsFalse(pipeline.Templates.Contains("k"));
    }

    [TestMethod]
    public void CustomEngine_TemplateTextOverTheLimit_IsRefusedBeforeTheEngineSeesIt()
    {
        var engine = new DelegateEngine(static (_, _) => new DelegateTemplate(static (_, _) => { }));
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine, Limits = new WebTemplateLimits { MaxTemplateBytes = 4 } });

        WebTemplateException error = Assert.ThrowsExactly<WebTemplateException>(() => pipeline.Templates.Add("k", "12345"));

        Assert.AreEqual(s_ps3016, error.Code);
        Assert.AreEqual(0, engine.Compiled.Count);
    }

    [TestMethod]
    public void CustomEngine_OutputOverTheLimit_FailsWithPs3016_AtTheEdge()
    {
        var engine = new DelegateEngine(static (_, text) => new DelegateTemplate((_, writer) => writer.Write(text)));
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine, Limits = new WebTemplateLimits { MaxOutputBytes = 5 } });
        pipeline.Templates.Add("five", "12345");
        pipeline.Templates.Add("six", "123456");
        pipeline.Templates.Add("accents", "\u00E9\u00E9\u00E9");

        Assert.AreEqual("12345", RenderToString(pipeline, "five"));
        WebTemplateException six = RenderFails(pipeline, "six");
        WebTemplateException accents = RenderFails(pipeline, "accents");

        Assert.AreEqual(s_ps3016, six.Code);
        Assert.AreEqual("six", six.TemplateKey);
        Assert.AreEqual(s_ps3016, accents.Code, "Three characters of two bytes are six bytes.");
    }

    [TestMethod]
    public void CustomEngine_WriteLine_UsesLf_AndEveryWriteOverloadIsCounted()
    {
        var engine = new DelegateEngine(static (_, _) => new DelegateTemplate(static (_, writer) =>
        {
            writer.Write('a');
            writer.Write("b");
            writer.Write("cde".ToCharArray(), 1, 2);
            writer.Write("f".AsSpan());
            writer.WriteLine("g");
            writer.Write("{0}", "h");
        }));
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine });
        pipeline.Templates.Add("t", "x");

        Assert.AreEqual("abdefg\nh", RenderToString(pipeline, "t"));

        var tight = new WebExportPipeline(new WebPipelineOptions { Engine = engine, Limits = new WebTemplateLimits { MaxOutputBytes = 7 } });
        tight.Templates.Add("t", "x");
        Assert.AreEqual(s_ps3016, RenderFails(tight, "t").Code, "The text is 8 bytes long.");
    }

    // ------------------------------------------------------------------ safe engine through the pipeline

    [TestMethod]
    public void SafeEngine_StrictOption_FailsWithPs3014_AndKeyLineAndColumn()
    {
        var sink = new CollectingDiagnosticsSink();
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Strict = true, Runtime = new ExportRuntimeOptions { Diagnostics = sink } });
        pipeline.Templates.Add("x.html", "x\n{{missing}}");

        WebTemplateException error = RenderFails(pipeline, "x.html");

        Assert.AreEqual(s_ps3014, error.Code);
        Assert.AreEqual("x.html", error.TemplateKey);
        Assert.AreEqual(2, error.Line);
        Assert.AreEqual(1, error.Column);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual(s_ps3014, sink.Diagnostics[0].Code);
    }

    [TestMethod]
    public void SafeEngine_NotStrict_RendersAMissAsNothing()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("t", "[{{missing}}]");

        Assert.AreEqual("[]", RenderToString(pipeline, "t"));
    }

    [TestMethod]
    public void SafeEngine_RawValueThatIsNotTrusted_FailsWithPs3014()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("t", "{{{body}}}");

        WebTemplateException error = RenderFails(pipeline, "t", Obj(("body", S("<b>"))));

        Assert.AreEqual(s_ps3014, error.Code);
    }

    [TestMethod]
    public void SafeEngine_PipelineLimits_ApplyToRenders()
    {
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Limits = new WebTemplateLimits { MaxPartialDepth = 1, MaxLoopIterations = 2 } });
        pipeline.Templates.Add("a", "{{> b}}");
        pipeline.Templates.Add("b", "{{> c}}");
        pipeline.Templates.Add("c", "x");
        pipeline.Templates.Add("shallow", "{{> c}}");
        pipeline.Templates.Add("loop", "{{#each items}}x{{/each}}");
        WebValue two = Obj(("items", WebValue.Array([S("1"), S("2")])));
        WebValue three = Obj(("items", WebValue.Array([S("1"), S("2"), S("3")])));

        Assert.AreEqual("x", RenderToString(pipeline, "shallow"));
        Assert.AreEqual(s_ps3016, RenderFails(pipeline, "a").Code);
        Assert.AreEqual("xx", RenderToString(pipeline, "loop", two));
        Assert.AreEqual(s_ps3016, RenderFails(pipeline, "loop", three).Code);
    }

    [TestMethod]
    public void SafeEngine_OutputLimit_FailsWithPs3016()
    {
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Limits = new WebTemplateLimits { MaxOutputBytes = 3 } });
        pipeline.Templates.Add("ok", "abc");
        pipeline.Templates.Add("big", "abcd");

        Assert.AreEqual("abc", RenderToString(pipeline, "ok"));
        Assert.AreEqual(s_ps3016, RenderFails(pipeline, "big").Code);
    }

    [TestMethod]
    public void SafeEngine_DroppedUrl_IsReportedAsPs3002()
    {
        var sink = new CollectingDiagnosticsSink();
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Runtime = new ExportRuntimeOptions { Diagnostics = sink } });
        pipeline.Templates.Add("t", "<a href=\"{{u}}\">x</a>");

        string html = RenderToString(pipeline, "t", Obj(("u", S("javascript:alert(1)"))));

        Assert.DoesNotContain("javascript", html);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code == s_ps3002), "The URL policy reports the dropped URL.");
    }

    [TestMethod]
    public void SafeEngine_ResourceHelper_UsesTheBoundFileRelativeToTheOutputPath()
    {
        var pipeline = new WebExportPipeline();
        WebValue picture = S("picture");
        WebValue other = S("other");
        pipeline.Output.BindResource(pipeline.Output.AddImage("images/a b.png", new byte[] { 1 }, "image/png"), picture);
        pipeline.Templates.Add("t", "<img src=\"{{resource pic}}\">");

        Assert.AreEqual("<img src=\"../images/a%20b.png\">", RenderToString(pipeline, "t", Obj(("pic", picture)), "pages/index.html"));
        Assert.AreEqual("<img src=\"images/a%20b.png\">", RenderToString(pipeline, "t", Obj(("pic", picture)), "index.html"));
        Assert.AreEqual("<img src=\"\">", RenderToString(pipeline, "t", Obj(("pic", other)), "index.html"));
    }

    [TestMethod]
    public void SafeEngine_StandaloneInstance_CompilesAndReportsErrorsAsExceptions()
    {
        IWebTemplate template = SafeTemplateEngine.Instance.Compile("k", "{{a}}");

        Assert.IsNotNull(template);
        WebTemplateException error = Assert.ThrowsExactly<WebTemplateException>(() => SafeTemplateEngine.Instance.Compile("bad", "{{#if}}"));
        Assert.AreEqual(s_ps3015, error.Code);
        Assert.AreEqual("bad", error.TemplateKey);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SafeTemplateEngine.Instance.Compile(null!, "x"));
    }

    [TestMethod]
    public void RenderTemplate_UnknownKey_FailsWithPs3014()
    {
        var pipeline = new WebExportPipeline();

        WebTemplateException error = RenderFails(pipeline, "nothing");

        Assert.AreEqual(s_ps3014, error.Code);
        Assert.AreEqual("nothing", error.TemplateKey);
        Assert.AreEqual(0, error.Line);
        Assert.IsNull(error.Location?.Line);
    }

    // ------------------------------------------------------------------ SaveAsync

    [TestMethod]
    public async Task SaveAsync_RendersOneFileAtATimeInRegistrationOrder_AndHandsEachToTheSinkOnce()
    {
        var log = new List<string>();
        var engine = new DelegateEngine((key, _) => new DelegateTemplate((_, writer) =>
        {
            log.Add("render " + key);
            writer.Write(key);
        }));
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine });
        pipeline.Templates.Add("one", "-");
        pipeline.Templates.Add("two", "-");
        pipeline.Templates.Add("three", "-");

        // Registered out of the alphabetical order, and one template used twice.
        pipeline.AddFile(pipeline.CreateTemplateFile("b/two.html", "two", WebValue.Null));
        pipeline.AddFile(pipeline.CreateTemplateFile("a.html", "one", WebValue.Null));
        pipeline.AddFile(pipeline.CreateTemplateFile("c.css", "three", WebValue.Null));
        pipeline.AddFile(pipeline.CreateTemplateFile("again.html", "one", WebValue.Null));
        var sink = new RecordingSink(log);

        await pipeline.SaveAsync(sink);

        Assert.AreEqual(
            "begin b/two.html|render two|end b/two.html|begin a.html|render one|end a.html|begin c.css|render three|end c.css|begin again.html|render one|end again.html",
            string.Join("|", log));
        Assert.AreEqual("b/two.html|a.html|c.css|again.html", string.Join("|", sink.Files.Select(static f => f.Path)));
        Assert.AreEqual("two|one|three|one", string.Join("|", sink.Files.Select(static f => Utf8(f.Bytes))));
        Assert.AreEqual("text/html|text/html|text/css|text/html", string.Join("|", sink.Files.Select(static f => f.MediaType)));
    }

    [TestMethod]
    public async Task SaveAsync_FileText_IsUtf8WithoutByteOrderMark()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("t", "\u00E9{{x}}\U0001F600\n");
        pipeline.AddFile(pipeline.CreateTemplateFile("index.html", "t", Obj(("x", S("<")))));
        var sink = new RecordingSink();

        await pipeline.SaveAsync(sink);

        // U+00E9 is C3 A9; "&lt;" is 26 6C 74 3B; U+1F600 is F0 9F 98 80; then LF.
        CollectionAssert.AreEqual(new byte[] { 0xC3, 0xA9, 0x26, 0x6C, 0x74, 0x3B, 0xF0, 0x9F, 0x98, 0x80, 0x0A }, sink.Files.Single().Bytes);
    }

    [TestMethod]
    public async Task SaveAsync_FailedRender_WritesNothing_ReportsPs3014_AndStopsTheLaterFiles()
    {
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Strict = true });
        pipeline.Templates.Add("ok", "fine");
        pipeline.Templates.Add("bad", "start {{missing}}");
        pipeline.AddFile(pipeline.CreateTemplateFile("a.html", "ok", WebValue.Null));
        pipeline.AddFile(pipeline.CreateTemplateFile("b.html", "bad", WebValue.Null));
        pipeline.AddFile(pipeline.CreateTemplateFile("c.html", "ok", WebValue.Null));
        var sink = new RecordingSink();

        WebTemplateException error = await Assert.ThrowsExactlyAsync<WebTemplateException>(async () => await pipeline.SaveAsync(sink));

        Assert.AreEqual(s_ps3014, error.Code);
        Assert.AreEqual("bad", error.TemplateKey);
        Assert.AreEqual("begin a.html|end a.html|begin b.html", string.Join("|", sink.Log));
        Assert.IsNotNull(sink.LastDestination);
        Assert.AreEqual(0L, sink.LastDestination.Length, "The text before the failing tag is not written.");
    }

    [TestMethod]
    public async Task SaveAsync_TemplateKeyIsLookedUpWhenTheFileIsWritten_SoATemplateMayBeAddedUntilThen()
    {
        var pipeline = new WebExportPipeline();
        pipeline.AddFile(pipeline.CreateTemplateFile("a.html", "late", WebValue.Null));
        pipeline.Templates.Add("late", "added after the file");
        var sink = new RecordingSink();

        await pipeline.SaveAsync(sink);

        Assert.AreEqual("added after the file", Utf8(sink.Files.Single().Bytes));
        var empty = new WebExportPipeline();
        empty.AddFile(empty.CreateTemplateFile("a.html", "nothing", WebValue.Null));
        WebTemplateException error = await Assert.ThrowsExactlyAsync<WebTemplateException>(async () => await empty.SaveAsync(new RecordingSink()));
        Assert.AreEqual(s_ps3014, error.Code);
    }

    [TestMethod]
    public async Task SaveAsync_NoFiles_NeverCallsTheSink()
    {
        var pipeline = new WebExportPipeline();
        var sink = new RecordingSink();

        await pipeline.SaveAsync(sink);

        Assert.IsEmpty(sink.Log);
    }

    [TestMethod]
    public void SaveAsync_NullSink_IsRefusedAtOnce()
    {
        var pipeline = new WebExportPipeline();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = pipeline.SaveAsync(null!).AsTask();
        });
    }

    [TestMethod]
    public async Task SaveAsync_CancelledToken_StopsBeforeTheNextFile()
    {
        using var cts = new CancellationTokenSource();
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("t", "x");
        pipeline.AddFile(pipeline.CreateTemplateFile("a.html", "t", WebValue.Null));
        pipeline.AddFile(pipeline.CreateTemplateFile("b.html", "t", WebValue.Null));
        var sink = new CancellingSink(cts);

        _ = await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await pipeline.SaveAsync(sink, cts.Token));

        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    public async Task SaveAsync_FilesRegisteredDuringTheSave_BelongToTheNextSave()
    {
        var pipeline = new WebExportPipeline();
        pipeline.Templates.Add("t", "x");
        pipeline.AddFile(pipeline.CreateTemplateFile("a.html", "t", WebValue.Null));
        var sink = new RecordingSink();
        var growing = new GrowingSink(sink, () => pipeline.AddFile(pipeline.CreateTemplateFile("late.html", "t", WebValue.Null)));

        await pipeline.SaveAsync(growing);
        Assert.AreEqual(1, sink.Files.Count);

        await pipeline.SaveAsync(sink);
        Assert.AreEqual(3, sink.Files.Count);
    }

    [TestMethod]
    public async Task SaveAsync_LargeFile_CrossesTheChunksOfTheBuffer_Intact()
    {
        const int Size = (80 * 1024 * 2) + 5;
        var engine = new DelegateEngine(static (_, _) => new DelegateTemplate(static (_, writer) =>
        {
            for (int i = 0; i < Size; i++)
            {
                writer.Write((char)('a' + (i % 26)));
            }
        }));
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Engine = engine });
        pipeline.Templates.Add("t", "x");
        pipeline.AddFile(pipeline.CreateTemplateFile("big.html", "t", WebValue.Null));
        var sink = new RecordingSink();

        await pipeline.SaveAsync(sink);

        byte[] bytes = sink.Files.Single().Bytes;
        Assert.AreEqual(Size, bytes.Length);
        for (int i = 0; i < Size; i++)
        {
            if (bytes[i] != (byte)('a' + (i % 26)))
            {
                Assert.Fail("Byte " + i + " differs.");
            }
        }
    }

    // ------------------------------------------------------------------ template files

    [TestMethod]
    [DataRow("a.html", "text/html")]
    [DataRow("a/b.HTM", "text/html")]
    [DataRow("a.css", "text/css")]
    [DataRow("a.js", "text/javascript")]
    [DataRow("a.mjs", "text/javascript")]
    [DataRow("data.json", "application/json")]
    [DataRow("a.svg", "image/svg+xml")]
    [DataRow("a.xml", "application/xml")]
    [DataRow("a.md", "text/markdown")]
    [DataRow("README", "text/plain")]
    [DataRow("a.txt", "text/plain")]
    public void CreateTemplateFile_MediaType_FollowsTheExtension(string path, string mediaType)
    {
        var pipeline = new WebExportPipeline();

        WebOutputFile file = pipeline.CreateTemplateFile(path, "t", WebValue.Null);

        Assert.AreEqual(path, file.Path);
        Assert.AreEqual(mediaType, file.MediaType);
    }

    [TestMethod]
    public void CreateTemplateFile_BadArguments_AreRefused()
    {
        var pipeline = new WebExportPipeline();

        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.CreateTemplateFile("../x.html", "t", WebValue.Null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.CreateTemplateFile("/x.html", "t", WebValue.Null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pipeline.CreateTemplateFile("x.html", string.Empty, WebValue.Null));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.CreateTemplateFile("x.html", "t", null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.CreateTemplateFile(null!, "t", WebValue.Null));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pipeline.AddFile(null!));
        Assert.AreEqual(0, pipeline.FileCount);
    }

    [TestMethod]
    public void OutputFile_WriteToNullDestination_IsRefused()
    {
        var pipeline = new WebExportPipeline();
        WebOutputFile file = pipeline.CreateTemplateFile("a.html", "t", WebValue.Null);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = file.WriteAsync(null!).AsTask();
        });
    }

    // ------------------------------------------------------------------ the buffer and the limited writer

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(81919)]
    [DataRow(81920)]
    [DataRow(81921)]
    [DataRow(163840)]
    [DataRow(250000)]
    public async Task ChunkedBuffer_WritesBackExactlyWhatWasWritten(int size)
    {
        byte[] expected = new byte[size];
        for (int i = 0; i < size; i++)
        {
            expected[i] = (byte)((i * 7) + 3);
        }

        using var buffer = new ChunkedBuffer();

        // Written in uneven pieces so that pieces straddle the chunk edges.
        int offset = 0;
        int piece = 1;
        while (offset < size)
        {
            int count = Math.Min(piece, size - offset);
            buffer.Write(expected, offset, count);
            offset += count;
            piece = Math.Min((piece * 3) + 1, 100_000);
        }

        using var result = new MemoryStream();
        await buffer.WriteToAsync(result, CancellationToken.None);

        Assert.AreEqual((long)size, buffer.Length);
        Assert.AreEqual((long)size, buffer.Position);
        CollectionAssert.AreEqual(expected, result.ToArray());
    }

    [TestMethod]
    public void ChunkedBuffer_IsWriteOnly()
    {
        using var buffer = new ChunkedBuffer();

        Assert.IsTrue(buffer.CanWrite);
        Assert.IsFalse(buffer.CanRead);
        Assert.IsFalse(buffer.CanSeek);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => buffer.Read(new byte[1], 0, 1));
        _ = Assert.ThrowsExactly<NotSupportedException>(() => buffer.Seek(0, SeekOrigin.Begin));
        _ = Assert.ThrowsExactly<NotSupportedException>(() => buffer.SetLength(0));
        _ = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            buffer.Position = 0;
        });
    }

    [TestMethod]
    public async Task ChunkedBuffer_CancelledToken_StopsTheWrite()
    {
        using var buffer = new ChunkedBuffer();
        buffer.WriteByte(1);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await buffer.WriteToAsync(new MemoryStream(), cts.Token));
    }

    [TestMethod]
    public void LimitedTextWriter_CountsSurrogatePairsAsFourBytes_EvenWhenSplit()
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        // U+1F600 is four bytes, in one write or in two.
        var whole = new LimitedTextWriter(new StringWriter(), 4, reporter, "k");
        whole.Write("\U0001F600");
        var split = new LimitedTextWriter(new StringWriter(), 4, reporter, "k");
        split.Write('\uD83D');
        split.Write('\uDE00');
        var spanSplit = new LimitedTextWriter(new StringWriter(), 4, reporter, "k");
        spanSplit.Write("a\uD83D".AsSpan());
        _ = Assert.ThrowsExactly<WebTemplateException>(() => spanSplit.Write("\uDE00".AsSpan()), "One byte, then a pair: five bytes.");

        var tooTight = new LimitedTextWriter(new StringWriter(), 3, reporter, "k");
        tooTight.Write('\uD83D');
        _ = Assert.ThrowsExactly<WebTemplateException>(() => tooTight.Write('\uDE00'));

        // A lone high surrogate is replaced by three bytes (U+FFFD) when it is encoded.
        var lone = new LimitedTextWriter(new StringWriter(), 4, reporter, "k");
        lone.Write('\uD83D');
        lone.Write('a');
        _ = Assert.ThrowsExactly<WebTemplateException>(() => lone.Write('b'));
    }

    [TestMethod]
    public void LimitedTextWriter_ForwardsTextAndFlush_AndIgnoresNullString()
    {
        using var inner = new StringWriter();
        var writer = new LimitedTextWriter(inner, 100, new DiagnosticsReporter(DiagnosticsSinks.Null), "k");

        writer.Write((string?)null);
        writer.Write("ab");
        writer.WriteLine();
        writer.Flush();

        Assert.AreEqual("ab\n", inner.ToString());
        Assert.AreEqual(Encoding.UTF8.WebName, writer.Encoding.WebName);
    }
}
