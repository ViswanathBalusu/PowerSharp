// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.PresetCompiler;

namespace PowerSharp.Tools.Tests;

/// <summary>Tests of tools/PresetCompiler (T20.10.01, FR-ANI-181, FR-ANI-280, FR-ANI-281): what valid sources become, every rule that a source can break, and that the committed catalog is current.</summary>
[TestClass]
public sealed class PresetCompilerTests
{
    private const string Subtype = "<subtype id=\"0\" name=\"None\" source=\"deck\"/>";

    private const string Sides = "<subtype id=\"8\" name=\"Left\" source=\"a\"/><subtype id=\"2\" name=\"Right\" source=\"b\"/>";

    [TestMethod]
    public void AValidSource_BecomesTheCatalog()
    {
        string code = Compile(Preset(
            " defaultDuration=\"500\" color=\"accent2\" defaultSubtype=\"8\" aliases=\"one two\"",
            "<subtype id=\"4\" name=\"Bottom\" source=\"a\"><let name=\"x\" value=\"#ppt_x\"/></subtype><subtype id=\"8\" name=\"Left\" source=\"b\"><let name=\"x\" value=\"0.5\"/></subtype>",
            "<set attr=\"style.visibility\" to=\"visible\" dur=\"1\" delay=\"{dur-1}\" fill=\"hold\"/><anim when=\"8\" attr=\"ppt_x\" from=\"{x}\" to=\"#ppt_x\" dur=\"{dur*0.5}\" additive=\"base\"/><animClr attr=\"fillcolor\" to=\"{color}\" dur=\"{dur}\"/>"));

        StringAssert.Contains(code, "private const int Version = 7;");
        StringAssert.Contains(code, "new(EffectClass.Entrance, 5, \"test\", \"Test\", [\"one\", \"two\"], [EffectType.Fade], 8, TimeValue.FromMilliseconds(500), new(\"\", Application, date, Author))");
        StringAssert.Contains(code, "new System.DateOnly(2026, 1, 2)");
        StringAssert.Contains(code, "new(4, EffectSubtype.Bottom, \"a\", true) { Values = [TemplateValue.OfText(\"#ppt_x\")] }");
        StringAssert.Contains(code, "new(8, EffectSubtype.Left, \"b\", true) { Values = [TemplateValue.OfNumber(0.5)] }");
        StringAssert.Contains(code, "Delay = TemplateValue.OfDuration(1, -1)");
        StringAssert.Contains(code, "When = [8], Attributes = [\"ppt_x\"], From = TemplateValue.OfVariable(0), To = TemplateValue.OfText(\"#ppt_x\"), Duration = TemplateValue.OfDuration(0.5), Additive = BehaviorAdditive.Base");
        StringAssert.Contains(code, "To = TemplateValue.OfParameter(TemplateValueKind.Color)");
        StringAssert.Contains(code, "Color = SchemeColor.Accent2");
        StringAssert.Contains(code, "CreateExit()\n    {\n        return [];");
        Assert.DoesNotContain("\r", code);
    }

    [TestMethod]
    public void KeyframesValuesAndScales_BecomeWhatTheyAre()
    {
        string code = Compile(Preset(
            " defaultDuration=\"500\"",
            Subtype,
            "<anim attr=\"ppt_y\" dur=\"{dur}\" accel=\"50\" decel=\"12.5\"><frame at=\"0\" value=\"0.5\" formula=\"#ppt_y+$\"/><frame at=\"100\" value=\"#ppt_y\"/></anim>"
            + "<anim attr=\"r\" fromValue=\"0\" byValue=\"5\" calc=\"discrete\" type=\"str\" additive=\"sum\" dur=\"1\"/><animScale from=\"100 100\" to=\"80 100\" dur=\"1\"/>"));

        StringAssert.Contains(code, "Frames = [new(0, TemplateValue.OfNumber(0.5), \"#ppt_y+$\"), new(100000, TemplateValue.OfText(\"#ppt_y\"))]");
        StringAssert.Contains(code, "Accelerate = 50, Decelerate = 12.5");
        StringAssert.Contains(code, "FromText = \"0\", ByText = \"5\"");
        StringAssert.Contains(code, "CalcMode = AnimateCalcMode.Discrete");
        StringAssert.Contains(code, "ValueType = AnimateValueType.String");
        StringAssert.Contains(code, "Additive = BehaviorAdditive.Sum");
        StringAssert.Contains(code, "FromScale = (100, 100), ToScale = (80, 100)");
    }

    [TestMethod]
    public void TheOrderOfTheFiles_DoesNotMatter()
    {
        string first = Source(Preset("", Subtype, null), "entr");
        string second = Source(Preset("", Subtype, null), "exit");
        string schema = Schema();

        Assert.AreEqual(PresetSourceCompiler.Compile([("a.xml", first), ("b.xml", second)], schema), PresetSourceCompiler.Compile([("b.xml", second), ("a.xml", first)], schema));
    }

