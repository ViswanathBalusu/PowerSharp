// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Templating;

/// <summary>
/// Tests of <see cref="WebTemplateLimits"/> (T30.12.04, FR-WEB-206, TR-WEB-007): the defaults, the ranges, and every limit (template size, nesting,
/// partial depth, output size, loop iterations and steps) failing with <c>PS3016</c> at the edge and not before it. The expected numbers are written out
/// by hand from FR-WEB-206 and from the templates used.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-206")]
[Requirement("TR-WEB-007")]
public sealed class TemplateLimitsTests
{
    private static readonly DiagnosticCode s_ps3016 = DiagnosticCode.Parse("PS3016");

    private static SafeTemplate Compile(string text, WebTemplateLimits limits, string key = "page.html")
    {
        bool ok = SafeTemplateEngine.TryCompile(key, text, limits.ToParseLimits(), out SafeTemplate? template, out TemplateSyntaxError? error);
        Assert.IsTrue(ok, error?.ToString());
        return template!;
    }

    private static TemplateSyntaxError CompileFails(string text, WebTemplateLimits limits)
    {
        bool ok = SafeTemplateEngine.TryCompile("page.html", text, limits.ToParseLimits(), out SafeTemplate? template, out TemplateSyntaxError? error);
        Assert.IsFalse(ok);
        Assert.IsNull(template);
        Assert.IsNotNull(error);
        Assert.IsTrue(error.IsLimitExceeded, error.ToString());
        Assert.AreEqual(s_ps3016, error.Descriptor.Code);
        Assert.StartsWith("PS3016: template 'page.html', line ", error.ToString(), StringComparison.Ordinal);
        return error;
    }

    private static TemplateRenderInput Input(WebValue model, WebTemplateLimits limits, Func<string, SafeTemplate?>? partials = null)
    {
        return new TemplateRenderInput(model) { Limits = limits.ToRenderLimits(), Partials = partials };
    }

    private static string Render(SafeTemplate template, TemplateRenderInput input)
    {
        bool ok = template.TryRender(input, out string? output, out TemplateRenderError? error);
        Assert.IsTrue(ok, error?.ToString());
        return output!;
    }

    private static TemplateRenderError RenderFails(SafeTemplate template, TemplateRenderInput input, TextWriter? writer = null)
    {
        writer ??= new StringWriter();
        bool ok = template.TryRender(input, writer, out TemplateRenderError? error);
        Assert.IsFalse(ok);
        Assert.IsNotNull(error);
        Assert.IsTrue(error.IsLimitExceeded, error.ToString());
        Assert.AreEqual(s_ps3016, error.Descriptor.Code);
        Assert.StartsWith("PS3016: template 'page.html', line ", error.ToString(), StringComparison.Ordinal);
        return error;
    }

    private static WebValue Items(int count)
    {
        return WebValue.Object([new KeyValuePair<string, WebValue>("items", WebValue.Array(Enumerable.Range(0, count).Select(static i => WebValue.From(i))))]);
    }

    // ------------------------------------------------------------------ defaults and ranges

    [TestMethod]
    public void Defaults_AreTheNumbersOfFrWeb206()
    {
        var limits = new WebTemplateLimits();

        Assert.AreEqual(1_048_576, limits.MaxTemplateBytes);
        Assert.AreEqual(16, limits.MaxPartialDepth);
        Assert.AreEqual(268_435_456L, limits.MaxOutputBytes);
        Assert.AreEqual(10_000_000L, limits.MaxLoopIterations);
        Assert.AreEqual(64, limits.MaxNestingDepth);
        Assert.AreEqual(100_000_000L, limits.MaxSteps);
        limits.Validate();
    }

    [TestMethod]
    public void Defaults_ReachTheParserAndTheRenderer()
    {
        var limits = new WebTemplateLimits();

        Assert.AreEqual(new TemplateParseLimits(1_048_576, 64), limits.ToParseLimits());
        Assert.AreEqual(new TemplateRenderLimits(16, 268_435_456L, 10_000_000L, 100_000_000L), limits.ToRenderLimits());
        Assert.AreEqual(TemplateParseLimits.Default, limits.ToParseLimits());
        Assert.AreEqual(TemplateRenderLimits.Default, limits.ToRenderLimits());
    }

    [TestMethod]
    public void ChangedLimits_ReachTheParserAndTheRenderer()
    {
        var limits = new WebTemplateLimits { MaxTemplateBytes = 7, MaxNestingDepth = 5, MaxPartialDepth = 2, MaxOutputBytes = 11, MaxLoopIterations = 13, MaxSteps = 17 };

        Assert.AreEqual(new TemplateParseLimits(7, 5), limits.ToParseLimits());
        Assert.AreEqual(new TemplateRenderLimits(2, 11L, 13L, 17L), limits.ToRenderLimits());
    }

