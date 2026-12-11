// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="AnimatedAttribute"/> and <see cref="AttributeNameList"/> (T20.05.01, chapter 20 sections 3.5 and 3.10,
/// FR-ANI-060, FR-ANI-061, SR-ANI-061).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-060")]
[Requirement("FR-ANI-061")]
public sealed class AnimatedAttributeTests
{
    private static readonly string[] s_afterInsert = ["ppt_x", "ppt_y", "custom", "ppt_x"];
    private static readonly string[] s_afterRemove = ["ppt_x"];

    // The vocabulary of section 3.10, written out here so that a name that the library misspells or leaves out is caught.
    private static readonly string[] s_vocabulary =
    [
        // Position and size
        "ppt_x", "ppt_y", "ppt_w", "ppt_h", "ppt_c", "ppt_r", "xshear", "yshear", "image", "ScaleX", "ScaleY", "r",
        // Style
        "style.opacity", "style.rotation", "style.visibility", "style.color", "style.fontSize", "style.fontWeight",
        "style.fontStyle", "style.fontFamily", "style.textEffectEmboss", "style.textShadow", "style.textTransform",
        "style.textDecorationUnderline", "style.textEffectOutline", "style.textDecorationLineThrough", "style.sRotation",
        // Image data
        "imageData.cropTop", "imageData.cropBottom", "imageData.cropLeft", "imageData.cropRight", "imageData.gain",
        "imageData.blacklevel", "imageData.gamma", "imageData.grayscale", "imageData.chromakey",
        // Fill
        "fillcolor", "fill.on", "fill.type", "fill.color", "fill.opacity", "fill.color2", "fill.method", "fill.opacity2",
        "fill.angle", "fill.focus", "fill.focusposition.x", "fill.focusposition.y", "fill.focussize.x", "fill.focussize.y",
        // Stroke
        "stroke.on", "stroke.color", "stroke.weight", "stroke.opacity", "stroke.linestyle", "stroke.dashstyle",
        "stroke.filltype", "stroke.src", "stroke.color2", "stroke.imagesize.x", "stroke.imagesize.y", "stroke.startArrow",
        "stroke.endArrow", "stroke.startArrowWidth", "stroke.startArrowLength", "stroke.endArrowWidth",
        "stroke.endArrowLength",
        // Shadow
        "shadow.on", "shadow.type", "shadow.color", "shadow.color2", "shadow.opacity", "shadow.offset.x", "shadow.offset.y",
        "shadow.offset2.x", "shadow.offset2.y", "shadow.origin.x", "shadow.origin.y", "shadow.matrix.xtox",
        "shadow.matrix.xtoy", "shadow.matrix.ytox", "shadow.matrix.ytoy", "shadow.matrix.perspectiveX",
        "shadow.matrix.perspectiveY",
        // Skew
        "skew.on", "skew.offset.x", "skew.offset.y", "skew.origin.x", "skew.origin.y", "skew.matrix.xtox", "skew.matrix.xtoy",
        "skew.matrix.ytox", "skew.matrix.ytoy", "skew.matrix.perspectiveX", "skew.matrix.perspectiveY",
        // Extrusion
        "extrusion.on", "extrusion.type", "extrusion.render", "extrusion.viewpointorigin.x", "extrusion.viewpointorigin.y",
        "extrusion.viewpoint.x", "extrusion.viewpoint.y", "extrusion.viewpoint.z", "extrusion.plane", "extrusion.skewangle",
        "extrusion.skewamt", "extrusion.backdepth", "extrusion.foredepth", "extrusion.orientation.x",
        "extrusion.orientation.y", "extrusion.orientation.z", "extrusion.orientationangle", "extrusion.color",
        "extrusion.rotationangle.x", "extrusion.rotationangle.y", "extrusion.lockrotationcenter",
        "extrusion.autorotationcenter", "extrusion.rotationcenter.x", "extrusion.rotationcenter.y",
        "extrusion.rotationcenter.z", "extrusion.colormode",
    ];

    private static FieldInfo[] StaticMembers()
    {
        return [.. typeof(AnimatedAttribute).GetFields(BindingFlags.Public | BindingFlags.Static).Where(static f => f.FieldType == typeof(AnimatedAttribute))];
    }

    // The naming rule of the members: the first letter of every part between '.' and '_' in upper case, the separators removed.
    private static string MemberNameOf(string name)
    {
        // "fillcolor" would differ from "fill.color" only in case; its member is FillColorShorthand.
        return name == "fillcolor"
            ? "FillColorShorthand"
            : string.Concat(name.Split('.', '_').Select(static part => char.ToUpperInvariant(part[0]) + part[1..]));
    }

