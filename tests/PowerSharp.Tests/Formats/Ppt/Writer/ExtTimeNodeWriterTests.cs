// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Timing trees and build lists are read back as they were written (T22.21.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExtTimeNodeWriterTests
{
    private const string Whole = "<p:tgtEl><p:spTgt spid='SHAPE'/></p:tgtEl>";
    private const string Name = "<p:attrNameLst><p:attrName>ppt_x</p:attrName></p:attrNameLst>";

    public static IEnumerable<object[]> Fixtures()
    {
        yield return Behavior("anim with key points", "anim calcmode='lin' valueType='num'", "<p:tavLst><p:tav tm='0'><p:val><p:strVal val='#ppt_x-1'/></p:val></p:tav><p:tav tm='100000' fmla='$*2'><p:val><p:fltVal val='0.5'/></p:val></p:tav></p:tavLst>");
        yield return Behavior("anim by, from and to", "anim by='a' from='b' to='c' calcmode='discrete' valueType='str'", "");
        yield return Behavior(
            "anim of colors",
            "anim calcmode='fmla' valueType='clr'",
            "<p:tavLst><p:tav tm='0'><p:val><p:clrVal><p:clr rgb='ED7D31'/></p:clrVal></p:val></p:tav><p:tav tm='100000'><p:val><p:clrVal><p:clr scheme='Accent2'/></p:clrVal></p:val></p:tav></p:tavLst>");
        yield return Behavior("anim with other values", "anim", "<p:tavLst><p:tav tm='indefinite'><p:val><p:boolVal val='1'/></p:val></p:tav><p:tav tm='50000'><p:val><p:intVal val='-7'/></p:val></p:tav></p:tavLst>");
        yield return Behavior("animClr to a scheme color", "animClr clrSpc='rgb' dir='cw'", "<p:to><p:clr scheme='Accent2'/></p:to>");
        yield return Behavior("animClr from and to", "animClr clrSpc='hsl' dir='ccw'", "<p:from><p:clr rgb='102030'/></p:from><p:to><p:clr rgb='FF8000'/></p:to>");
        yield return Behavior("animClr by a hue", "animClr clrSpc='hsl'", "<p:by><p:hsl h='10842353' s='0' l='-100000'/></p:by>");
        yield return Behavior("animClr by red", "animClr clrSpc='rgb'", "<p:by><p:rgb r='100000' g='0' b='-100000'/></p:by>");
        yield return Behavior("animEffect in", "animEffect transition='in' filter='wipe(left)'", "", "");
        yield return Behavior("animEffect out with progress", "animEffect transition='out' filter='image' prLst='opacity: 0.5'", "<p:progress><p:fltVal val='0.25'/></p:progress>", "");
        yield return Behavior("animMotion", "animMotion origin='layout' path='M 0 0 L 0.25 0 E' pathEditMode='relative' rAng='5400000' ptsTypes='AA'", "<p:rCtr x='12500' y='0'/>");
        yield return Behavior("animMotion with points", "animMotion origin='parent' pathEditMode='fixed'", "<p:by x='10000' y='20000'/><p:from x='0' y='1000'/><p:to x='50000' y='-3000'/>");
        yield return Behavior("animRot", "animRot by='21600000'", "");
        yield return Behavior("animRot from and to", "animRot from='-5400000' to='2700000'", "");
        yield return Behavior("animScale", "animScale zoomContents='1'", "<p:by x='150000' y='50500'/>");
        yield return Behavior("animScale from and to", "animScale", "<p:from x='0' y='0'/><p:to x='100000' y='80000'/>");
        yield return Behavior("set", "set", "<p:to><p:strVal val='visible'/></p:to>");
        yield return Behavior("cmd", "cmd type='call' cmd='playFrom(0.0)'", "", "");
        yield return
        [
            "behavior with the additive, context and override attributes",
            "<p:set><p:cBhvr additive='sum' rctx='PPT' override='childStyle'><p:cTn id='2' dur='500'/><p:tgtEl><p:spTgt spid='SHAPE'><p:txEl><p:pRg st='1' end='1'/></p:txEl></p:spTgt></p:tgtEl>" + Name
                + "</p:cBhvr><p:to><p:strVal val='visible'/></p:to></p:set>",
            null!,
        ];
        yield return
        [
            "targets inside a shape",
            Set("2", "<p:bg/>") + Set("3", "<p:txEl><p:charRg st='1' end='2'/></p:txEl>") + Set("4", "<p:txEl><p:charRg st='4294967295' end='4294967295'/></p:txEl>") + Set("5", "<p:txEl><p:pRg st='0' end='2'/></p:txEl>"),
            null!,
        ];
        yield return
        [
            "node with all properties and modifiers",
            "<p:par><p:cTn id='2' presetID='10' presetClass='entr' presetSubtype='4' dur='2000' repeatCount='3000' repeatDur='9000' spd='50000' accel='50000' decel='25000' autoRev='1' restart='always' fill='hold'"
                + " tmFilter='0,0; 1,1' evtFilter='cancelBubble' display='0' masterRel='sameClick' grpId='2' afterEffect='1' nodeType='withEffect' nodePh='1'><p:stCondLst><p:cond delay='500'/></p:stCondLst>"
                + "<p:endCondLst><p:cond evt='end' delay='0'><p:tn val='1'/></p:cond><p:cond evt='begin' delay='indefinite'><p:tn val='3'/></p:cond></p:endCondLst><p:endSync evt='end' delay='0'><p:rtn val='all'/></p:endSync>"
                + "<p:iterate type='lt' backwards='1'><p:tmPct val='10000'/></p:iterate><p:childTnLst>" + Set("3", "") + "</p:childTnLst></p:cTn></p:par>",
            null!,
        ];
        yield return
        [
            "node without an end and a time between words",
            "<p:par><p:cTn id='2' dur='indefinite' repeatCount='indefinite' restart='whenNotActive' fill='remove'><p:stCondLst><p:cond delay='0'/></p:stCondLst><p:iterate type='wd'><p:tmAbs val='25'/></p:iterate>"
                + "<p:childTnLst>" + Set("3", "") + "</p:childTnLst></p:cTn></p:par>",
            null!,
        ];
        yield return
        [
            "main sequence",
            "<p:seq concurrent='1' nextAc='seek'><p:cTn id='2' dur='indefinite' nodeType='mainSeq'><p:childTnLst><p:par><p:cTn id='3' fill='hold' nodeType='clickPar'><p:stCondLst><p:cond delay='indefinite'/>"
                + "<p:cond evt='onBegin' delay='0'><p:tn val='2'/></p:cond></p:stCondLst><p:childTnLst>" + Set("4", "") + "</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn><p:prevCondLst><p:cond evt='onPrev' delay='0'>"
                + "<p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst><p:nextCondLst><p:cond evt='onNext' delay='0'><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst></p:seq>",
            "<p:bldP spid='SHAPE' grpId='0' build='p' bldLvl='2' rev='1' advAuto='1000'/>",
        ];
        yield return
        [
            "interactive sequence",
            "<p:seq concurrent='1' nextAc='seek' prevAc='skipTimed'><p:cTn id='2' restart='whenNotActive' fill='hold' evtFilter='cancelBubble' nodeType='interactiveSeq'><p:stCondLst><p:cond evt='onClick' delay='0'>" + Whole
                + "</p:cond></p:stCondLst><p:endSync evt='end' delay='0'><p:rtn val='all'/></p:endSync><p:childTnLst>" + Set("3", "") + "</p:childTnLst></p:cTn><p:nextCondLst><p:cond evt='onClick' delay='0'>" + Whole
                + "</p:cond></p:nextCondLst></p:seq>",
            "<p:bldP spid='SHAPE' grpId='1' uiExpand='1' build='allAtOnce' animBg='1' autoUpdateAnimBg='0'/>",
        ];
        yield return
        [
            "effect with a node behind it",
            "<p:par><p:cTn id='2' fill='hold'><p:childTnLst>" + Set("3", "") + "</p:childTnLst><p:subTnLst><p:set><p:cBhvr override='childStyle'><p:cTn dur='1' fill='hold' display='0' masterRel='nextClick' afterEffect='1'/>" + Whole + Name
                + "</p:cBhvr><p:to><p:strVal val='hidden'/></p:to></p:set></p:subTnLst></p:cTn></p:par>",
            null!,
        ];
        yield return
        [
            "build with templates",
            Set("2", "<p:txEl><p:pRg st='0' end='0'/></p:txEl>"),
            "<p:bldP spid='SHAPE' grpId='0' build='cust'><p:tmplLst><p:tmpl lvl='1'><p:tnLst><p:par><p:cTn presetID='1' presetClass='entr' presetSubtype='0' fill='hold' nodeType='clickEffect'><p:childTnLst>" + Set(null, "")
                + "</p:childTnLst></p:cTn></p:par></p:tnLst></p:tmpl></p:tmplLst></p:bldP>",
        ];
    }

    [TestMethod]
    [Requirement("FR-PPT-327")]
    [DynamicData(nameof(Fixtures))]
    public void Timing_IsReadBackEqual(string name, string nodes, string? builds)
    {
        Presentation presentation = TimingRoundTrip.Create(nodes, builds);
        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false });

        Assert.IsFalse(written.ReadCodes.Contains("PS2215"), name + ": " + string.Join('\n', written.ReadMessages));
        Assert.AreEqual(TimingRoundTrip.Describe(presentation)[0], TimingRoundTrip.Describe(written.Presentation)[0], name);
    }

    [TestMethod]
    [Requirement("FR-PPT-327")]
    [TestCategory(TestCategories.Integration)]
    [DataRow("ppt-animation")]
    [DataRow("ppt-animation-builds")]
    [DataRow("ppt-animation-legacy")]
    [DataRow("ppt-animation-legacy-text")]
    [DataRow("ppt-media")]
    public void TimingsOfPowerPoint_AreReadBackEqual(string name)
    {
        Presentation original = PptCorpus.Load(name);

        var written = WrittenPpt.Write(original, new PptSaveOptions { WriteRoundTripRecords = false });

        string[] before = TimingRoundTrip.Describe(original);
        string[] after = TimingRoundTrip.Describe(written.Presentation);
        Assert.HasCount(before.Length, after);
        for (int i = 0; i < before.Length; i++)
        {
            Assert.AreEqual(before[i], after[i], $"slide {i + 1}");
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-327")]
    public void Records_AreInTheOrderOfPowerPoint()
    {
        var written = WrittenPpt.Write(TimingRoundTrip.Create(Set("2", string.Empty), "<p:bldP spid='SHAPE' grpId='0'/>"));

        WrittenRecord[] tag = written.Slides[0].Tag("___PPT10");
        WrittenRecord.AreEqual(tag.Select(static record => record.Type), RecordType.HashCodeAtom, RecordType.TimeExtTimeNodeContainer, RecordType.BuildList);
        WrittenRecord set = tag[1][RecordType.TimeExtTimeNodeContainer];
        WrittenRecord.AreEqual(set.ChildTypes, RecordType.TimeNode, RecordType.TimePropertyList, RecordType.TimeSetBehaviorContainer);
        WrittenRecord.AreEqual(set[RecordType.TimeSetBehaviorContainer].ChildTypes, RecordType.TimeSetBehavior, RecordType.TimeVariant, RecordType.TimeBehaviorContainer);
    }

    [TestMethod]
    [Requirement("FR-PPT-361")]
    public void WhatTheRecordsCannotHold_IsReported()
    {
        Presentation presentation = TimingRoundTrip.Create(
            "<p:set><p:cBhvr accumulate='always' xfrmType='img'><p:cTn id='2' dur='500' syncBehavior='locked'/>" + Whole + Name + "</p:cBhvr><p:to><p:strVal val='visible'/></p:to></p:set>");

        ConversionReport without = PptConversionPlanner.Default.Plan(presentation, new PptSaveOptions { WriteRoundTripRecords = false }, DocumentFormat.Ppt).Report;
        ConversionReport with = PptConversionPlanner.Default.Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt).Report;

        string[] features = [.. without.Losses.Where(static loss => loss.Code == "PS2248").Select(static loss => loss.Feature).Order(StringComparer.Ordinal)];
        Assert.AreEqual("animation.accumulate animation.syncBehavior animation.xfrmType", string.Join(' ', features));
        Assert.IsFalse(with.Losses.Any(static loss => loss.Code == "PS2248"));
    }

    [TestMethod]
    [Requirement("FR-PPT-327")]
    public void ShapeThatIsNotThere_TakesItsBehaviorAlong()
    {
        var written = WrittenPpt.Write(TimingRoundTrip.Create(Set("2", string.Empty) + Set("3", string.Empty).Replace("SHAPE", "9999", StringComparison.Ordinal)));

        Assert.IsFalse(written.ReadCodes.Contains("PS2215"));
        Assert.HasCount(1, written.Presentation.Slides[0].Timing!.Root.Children);
    }

    private static object[] Behavior(string name, string start, string content, string names = Name)
    {
        string end = start.Split(' ')[0];
        return [name, $"<p:{start}><p:cBhvr><p:cTn id='2' dur='500'/>{Whole}{names}</p:cBhvr>{content}</p:{end}>", null!];
    }

    private static string Set(string? id, string part)
    {
        string number = id is null ? string.Empty : $" id='{id}'";
        string target = part.Length == 0 ? "<p:spTgt spid='SHAPE'/>" : "<p:spTgt spid='SHAPE'>" + part + "</p:spTgt>";
        return $"<p:set><p:cBhvr><p:cTn{number} dur='1' fill='hold'/><p:tgtEl>{target}</p:tgtEl>{Name}</p:cBhvr><p:to><p:strVal val='visible'/></p:to></p:set>";
    }
}
