// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Builders;

/// <summary>Timing markup with every element, attribute and token of spec 20 sections 5.1 to 5.6, written by hand after ECMA-376 Part 1 section 19.5 (T20.01).</summary>
public static class TimingSamples
{
    /// <summary>The namespace that <see cref="Unknown"/> uses.</summary>
    public const string UnknownNamespace = "urn:test:unknown";

    /// <summary>Gets a timing with everything that the model knows. It names the shapes 2 and 3 and the sound relationship <c>rId20</c>.</summary>
    public static string Everything { get; } =
        "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst>"
        + "<p:seq concurrent=\"1\" prevAc=\"skipTimed\" nextAc=\"seek\"><p:cTn id=\"2\" dur=\"indefinite\" nodeType=\"mainSeq\"><p:childTnLst>"
        + "<p:par><p:cTn id=\"3\" fill=\"hold\" nodeType=\"clickPar\"><p:stCondLst><p:cond delay=\"indefinite\"/><p:cond evt=\"onBegin\" delay=\"0\"><p:tn val=\"2\"/></p:cond></p:stCondLst><p:childTnLst>"
        + "<p:par><p:cTn id=\"4\" presetID=\"10\" presetClass=\"entr\" presetSubtype=\"8\" dur=\"500\" repeatCount=\"2500\" repeatDur=\"4000\" spd=\"-50000\" accel=\"20000\" decel=\"30000\" autoRev=\"1\" restart=\"whenNotActive\" fill=\"hold\" syncBehavior=\"canSlip\""
        + " tmFilter=\"0,0; .5, 1; 1, 1\" evtFilter=\"cancelBubble\" display=\"0\" masterRel=\"sameClick\" bldLvl=\"2\" grpId=\"0\" afterEffect=\"1\" nodeType=\"clickEffect\" nodePh=\"1\">"
        + "<p:stCondLst><p:cond delay=\"250\"/></p:stCondLst>"
        + "<p:endCondLst><p:cond evt=\"onStopAudio\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond><p:cond evt=\"onNext\"/><p:cond evt=\"onPrev\"/><p:cond evt=\"onEnd\"/><p:cond evt=\"begin\"/><p:cond evt=\"end\"/><p:cond evt=\"onDblClick\"/><p:cond evt=\"onMouseOver\"/><p:cond evt=\"onMouseOut\"><p:tgtEl><p:inkTgt spid=\"3\"/></p:tgtEl></p:cond></p:endCondLst>"
        + "<p:endSync evt=\"end\" delay=\"0\"><p:rtn val=\"all\"/></p:endSync><p:iterate type=\"lt\" backwards=\"1\"><p:tmPct val=\"10000\"/></p:iterate><p:childTnLst>"
        + "<p:set><p:cBhvr additive=\"repl\" accumulate=\"always\" xfrmType=\"img\" from=\"a\" to=\"b\" by=\"c\" rctx=\"PPT\" override=\"childStyle\"><p:cTn id=\"5\" dur=\"1\" fill=\"freeze\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"visible\"/></p:to></p:set>"
        + "<p:anim by=\"1\" from=\"2\" to=\"3\" calcmode=\"lin\" valueType=\"num\"><p:cBhvr additive=\"base\"><p:cTn id=\"6\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"><p:txEl><p:pRg st=\"0\" end=\"1\"/></p:txEl></p:spTgt></p:tgtEl><p:attrNameLst><p:attrName>ppt_x</p:attrName><p:attrName>ppt_y</p:attrName></p:attrNameLst></p:cBhvr>"
        + "<p:tavLst><p:tav tm=\"0\"><p:val><p:strVal val=\"#ppt_x\"/></p:val></p:tav><p:tav tm=\"25000\"><p:val><p:boolVal val=\"1\"/></p:val></p:tav><p:tav tm=\"50000\" fmla=\"#ppt_x+sin(2*pi*$)\"><p:val><p:fltVal val=\"0.5\"/></p:val></p:tav><p:tav tm=\"75000\"><p:val><p:intVal val=\"3\"/></p:val></p:tav><p:tav tm=\"100000\"><p:val><p:clrVal><a:srgbClr val=\"FF0000\"/></p:clrVal></p:val></p:tav></p:tavLst></p:anim>"
        + "<p:animClr clrSpc=\"rgb\" dir=\"cw\"><p:cBhvr><p:cTn id=\"7\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"><p:bg/></p:spTgt></p:tgtEl></p:cBhvr><p:by><p:rgb r=\"10000\" g=\"-20000\" b=\"30000\"/></p:by><p:from><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr></p:from><p:to><a:srgbClr val=\"00FF00\"/></p:to></p:animClr>"
        + "<p:animClr clrSpc=\"hsl\" dir=\"ccw\"><p:cBhvr><p:cTn id=\"8\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"><p:txEl><p:charRg st=\"1\" end=\"4\"/></p:txEl></p:spTgt></p:tgtEl></p:cBhvr><p:by><p:hsl h=\"7200000\" s=\"0\" l=\"-10000\"/></p:by></p:animClr>"
        + "<p:animEffect transition=\"in\" filter=\"wipe(left)\" prLst=\"opacity\"><p:cBhvr><p:cTn id=\"9\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"><p:subSp spid=\"7\"/></p:spTgt></p:tgtEl></p:cBhvr><p:progress><p:fltVal val=\"0.25\"/></p:progress></p:animEffect>"
        + "<p:animMotion origin=\"layout\" path=\"M 0 0 L 0.25 0 E\" pathEditMode=\"relative\" rAng=\"5400000\" ptsTypes=\"AA\"><p:cBhvr><p:cTn id=\"10\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"><p:oleChartEl type=\"ptInSeries\" lvl=\"2\"/></p:spTgt></p:tgtEl></p:cBhvr><p:by x=\"1000\" y=\"2000\"/><p:from x=\"0\" y=\"0\"/><p:to x=\"3000\" y=\"-4000\"/><p:rCtr x=\"12500\" y=\"0\"/></p:animMotion>"
        + "<p:animRot by=\"21600000\" from=\"0\" to=\"5400000\"><p:cBhvr><p:cTn id=\"11\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"><p:graphicEl><a:dgm id=\"{0F8FAD5B-D9CB-469F-A165-70867728950E}\" bldStep=\"sp\"/></p:graphicEl></p:spTgt></p:tgtEl></p:cBhvr></p:animRot>"
        + "<p:animScale zoomContents=\"1\"><p:cBhvr><p:cTn id=\"12\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"><p:graphicEl><a:chart seriesIdx=\"0\" categoryIdx=\"1\" bldStep=\"ptInSeries\"/></p:graphicEl></p:spTgt></p:tgtEl></p:cBhvr><p:by x=\"150000\" y=\"150000\"/><p:from x=\"100000\" y=\"100000\"/><p:to x=\"50000\" y=\"50000\"/></p:animScale>"
        + "<p:cmd type=\"call\" cmd=\"playFrom(0.0)\"><p:cBhvr><p:cTn id=\"13\" dur=\"1\"/><p:tgtEl><p:sldTgt/></p:tgtEl></p:cBhvr></p:cmd>"
        + "</p:childTnLst><p:subTnLst><p:audio><p:cMediaNode vol=\"80000\"><p:cTn id=\"14\" display=\"0\" masterRel=\"nextClick\"><p:stCondLst><p:cond evt=\"begin\" delay=\"0\"><p:tn val=\"4\"/></p:cond></p:stCondLst></p:cTn><p:tgtEl><p:sndTgt r:embed=\"rId20\" name=\"chime.wav\" builtIn=\"1\"/></p:tgtEl></p:cMediaNode></p:audio></p:subTnLst></p:cTn></p:par>"
        + "<p:excl><p:cTn id=\"15\" nodeType=\"withEffect\"><p:iterate><p:tmAbs val=\"100\"/></p:iterate></p:cTn></p:excl>"
        + "</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn><p:prevCondLst><p:cond evt=\"onPrev\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst><p:nextCondLst><p:cond evt=\"onNext\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst></p:seq>"
        + "<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"16\" restart=\"whenNotActive\" fill=\"hold\" evtFilter=\"cancelBubble\" nodeType=\"interactiveSeq\"><p:stCondLst><p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl></p:cond></p:stCondLst></p:cTn></p:seq>"
        + "<p:video fullScrn=\"1\"><p:cMediaNode vol=\"50000\" mute=\"1\" numSld=\"3\" showWhenStopped=\"0\"><p:cTn id=\"17\" fill=\"hold\" display=\"0\"/><p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl></p:cMediaNode></p:video>"
        + "<p:audio isNarration=\"1\"><p:cMediaNode><p:cTn id=\"18\"/><p:tgtEl><p:inkTgt spid=\"3\"/></p:tgtEl></p:cMediaNode></p:audio>"
        + "</p:childTnLst></p:cTn></p:par></p:tnLst>"
        + "<p:bldLst><p:bldP spid=\"2\" grpId=\"0\" uiExpand=\"1\" build=\"p\" bldLvl=\"2\" animBg=\"1\" autoUpdateAnimBg=\"0\" rev=\"1\" advAuto=\"1000\"><p:tmplLst><p:tmpl lvl=\"1\"><p:tnLst><p:par><p:cTn presetID=\"1\" presetClass=\"entr\" presetSubtype=\"0\" fill=\"hold\" nodeType=\"clickEffect\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst></p:cTn></p:par></p:tnLst></p:tmpl></p:tmplLst></p:bldP>"
        + "<p:bldDgm spid=\"3\" grpId=\"0\" bld=\"breadthByLvl\"/><p:bldOleChart spid=\"3\" grpId=\"1\" bld=\"seriesEl\" animBg=\"0\"/><p:bldGraphic spid=\"3\" grpId=\"2\"><p:bldAsOne/></p:bldGraphic>"
        + "<p:bldGraphic spid=\"3\" grpId=\"3\"><p:bldSub><a:bldChart bld=\"category\" animBg=\"0\"/></p:bldSub></p:bldGraphic><p:bldGraphic spid=\"3\" grpId=\"4\"><p:bldSub><a:bldDgm bld=\"lvlAtOnce\" rev=\"1\"/></p:bldSub></p:bldGraphic></p:bldLst></p:timing>";