    [TestMethod]
    [DataRow("<set attr=\"x\" to=\"{size}\" dur=\"1\"/>", "Unknown placeholder {size}.")]
    [DataRow("<set attr=\"x\" to=\"{color}\" dur=\"1\"/>", "The placeholder {color} needs the attribute color of the preset")]
    [DataRow("<set attr=\"x\" to=\"{dur\" dur=\"1\"/>", "is no literal and no text with one placeholder at its end")]
    [DataRow("<set attr=\"x\" to=\"1\" dur=\"{dur/2}\"/>", "is no literal and no text with one placeholder at its end")]
    [DataRow("<set attr=\"x\" to=\"{dur} s\" dur=\"1\"/>", "is no literal and no text with one placeholder at its end")]
    [DataRow("<set attr=\"x\" dur=\"1\"/>", "The element set needs the attribute to.")]
    [DataRow("<set attr=\"x\" to=\"1\" by=\"2\" dur=\"1\"/>", "The element set takes no attribute by.")]
    [DataRow("<set when=\"3\" attr=\"x\" to=\"1\" dur=\"1\"/>", "The behavior is for the subtype 3, which the preset does not have.")]
    [DataRow("<set attr=\"x\" to=\"1\"/>", "dur")]
    [DataRow("<blink dur=\"1\"/>", "blink")]
    [DataRow("<anim attr=\"x\" dur=\"1\"/>", "The element anim needs from and to, or keyframes, or some of fromValue, toValue and byValue, and only one of these forms.")]
    [DataRow("<anim attr=\"x\" from=\"1\" to=\"2\" byValue=\"3\" dur=\"1\"/>", "only one of these forms.")]
    [DataRow("<anim attr=\"x\" from=\"1\" to=\"2\" dur=\"1\"><frame at=\"0\" value=\"1\"/></anim>", "only one of these forms.")]
    [DataRow("<set attr=\"x\" to=\"1\" dur=\"1\"><frame at=\"0\" value=\"1\"/></set>", "The element set takes no keyframes.")]
    [DataRow("<animScale dur=\"1\"/>", "The element animScale needs by, or to and perhaps from.")]
    [DataRow("<animScale to=\"80\" dur=\"1\"/>", "is no width and height in percent.")]
    [DataRow("<anim attr=\"x\" dur=\"1\"><frame at=\"101\" value=\"1\"/></anim>", "at")]
    public void AWrongTemplate_IsRefusedWithItsPlace(string behavior, string message)
    {
        AssertRefused(Preset(" defaultDuration=\"500\"", Subtype, behavior), message);
    }

    [TestMethod]
    [DataRow(" defaultSubtype=\"4\"", Subtype, "The default subtype 4 is none of the subtypes.")]
    [DataRow(" color=\"accent9\"", Subtype, "The color accent9 is no color of the scheme.")]
    [DataRow("", "<subtype id=\"0\" name=\"None\"/>", "The subtype names no source")]
    [DataRow("", Subtype + "<subtype id=\"0\" name=\"Left\" source=\"d\"/>", "Two subtypes have the same ID or name.")]
    [DataRow(" size=\"3\"", Subtype, "size")]
    [DataRow("", "", "subtype")]
    public void AWrongPreset_IsRefusedWithItsPlace(string attributes, string subtypes, string message)
    {
        AssertRefused(Preset(attributes, subtypes, null), message);
    }

    [TestMethod]
    public void AVariableThatOneSubtypeLacks_IsRefused()
    {
        AssertRefused(
            Preset(" defaultDuration=\"500\"", "<subtype id=\"0\" name=\"None\" source=\"a\"><let name=\"x\" value=\"1\"/></subtype><subtype id=\"8\" name=\"Left\" source=\"b\"/>", "<anim attr=\"ppt_x\" from=\"{x}\" to=\"1\" dur=\"{dur}\"/>"),
            "The subtype Left has no value for {x}.");
    }

    [TestMethod]
    public void ATemplateWithoutADuration_TwoFilesOfAClass_AndTwoVersions_AreRefused()
    {
        AssertRefused(Preset("", Subtype, "<set attr=\"x\" to=\"1\" dur=\"1\"/>"), "A preset with a template needs a defaultDuration.");
        AssertRefused(Preset("", Subtype, null) + Preset("", Subtype, null), "5");
        string source = Source(Preset("", Subtype, null), "entr");
        string schema = Schema();
        StringAssert.Contains(Assert.ThrowsExactly<PresetSourceException>(() => PresetSourceCompiler.Compile([("a.xml", source), ("b.xml", source)], schema)).Message, "The class entr has a file already: a.xml.");
        string other = source.Replace("class=\"entr\"", "class=\"exit\"", StringComparison.Ordinal).Replace("catalogVersion=\"7\"", "catalogVersion=\"8\"", StringComparison.Ordinal);
        StringAssert.Contains(Assert.ThrowsExactly<PresetSourceException>(() => PresetSourceCompiler.Compile([("a.xml", source), ("b.xml", other)], schema)).Message, "The sources need one catalogVersion, and they have 7, 8.");
        StringAssert.Contains(Assert.ThrowsExactly<PresetSourceException>(() => PresetSourceCompiler.Compile([("a.xml", "<presets")], schema)).Message, "a.xml(1)");
    }

