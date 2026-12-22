// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>The behaviors with their values (T20.08.04).</summary>
[TestClass]
[Requirement("SR-ANI-060")]
[Requirement("SR-ANI-061")]
[Requirement("SR-ANI-062")]
[Requirement("SR-ANI-063")]
[Requirement("SR-ANI-064")]
[Requirement("SR-ANI-065")]
[Requirement("SR-ANI-066")]
[Requirement("SR-ANI-067")]
[Requirement("SR-ANI-068")]
[Requirement("SR-ANI-069")]
[Requirement("SR-ANI-070")]
public sealed class BehaviorReaderTests
{
    [TestMethod]
    public void TheCommonPart_IsRead()
    {
        const string Common = " additive=\"sum\" accumulate=\"none\" xfrmType=\"pt\" from=\"a\" to=\"b\" by=\"c\" rctx=\"PPT\" override=\"normal\"";
        SetBehavior behavior = Node<SetBehavior>(Behavior("set", string.Empty, string.Empty, Common, "<p:attrNameLst><p:attrName>ppt_x</p:attrName><p:attrName>ppt_y</p:attrName></p:attrNameLst>"));

        Assert.AreEqual((BehaviorAdditive.Sum, BehaviorAccumulate.None, BehaviorTransformType.Point, BehaviorOverride.Normal), (behavior.Additive, behavior.Accumulate, behavior.TransformType, behavior.Override));
        Assert.AreEqual(("a", "b", "c", "PPT"), (behavior.From, behavior.To, behavior.By, behavior.RuntimeContext));
        Assert.AreEqual(new ShapeTarget(2), behavior.Target);
        Assert.HasCount(2, behavior.AttributeNames);
    }

    [TestMethod]
    public void AnAnimation_HasItsKeyframes()
    {
        AnimateBehavior behavior = Node<AnimateBehavior>(Behavior("anim", " by=\"1\" from=\"2\" to=\"3\" calcmode=\"fmla\" valueType=\"num\"", "<p:tavLst><p:tav tm=\"0\"/><p:tav tm=\"50%\" fmla=\"#ppt_x*2\"/><p:tav tm=\"indefinite\"/></p:tavLst>"));

        Assert.AreEqual(("1", "2", "3"), (behavior.ByValue, behavior.FromValue, behavior.ToValue));
        CollectionAssert.AreEqual(new int?[] { 0, 50_000, null }, behavior.Keyframes.Select(static keyframe => keyframe.Time.Fraction?.Units).ToArray());
        Assert.AreEqual("#ppt_x*2", behavior.Keyframes[1].Formula);
    }

    [TestMethod]
    [DataRow("<p:boolVal val=\"true\"/>", "True")]
    [DataRow("<p:intVal val=\"-3\"/>", "-3")]
    [DataRow("<p:fltVal val=\"0.1\"/>", "0.1")]
    [DataRow("<p:strVal val=\"visible\"/>", "visible")]
    [DataRow("<p:strVal val=\"\"/>", "")]
    [DataRow("<p:clrVal><a:srgbClr val=\"FF8000\"/></p:clrVal>", "color")]
    public void AVariant_IsReadAndWritten(string variant, string expected)
    {
        string xml = Behavior("set", string.Empty, "<p:to>" + variant + "</p:to>");
        AnimVariant? value = Node<SetBehavior>(xml).ToValue;

        Assert.AreEqual(expected, value switch
        {
            BoolVariant flag => flag.Value.ToString(),
            IntVariant number => number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            FloatVariant number => number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            StringVariant text => text.Value,
            ColorVariant => "color",
            _ => null,
        });
        AssertWritten(xml);
    }

    [TestMethod]
    public void AColorChange_HasColorsOrAnOffset()
    {
        AnimateColorBehavior colors = Node<AnimateColorBehavior>(Behavior("animClr", " clrSpc=\"rgb\" dir=\"cw\"", "<p:from><a:schemeClr val=\"accent1\"/></p:from><p:to><a:srgbClr val=\"00FF00\"/></p:to>"));
        Assert.AreEqual((ColorAnimationSpace.Rgb, ColorAnimationDirection.Clockwise), (colors.ColorSpace, colors.Direction));
        Assert.AreEqual((true, true, true), (colors.FromColor is not null, colors.ToColor is not null, colors.ByOffset is null));

        var rgb = (RgbOffset)Node<AnimateColorBehavior>(Behavior("animClr", string.Empty, "<p:by><p:rgb r=\"10000\" g=\"-20%\" b=\"0\"/></p:by>")).ByOffset!;
        Assert.AreEqual((10_000, -20_000, 0), (rgb.Red.Units, rgb.Green.Units, rgb.Blue.Units));
        var hsl = (HslOffset)Node<AnimateColorBehavior>(Behavior("animClr", string.Empty, "<p:by><p:hsl h=\"7200000\" s=\"0\" l=\"-10000\"/></p:by>")).ByOffset!;
        Assert.AreEqual((7_200_000, 0, -10_000), (hsl.Hue.Units, hsl.Saturation.Units, hsl.Luminance.Units));
    }