    /// <summary>Gets a timing with elements and attributes that no standard has, at every place of the tree. The effect with the ID 9 has none, so that a test can change it.</summary>
    public static string Unknown { get; } =
        "<p:timing xmlns:u=\"" + UnknownNamespace + "\" u:t=\"1\"><u:a/><p:tnLst><p:par u:n=\"1\"><u:b1/><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\" u:n=\"2\"><u:b/><p:childTnLst u:l=\"1\"><u:c/>"
        + "<p:seq u:n=\"3\"><p:cTn id=\"2\" nodeType=\"mainSeq\"><p:stCondLst u:l=\"2\"><u:d/><p:cond delay=\"0\" u:n=\"4\"><u:e/></p:cond><u:f/></p:stCondLst><p:childTnLst>"
        + "<p:par><p:cTn id=\"3\" grpId=\"0\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>"
        + "<p:anim u:n=\"5\"><p:cBhvr u:n=\"6\"><p:cTn id=\"4\" dur=\"500\"><u:g/></p:cTn><p:tgtEl u:n=\"7\"><p:spTgt spid=\"2\" u:n=\"8\"><u:h u:x=\"1\">text</u:h></p:spTgt></p:tgtEl><p:attrNameLst><p:attrName>ppt_x</p:attrName><u:i/></p:attrNameLst><u:j/></p:cBhvr><p:tavLst><p:tav tm=\"0\" u:n=\"9\"><p:val><u:k/></p:val></p:tav><u:l/><p:tav tm=\"100000\"/></p:tavLst><u:m/></p:anim>"
        + "<u:n><u:o/></u:n>"
        + "<p:animClr><p:cBhvr><p:cTn id=\"5\" dur=\"500\"/><p:tgtEl><p:sldTgt/></p:tgtEl></p:cBhvr><p:to><u:p/></p:to></p:animClr>"
        + "<p:cmd type=\"later\" cmd=\"jump\"><p:cBhvr additive=\"new\"><p:cTn id=\"6\" dur=\"1\" fill=\"later\" accel=\"wrong\"/><p:tgtEl><u:q/></p:tgtEl></p:cBhvr></p:cmd>"
        + "<p:audio><p:cMediaNode u:n=\"10\"><p:cTn id=\"7\"/><p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl><u:r/></p:cMediaNode><u:s/></p:audio>"
        + "</p:childTnLst></p:cTn><u:s1/></p:par>"
        + "<p:par><p:cTn id=\"9\" grpId=\"1\" dur=\"500\" nodeType=\"withEffect\"/></p:par>"
        + "</p:childTnLst></p:cTn><p:nextCondLst><p:cond evt=\"later\" delay=\"0\"/></p:nextCondLst><u:t/></p:seq></p:childTnLst></p:cTn></p:par></p:tnLst>"
        + "<p:bldLst u:l=\"3\"><p:bldP spid=\"2\" grpId=\"0\" u:n=\"11\"><u:v/><p:tmplLst><p:tmpl u:n=\"12\"><p:tnLst><p:par><p:cTn u:n=\"13\"/></p:par></p:tnLst><u:w/></p:tmpl></p:tmplLst></p:bldP><u:x/><p:bldGraphic spid=\"3\" grpId=\"1\"><p:bldSub><u:y/></p:bldSub></p:bldGraphic></p:bldLst>"
        + "<p:extLst><p:ext uri=\"{00000000-1111-2222-3333-444444444444}\"><u:z>kept</u:z></p:ext></p:extLst></p:timing>";
}
