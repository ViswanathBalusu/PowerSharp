// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Callbacks;

/// <summary>
/// Tests of the callback contexts (T29.11.01, FR-SVG-086, FR-SVG-087, FR-SVG-016): what a context exposes, the validation of what a callback sets,
/// the order of the calls, the wrapping of an exception into <c>SvgExportException</c> with <c>PS2909</c> and the ref, and the end of a context's
/// life. Shapes come from a real presentation, resolved through <c>ElementRef.Resolve</c>; the document model has no public way yet to add a slide or
/// a shape (and no shape that hosts text), so the deck is built by reflection as the traversal tests do and the text spans are looked up in a table.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgCallbackTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly SizeF s_page = new(960f, 540f);

    private static readonly string[] s_allAttributes = ["id", "data-ref", "class", "data-kind", "data-x-1", "aria-label"];

    private static readonly string[] s_plainAttributes = ["id", "data-ref"];

    private static readonly string[] s_heroIds = ["hero", "hero-2", "hero-3"];

    private static readonly string[] s_badClasses = ["", " ", "a b", "1a", "-a", "a.b", "a:b", "a\u00e9", "a\n", "a#b"];

    private static readonly string[] s_goodClasses = ["a", "_", "_a", "A-b_1", "hero", "x--y", "Z9"];

    private static readonly string[] s_badDataNames = ["", "A", "1a", "-a", "a_b", "a.b", "a b", "aB", "a\u00e9", "ref"];

    private static readonly string[] s_goodDataNames = ["a", "z9", "my-value", "a-", "role", "refs", "xref"];

    private static readonly string[] s_badIds = ["", "1a", "a b", "a:b", "-a", "a<b", "a\"b"];

    private sealed class Deck
    {
        internal Deck(int shapes = 3)
        {
            Presentation = Presentation.Create();
            Slide = Construct<Slide>(Presentation);
            object ids = typeof(Presentation).GetProperty("PageIds", Any)!.GetValue(Presentation)!;
            _ = ids.GetType().GetMethod("AssignNewId", Any)!.Invoke(ids, [Slide]);
            _ = Presentation.Slides.GetType().GetMethod("AttachLast", Any)!.Invoke(Presentation.Slides, [Slide]);
            var shapeList = new List<AutoShape>();
            for (int i = 0; i < shapes; i++)
            {
                AutoShape shape = Construct<AutoShape>();
                shape.Name = "shape " + i;
                Slide.Shapes.Shapes.Add(shape);
                shapeList.Add(shape);
            }

            Shapes = shapeList;
            Refs = [.. shapeList.Select(static shape => ElementRef.Of(shape))];
        }

        internal Presentation Presentation { get; }

        internal Slide Slide { get; }

        internal List<AutoShape> Shapes { get; }

        internal IReadOnlyList<ElementRef> Refs { get; }

        internal DisplayListBuilder Page()
        {
            var builder = new DisplayListBuilder(s_page);
            foreach (ElementRef reference in Refs)
            {
                builder.BeginElement(reference.ToString());
                builder.EndElement();
            }

            return builder;
        }
    }

    private static T Construct<T>(params object[] arguments)
        where T : class
    {
        return (T)Activator.CreateInstance(typeof(T), Any, binder: null, arguments, culture: null)!;
    }

    private static string Emit(DisplayListBuilder page, SvgCallbackInvoker invoker, DiagnosticsReporter? diagnostics = null)
    {
        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, new SvgDefinitions(), accessibility: true, invoker.HasShapeCallback ? invoker.InvokeShape : null, diagnostics).EmitPage(page.Build());
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        return text.ToString();
    }

    private static XElement[] Groups(string svg)
    {
        return [.. XDocument.Parse(svg).Root!.Elements().Where(static e => e.Name.LocalName == "g")];
    }

    private static SvgCallbackInvoker ForShapes(Deck deck, Action<SvgShapeContext> onShape, DiagnosticsReporter? diagnostics = null)
    {
        return SvgCallbackInvoker.For(new SvgCallbacks(OnShape: onShape), deck.Presentation, diagnostics);
    }

    private static SvgShapeGroup Group(string reference)
    {
        var parsed = ElementRef.Parse(reference);
        return new SvgShapeGroup(parsed, "s1-" + parsed.Steps[^1].Id);
    }

    // ------------------------------------------------------------------ what a shape context exposes

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void ShapeContext_ExposesTheRef_TheShapeOfTheModel_AndTheGeneratedId()
    {
        var deck = new Deck(shapes: 1);
        var seen = new List<(ElementRef Ref, Shape Shape, string Id)>();
        SvgCallbackInvoker invoker = ForShapes(deck, context => seen.Add((context.Ref, context.Shape, context.Id)));

        _ = Emit(deck.Page(), invoker);

        Assert.HasCount(1, seen);
        Assert.AreEqual(deck.Refs[0], seen[0].Ref);
        Assert.AreSame(deck.Shapes[0], seen[0].Shape);
        Assert.AreEqual("s" + deck.Slide.Id + "-" + deck.Shapes[0].Id, seen[0].Id);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    [Requirement("FR-SVG-016")]
    [Requirement("FR-SVG-087")]
    public void ShapeContext_IdClassesDataAndAriaLabel_AreWrittenOnTheGroup_AfterIdAndDataRef()
    {
        var deck = new Deck(shapes: 1);
        SvgCallbackInvoker invoker = ForShapes(deck, static context =>
        {
            context.Id = "hero";
            context.AddClass("card");
            context.SetData("kind", "title");
            context.AddClass("wide");
            context.AddClass("card");
            context.SetData("kind", "headline");
            context.SetData("x-1", "v");
            context.SetAriaLabel("Quarterly \"results\" <draft> & more");
        });

        XElement group = Groups(Emit(deck.Page(), invoker)).Single();

        CollectionAssert.AreEqual(
            s_allAttributes,
            group.Attributes().Select(static a => a.Name.LocalName).ToArray());
        Assert.AreEqual("hero", (string?)group.Attribute("id"));
        Assert.AreEqual(deck.Refs[0].ToString(), (string?)group.Attribute("data-ref"));
        Assert.AreEqual("card wide", (string?)group.Attribute("class"));
        Assert.AreEqual("headline", (string?)group.Attribute("data-kind"));
        Assert.AreEqual("v", (string?)group.Attribute("data-x-1"));
        Assert.AreEqual("Quarterly \"results\" <draft> & more", (string?)group.Attribute("aria-label"));
    }

    [TestMethod]
    [Requirement("FR-SVG-087")]
    public void ShapeContext_WithoutASetting_WritesNoExtraAttribute()
    {
        var deck = new Deck(shapes: 1);
        SvgCallbackInvoker invoker = ForShapes(deck, static _ => { });

        XElement group = Groups(Emit(deck.Page(), invoker)).Single();

        CollectionAssert.AreEqual(s_plainAttributes, group.Attributes().Select(static a => a.Name.LocalName).ToArray());
    }

    [TestMethod]
    [Requirement("FR-SVG-016")]
    public void ShapeContext_CallbackIdThatCollides_IsSuffixedWithPS2902()
    {
        var deck = new Deck();
        var sink = new CollectingDiagnosticsSink();
        SvgCallbackInvoker invoker = ForShapes(deck, static context => context.Id = "hero", new DiagnosticsReporter(sink));

        string svg = Emit(deck.Page(), invoker, new DiagnosticsReporter(sink));

        CollectionAssert.AreEqual(s_heroIds, Groups(svg).Select(static g => (string?)g.Attribute("id")).ToArray());
        Assert.HasCount(2, sink.Diagnostics);
        Assert.AreEqual("PS2902", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(deck.Refs[1].ToString(), sink.Diagnostics[0].ElementRef);
    }

    // ------------------------------------------------------------------ order (FR-SVG-086)

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void OnShape_IsCalledOncePerShapeGroup_InDocumentOrder_BeforeTheGroupIsWritten()
    {
        var deck = new Deck();
        var seen = new List<string>();

        // Calls are made while the page is emitted; the second shape's group is not in the buffer yet when its callback runs.
        var body = new SvgPageBuffer();
        SvgCallbackInvoker invoker = ForShapes(deck, context =>
        {
            seen.Add(context.Ref.ToString() + "@" + body.OperationCount);
        });
        // The display list lists the shapes in reverse of their order in the model: document order is the order of the display list.
        var builder = new DisplayListBuilder(s_page);
        foreach (ElementRef reference in deck.Refs.Reverse())
        {
            builder.BeginElement(reference.ToString());
            builder.EndElement();
        }

        new SvgPageEmitter(body, new SvgDefinitions(), accessibility: true, invoker.InvokeShape).EmitPage(builder.Build());

        // Every group is start, two attributes and end: 4 operations each, so the n-th callback ran with 4 * n operations in the buffer.
        string[] expected = [.. deck.Refs.Reverse().Select(static (r, i) => r.ToString() + "@" + (4 * i))];
        CollectionAssert.AreEqual(expected, seen);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void OnShape_ForNestedShapes_RunsOuterBeforeInner()
    {
        var deck = new Deck(shapes: 2);
        var seen = new List<string>();
        SvgCallbackInvoker invoker = ForShapes(deck, context => seen.Add(context.Ref.ToString()));
        var builder = new DisplayListBuilder(s_page);
        builder.BeginElement(deck.Refs[0].ToString());
        builder.BeginElement(deck.Refs[1].ToString());
        builder.EndElement();
        builder.EndElement();

        _ = Emit(builder, invoker);

        CollectionAssert.AreEqual(new[] { deck.Refs[0].ToString(), deck.Refs[1].ToString() }, seen);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void WithoutAnOnShapeAction_NothingIsLookedUpAndNothingIsCalled()
    {
        int lookups = 0;
        var onlySpans = new SvgCallbacks(OnTextSpan: static _ => { });
        var invoker = new SvgCallbackInvoker(onlySpans, _ =>
        {
            lookups++;
            return null;
        });

        invoker.InvokeShape(Group("slide:1/shape:2"));
        new SvgCallbackInvoker(null, _ => throw new InvalidOperationException()).InvokeShape(Group("slide:1/shape:2"));

        Assert.IsFalse(invoker.HasShapeCallback);
        Assert.IsTrue(invoker.HasTextSpanCallback);
        Assert.AreEqual(0, lookups);
        Assert.IsFalse(new SvgCallbackInvoker(null, _ => null).HasTextSpanCallback);
    }

    // ------------------------------------------------------------------ validation (FR-SVG-087, FR-SVG-016)

    [TestMethod]
    [Requirement("FR-SVG-087")]
    public void AddClass_RefusesWhatIsNotAClassToken_AndAcceptsTheTokensOfTheSpec()
    {
        var deck = new Deck(shapes: 1);
        SvgCallbackInvoker invoker = ForShapes(deck, static context =>
        {
            foreach (string bad in s_badClasses)
            {
                _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddClass(bad), "Class '" + bad + "'");
            }

            foreach (string good in s_goodClasses)
            {
                context.AddClass(good);
            }

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => context.AddClass(null!));
        });

        XElement group = Groups(Emit(deck.Page(), invoker)).Single();

        Assert.AreEqual(string.Join(' ', s_goodClasses), (string?)group.Attribute("class"));
    }

    [TestMethod]
    [Requirement("FR-SVG-087")]
    public void SetData_RefusesWhatIsNotADataName_AndAcceptsTheNamesOfTheSpec()
    {
        var deck = new Deck(shapes: 1);
        SvgCallbackInvoker invoker = ForShapes(deck, static context =>
        {
            foreach (string bad in s_badDataNames)
            {
                _ = Assert.ThrowsExactly<ArgumentException>(() => context.SetData(bad, "v"), "Name '" + bad + "'");
            }

            foreach (string good in s_goodDataNames)
            {
                context.SetData(good, "v-" + good);
            }

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => context.SetData(null!, "v"));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => context.SetData("a", null!));
        });

        XElement group = Groups(Emit(deck.Page(), invoker)).Single();

        foreach (string good in s_goodDataNames)
        {
            Assert.AreEqual("v-" + good, (string?)group.Attribute("data-" + good), good);
        }

        Assert.AreEqual(deck.Refs[0].ToString(), (string?)group.Attribute("data-ref"), "The exporter's data-ref is not touched.");
        Assert.AreEqual(s_goodDataNames.Length + 2, group.Attributes().Count());
    }

    [TestMethod]
    [Requirement("FR-SVG-016")]
    public void Id_RefusesWhatIsNotAnXmlName_AndKeepsTheGeneratedIdWhenTheCallbackSetsNothing()
    {
        var deck = new Deck(shapes: 1);
        string generated = string.Empty;
        SvgCallbackInvoker invoker = ForShapes(deck, context =>
        {
            generated = context.Id;
            foreach (string bad in s_badIds)
            {
                _ = Assert.ThrowsExactly<ArgumentException>(() => context.Id = bad, "ID '" + bad + "'");
            }

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => context.Id = null!);
            Assert.AreEqual(generated, context.Id, "A refused value changes nothing.");
        });

        XElement group = Groups(Emit(deck.Page(), invoker)).Single();

        Assert.AreEqual(generated, (string?)group.Attribute("id"));
    }

    [TestMethod]
    [Requirement("FR-SVG-087")]
    public void AriaLabel_IsAnyText_AndNullIsRefused()
    {
        var deck = new Deck(shapes: 1);
        SvgCallbackInvoker invoker = ForShapes(deck, static context =>
        {
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => context.SetAriaLabel(null!));
            context.SetAriaLabel("Chart: 5 < 6 && 7 > 3, \"quoted\", 'single', line\tbreak \u00e9\u4e2d");
        });

        XElement group = Groups(Emit(deck.Page(), invoker)).Single();

        Assert.AreEqual("Chart: 5 < 6 && 7 > 3, \"quoted\", 'single', line\tbreak \u00e9\u4e2d", (string?)group.Attribute("aria-label"));
    }

    // ------------------------------------------------------------------ exceptions (FR-SVG-086)

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void ACallbackThatThrows_AbortsTheExport_WithPS2909_TheRef_AndTheInnerException()
    {
        var deck = new Deck();
        var sink = new CollectingDiagnosticsSink();
        var boom = new InvalidOperationException("secret text of the callback");
        var calls = new List<string>();
        SvgCallbackInvoker invoker = ForShapes(
            deck,
            context =>
            {
                calls.Add(context.Ref.ToString());
                if (context.Ref == deck.Refs[1])
                {
                    throw boom;
                }
            },
            new DiagnosticsReporter(sink));

        SvgExportException exception = Assert.ThrowsExactly<SvgExportException>(() => Emit(deck.Page(), invoker));

        Assert.AreEqual("PS2909", exception.Code.Value);
        Assert.AreEqual(deck.Refs[1], exception.Ref);
        Assert.AreSame(boom, exception.InnerException);
        Assert.Contains(deck.Refs[1].ToString(), exception.Message);
        Assert.Contains("OnShape", exception.Message);
        Assert.Contains("InvalidOperationException", exception.Message);
        Assert.DoesNotContain("secret", exception.Message, "The message of the callback's exception is not the library's to repeat.");
        CollectionAssert.AreEqual(new[] { deck.Refs[0].ToString(), deck.Refs[1].ToString() }, calls, "The export stops at the first failure.");
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS2909", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics[0].Severity);
        Assert.AreEqual(deck.Refs[1].ToString(), sink.Diagnostics[0].ElementRef);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    [Requirement("FR-SVG-087")]
    public void AnInvalidValueThatTheCallbackDoesNotCatch_AbortsTheExportAsPS2909_WithTheArgumentExceptionInside()
    {
        var deck = new Deck(shapes: 1);
        SvgCallbackInvoker invoker = ForShapes(deck, static context => context.AddClass("not valid"));

        SvgExportException exception = Assert.ThrowsExactly<SvgExportException>(() => Emit(deck.Page(), invoker));

        Assert.AreEqual("PS2909", exception.Code.Value);
        _ = Assert.IsInstanceOfType<ArgumentException>(exception.InnerException);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void ASvgExportExceptionFromACallback_IsWrappedToo_WithoutAReporter()
    {
        var deck = new Deck(shapes: 1);
        var nested = new SvgExportException(DiagnosticCode.Parse("PS2915"), "nested");
        SvgCallbackInvoker invoker = ForShapes(deck, _ => throw nested);

        SvgExportException exception = Assert.ThrowsExactly<SvgExportException>(() => Emit(deck.Page(), invoker));

        Assert.AreEqual("PS2909", exception.Code.Value);
        Assert.AreSame(nested, exception.InnerException);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void ACanceledCallback_PassesUnchanged()
    {
        var deck = new Deck(shapes: 1);
        var sink = new CollectingDiagnosticsSink();
        var canceled = new OperationCanceledException();
        SvgCallbackInvoker invoker = ForShapes(deck, _ => throw canceled, new DiagnosticsReporter(sink));

        OperationCanceledException thrown = Assert.ThrowsExactly<OperationCanceledException>(() => Emit(deck.Page(), invoker));

        Assert.AreSame(canceled, thrown);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void ARefThatThePresentationDoesNotHave_FailsAsPS2901_AndTheCallbackIsNotCalled()
    {
        var deck = new Deck(shapes: 1);
        int calls = 0;
        SvgCallbackInvoker invoker = ForShapes(deck, _ => calls++);
        var builder = new DisplayListBuilder(s_page);
        builder.BeginElement("slide:" + deck.Slide.Id + "/shape:" + (deck.Shapes[0].Id + 50));
        builder.EndElement();

        SvgExportException exception = Assert.ThrowsExactly<SvgExportException>(() => Emit(builder, invoker));

        Assert.AreEqual("PS2901", exception.Code.Value);
        Assert.AreEqual(0, calls);
        Assert.IsNotNull(exception.Ref);
    }

    // ------------------------------------------------------------------ the end of a context's life

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void AContextThatTheCallbackKeeps_RefusesChanges_AfterTheCallbackReturned_ButStaysReadable()
    {
        var deck = new Deck(shapes: 1);
        SvgShapeContext? kept = null;
        SvgCallbackInvoker invoker = ForShapes(deck, context =>
        {
            context.Id = "first";
            kept = context;
        });

        _ = Emit(deck.Page(), invoker);

        Assert.IsNotNull(kept);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.Id = "second");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.AddClass("late"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.SetData("late", "v"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.SetAriaLabel("late"));
        Assert.AreEqual("first", kept.Id);
        Assert.AreEqual(deck.Refs[0], kept.Ref);
        Assert.AreSame(deck.Shapes[0], kept.Shape);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void AContext_IsEndedWhenTheCallbackThrows_Too()
    {
        var deck = new Deck(shapes: 1);
        SvgShapeContext? kept = null;
        SvgCallbackInvoker invoker = ForShapes(deck, context =>
        {
            kept = context;
            throw new InvalidOperationException();
        });

        _ = Assert.ThrowsExactly<SvgExportException>(() => Emit(deck.Page(), invoker));

        Assert.IsNotNull(kept);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.AddClass("late"));
    }

    // ------------------------------------------------------------------ text spans (FR-SVG-086, FR-SVG-087)

    private sealed class TextFixture
    {
        internal TextFixture()
        {
            Body = Construct<TextBody>();
            First = Body.AddParagraph("alpha beta");
            Second = Body.AddParagraph("gamma");
            FirstRun = First.Items[0];
            SecondRun = Second.Items[0];
            Table = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["slide:1/shape:2/text"] = Body,
                ["slide:1/shape:2/text/para:0"] = First,
                ["slide:1/shape:2/text/para:1"] = Second,
                ["slide:1/shape:2/text/para:0/run:0"] = FirstRun,
                ["slide:1/shape:2/text/para:1/run:0"] = SecondRun,
            };
        }

        internal TextBody Body { get; }

        internal Paragraph First { get; }

        internal Paragraph Second { get; }

        internal InlineItem FirstRun { get; }

        internal InlineItem SecondRun { get; }

        internal Dictionary<string, object> Table { get; }

        internal SvgCallbackInvoker Invoker(Action<SvgTextSpanContext> onTextSpan, DiagnosticsReporter? diagnostics = null)
        {
            return new SvgCallbackInvoker(
                new SvgCallbacks(OnTextSpan: onTextSpan),
                reference => Table.TryGetValue(reference.ToString(), out object? node) ? node : null,
                diagnostics);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void TextSpanContext_ExposesTheRef_TheRun_TheParagraph_AndTheTextBody()
    {
        var text = new TextFixture();
        var seen = new List<(ElementRef Ref, InlineItem Run, Paragraph Paragraph, TextBody Body)>();
        SvgCallbackInvoker invoker = text.Invoker(context => seen.Add((context.Ref, context.Run, context.Paragraph, context.TextBody)));

        invoker.InvokeTextSpan(Group("slide:1/shape:2/text/para:1/run:0"));
        invoker.InvokeTextSpan(Group("slide:1/shape:2/text/para:0/run:0"));

        Assert.HasCount(2, seen);
        Assert.AreEqual("slide:1/shape:2/text/para:1/run:0", seen[0].Ref.ToString());
        Assert.AreSame(text.SecondRun, seen[0].Run);
        Assert.AreSame(text.Second, seen[0].Paragraph);
        Assert.AreSame(text.Body, seen[0].Body);
        Assert.AreEqual("slide:1/shape:2/text/para:0/run:0", seen[1].Ref.ToString(), "Calls are made in the order the writer asks.");
        Assert.AreSame(text.FirstRun, seen[1].Run);
        Assert.AreSame(text.First, seen[1].Paragraph);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    [Requirement("FR-SVG-087")]
    public void TextSpanContext_IdClassesAndData_GoToTheSpan_WithTheValidationOfTheSpec()
    {
        var text = new TextFixture();
        SvgShapeGroup span = Group("slide:1/shape:2/text/para:0/run:0");
        string generated = span.Id;
        SvgCallbackInvoker invoker = text.Invoker(context =>
        {
            Assert.AreEqual(generated, context.Id);
            context.Id = "emph";
            context.AddClass("strong");
            context.AddClass("strong");
            context.AddClass("blue");
            context.SetData("lang", "en");
            foreach (string bad in s_badClasses)
            {
                _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddClass(bad), "Class '" + bad + "'");
            }

            foreach (string bad in s_badDataNames)
            {
                _ = Assert.ThrowsExactly<ArgumentException>(() => context.SetData(bad, "v"), "Name '" + bad + "'");
            }

            foreach (string bad in s_badIds)
            {
                _ = Assert.ThrowsExactly<ArgumentException>(() => context.Id = bad, "ID '" + bad + "'");
            }

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => context.SetData("a", null!));
        });

        invoker.InvokeTextSpan(span);

        Assert.AreEqual("emph", span.Id);
        Assert.IsTrue(span.IdAssigned);
        CollectionAssert.AreEqual(
            new[] { new KeyValuePair<string, string>("class", "strong blue"), new KeyValuePair<string, string>("data-lang", "en") },
            span.Attributes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void ATextSpanCallbackThatThrows_AbortsTheExportAsPS2909_WithTheRunRef()
    {
        var text = new TextFixture();
        var sink = new CollectingDiagnosticsSink();
        var boom = new NotSupportedException("hidden");
        SvgCallbackInvoker invoker = text.Invoker(_ => throw boom, new DiagnosticsReporter(sink));

        SvgExportException exception = Assert.ThrowsExactly<SvgExportException>(() => invoker.InvokeTextSpan(Group("slide:1/shape:2/text/para:1/run:0")));

        Assert.AreEqual("PS2909", exception.Code.Value);
        Assert.AreEqual("slide:1/shape:2/text/para:1/run:0", exception.Ref?.ToString());
        Assert.AreSame(boom, exception.InnerException);
        Assert.Contains("OnTextSpan", exception.Message);
        Assert.DoesNotContain("hidden", exception.Message);
        Assert.AreEqual("slide:1/shape:2/text/para:1/run:0", sink.Diagnostics.Single().ElementRef);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void ATextSpanWhoseRunParagraphOrBodyIsNotInThePresentation_FailsAsPS2901()
    {
        var text = new TextFixture();
        int calls = 0;
        SvgCallbackInvoker invoker = text.Invoker(_ => calls++);

        foreach (string missing in new[] { "slide:1/shape:2/text/para:0/run:5", "slide:1/shape:2/text/para:7/run:0", "slide:1/shape:9/text/para:0/run:0" })
        {
            SvgExportException exception = Assert.ThrowsExactly<SvgExportException>(() => invoker.InvokeTextSpan(Group(missing)), missing);
            Assert.AreEqual("PS2901", exception.Code.Value, missing);
        }

        text.Table["slide:1/shape:2/text"] = text.First;
        _ = Assert.ThrowsExactly<SvgExportException>(() => invoker.InvokeTextSpan(Group("slide:1/shape:2/text/para:0/run:0")), "A body that is not a text body.");
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void ATextSpanContext_IsEndedWhenTheCallbackReturns()
    {
        var text = new TextFixture();
        SvgTextSpanContext? kept = null;
        SvgCallbackInvoker invoker = text.Invoker(context => kept = context);

        invoker.InvokeTextSpan(Group("slide:1/shape:2/text/para:0/run:0"));

        Assert.IsNotNull(kept);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.Id = "late");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.AddClass("late"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => kept.SetData("late", "v"));
        Assert.AreSame(text.FirstRun, kept.Run);
    }

    // ------------------------------------------------------------------ the record and the exception

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void SvgCallbacks_HasNoActionsByDefault_AndComparesByItsActions()
    {
        Action<SvgShapeContext> shape = static _ => { };
        var callbacks = new SvgCallbacks();

        Assert.IsNull(callbacks.OnShape);
        Assert.IsNull(callbacks.OnTextSpan);
        Assert.AreEqual(new SvgCallbacks(shape), new SvgCallbacks(shape));
        Assert.AreNotEqual(new SvgCallbacks(shape), callbacks);
        Assert.AreSame(shape, (callbacks with { OnShape = shape }).OnShape);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void SvgExportException_CarriesTheCodeTheRefAndTheInnerException_AndRefusesADefaultCode()
    {
        var reference = ElementRef.Parse("slide:3/shape:9");
        var inner = new InvalidOperationException();

        var exception = new SvgExportException(DiagnosticCode.Parse("PS2909"), "A formatting callback threw.", reference, innerException: inner);

        Assert.AreEqual("PS2909", exception.Code.Value);
        Assert.AreEqual(reference, exception.Ref);
        Assert.AreSame(inner, exception.InnerException);
        Assert.IsNull(new SvgExportException(DiagnosticCode.Parse("PS2901"), "x").Ref);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new SvgExportException(default, "x"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgExportException(DiagnosticCode.Parse("PS2901"), null!));
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void TheInvoker_RefusesNulls()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgCallbackInvoker(null, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgCallbackInvoker.For(null, null!));
        var invoker = new SvgCallbackInvoker(null, static _ => null);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => invoker.InvokeShape(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => invoker.InvokeTextSpan(null!));
    }
}