    // ---- The vocabulary ----

    [TestMethod]
    public void Vocabulary_HasOneHundredAndTwentyOneDistinctNames()
    {
        Assert.HasCount(121, s_vocabulary);
        Assert.HasCount(121, s_vocabulary.Distinct(StringComparer.Ordinal));
    }

    [TestMethod]
    public void EveryWellKnownName_HasAStaticMember_WithTheNameOfTheSpec()
    {
        Dictionary<string, AnimatedAttribute> members = StaticMembers().ToDictionary(static f => f.Name, static f => (AnimatedAttribute)f.GetValue(null)!, StringComparer.Ordinal);

        Assert.HasCount(s_vocabulary.Length, members);
        foreach (string name in s_vocabulary)
        {
            string memberName = MemberNameOf(name);

            Assert.IsTrue(members.TryGetValue(memberName, out AnimatedAttribute member), "No static member " + memberName + " for " + name);
            Assert.AreEqual(name, member.Name, memberName);
            Assert.AreEqual(name, member.ToString(), memberName);
            Assert.IsTrue(member.IsWellKnown, name);
            Assert.AreEqual(new AnimatedAttribute(name), member, name);
            Assert.IsTrue(new AnimatedAttribute(name).IsWellKnown, name);
        }
    }

    [TestMethod]
    public void NamedMembers_ReadAsTheirNames()
    {
        Assert.AreEqual("ppt_x", AnimatedAttribute.PptX.Name);
        Assert.AreEqual("ppt_h", AnimatedAttribute.PptH.Name);
        Assert.AreEqual("ScaleX", AnimatedAttribute.ScaleX.Name);
        Assert.AreEqual("r", AnimatedAttribute.R.Name);
        Assert.AreEqual("style.opacity", AnimatedAttribute.StyleOpacity.Name);
        Assert.AreEqual("style.fontSize", AnimatedAttribute.StyleFontSize.Name);
        Assert.AreEqual("style.sRotation", AnimatedAttribute.StyleSRotation.Name);
        Assert.AreEqual("imageData.cropTop", AnimatedAttribute.ImageDataCropTop.Name);
        Assert.AreEqual("fillcolor", AnimatedAttribute.FillColorShorthand.Name);
        Assert.AreEqual("fill.color", AnimatedAttribute.FillColor.Name);
        Assert.AreEqual("fill.focusposition.x", AnimatedAttribute.FillFocuspositionX.Name);
        Assert.AreEqual("stroke.startArrowWidth", AnimatedAttribute.StrokeStartArrowWidth.Name);
        Assert.AreEqual("shadow.matrix.perspectiveY", AnimatedAttribute.ShadowMatrixPerspectiveY.Name);
        Assert.AreEqual("skew.matrix.xtox", AnimatedAttribute.SkewMatrixXtox.Name);
        Assert.AreEqual("extrusion.rotationcenter.z", AnimatedAttribute.ExtrusionRotationcenterZ.Name);
    }

    // ---- Custom names ----

    [TestMethod]
    [DataRow("custom")]
    [DataRow("my.attribute")]
    [DataRow("ppt_x ")]
    [DataRow(" ppt_x")]
    [DataRow("style.opacity\n")]
    [DataRow("é")]
    public void AnyOtherNonEmptyString_IsACustomAttribute_KeptAsGiven(string name)
    {
        var attribute = new AnimatedAttribute(name);

        Assert.AreEqual(name, attribute.Name);
        Assert.AreEqual(name, attribute.ToString());
        Assert.IsFalse(attribute.IsWellKnown);
    }

