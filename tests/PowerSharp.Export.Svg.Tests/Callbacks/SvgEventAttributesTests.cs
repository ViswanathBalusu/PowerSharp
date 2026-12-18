// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Callbacks;

/// <summary>
/// Tests of the opt-in event attributes (T29.11.02, FR-SVG-088, FR-SVG-089): the 19 attribute names, the escaping of what a handler holds, the 16 KiB limit, the write only with
/// <c>AllowEventAttributes</c>, and the drop with one <c>PS2910</c> per export and a count otherwise. The expected names are the ones the spec lists, written out by hand; the escaped
/// text is read back with <see cref="XDocument"/>, which decodes it as any consumer does.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgEventAttributesTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly SizeF s_page = new(960f, 540f);

    // FR-SVG-088, in the order of the spec and of the enum.
    private static readonly (SvgEvent Event, string Attribute)[] s_events =
    [
        (SvgEvent.OnFocusIn, "onfocusin"),
        (SvgEvent.OnFocusOut, "onfocusout"),
        (SvgEvent.OnActivate, "onactivate"),
        (SvgEvent.OnClick, "onclick"),
        (SvgEvent.OnMouseDown, "onmousedown"),
        (SvgEvent.OnMouseUp, "onmouseup"),
        (SvgEvent.OnMouseOver, "onmouseover"),
        (SvgEvent.OnMouseMove, "onmousemove"),
        (SvgEvent.OnMouseOut, "onmouseout"),
        (SvgEvent.OnLoad, "onload"),
        (SvgEvent.OnUnload, "onunload"),
        (SvgEvent.OnAbort, "onabort"),
        (SvgEvent.OnError, "onerror"),
        (SvgEvent.OnResize, "onresize"),
        (SvgEvent.OnScroll, "onscroll"),
        (SvgEvent.OnZoom, "onzoom"),
        (SvgEvent.OnBegin, "onbegin"),
        (SvgEvent.OnEnd, "onend"),
        (SvgEvent.OnRepeat, "onrepeat"),
    ];

    private static readonly string[] s_idAndRef = ["id", "data-ref"];

    private static readonly string[] s_orderWithOthers = ["id", "data-ref", "class", "data-kind", "onmouseover", "onclick"];

    private static readonly string[] s_clickThenLoad = ["id", "data-ref", "onclick", "onload"];

    private static readonly string[] s_refs = ["slide:1/shape:2", "slide:1/shape:3", "slide:1/shape:4"];

    private static DisplayListBuilder Page(params string[] refs)
    {
        var builder = new DisplayListBuilder(s_page);
        foreach (string reference in refs)
        {
            builder.BeginElement(reference);
            builder.EndElement();
        }

        return builder;
    }

    private static string Emit(
        DisplayListBuilder page,
        Action<SvgShapeGroup> onShape,
        SvgEventAttributes? events = null,
        DiagnosticsReporter? diagnostics = null)
    {
        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, new SvgDefinitions(), accessibility: true, onShape, diagnostics, hairlineWidth: null, events).EmitPage(page.Build());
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

    private static string[] AttributeNames(XElement element)
    {
        return [.. element.Attributes().Select(static a => a.Name.LocalName)];
    }

    private static AutoShape NewShape()
    {
        return (AutoShape)Activator.CreateInstance(typeof(AutoShape), Any, binder: null, [], culture: null)!;
    }

    private static SvgShapeContext NewContext(out SvgShapeGroup group)
    {
        group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");
        return new SvgShapeContext(group, NewShape());
    }

    // ------------------------------------------------------------------ the 19 names (FR-SVG-088)

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void TheEnum_HasTheNineteenEventsOfTheSpec_InTheirOrder()
    {
        SvgEvent[] defined = Enum.GetValues<SvgEvent>();

        Assert.HasCount(19, defined);
        CollectionAssert.AreEqual(s_events.Select(static e => e.Event).ToArray(), defined);
        for (int i = 0; i < defined.Length; i++)
        {
            Assert.AreEqual(i, (int)defined[i]);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void EachEvent_IsWrittenAsItsLowerCaseAttribute_WithTheScriptAsValue()
    {
        foreach ((SvgEvent svgEvent, string attribute) in s_events)
        {
            Assert.AreEqual(attribute, SvgEventAttributes.AttributeName(svgEvent));

            var events = new SvgEventAttributes(allowed: true);
            string svg = Emit(Page("slide:1/shape:2"), group => group.SetEventHandler(svgEvent, "run('" + attribute + "')"), events);

            XElement group1 = Groups(svg).Single();
            CollectionAssert.AreEqual(s_idAndRef.Append(attribute).ToArray(), AttributeNames(group1), attribute);
            Assert.AreEqual("run('" + attribute + "')", (string?)group1.Attribute(attribute));
            Assert.AreEqual(1, events.HandlersWritten);
            Assert.AreEqual(0, events.HandlersDropped);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void AllNineteenHandlers_OnOneGroup_AreWrittenInTheOrderTheyWereSet()
    {
        var events = new SvgEventAttributes(allowed: true);
        string svg = Emit(
            Page("slide:1/shape:2"),
            static group =>
            {
                for (int i = s_events.Length - 1; i >= 0; i--)
                {
                    group.SetEventHandler(s_events[i].Event, "h" + i);
                }
            },
            events);

        XElement group1 = Groups(svg).Single();
        string[] expected = [.. s_idAndRef, .. s_events.Reverse().Select(static e => e.Attribute)];
        CollectionAssert.AreEqual(expected, AttributeNames(group1));
        Assert.AreEqual(19, events.HandlersWritten);
        Assert.AreEqual("h18", (string?)group1.Attribute("onrepeat"));
        Assert.AreEqual("h0", (string?)group1.Attribute("onfocusin"));
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void TheHandlers_AreWrittenAfterTheAttributesOfTheCallback()
    {
        var events = new SvgEventAttributes(allowed: true);
        string svg = Emit(
            Page("slide:1/shape:2"),
            static group =>
            {
                group.SetEventHandler(SvgEvent.OnMouseOver, "a()");
                group.SetAttribute("class", "card");
                group.SetEventHandler(SvgEvent.OnClick, "b()");
                group.SetAttribute("data-kind", "title");
            },
            events);

        CollectionAssert.AreEqual(s_orderWithOthers, AttributeNames(Groups(svg).Single()));
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void SettingAnEventAgain_ReplacesTheScript_AndKeepsItsPlace()
    {
        var events = new SvgEventAttributes(allowed: true);
        string svg = Emit(
            Page("slide:1/shape:2"),
            static group =>
            {
                group.SetEventHandler(SvgEvent.OnClick, "first()");
                group.SetEventHandler(SvgEvent.OnLoad, "load()");
                group.SetEventHandler(SvgEvent.OnClick, "second()");
            },
            events);

        XElement group1 = Groups(svg).Single();
        CollectionAssert.AreEqual(s_clickThenLoad, AttributeNames(group1));
        Assert.AreEqual("second()", (string?)group1.Attribute("onclick"));
        Assert.AreEqual(2, events.HandlersWritten);
    }

    // ------------------------------------------------------------------ escaping (FR-SVG-088)

    [TestMethod]
    [Requirement("FR-SVG-088")]
    [Requirement("FR-SVG-089")]
    public void AHandler_IsXmlEscaped_SoItCannotLeaveItsAttribute()
    {
        const string Script = "alert(\"a\" & 'b') < x > y; ]]> \"/><script>alert(1)</script><g onload=\"z";
        var events = new SvgEventAttributes(allowed: true);

        string svg = Emit(Page("slide:1/shape:2"), static group => group.SetEventHandler(SvgEvent.OnClick, Script), events);

        Assert.Contains(
            "onclick=\"alert(&quot;a&quot; &amp; 'b') &lt; x &gt; y; ]]&gt; &quot;/&gt;&lt;script&gt;alert(1)&lt;/script&gt;&lt;g onload=&quot;z\"",
            svg);
        Assert.DoesNotContain("<script", svg);
        XElement group1 = Groups(svg).Single();
        Assert.AreEqual(Script, (string?)group1.Attribute("onclick"));
        Assert.IsNull(group1.Attribute("onload"));
        Assert.IsEmpty(group1.Elements());
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void AHandler_KeepsLineEndsAndTabs_AsCharacterReferences()
    {
        const string Script = "if (a) {\n\tb();\r\n}";
        var events = new SvgEventAttributes(allowed: true);

        string svg = Emit(Page("slide:1/shape:2"), static group => group.SetEventHandler(SvgEvent.OnActivate, Script), events);

        Assert.Contains("onactivate=\"if (a) {&#xA;&#x9;b();&#xD;&#xA;}\"", svg);
        Assert.AreEqual(Script, (string?)Groups(svg).Single().Attribute("onactivate"));
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    [Requirement("FR-SVG-019")]
    public void AHandler_WithCharactersXmlDoesNotAllow_HasThemRemoved()
    {
        var events = new SvgEventAttributes(allowed: true);

        string svg = Emit(Page("slide:1/shape:2"), static group => group.SetEventHandler(SvgEvent.OnClick, "a\u0001b\uD800c"), events);

        Assert.AreEqual("abc", (string?)Groups(svg).Single().Attribute("onclick"));
    }

    // ------------------------------------------------------------------ the drop (FR-SVG-088)

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void WithoutAllowEventAttributes_EveryHandlerIsDropped_WithOnePS2910PerExport_AndCounted()
    {
        var sink = new CollectingDiagnosticsSink();
        var diagnostics = new DiagnosticsReporter(sink);
        var events = new SvgEventAttributes(allowed: false, diagnostics);

        // Two pages of one export share the event attributes; three groups with two handlers each.
        string first = Emit(
            Page(s_refs),
            static group =>
            {
                group.SetEventHandler(SvgEvent.OnClick, "a()");
                group.SetEventHandler(SvgEvent.OnLoad, "b()");
            },
            events,
            diagnostics);
        string second = Emit(
            Page(s_refs),
            static group => group.SetEventHandler(SvgEvent.OnMouseOver, "c()"),
            events,
            diagnostics);

        foreach (XElement group in Groups(first).Concat(Groups(second)))
        {
            CollectionAssert.AreEqual(s_idAndRef, AttributeNames(group));
        }

        Assert.DoesNotContain("onclick", string.Concat(first, second));
        Assert.DoesNotContain("onmouseover", string.Concat(first, second));
        Assert.AreEqual(0, events.HandlersWritten);
        Assert.AreEqual((3 * 2) + (3 * 1), events.HandlersDropped);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS2910", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
        Assert.AreEqual("slide:1/shape:2", sink.Diagnostics[0].ElementRef);
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void WithoutAnEventAttributesObject_TheEmitterDrops_AsIfTheOptionWereOff()
    {
        var sink = new CollectingDiagnosticsSink();
        var diagnostics = new DiagnosticsReporter(sink);
        var body = new SvgPageBuffer();
        var emitter = new SvgPageEmitter(body, new SvgDefinitions(), true, static group => group.SetEventHandler(SvgEvent.OnClick, "x()"), diagnostics);

        emitter.EmitPage(Page("slide:1/shape:2", "slide:1/shape:3").Build());

        Assert.IsFalse(emitter.Events.Allowed);
        Assert.AreEqual(2, emitter.Events.HandlersDropped);
        Assert.AreEqual(0, emitter.Events.HandlersWritten);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS2910", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void ADroppedHandler_IsDroppedWithoutAReporter_AndStillCounted()
    {
        var events = new SvgEventAttributes(allowed: false);

        string svg = Emit(Page("slide:1/shape:2"), static group => group.SetEventHandler(SvgEvent.OnClick, "x()"), events);

        CollectionAssert.AreEqual(s_idAndRef, AttributeNames(Groups(svg).Single()));
        Assert.AreEqual(1, events.HandlersDropped);
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    [Requirement("FR-SVG-089")]
    public void WithoutAnyHandler_NothingIsWritten_CountedOrReported_WhateverTheOption()
    {
        foreach (bool allowed in new[] { false, true })
        {
            var sink = new CollectingDiagnosticsSink();
            var diagnostics = new DiagnosticsReporter(sink);
            var events = new SvgEventAttributes(allowed, diagnostics);

            string svg = Emit(Page(s_refs), static group => group.SetAttribute("class", "card"), events, diagnostics);

            foreach (XElement group in Groups(svg))
            {
                Assert.IsFalse(group.Attributes().Any(static a => a.Name.LocalName.StartsWith("on", StringComparison.Ordinal)));
            }

            Assert.AreEqual(0, events.HandlersWritten);
            Assert.AreEqual(0, events.HandlersDropped);
            Assert.IsEmpty(sink.Diagnostics);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-089")]
    public void WithoutACallback_AnExportWithAllowEventAttributes_WritesNoEventAttribute()
    {
        var events = new SvgEventAttributes(allowed: true);
        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, new SvgDefinitions(), true, onShape: null, diagnostics: null, hairlineWidth: null, events).EmitPage(Page(s_refs).Build());

        Assert.AreEqual(0, events.HandlersWritten);
        Assert.AreEqual(3, body.OperationCount / 4);
    }

    // ------------------------------------------------------------------ validation (FR-SVG-089)

    [TestMethod]
    [Requirement("FR-SVG-089")]
    public void AHandler_OfExactly16KiB_IsAccepted_AndOneByteMoreIsRejected()
    {
        SvgShapeContext context = NewContext(out SvgShapeGroup group);

        context.SetEventHandler(SvgEvent.OnClick, new string('a', 16384));

        Assert.AreEqual(16384, group.EventHandlers.Single().Value.Length);
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.SetEventHandler(SvgEvent.OnLoad, new string('a', 16385)));
        Assert.HasCount(1, group.EventHandlers);
    }

    [TestMethod]
    [Requirement("FR-SVG-089")]
    public void TheLimit_IsInBytesOfUtf8_NotInCharacters()
    {
        SvgShapeContext context = NewContext(out SvgShapeGroup group);

        // 5461 euro signs are 16383 bytes, 5462 are 16386; a pair of surrogates (one emoji) is 4 bytes; 4096 of them are exactly 16384 bytes.
        context.SetEventHandler(SvgEvent.OnClick, new string('\u20AC', 5461));
        context.SetEventHandler(SvgEvent.OnLoad, string.Concat(Enumerable.Repeat("\U0001F600", 4096)));
        Assert.AreEqual(16384, Encoding.UTF8.GetByteCount(group.EventHandlers[1].Value));

        _ = Assert.ThrowsExactly<ArgumentException>(() => context.SetEventHandler(SvgEvent.OnError, new string('\u20AC', 5462)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.SetEventHandler(SvgEvent.OnError, string.Concat(Enumerable.Repeat("\U0001F600", 4097))));
        _ = Assert.ThrowsExactly<ArgumentException>(() => context.SetEventHandler(SvgEvent.OnError, new string('a', 1_000_000)));
        Assert.HasCount(2, group.EventHandlers);
    }

    [TestMethod]
    [Requirement("FR-SVG-089")]
    public void AnInvalidHandler_ThrowsAtTheCall_AndLeavesTheGroupUnchanged()
    {
        SvgShapeContext context = NewContext(out SvgShapeGroup group);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => context.SetEventHandler(SvgEvent.OnClick, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.SetEventHandler((SvgEvent)19, "x()"));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.SetEventHandler((SvgEvent)(-1), "x()"));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgEventAttributes.AttributeName((SvgEvent)19));

        Assert.IsEmpty(group.EventHandlers);
    }

    [TestMethod]
    [Requirement("FR-SVG-089")]
    public void AnEmptyScript_IsAHandler_LikeAnyOther()
    {
        SvgShapeContext context = NewContext(out SvgShapeGroup group);

        context.SetEventHandler(SvgEvent.OnClick, string.Empty);

        Assert.AreEqual(string.Empty, group.EventHandlers.Single().Value);
    }

    [TestMethod]
    [Requirement("FR-SVG-089")]
    public void TheContext_RefusesAHandlerAfterTheCallbackHasReturned()
    {
        AutoShape shape = NewShape();
        var group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");
        SvgShapeContext captured = null!;
        var invoker = new SvgCallbackInvoker(new SvgCallbacks(OnShape: context => captured = context), _ => shape);

        invoker.InvokeShape(group);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => captured.SetEventHandler(SvgEvent.OnClick, "x()"));
        Assert.IsEmpty(group.EventHandlers);
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void ACallback_SetsAHandlerThroughThePublicContext_AndItReachesTheGroup()
    {
        AutoShape shape = NewShape();
        var sink = new CollectingDiagnosticsSink();
        var invoker = new SvgCallbackInvoker(
            new SvgCallbacks(OnShape: static context => context.SetEventHandler(SvgEvent.OnClick, "select(this)")),
            _ => shape,
            new DiagnosticsReporter(sink));
        var events = new SvgEventAttributes(allowed: true);

        string svg = Emit(Page("slide:1/shape:2"), invoker.InvokeShape, events);

        Assert.AreEqual("select(this)", (string?)Groups(svg).Single().Attribute("onclick"));
        Assert.AreEqual(1, events.HandlersWritten);
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ------------------------------------------------------------------ no other source (FR-SVG-089)

    [TestMethod]
    [Requirement("FR-SVG-089")]
    public void NoOtherCallbackSetting_CanProduceAnEventAttribute()
    {
        var group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");

        foreach (string name in new[] { "onclick", "onload", "ONCLICK", "onfocusin", "href", "xlink:href", "style", "data-ref", "id", "data-onclick-x " })
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => group.SetAttribute(name, "alert(1)"), name);
        }

        Assert.IsEmpty(group.Attributes);
        Assert.IsEmpty(group.EventHandlers);
    }

    [TestMethod]
    [Requirement("FR-SVG-089")]
    public void DataNamesThatLookLikeEventNames_StayDataAttributes()
    {
        var group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");
        var context = new SvgShapeContext(group, NewShape());

        context.SetData("onclick", "alert(1)");

        Assert.AreEqual("data-onclick", group.Attributes.Single().Key);
        Assert.IsEmpty(group.EventHandlers);
    }

    [TestMethod]
    [Requirement("FR-SVG-088")]
    public void TheTextSpanContext_HasNoEventHandlers()
    {
        Assert.IsNull(typeof(SvgTextSpanContext).GetMethod("SetEventHandler", Any));
        Assert.IsNotNull(typeof(SvgShapeContext).GetMethod("SetEventHandler", Any));
    }
}