    [TestMethod]
    public void TheMirrorTable_BecomesThePairsOfEachAxis()
    {
        string code = PresetSourceCompiler.Compile(
            [("test.xml", Source(Preset("", Sides, null) + Preset("", Subtype, null).Replace("id=\"5\"", "id=\"6\"", StringComparison.Ordinal).Replace("name=\"test\"", "name=\"other\"", StringComparison.Ordinal), "entr"))],
            Schema(),
            Mirrors("<subtypes first=\"Left\" second=\"Right\"/><same names=\"None\"/><presets class=\"entr\" first=\"5\" second=\"6\"/>", "<subtypes first=\"Top\" second=\"Bottom\"/><same names=\"None Left Right\"/>"));

        StringAssert.Contains(code, "(EffectSubtype.Left, EffectSubtype.Right)");
        StringAssert.Contains(code, "(EffectClass.Entrance, 5, 6)");
        StringAssert.Contains(code, "(EffectSubtype.Top, EffectSubtype.Bottom)");
        StringAssert.Contains(code, "CreateVerticalPresets()\n    {\n        return [];");
    }

    [TestMethod]
    [DataRow(Sides, null, "<subtypes first=\"Top\" second=\"Bottom\"/><same names=\"Left\"/>", "does not have the subtype Right.")]
    [DataRow(Sides, null, "<subtypes first=\"Left\" second=\"Right\"/><same names=\"Left\"/>", "has the subtype Left twice.")]
    [DataRow("<subtype id=\"8\" name=\"Left\" source=\"a\"/>", null, "<subtypes first=\"Left\" second=\"Right\"/><same names=\"None\"/>", "The preset has the subtype Left but not Right")]
    [DataRow(Sides, "<set when=\"8\" attr=\"x\" to=\"1\" dur=\"1\"/>", "<subtypes first=\"Left\" second=\"Right\"/><same names=\"None\"/>", "The behavior is for only one of the subtypes Left and Right")]
    [DataRow(Sides, null, "<subtypes first=\"Left\" second=\"Right\"/><same names=\"None\"/><presets class=\"entr\" first=\"5\" second=\"9\"/>", "The class entr has no preset 9.")]
    public void AWrongMirrorTable_IsRefused(string subtypes, string? behaviors, string horizontal, string message)
    {
        string source = Source(Preset(" defaultDuration=\"500\"", subtypes, behaviors), "entr");
        string schema = Schema();
        string mirrors = Mirrors(horizontal, "<subtypes first=\"Top\" second=\"Bottom\"/><same names=\"Left Right\"/>");
        StringAssert.Contains(Assert.ThrowsExactly<PresetSourceException>(() => PresetSourceCompiler.Compile([("test.xml", source)], schema, mirrors)).Message, message);
    }

    [TestMethod]
    public void TheCommittedCatalog_IsCurrent()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        Assert.AreEqual(0, PresetSourceCompiler.Run(["--check", "--root", Root()], output, error), error.ToString());
        Assert.AreEqual(2, PresetSourceCompiler.Run(["--unknown"], output, error));
    }

    private static void AssertRefused(string presets, string message)
    {
        string text = Source(presets, "entr");
        string schema = Schema();
        PresetSourceException exception = Assert.ThrowsExactly<PresetSourceException>(() => PresetSourceCompiler.Compile([("test.xml", text)], schema));
        StringAssert.StartsWith(exception.Message, "test.xml(");
        StringAssert.Contains(exception.Message, message);
    }

    private static string Compile(string presets)
    {
        return PresetSourceCompiler.Compile([("test.xml", Source(presets, "entr"))], Schema());
    }

    private static string Preset(string attributes, string subtypes, string? behaviors)
    {
        return "<preset id=\"5\" type=\"Fade\" name=\"test\" displayName=\"Test\"" + attributes + ">" + subtypes + (behaviors is null ? "" : "<template>" + behaviors + "</template>") + "</preset>";
    }

    private static string Source(string presets, string effectClass)
    {
        return "<presets xmlns=\"https://powersharp.dev/schemas/effect-presets\" class=\"" + effectClass + "\" catalogVersion=\"7\" application=\"App 1\" date=\"2026-01-02\" author=\"Team\">\n" + presets + "</presets>";
    }

    private static string Mirrors(string horizontal, string vertical)
    {
        return "<mirrors xmlns=\"https://powersharp.dev/schemas/effect-presets\"><axis name=\"horizontal\">" + horizontal + "</axis><axis name=\"vertical\">" + vertical + "</axis></mirrors>";
    }

    private static string Schema()
    {
        return File.ReadAllText(Path.Combine(Root(), PresetSourceCompiler.Folder, "presets.xsd"));
    }

    // Not from the path of this file, which is /_/tests/... in a build of GitHub.
    private static string Root()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory ?? throw new DirectoryNotFoundException("The repository was not found above " + AppContext.BaseDirectory);
    }
}