    [TestMethod]
    public void Constructor_RejectsNullAndEmpty()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new AnimatedAttribute(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new AnimatedAttribute(string.Empty));
    }

    [TestMethod]
    public void DefaultValue_HasNoName_AndIsNotWellKnown()
    {
        AnimatedAttribute value = default;

        Assert.AreEqual(string.Empty, value.Name);
        Assert.AreEqual(string.Empty, value.ToString());
        Assert.IsFalse(value.IsWellKnown);
        Assert.AreNotEqual(AnimatedAttribute.PptX, value);
    }

    // ---- Ordinal comparison ----

    [TestMethod]
    public void Comparison_IsOrdinalAndCaseSensitive()
    {
        Assert.AreEqual(new AnimatedAttribute("ScaleX"), AnimatedAttribute.ScaleX);
        Assert.AreNotEqual(new AnimatedAttribute("scalex"), AnimatedAttribute.ScaleX);
        Assert.AreNotEqual(new AnimatedAttribute("SCALEX"), AnimatedAttribute.ScaleX);
        Assert.IsFalse(new AnimatedAttribute("scalex").IsWellKnown);
        Assert.IsFalse(new AnimatedAttribute("Style.Opacity").IsWellKnown);
        Assert.AreNotEqual(AnimatedAttribute.FillColorShorthand, AnimatedAttribute.FillColor);
        Assert.AreEqual(AnimatedAttribute.PptX.GetHashCode(), new AnimatedAttribute("ppt_x").GetHashCode());
        Assert.IsTrue(AnimatedAttribute.PptX == new AnimatedAttribute("ppt_x"));
        Assert.IsTrue(AnimatedAttribute.PptX != AnimatedAttribute.PptY);
    }

    [TestMethod]
    public void Comparison_DoesNotDependOnTheCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("tr-TR");

            Assert.AreNotEqual(new AnimatedAttribute("IMAGE"), AnimatedAttribute.Image);
            Assert.AreNotEqual(new AnimatedAttribute("Image"), AnimatedAttribute.Image);
            Assert.AreEqual(new AnimatedAttribute("image"), AnimatedAttribute.Image);
            Assert.IsFalse(new AnimatedAttribute("IMAGE").IsWellKnown);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ---- The list of names of a behavior ----

    [TestMethod]
    public void NameList_StartsEmpty_AndIsOwnedByItsBehavior()
    {
        var behavior = new TestBehavior();

        Assert.AreEqual(0, behavior.AttributeNames.Count);
        AttributeNameList list = behavior.AttributeNames;
        Assert.AreSame(list, behavior.AttributeNames);
        Assert.AreSame(behavior, behavior.AttributeNames.Parent);
    }

    [TestMethod]
    public void NameList_KeepsTheOrderOfTheFile_AndRepeatedNames()
    {
        var behavior = new TestBehavior();
        AttributeNameList names = behavior.AttributeNames;

        names.Add(AnimatedAttribute.PptX);
        names.Add(new AnimatedAttribute("custom"));
        names.Add(AnimatedAttribute.PptX);
        names.Insert(1, AnimatedAttribute.PptY);

        CollectionAssert.AreEqual(
            s_afterInsert,
            names.Select(static n => n.Name).ToArray());
        Assert.AreEqual(4, names.Count);
        Assert.AreEqual(AnimatedAttribute.PptY, names[1]);
        Assert.AreEqual(0, names.IndexOf(AnimatedAttribute.PptX));
        Assert.IsTrue(names.Contains(new AnimatedAttribute("custom")));
        Assert.IsFalse(names.Contains(new AnimatedAttribute("Custom")));
    }

    [TestMethod]
    public void NameList_Remove_TakesTheFirstEqualName()
    {
        var behavior = new TestBehavior();
        AttributeNameList names = behavior.AttributeNames;
        names.Add(AnimatedAttribute.PptX);
        names.Add(AnimatedAttribute.PptY);
        names.Add(AnimatedAttribute.PptX);

        Assert.IsTrue(names.Remove(AnimatedAttribute.PptX));
        Assert.IsFalse(names.Remove(AnimatedAttribute.StyleOpacity));
        names.RemoveAt(0);

        CollectionAssert.AreEqual(s_afterRemove, names.Select(static n => n.Name).ToArray());

        names.Clear();
        names.Clear();

        Assert.AreEqual(0, names.Count);
    }

    [TestMethod]
    public void NameList_RejectsTheDefaultValue_AndBadPositions()
    {
        var behavior = new TestBehavior();
        AttributeNameList names = behavior.AttributeNames;
        names.Add(AnimatedAttribute.PptX);

        Assert.ThrowsExactly<ArgumentException>(() => names.Add(default));
        Assert.ThrowsExactly<ArgumentException>(() => names.Insert(0, default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => names.Insert(-1, AnimatedAttribute.PptY));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => names.Insert(2, AnimatedAttribute.PptY));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => names.RemoveAt(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => names.RemoveAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = names[1]);
        Assert.AreEqual(1, names.Count);
    }

    [TestMethod]
    public void NameList_ThrowsWhenChangedDuringEnumeration()
    {
        var behavior = new TestBehavior();
        AttributeNameList names = behavior.AttributeNames;
        names.Add(AnimatedAttribute.PptX);
        names.Add(AnimatedAttribute.PptY);

        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (AnimatedAttribute _ in names)
            {
                names.Add(AnimatedAttribute.PptW);
            }
        });
    }

    // A behavior kind of the model is added by a later task; the common data is tested through this one.
    private sealed class TestBehavior : BehaviorNode
    {
    }
}
