// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Timing;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Timing;

/// <summary>Tests of <see cref="SmilBehaviorReader"/> and its tables (T23.12.03): one case per behavior, attribute name and filter.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-294")]
[Requirement("FR-ODP-296")]
public sealed class SmilBehaviorReaderTests
{
    private static T Read<T>(string element, string codes = "")
        where T : BehaviorNode
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(element.Replace("@", " smil:dur=\"1s\" smil:targetElement=\"a\" ", StringComparison.Ordinal))));
        using (run)
        {
            Assert.AreEqual(codes, string.Join(' ', run.ShapeCodes));
            Assert.IsNotNull(slide.Timing);
            var behavior = (T)SmilRun.EffectsOf(slide).Single().Children.Single();
            Assert.AreEqual(TimeValue.FromMilliseconds(1000), behavior.Timing.Duration);
            Assert.AreEqual(new ShapeTarget(slide.Shapes.Shapes[0].Id), behavior.Target);
            return behavior;
        }
    }

    private static string Describe(AnimVariant? value)
    {
        return value switch
        {
            FloatVariant number => FormattableString.Invariant($"{number.Value}"),
            StringVariant text => "'" + text.Value + "'",
            ColorVariant color => "color " + color.Value,
            _ => "?",
        };
    }

    // ---- table 5.11 ----

    [TestMethod]
    [DataRow("x", "x+0.5", "ppt_x", "'#ppt_x+0.5'", false)]
    [DataRow("y", "1+height/2", "ppt_y", "'1+#ppt_h/2'", false)]
    [DataRow("width", "0", "ppt_w", "'0'", false)]
    [DataRow("height", "height", "ppt_h", "'#ppt_h'", false)]
    [DataRow("rotate", "90", "style.rotation", "'90'", false)]
    [DataRow("skewX", "0.2", "xshear", "'0.2'", false)]
    [DataRow("skewY", "0.2", "yshear", "'0.2'", false)]
    [DataRow("opacity", "0.5", "style.opacity", "'0.5'", false)]
    [DataRow("visibility", "visible", "style.visibility", "'visible'", false)]
    [DataRow("fill", "solid", "fill.type", "'solid'", false)]
    [DataRow("FillOn", "", "fill.on", "'true'", false)]
    [DataRow("stroke", "solid", "stroke.on", "'true'", false)]
    [DataRow("stroke", "none", "stroke.on", "'false'", false)]
    [DataRow("font-family", "Arial", "style.fontFamily", "'Arial'", true)]
    [DataRow("font-size", "150%", "style.fontSize", "'1.5'", true)]
    [DataRow("font-weight", "bold", "style.fontWeight", "'bold'", true)]
    [DataRow("font-style", "italic", "style.fontStyle", "'italic'", true)]
    [DataRow("text-underline", "solid", "style.textDecorationUnderline", "'true'", true)]
    [DataRow("char-font-name", "Arial", "style.fontFamily", "'Arial'", true)]
    [DataRow("char-height", "50%", "style.fontSize", "'0.5'", true)]
    [DataRow("char-weight", "bold", "style.fontWeight", "'bold'", true)]
    [DataRow("char-posture", "italic", "style.fontStyle", "'italic'", true)]
    [DataRow("char-underline", "none", "style.textDecorationUnderline", "'false'", true)]
    public void Read_Set_HasTheAttributeAndTheValue(string name, string to, string attribute, string value, bool isText)
    {
        SetBehavior set = Read<SetBehavior>("<anim:set@smil:attributeName=\"" + name + "\" smil:to=\"" + to + "\"/>");
        Assert.AreEqual(attribute, set.AttributeNames.Single().Name);
        Assert.AreEqual(value, Describe(set.ToValue));
        Assert.AreEqual(isText ? BehaviorOverride.ChildStyle : null, set.Override);
    }

    [TestMethod]
    [DataRow("color", "style.color")]
    [DataRow("fill-color", "fillcolor")]
    [DataRow("stroke-color", "stroke.color")]
    [DataRow("char-color", "style.color")]
    public void Read_SetOfAColor_IsAColor(string name, string attribute)
    {
        SetBehavior set = Read<SetBehavior>("<anim:set@smil:attributeName=\"" + name + "\" smil:to=\"#336699\"/>");
        Assert.AreEqual(attribute, set.AttributeNames.Single().Name);
        Assert.AreEqual(new ColorVariant(ColorSpec.FromSrgb(0x33, 0x66, 0x99)), set.ToValue);
    }

    [TestMethod]
    public void AttributeTable_EveryRow_IsFoundByNameAndByAttribute()
    {
        foreach (AnimatedAttributeRow row in AnimatedAttributeTable.Rows)
        {
            Assert.AreEqual(row.Name, AnimatedAttributeTable.Find(row.Name)!.Name);
            AnimatedAttributeRow written = AnimatedAttributeTable.Find(row.Attribute)!;
            Assert.AreEqual(row.Attribute, written.Attribute);
            Assert.AreEqual(row.Kind, written.Kind);
        }

        Assert.IsNull(AnimatedAttributeTable.Find("invalid"));
    }

    [TestMethod]
    [DataRow("x+width*2", "#ppt_x+#ppt_w*2")]
    [DataRow("-width/2", "-#ppt_w/2")]
    [DataRow("max(x,y)+1e3", "max(#ppt_x,#ppt_y)+1e3")]
    [DataRow("0.5", "0.5")]
    [DataRow("sin(2*pi*$)*height", "sin(2*pi*$)*#ppt_h")]
    public void ConvertNames_Expression_IsConvertedBothWays(string odf, string model)
    {
        Assert.AreEqual(model, SmilAnimationValues.ConvertNames(odf, isToModel: true));
        Assert.AreEqual(odf, SmilAnimationValues.ConvertNames(model, isToModel: false));
        Assert.AreEqual(odf, SmilAnimationValues.ConvertNames(model.Replace("#", string.Empty, StringComparison.Ordinal), isToModel: false));
    }

    // ---- anim:animate ----

    [TestMethod]
    public void Read_AnimateWithValues_HasKeyframes()
    {
        AnimateBehavior animate = Read<AnimateBehavior>(
            "<anim:animate@smil:attributeName=\"x\" smil:values=\"0-width/2;0.25;x\" smil:keyTimes=\"0;0.4;1\" anim:formula=\"$+width\" smil:additive=\"base\" smil:accumulate=\"sum\"/>");
        Assert.AreEqual((AnimateCalcMode.Linear, AnimateValueType.Number), (animate.CalcMode, animate.ValueType));
        Assert.AreEqual("0 '0-#ppt_w/2' $+#ppt_w|0.4 0.25 |1 '#ppt_x' ", string.Join('|', animate.Keyframes.Select(static frame => FormattableString.Invariant($"{frame.Time.Fraction!.Value.ToFraction()} {Describe(frame.Value)} {frame.Formula}"))));
        Assert.AreEqual((BehaviorAdditive.Base, BehaviorAccumulate.Always), (animate.Additive, animate.Accumulate));
    }

    [TestMethod]
    [DataRow("smil:calcMode=\"spline\" smil:keySplines=\"0 0 1 1\"")]
    [DataRow("smil:calcMode=\"paced\"")]
    [DataRow("smil:keySplines=\"0 0 1 1\"")]
    public void Read_KeySplines_AreLinearAndReported(string attributes)
    {
        AnimateBehavior animate = Read<AnimateBehavior>("<anim:animate@smil:attributeName=\"opacity\" smil:values=\"0;1\" smil:keyTimes=\"0;1\" " + attributes + "/>", "PS2321");
        Assert.AreEqual(AnimateCalcMode.Linear, animate.CalcMode);
        Assert.HasCount(2, animate.Keyframes);
    }

    [TestMethod]
    [DataRow("", "", "0 0.5 1")]
    [DataRow("0;0.9;0.1", "PS2321", "0 0.5 1")]
    [DataRow("0;1", "PS2321", "0 0.5 1")]
    [DataRow("0;0.1;1", "", "0 0.1 1")]
    public void Read_KeyTimes_AreEqualStepsWhenTheyDoNotFit(string keyTimes, string codes, string expected)
    {
        AnimateBehavior animate = Read<AnimateBehavior>("<anim:animate@smil:attributeName=\"opacity\" smil:values=\"0;1;0\" smil:keyTimes=\"" + keyTimes + "\"/>", codes);
        Assert.AreEqual(expected, string.Join(' ', animate.Keyframes.Select(static frame => FormattableString.Invariant($"{frame.Time.Fraction!.Value.ToFraction()}"))));
    }

    [TestMethod]
    public void Read_AnimateFromToBy_HasTheTexts()
    {
        AnimateBehavior animate = Read<AnimateBehavior>("<anim:animate@smil:attributeName=\"width\" smil:calcMode=\"discrete\" smil:from=\"width\" smil:to=\"0\" smil:by=\"width/2\"/>");
        Assert.AreEqual((AnimateCalcMode.Discrete, "#ppt_w", "0", "#ppt_w/2"), (animate.CalcMode, animate.FromValue, animate.ToValue, animate.ByValue));
    }

    // ---- the others ----

    [TestMethod]
    public void Read_AnimateColor_HasSpaceDirectionAndColors()
    {
        AnimateColorBehavior color = Read<AnimateColorBehavior>(
            "<anim:animateColor@smil:attributeName=\"fill-color\" smil:from=\"#000000\" smil:to=\"#ff0000\" anim:color-interpolation=\"hsl\" anim:color-interpolation-direction=\"counter-clockwise\"/>");
        Assert.AreEqual((ColorAnimationSpace.Hsl, ColorAnimationDirection.CounterClockwise), (color.ColorSpace, color.Direction));
        Assert.AreEqual((ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromSrgb(255, 0, 0)), (color.FromColor!, color.ToColor!));
        color = Read<AnimateColorBehavior>("<anim:animateColor@smil:attributeName=\"color\" smil:by=\"hsl(72,-10%,25%)\"/>");
        Assert.AreEqual(new HslOffset(Angle.FromDegrees(72), Ratio.FromPercent(-10), Ratio.FromPercent(25)), color.ByOffset);
        color = Read<AnimateColorBehavior>("<anim:animateColor@smil:attributeName=\"color\" smil:values=\"#000000;#ffffff\"/>");
        Assert.AreEqual(ColorSpec.FromSrgb(255, 255, 255), color.ToColor);
    }

    [TestMethod]
    [DataRow("M 0 0 L 0.25 0", "M 0 0 L 0.25 0 E")]
    [DataRow("M 0 0 C 0.1 0 0.2 0 0.2 0.1 Z", "M 0 0 C 0.1 0 0.2 0 0.2 0.1 Z")]
    public void Read_AnimateMotion_HasThePath(string path, string expected)
    {
        AnimateMotionBehavior motion = Read<AnimateMotionBehavior>("<anim:animateMotion@svg:path=\"" + path + "\"/>");
        Assert.AreEqual(expected, motion.Path!.ToCanonicalString());
        Assert.AreEqual(MotionOrigin.Layout, motion.Origin);
        Assert.AreEqual("ppt_x ppt_y", string.Join(' ', motion.AttributeNames.Select(static name => name.Name)));
    }

    [TestMethod]
    public void Read_AnimateTransform_IsScaleRotationMotionOrSkew()
    {
        AnimateScaleBehavior scale = Read<AnimateScaleBehavior>("<anim:animateTransform@svg:type=\"scale\" smil:from=\"1,1\" smil:to=\"1.5,2\"/>");
        Assert.AreEqual(new ScalePoint(Ratio.FromPercent(150), Ratio.FromPercent(200)), scale.To);
        scale = Read<AnimateScaleBehavior>("<anim:animateTransform@svg:type=\"scale\" smil:by=\"1.5\"/>");
        Assert.AreEqual(new ScalePoint(Ratio.FromPercent(150), Ratio.FromPercent(150)), scale.By);
        AnimateRotationBehavior rotation = Read<AnimateRotationBehavior>("<anim:animateTransform@svg:type=\"rotate\" smil:by=\"-360\"/>");
        Assert.AreEqual(Angle.FromDegrees(-360), rotation.By);
        Assert.AreEqual("r", rotation.AttributeNames.Single().Name);
        AnimateMotionBehavior motion = Read<AnimateMotionBehavior>("<anim:animateTransform@svg:type=\"translate\" smil:by=\"0.1,-0.2\"/>");
        Assert.AreEqual(new SlidePoint(0.1, -0.2), motion.ByPoint);
        AnimateBehavior skew = Read<AnimateBehavior>("<anim:animateTransform@svg:type=\"skewX\" smil:to=\"0.5\"/>");
        Assert.AreEqual(("xshear", "0.5"), (skew.AttributeNames.Single().Name, skew.ToValue));
    }

    // ---- table 5.12, as LibreOffice writes the filters of PowerPoint ----

    [TestMethod]
    [DataRow("barWipe", "leftToRight", false, "wipe(left)")]
    [DataRow("barWipe", "leftToRight", true, "wipe(right)")]
    [DataRow("barWipe", "topToBottom", false, "wipe(up)")]
    [DataRow("blindsWipe", "horizontal", false, "blinds(horizontal)")]
    [DataRow("irisWipe", "rectangle", true, "box(in)")]
    [DataRow("irisWipe", "diamond", false, "diamond(out)")]
    [DataRow("ellipseWipe", "horizontal", true, "circle(in)")]
    [DataRow("checkerBoardWipe", "across", false, "checkerboard(across)")]
    [DataRow("barnDoorWipe", "vertical", true, "barn(inVertical)")]
    [DataRow("waterfallWipe", "horizontalLeft", true, "strips(upLeft)")]
    [DataRow("pinWheelWipe", "fourBlade", false, "wheel(4)")]
    [DataRow("fanWipe", "centerTop", false, "wedge")]
    [DataRow("dissolve", null, false, "dissolve")]
    [DataRow("fade", "crossfade", false, "fade")]
    [DataRow("slideWipe", "fromBottom", false, "slide(fromBottom)")]
    public void Read_TransitionFilter_IsTheFilter(string type, string? subtype, bool isReverse, string filter)
    {
        AnimateEffectBehavior effect = Read<AnimateEffectBehavior>(
            "<anim:transitionFilter@smil:mode=\"out\" smil:type=\"" + type + "\"" + (subtype is null ? "" : " smil:subtype=\"" + subtype + "\"") + (isReverse ? " smil:direction=\"reverse\"" : "") + "/>");
        Assert.AreEqual(filter, effect.Filter!.ToCanonicalString());
        Assert.AreEqual(FilterTransition.Out, effect.Transition);
    }

    [TestMethod]
    public void FilterTable_EveryRow_IsReadAndItsFilterIsWritten()
    {
        foreach (TransitionFilterRow row in TransitionFilterTable.Rows)
        {
            TransitionFilterRow? found = TransitionFilterTable.Find(row.Type, row.Subtype, row.IsReverse, out bool isExact);
            Assert.AreSame(row, found);
            Assert.IsTrue(isExact);
            TransitionFilterRow written = TransitionFilterTable.Find(row.ToFilter(), out isExact);
            Assert.IsTrue(isExact);
            Assert.AreEqual(row.ToFilter(), written.ToFilter());
        }
    }

    [TestMethod]
    [DataRow("barWipe", "diagonal", "wipe(left)")]
    [DataRow("saloonDoorWipe", "top", "fade")]
    public void Read_FilterThatPowerPointDoesNotHave_IsTheNearest(string type, string subtype, string filter)
    {
        AnimateEffectBehavior effect = Read<AnimateEffectBehavior>("<anim:transitionFilter@smil:type=\"" + type + "\" smil:subtype=\"" + subtype + "\"/>", "PS2321");
        Assert.AreEqual((filter, FilterTransition.In), (effect.Filter!.ToCanonicalString(), effect.Transition));
    }

    [TestMethod]
    [DataRow("anim:command=\"play\"/>", CommandKind.Call, "playFrom(0.0)")]
    [DataRow("anim:command=\"toggle-pause\"/>", CommandKind.Call, "togglePause")]
    [DataRow("anim:command=\"stop\"/>", CommandKind.Call, "stop")]
    [DataRow("anim:command=\"verb\"><anim:param anim:name=\"verb\" anim:value=\"1\"/></anim:command>", CommandKind.Verb, "1")]
    [DataRow("anim:command=\"verb\"/>", CommandKind.Verb, "0")]
    public void Read_Command_IsTheCommandOfPowerPoint(string rest, CommandKind kind, string command)
    {
        CommandBehavior behavior = Read<CommandBehavior>("<anim:command@" + rest);
        Assert.AreEqual((kind, command), (behavior.Kind, behavior.Command));
    }

    [TestMethod]
    [DataRow("<anim:command@anim:command=\"custom\"/>")]
    [DataRow("<anim:animate@smil:attributeName=\"invalid\"/>")]
    [DataRow("<anim:animate@smil:attributeName=\"x\"/>")]
    [DataRow("<anim:set@smil:attributeName=\"color\" smil:to=\"red\"/>")]
    [DataRow("<anim:animateMotion@svg:path=\"loop\"/>")]
    [DataRow("<anim:animateTransform@svg:type=\"matrix\" smil:to=\"1\"/>")]
    [DataRow("<anim:animateColor@smil:attributeName=\"x\" smil:to=\"#000000\"/>")]
    [DataRow("<anim:transitionFilter@smil:type=\"\"/>")]
    [DataRow("<anim:unheardOf@/>")]
    public void Read_InvalidBehavior_IsDroppedAndReported(string element)
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(element.Replace("@", " smil:targetElement=\"a\" ", StringComparison.Ordinal))));
        using (run)
        {
            Assert.IsNull(slide.Timing);
            Assert.AreEqual("PS2321", string.Join(' ', run.ShapeCodes));
        }
    }
}