    [TestMethod]
    public void Records_CompareByValue()
    {
        Assert.AreEqual(new WebTemplateLimits(), new WebTemplateLimits());
        Assert.AreEqual(new WebTemplateLimits { MaxSteps = 5 }, new WebTemplateLimits() with { MaxSteps = 5 });
        Assert.AreNotEqual(new WebTemplateLimits(), new WebTemplateLimits { MaxPartialDepth = 0 });
    }

    [TestMethod]
    public void Validate_AcceptsTheEdgesOfEveryRange()
    {
        new WebTemplateLimits { MaxTemplateBytes = 1, MaxNestingDepth = 1, MaxPartialDepth = 0, MaxOutputBytes = 1, MaxLoopIterations = 1, MaxSteps = 1 }.Validate();
        new WebTemplateLimits
        {
            MaxTemplateBytes = int.MaxValue,
            MaxNestingDepth = 256,
            MaxPartialDepth = int.MaxValue,
            MaxOutputBytes = long.MaxValue,
            MaxLoopIterations = long.MaxValue,
            MaxSteps = long.MaxValue,
        }.Validate();
    }

    [TestMethod]
    [DataRow("MaxTemplateBytes", 0)]
    [DataRow("MaxTemplateBytes", -1)]
    [DataRow("MaxNestingDepth", 0)]
    [DataRow("MaxNestingDepth", 257)]
    [DataRow("MaxPartialDepth", -1)]
    [DataRow("MaxOutputBytes", 0)]
    [DataRow("MaxOutputBytes", -5)]
    [DataRow("MaxLoopIterations", 0)]
    [DataRow("MaxLoopIterations", -1)]
    [DataRow("MaxSteps", 0)]
    [DataRow("MaxSteps", -1)]
    public void Validate_RefusesAValueOutOfRange_AndNamesTheProperty(string property, int value)
    {
        WebTemplateLimits limits = property switch
        {
            "MaxTemplateBytes" => new WebTemplateLimits { MaxTemplateBytes = value },
            "MaxNestingDepth" => new WebTemplateLimits { MaxNestingDepth = value },
            "MaxPartialDepth" => new WebTemplateLimits { MaxPartialDepth = value },
            "MaxOutputBytes" => new WebTemplateLimits { MaxOutputBytes = value },
            "MaxLoopIterations" => new WebTemplateLimits { MaxLoopIterations = value },
            _ => new WebTemplateLimits { MaxSteps = value },
        };

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(limits.Validate);
        Assert.AreEqual(property, thrown.ParamName);
        Assert.Contains(property, thrown.Message, StringComparison.Ordinal);
        Assert.Contains(value.ToString(System.Globalization.CultureInfo.InvariantCulture), thrown.Message, StringComparison.Ordinal);
        Assert.ThrowsExactly<ArgumentException>(() => limits.ToParseLimits());
        Assert.ThrowsExactly<ArgumentException>(() => limits.ToRenderLimits());
    }

    // ------------------------------------------------------------------ template size