    [TestMethod]
    public void AnEffect_KeepsTheTextOfItsFilter()
    {
        AnimateEffectBehavior effect = Node<AnimateEffectBehavior>(Behavior("animEffect", " transition=\"out\" filter=\"wheel(4)\" prLst=\"p\"", "<p:progress><p:fltVal val=\"0.25\"/></p:progress>"));

        Assert.AreEqual((FilterTransition.Out, "wheel(4)", "p"), (effect.Transition, effect.Filter!.ToString(), effect.PropertyList));
        Assert.AreEqual(0.25f, ((FloatVariant)effect.Progress!).Value);
    }

    [TestMethod]
    public void AMotion_KeepsTheTextOfItsPath()
    {
        const string Attributes = " origin=\"parent\" path=\"M 0 0 L 0.250 0  E\" pathEditMode=\"fixed\" rAng=\"5400000\" ptsTypes=\"AA\"";
        const string Points = "<p:by x=\"1000\" y=\"2000\"/><p:from x=\"0\" y=\"0\"/><p:to x=\"3000\" y=\"-4%\"/><p:rCtr x=\"12500\" y=\"0\"/>";
        AnimateMotionBehavior motion = Node<AnimateMotionBehavior>(Behavior("animMotion", Attributes, Points));

        Assert.AreEqual((MotionOrigin.Parent, MotionPathEditMode.Fixed, 5_400_000, "AA"), (motion.Origin, motion.PathEditMode, motion.PathRotation!.Value.Units, motion.PointTypes));
        Assert.AreEqual("M 0 0 L 0.250 0  E", motion.Path!.ToString());
        Assert.AreEqual((0.01, 0.0, 0.03, 0.125), (Math.Round(motion.ByPoint!.Value.X, 9), motion.FromPoint!.Value.X, Math.Round(motion.ToPoint!.Value.X, 9), Math.Round(motion.RotationCenter!.Value.X, 9)));
        Assert.AreEqual(-0.04, motion.ToPoint!.Value.Y, 1e-9);
    }

    [TestMethod]
    public void RotationsScalesAndCommands_HaveTheirValues()
    {
        AnimateRotationBehavior rotation = Node<AnimateRotationBehavior>(Behavior("animRot", " by=\"21600000\" from=\"0\" to=\"-60000\"", string.Empty));
        Assert.AreEqual((21_600_000, 0, -60_000), (rotation.By!.Value.Units, rotation.From!.Value.Units, rotation.To!.Value.Units));

        AnimateScaleBehavior scale = Node<AnimateScaleBehavior>(Behavior("animScale", " zoomContents=\"1\"", "<p:by x=\"150000\" y=\"150%\"/><p:from x=\"0\" y=\"0\"/><p:to x=\"50000\" y=\"25000\"/>"));
        Assert.IsTrue(scale.ZoomContents);
        Assert.AreEqual((150_000, 150_000, 0, 25_000), (scale.By!.Value.X.Units, scale.By.Value.Y.Units, scale.From!.Value.X.Units, scale.To!.Value.Y.Units));

        foreach ((string token, CommandKind kind) in new[] { ("evt", CommandKind.Event), ("call", CommandKind.Call), ("verb", CommandKind.Verb), ("later", CommandKind.Unknown) })
        {
            CommandBehavior command = Node<CommandBehavior>(Behavior("cmd", " type=\"" + token + "\" cmd=\"go\"", string.Empty));
            Assert.AreEqual((kind, token, "go"), (command.Kind, command.KindToken, command.Command));
        }
    }

    private static T Node<T>(string xml)
        where T : TimeNode
    {
        (SlideTiming timing, string codes) = Read(xml);
        Assert.AreEqual(string.Empty, codes);
        TimeNode node = timing.FindNode(5)!;
        AssertWrittenAgain(xml);
        return (T)node;
    }

    // Strict percentages come back in the form of the file, which is not theirs, so only the others are compared.
    private static void AssertWrittenAgain(string xml)
    {
        if (!xml.Contains('%', StringComparison.Ordinal))
        {
            AssertWritten(xml);
        }
    }
}
