// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>The names of the elements that the readers of the timing tree look for, in the namespace of PresentationML. A name is looked up in a table when it is made from its text, which takes longer than the reading of an element.</summary>
internal static class TimingNames
{
    public static readonly XName AnimMotion = TimingXml.P + "animMotion";
    public static readonly XName AttrName = TimingXml.P + "attrName";
    public static readonly XName BldSub = TimingXml.P + "bldSub";
    public static readonly XName By = TimingXml.P + "by";
    public static readonly XName CharRg = TimingXml.P + "charRg";
    public static readonly XName ClrVal = TimingXml.P + "clrVal";
    public static readonly XName Cond = TimingXml.P + "cond";
    public static readonly XName EndCondLst = TimingXml.P + "endCondLst";
    public static readonly XName EndSync = TimingXml.P + "endSync";
    public static readonly XName From = TimingXml.P + "from";
    public static readonly XName Hsl = TimingXml.P + "hsl";
    public static readonly XName Iterate = TimingXml.P + "iterate";
    public static readonly XName NextCondLst = TimingXml.P + "nextCondLst";
    public static readonly XName Par = TimingXml.P + "par";
    public static readonly XName PrevCondLst = TimingXml.P + "prevCondLst";
    public static readonly XName PRg = TimingXml.P + "pRg";
    public static readonly XName Progress = TimingXml.P + "progress";
    public static readonly XName RCtr = TimingXml.P + "rCtr";
    public static readonly XName Rgb = TimingXml.P + "rgb";
    public static readonly XName Rtn = TimingXml.P + "rtn";
    public static readonly XName SldTgt = TimingXml.P + "sldTgt";
    public static readonly XName StCondLst = TimingXml.P + "stCondLst";
    public static readonly XName Tav = TimingXml.P + "tav";
    public static readonly XName TmAbs = TimingXml.P + "tmAbs";
    public static readonly XName TmPct = TimingXml.P + "tmPct";
    public static readonly XName Tmpl = TimingXml.P + "tmpl";
    public static readonly XName Tn = TimingXml.P + "tn";
    public static readonly XName To = TimingXml.P + "to";
    public static readonly XName Val = TimingXml.P + "val";
}

/// <summary>The names of the attributes of the timing tree, which are in no namespace.</summary>
internal static class TimingAttributes
{
    public static readonly XName Accel = "accel";
    public static readonly XName Accumulate = "accumulate";
    public static readonly XName Additive = "additive";
    public static readonly XName AdvAuto = "advAuto";
    public static readonly XName AfterEffect = "afterEffect";
    public static readonly XName AnimBg = "animBg";
    public static readonly XName AutoRev = "autoRev";
    public static readonly XName AutoUpdateAnimBg = "autoUpdateAnimBg";
    public static readonly XName B = "b";
    public static readonly XName Backwards = "backwards";
    public static readonly XName Bld = "bld";
    public static readonly XName BldLvl = "bldLvl";
    public static readonly XName BldStep = "bldStep";
    public static readonly XName BmkName = "bmkName";
    public static readonly XName Build = "build";
    public static readonly XName BuiltIn = "builtIn";
    public static readonly XName By = "by";
    public static readonly XName Calcmode = "calcmode";
    public static readonly XName CategoryIdx = "categoryIdx";
    public static readonly XName ClrSpc = "clrSpc";
    public static readonly XName Cmd = "cmd";
    public static readonly XName Concurrent = "concurrent";
    public static readonly XName Decel = "decel";
    public static readonly XName Delay = "delay";
    public static readonly XName Dir = "dir";
    public static readonly XName Display = "display";
    public static readonly XName Dur = "dur";
    public static readonly XName End = "end";
    public static readonly XName Evt = "evt";
    public static readonly XName EvtFilter = "evtFilter";
    public static readonly XName Fill = "fill";
    public static readonly XName Filter = "filter";
    public static readonly XName Fmla = "fmla";
    public static readonly XName From = "from";
    public static readonly XName FullScrn = "fullScrn";
    public static readonly XName G = "g";
    public static readonly XName GrpId = "grpId";
    public static readonly XName H = "h";
    public static readonly XName Id = "id";
    public static readonly XName IsNarration = "isNarration";
    public static readonly XName L = "l";
    public static readonly XName Lvl = "lvl";
    public static readonly XName MasterRel = "masterRel";
    public static readonly XName Mute = "mute";
    public static readonly XName Name = "name";
    public static readonly XName NextAc = "nextAc";
    public static readonly XName NodePh = "nodePh";
    public static readonly XName NodeType = "nodeType";
    public static readonly XName NumSld = "numSld";
    public static readonly XName Origin = "origin";
    public static readonly XName Override = "override";
    public static readonly XName Path = "path";
    public static readonly XName PathEditMode = "pathEditMode";
    public static readonly XName PresetClass = "presetClass";
    public static readonly XName PresetID = "presetID";
    public static readonly XName PresetSubtype = "presetSubtype";
    public static readonly XName PrevAc = "prevAc";
    public static readonly XName PrLst = "prLst";
    public static readonly XName PtsTypes = "ptsTypes";
    public static readonly XName R = "r";
    public static readonly XName RAng = "rAng";
    public static readonly XName Rctx = "rctx";
    public static readonly XName RepeatCount = "repeatCount";
    public static readonly XName RepeatDur = "repeatDur";
    public static readonly XName Restart = "restart";
    public static readonly XName Rev = "rev";
    public static readonly XName S = "s";
    public static readonly XName SeriesIdx = "seriesIdx";
    public static readonly XName ShowWhenStopped = "showWhenStopped";
    public static readonly XName Spd = "spd";
    public static readonly XName Spid = "spid";
    public static readonly XName St = "st";
    public static readonly XName SyncBehavior = "syncBehavior";
    public static readonly XName Tm = "tm";
    public static readonly XName TmFilter = "tmFilter";
    public static readonly XName To = "to";
    public static readonly XName Transition = "transition";
    public static readonly XName Type = "type";
    public static readonly XName UiExpand = "uiExpand";
    public static readonly XName Val = "val";
    public static readonly XName ValueType = "valueType";
    public static readonly XName Vol = "vol";
    public static readonly XName X = "x";
    public static readonly XName XfrmType = "xfrmType";
    public static readonly XName Y = "y";
    public static readonly XName ZoomContents = "zoomContents";
}