    [TestMethod]
    public void TemplateSize_OfOneMiB_IsTheDefaultLimit()
    {
        var limits = new WebTemplateLimits();
        string atLimit = new('x', 1_048_576);

        Assert.AreEqual(atLimit, Render(Compile(atLimit, limits), Input(WebValue.Null, limits)));
        TemplateSyntaxError error = CompileFails(atLimit + "x", limits);
        Assert.AreEqual(1, error.Line);
        Assert.AreEqual(1, error.Column);
        Assert.Contains("1048576", error.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void TemplateSize_CountsBytesOfUtf8_NotCharacters()
    {
        var limits = new WebTemplateLimits { MaxTemplateBytes = 10 };

        // Five two-byte letters are 10 bytes; ten characters of one byte too; a sixth two-byte letter is 12.
        _ = Compile("ééééé", limits);
        _ = Compile("0123456789", limits);
        _ = CompileFails("éééééé", limits);
        _ = CompileFails("0123456789A", limits);

        // A surrogate pair is four bytes of UTF-8 (two UTF-16 units): two pairs and two bytes are 10, three pairs are 12.
        _ = Compile("😀😀ab", limits);
        _ = CompileFails("😀😀😀", limits);
    }

    [TestMethod]
    public void TemplateSize_IsCheckedBeforeTheGrammar()
    {
        // The text is malformed twice over, but it is over the limit first: PS3016, not PS3015.
        _ = CompileFails("{{#if}}{{", new WebTemplateLimits { MaxTemplateBytes = 5 });
    }

    [TestMethod]
    public void NestingDepth_FailsOneLevelOverTheLimit()
    {
        var limits = new WebTemplateLimits { MaxNestingDepth = 3 };

        _ = Compile("{{#if a}}{{#each b}}{{#with c}}x{{/with}}{{/each}}{{/if}}", limits);
        TemplateSyntaxError error = CompileFails("{{#if a}}{{#each b}}{{#with c}}{{^d}}x{{/if}}{{/with}}{{/each}}{{/if}}", limits);
        Assert.AreEqual(1, error.Line);
        Assert.AreEqual(32, error.Column); // the fourth section tag starts at the 32nd character
        Assert.Contains("3", error.Message, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ partial depth

    [TestMethod]
    public void PartialDepth_FailsOnTheFirstPartialOverTheLimit()
    {
        // The page and every partial write "x" and then include the partial 'a' again.
        var limits = new WebTemplateLimits { MaxPartialDepth = 3 };
        SafeTemplate page = Compile("x{{> a}}", limits);
        Func<string, SafeTemplate?> partials = name => name == "a" ? page : null;
        var written = new StringWriter();

        TemplateRenderError error = RenderFails(page, Input(WebValue.Null, limits, partials), written);

        // The page and three nested partials wrote "x" before the fourth level was refused.
        Assert.AreEqual("xxxx", written.ToString());
        Assert.AreEqual(1, error.Line);
        Assert.AreEqual(2, error.Column);
        Assert.Contains("3", error.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void PartialDepth_Within_RendersAndZeroForbidsPartials()
    {
        var limits = new WebTemplateLimits { MaxPartialDepth = 2 };
        SafeTemplate leaf = Compile("c", limits);
        SafeTemplate middle = Compile("b{{> c}}", limits);
        SafeTemplate page = Compile("a{{> b}}", limits);
        Func<string, SafeTemplate?> partials = name => name switch { "b" => middle, "c" => leaf, _ => null };

        Assert.AreEqual("abc", Render(page, Input(WebValue.Null, limits, partials)));
        _ = RenderFails(page, Input(WebValue.Null, limits with { MaxPartialDepth = 1 }, partials));
        _ = RenderFails(page, Input(WebValue.Null, limits with { MaxPartialDepth = 0 }, partials));
        Assert.AreEqual("c", Render(leaf, Input(WebValue.Null, limits with { MaxPartialDepth = 0 }, partials)));
    }

    [TestMethod]
    public void PartialDepth_Default_IsSixteenLevels()
    {
        var limits = new WebTemplateLimits();
        SafeTemplate page = Compile("x{{> a}}", limits);
        Func<string, SafeTemplate?> partials = name => name == "a" ? page : null;
        var written = new StringWriter();

        _ = RenderFails(page, Input(WebValue.Null, limits, partials), written);

        Assert.AreEqual(new string('x', 17), written.ToString()); // the page and sixteen partials
    }

    // ------------------------------------------------------------------ output size

    [TestMethod]
    public void OutputSize_IsCountedInBytesOfUtf8_AndNothingIsWrittenPastIt()
    {
        var limits = new WebTemplateLimits { MaxOutputBytes = 10 };
        SafeTemplate template = Compile("{{v}}", limits);

        Assert.AreEqual("ééééé", Render(template, Input(WebValue.Object([new KeyValuePair<string, WebValue>("v", WebValue.From("ééééé"))]), limits)));

        var written = new StringWriter();
        TemplateRenderError error = RenderFails(template, Input(WebValue.Object([new KeyValuePair<string, WebValue>("v", WebValue.From("éééééé"))]), limits), written);
        Assert.AreEqual(string.Empty, written.ToString());
        Assert.Contains("10", error.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void OutputSize_StopsAtTheTextThatCrossesTheLimit()
    {
        var limits = new WebTemplateLimits { MaxOutputBytes = 5 };
        var written = new StringWriter();

        _ = RenderFails(Compile("abc{{#each items}}de{{/each}}", limits), Input(Items(3), limits), written);

        // "abc" and the first "de" are 5 bytes; the second "de" would be 7.
        Assert.AreEqual("abcde", written.ToString());
    }

    [TestMethod]
    public void OutputSize_Applies_ToAHugeJsonValueBeforeItIsBuilt()
    {
        var limits = new WebTemplateLimits { MaxOutputBytes = 100 };
        SafeTemplate template = Compile("<script type=\"application/json\">{{json this}}</script>", limits);
        WebValue model = Items(1000);

        TemplateRenderError error = RenderFails(template, Input(model, limits));

        Assert.AreEqual(1, error.Line);
    }

    // ------------------------------------------------------------------ iterations and steps

    [TestMethod]
    public void LoopIterations_FailOnTheFirstOneOverTheLimit()
    {
        SafeTemplate template = Compile("{{#each items}}x{{/each}}", new WebTemplateLimits());
        var exact = new WebTemplateLimits { MaxLoopIterations = 3 };

        Assert.AreEqual("xxx", Render(template, Input(Items(3), exact)));
        TemplateRenderError error = RenderFails(template, Input(Items(3), exact with { MaxLoopIterations = 2 }));
        Assert.AreEqual(1, error.Line);
        Assert.AreEqual(1, error.Column);
        Assert.Contains("2", error.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void LoopIterations_AreCountedAcrossNestedLoops_AndPartials()
    {
        var limits = new WebTemplateLimits { MaxLoopIterations = 8 };
        SafeTemplate inner = Compile("{{#each ../items}}y{{/each}}", limits);
        SafeTemplate page = Compile("{{#each items}}{{> inner}}{{/each}}", limits);
        Func<string, SafeTemplate?> partials = name => name == "inner" ? inner : null;

        // Three outer iterations, each running the inner loop of three items: 3 + 3 * 3 = 12 iterations.
        Assert.AreEqual("yyyyyyyyy", Render(page, Input(Items(3), limits with { MaxLoopIterations = 12 }, partials)));
        _ = RenderFails(page, Input(Items(3), limits with { MaxLoopIterations = 11 }, partials));
    }

    [TestMethod]
    public void Steps_CountEveryTagAndText_AndFailPastTheLimit()
    {
        SafeTemplate template = Compile("{{#each items}}x{{/each}}", new WebTemplateLimits());

        // The section is one step and each of the three iterations visits the text: four steps.
        Assert.AreEqual("xxx", Render(template, Input(Items(3), new WebTemplateLimits { MaxSteps = 4 })));
        _ = RenderFails(template, Input(Items(3), new WebTemplateLimits { MaxSteps = 3 }));
    }

    [TestMethod]
    public void Steps_StopPartialsThatMultiplyTheWork()
    {
        // Each of 14 partials includes the next one twice, so the last one runs 2^14 times; the depth stays under its limit and only the step limit bounds it.
        var limits = new WebTemplateLimits { MaxPartialDepth = 20, MaxSteps = 10_000 };
        var partials = new Dictionary<string, SafeTemplate>();
        for (int i = 0; i < 14; i++)
        {
            partials["p" + i] = Compile(i == 13 ? "z" : "{{> p" + (i + 1) + "}}{{> p" + (i + 1) + "}}", limits);
        }

        SafeTemplate page = Compile("{{> p0}}", limits);
        TemplateRenderInput input = Input(WebValue.Null, limits, name => partials.GetValueOrDefault(name));

        TemplateRenderError error = RenderFails(page, input);

        Assert.Contains("10000", error.Message, StringComparison.Ordinal);
        Assert.AreEqual(1, error.Line);

        // With room enough, the same page renders its 2^13 texts: 1 step for the page, 2 + 4 + ... + 2^13 partial tags above them, and 2^13 texts.
        string output = Render(page, Input(WebValue.Null, limits with { MaxSteps = 1 + 16_382 + 8_192 }, name => partials.GetValueOrDefault(name)));
        Assert.AreEqual(8_192, output.Length);
        _ = RenderFails(page, Input(WebValue.Null, limits with { MaxSteps = 16_382 + 8_192 }, name => partials.GetValueOrDefault(name)));
    }
    [TestMethod]
    public void Limits_FailWithTheSameCode_InTheDiagnosticDescriptor()
    {
        Assert.AreEqual("PS3016", new TemplateRenderError("k", default, "m", isLimitExceeded: true).Descriptor.Code.ToString());
        Assert.AreEqual("PS3014", new TemplateRenderError("k", default, "m").Descriptor.Code.ToString());
        Assert.AreEqual("PS3016", new TemplateSyntaxError("k", default, "m", isLimitExceeded: true).Descriptor.Code.ToString());
    }

    [TestMethod]
    public void TheLimits_DoNotChangeAnUnaffectedRender()
    {
        // The same template and model under tight and default limits give the same text when no limit is reached.
        SafeTemplate template = Compile("<p>{{#each items}}{{this}},{{/each}}</p>", new WebTemplateLimits());
        var tight = new WebTemplateLimits { MaxTemplateBytes = 64, MaxNestingDepth = 2, MaxPartialDepth = 1, MaxOutputBytes = 64, MaxLoopIterations = 4, MaxSteps = 64 };

        string expected = "<p>0,1,2,</p>";
        Assert.AreEqual(expected, Render(template, Input(Items(3), new WebTemplateLimits())));
        Assert.AreEqual(expected, Render(template, Input(Items(3), tight)));
        Assert.AreEqual(expected.Length, Encoding.UTF8.GetByteCount(expected));
    }
}
