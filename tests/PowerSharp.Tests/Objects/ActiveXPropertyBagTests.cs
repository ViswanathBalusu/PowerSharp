// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects;

/// <summary>The property bag of a control (T15.09.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-131")]
[Requirement("TR-MED-005")]
public sealed class ActiveXPropertyBagTests
{
    private const string Part = "ppt/activeX/activeX1.xml";
    private const string Font = "<ax:ocxPr ax:name=\"Font\"><ax:font ax:persistence=\"persistPropertyBag\" ax:id=\"{0BE35203-8F91-11CE-9DE3-00AA004BB851}\"><ax:ocxPr ax:name=\"Name\" ax:value=\"Arial\"/><ax:ocxPr ax:name=\"Size\" ax:value=\"9.75\"/></ax:font></ax:ocxPr>";
    private const string Picture = "<ax:ocxPr ax:name=\"Picture\"><ax:picture r:id=\"rId1\"/></ax:ocxPr>";
    private const string Bag = "<ax:ocxPr ax:name=\"First\" ax:value=\"1\"/>" + Font + "<ax:ocxPr ax:name=\"Second\" ax:value=\"2\"/>" + Picture + "<ax:ocxPr ax:name=\"Third\" ax:value=\"3\"/>";

    private static (Presentation Presentation, ActiveXControl Control) Load(string bag = Bag)
    {
        Presentation presentation = ObjectDecks.Load(ActiveXControlMappingTests.Deck(ActiveXControlMappingTests.Ocx(bag)));
        return (presentation, presentation.Slides[0].Controls.Single());
    }

    private static string Describe(IEnumerable<ActiveXProperty> properties)
    {
        return string.Join(';', properties.Select(static property => property.Name + "=" + property.Value));
    }

    [TestMethod]
    public void FontAndPicture_AreReadOnlySummaries()
    {
        (_, ActiveXControl control) = Load();

        Assert.AreEqual("First=1;Font=;Second=2;Picture=;Third=3", Describe(control.Properties));
        Assert.AreEqual((ActiveXPropertyKind.Font, true, "Name=Arial;Size=9.75"), (control.Properties[1].Kind, control.Properties[1].IsReadOnly, control.Properties[1].Summary));
        Assert.AreEqual((ActiveXPropertyKind.Picture, true, "/ppt/activeX/activeX1.bin"), (control.Properties[3].Kind, control.Properties[3].IsReadOnly, control.Properties[3].Summary));
        Assert.AreEqual((ActiveXPropertyKind.Text, false, null), (control.Properties[0].Kind, control.Properties[0].IsReadOnly, control.Properties[0].Summary));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => control.SetProperty("Font", "x"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => control.SetProperty("Picture", null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => control.SetProperty(string.Empty, "x"));
    }

    [TestMethod]
    public void Edits_KeepTheOrder_AndTheFontAndThePicture()
    {
        (Presentation presentation, ActiveXControl control) = Load();
        control.SetProperty("Second", "two <&> \"");
        control.SetProperty("First", null);
        control.SetProperty("Fourth", "4");

        byte[] saved = ObjectDecks.Save(presentation);

        string part = ObjectDecks.Text(saved, Part);
        string[] expected = [Font, "ax:value=\"two &lt;&amp;> &quot;\"", Picture, "ax:name=\"Third\"", "ax:name=\"Fourth\""];
        int position = 0;
        foreach (string text in expected)
        {
            int found = part.Replace(" />", "/>", StringComparison.Ordinal).Replace("&gt;", ">", StringComparison.Ordinal).IndexOf(text, position, StringComparison.Ordinal);
            Assert.IsGreaterThanOrEqualTo(position, found, text);
            position = found;
        }

        Assert.DoesNotContain("First", part);
        Assert.AreEqual("Font=;Second=two <&> \";Picture=;Third=3;Fourth=4", Describe(ObjectDecks.Load(saved).Slides[0].Controls.Single().Properties));
    }

    [TestMethod]
    public void AnEditThatIsUndone_LeavesThePartAsItIs()
    {
        byte[] deck = ActiveXControlMappingTests.Deck(ActiveXControlMappingTests.Ocx(Bag));
        Presentation presentation = ObjectDecks.Load(deck);
        ActiveXControl control = presentation.Slides[0].Controls.Single();
        control.SetProperty("Third", "x");
        control.SetProperty("Third", "3");
        control.Name = "Other";

        CollectionAssert.AreEqual(ObjectDecks.Part(deck, Part), ObjectDecks.Part(ObjectDecks.Save(presentation), Part));
    }

    [TestMethod]
    public void PropertiesOfOneName_AreEditedOneByOne()
    {
        (Presentation presentation, ActiveXControl control) = Load("<ax:ocxPr ax:name=\"a\" ax:value=\"1\"/><ax:ocxPr ax:name=\"a\" ax:value=\"2\"/><ax:ocxPr ax:name=\"b\" ax:value=\"3\"/>");
        control.SetProperty("a", null);
        control.SetProperty("a", "4");

        Assert.AreEqual("a=4;b=3", Describe(control.Properties));
        Assert.AreEqual("a=4;b=3", Describe(ObjectDecks.Load(ObjectDecks.Save(presentation)).Slides[0].Controls.Single().Properties));
    }
}
