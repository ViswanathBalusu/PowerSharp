// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Objects.Forms;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects.Forms;

/// <summary>
/// The Forms 2.0 controls (T15.09.04). The streams are those of controls that the team inserted with PowerPoint 16.0 build 20625 through its object model; the values that are expected are the ones that were
/// set there, not ones that were read from the streams.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-132")]
[Requirement("TR-MED-005")]
public sealed class FormsControlDecoderTests
{
    private const string CommandButton = "D7053240-CE69-11CD-A777-00DD01143C57";
    private const string TextBox = "8BD21D10-EC42-11CE-9E0D-00AA006002F3";
    private const string ListBox = "8BD21D20-EC42-11CE-9E0D-00AA006002F3";
    private const string ComboBox = "8BD21D30-EC42-11CE-9E0D-00AA006002F3";
    private const string CheckBox = "8BD21D40-EC42-11CE-9E0D-00AA006002F3";
    private const string OptionButton = "8BD21D50-EC42-11CE-9E0D-00AA006002F3";
    private const string ToggleButton = "8BD21D60-EC42-11CE-9E0D-00AA006002F3";
    private const string Label = "978C9E23-D4B0-11CE-BF2D-00AA003F40D0";
    private const string ScrollBar = "DFD181E0-5E2F-11CE-A449-00AA004A803D";
    private const string SpinButton = "79176FB0-B7F2-11CE-97EF-00AA006D2776";
    private const string Image = "4C599241-6926-101B-9992-00000B65C6F9";

    // BackColor 0x00C0FFFF, ForeColor 0x000000C0 and BorderColor 0x00FF0000, as the script set them.
    private const string Colors = "BackColor=12648447;ForeColor=192;Enabled=0;MousePointer=2";
    private const string Border = ";BorderColor=16711680;BorderStyle=1;SpecialEffect=0";

    private const string CommandButtonData = "000238006f010000c0000000ffffc0001d000000150000800200430043617074696f6e20436f6d6d616e64427574746f6e000000901b00002204000000021c007700000005000080002000401501000000020300417269616c919858";

    private static Dictionary<string, string?> Decode(string classId, byte[] data, ActiveXPersistence persistence = ActiveXPersistence.Stream)
    {
        using var stream = new MemoryStream(data);
        return FormsControlDecoder.Decode(new Guid(classId), persistence, stream).ToDictionary(static property => property.Name, static property => property.Value);
    }

    private static byte[] Storage(string stream, byte[] data)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var file = CompoundFile.Create();
        file.Root.AddStream(stream).SetContent(data);
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    [TestMethod]
    [DataRow(CommandButton, CommandButtonData, Colors + ";Locked=-1;WordWrap=0;Caption=Caption CommandButton;Accelerator=C;TakeFocusOnClick=-1;FontName=Arial;ParagraphAlign=3")]
    [DataRow(TextBox, "00023c009f034086000000001d48002cffffc000c00000002800000001022a00090000800000ff0000000000901b000022040000536f6d65207465787455f33700021c007700000005000080002000401501000000020300417269616c000000", Colors + Border + ";Locked=-1;WordWrap=0;Value=Some text;MaxLength=40;PasswordChar=*;ParagraphAlign=3")]
    [DataRow(Label, "00023800ef090000c0000000ffffc000190000000d000080020000000000ff000100430043617074696f6e204c6162656c000000901b00002204000000021c007700000005000080002000401501000000020300417269616c000000", Colors + Border + ";WordWrap=0;Caption=Caption Label;Accelerator=C;ParagraphAlign=3")]
    [DataRow(CheckBox, "00025000c701c0a4010000001d08002cffffc000c0000000040200000100008010000080000000004300000007000080901b000022040000319f4a1d43617074696f6e20436865636b426f7847726f757020412000021c007700000005000080002000401501000000020300417269616c000000", Colors + ";SpecialEffect=0;Locked=-1;WordWrap=0;Value=1;Caption=Caption CheckBox;Accelerator=C;GroupName=Group A")]
    [DataRow(OptionButton, "00025400c701c0a4010000001d08002cffffc000c0000000050200000100008014000080000000004300000007000080901b0000220400003110006343617074696f6e204f7074696f6e427574746f6e47726f757020412000021c007700000005000080002000401501000000020300417269616c000000", Colors + ";SpecialEffect=0;Locked=-1;WordWrap=0;Value=1;Caption=Caption OptionButton;Accelerator=C;GroupName=Group A")]
    [DataRow(ComboBox, "00024000df614586000000001d48802cffffc000c000000028000000010302000200050001020000050000800000ff0000000000901b000022040000547970656400003e00021c007700000005000080002000401501000000020300417269616c00003e", Colors + Border + ";Locked=-1;Value=Typed;MaxLength=40;ListRows=5;ColumnCount=2")]
    [DataRow(ListBox, "00022c00f7210186000000001d08802cffffc000c000000001030202020000000000ff0000000000901b0000600200000002180075000000050000801501000000020300417269616c002f43", Colors + Border + ";Locked=-1;ColumnCount=2;Value=")]
    [DataRow(ToggleButton, "00024400c701c0a0000000001d08002cffffc000c000000006020000010000801400008043000000901b00002204000031c34a1d43617074696f6e20546f67676c65427574746f6e00021c007700000005000080002000401501000000020300417269616c310000", Colors + ";Locked=-1;WordWrap=0;Value=1;Caption=Caption ToggleButton;Accelerator=C")]
    [DataRow(ScrollBar, "00023c00ff9e0000c0000000ffffc00019000000020000000500000032000000190000000000000000000000020000000a0000004b000000901b000022040000", Colors + ";Min=5;Max=50;Position=25;SmallChange=2;LargeChange=10;Delay=75;Orientation=-1")]
    [DataRow(SpinButton, "00023800ef570000c0000000ffffc000190000000500000032000000070000000000000000000000020000004b00000002000000901b000022040000", Colors + ";Min=5;Max=50;Position=7;SmallChange=2;Delay=75;Orientation=-1")]
    [DataRow(Image, "00021c00d82200000000ff00ffffc0000203000019000000901b000022040000", "BackColor=12648447;BorderColor=16711680;Enabled=0;MousePointer=2;PictureSizeMode=3;AutoSize=0")]
    public void ControlWithValuesOfItsOwn_HasThem(string classId, string data, string expected)
    {
        Dictionary<string, string?> properties = Decode(classId, Convert.FromHexString(data));

        foreach (string pair in expected.Split(';'))
        {
            int separator = pair.IndexOf('=', StringComparison.Ordinal);
            string name = pair[..separator];
            Assert.IsTrue(properties.TryGetValue(name, out string? value), name);
            Assert.AreEqual(pair[(separator + 1)..], value, name);
        }
    }

    [TestMethod]
    [DataRow(CommandButton, "00022000280000000e000080436f6d6d616e64427574746f6e310000901b0000220400000002180075000000050000801501000000020300417269616c000000", "Caption=CommandButton1;ForeColor=2147483666;BackColor=2147483663;Enabled=-1;Locked=0;Accelerator=;ParagraphAlign=3")]
    [DataRow(TextBox, "0002140001010080000000001b48802c901b0000220400000002180035000000050000801501000000020000417269616cffffff", "Value=;ForeColor=2147483656;BackColor=2147483653;MaxLength=0;WordWrap=-1;MultiLine=0;Editable=-1;ParagraphAlign=1")]
    [DataRow(ScrollBar, "00020c0008000000901b000022040000", "Min=0;Max=32767;Position=0;SmallChange=1;LargeChange=1;Delay=50;ProportionalThumb=-1")]
    [DataRow(SpinButton, "00020c0008000000901b000022040000", "Min=0;Max=100;Position=0;SmallChange=1;Delay=50")]
    [DataRow(Image, "00020c0000020000901b000022040000", "BorderStyle=1;PictureSizeMode=0;PictureAlignment=2;PictureTiling=0")]
    public void ControlWithDefaults_HasThoseOfTheFormat(string classId, string data, string expected)
    {
        ControlWithValuesOfItsOwn_HasThem(classId, data, expected);
        Assert.AreEqual("7056;1058", Decode(classId, Convert.FromHexString(data))["Size"]);
    }

    [TestMethod]
    public void PropertiesThatDoNotApply_AreNotListed()
    {
        Dictionary<string, string?> properties = Decode(CheckBox, Convert.FromHexString("000238004001c0800100000004000000010000800900008006000080901b00002204000030d26d00436865636b426f7831e4da62536c696465316f780002180035000000050000801501000000020000417269616c000000"));

        Assert.AreEqual("0", properties["Value"]);
        Assert.AreEqual("Slide1", properties["GroupName"]);
        foreach (string name in new[] { "ListRows", "PasswordChar", "cColumnInfo", "Reserved", "MultiLine", "Picture", "BorderStyle" })
        {
            Assert.IsFalse(properties.ContainsKey(name), name);
        }
    }

    [TestMethod]
    public void Picture_IsAReadOnlySummary_AndTheTextPropertiesBehindItAreFound()
    {
        // The caption "\u00E9\u4E2D" is not compressed; the picture of four bytes is between the control and its text properties.
        byte[] data = Convert.FromHexString(
            "00021800" + "A8000000" + "04000000" + "FFFF0000" + "E9002D4E" + "0A000000" + "14000000"
            + "0452E30B918FCE119DE300AA004BB851" + "6C740000" + "04000000" + "01020304"
            + "00020800" + "80000000" + "BC020000");

        using var stream = new MemoryStream(data);
        System.Collections.Immutable.ImmutableArray<ActiveXProperty> properties = FormsControlDecoder.Decode(new Guid(CommandButton), ActiveXPersistence.StreamInit, stream);

        ActiveXProperty picture = properties.Single(static property => property.Name == "Picture");
        Assert.AreEqual((ActiveXPropertyKind.Picture, null, "4 bytes", true), (picture.Kind, picture.Value, picture.Summary, picture.IsReadOnly));
        Assert.AreEqual("\u00E9\u4E2D", properties.Single(static property => property.Name == "Caption").Value);
        Assert.AreEqual("10;20", properties.Single(static property => property.Name == "Size").Value);
        Assert.AreEqual("700", properties.Single(static property => property.Name == "FontWeight").Value);
        Assert.AreEqual("MS Sans Serif", properties.Single(static property => property.Name == "FontName").Value);
        Assert.IsTrue(properties.All(static property => property.IsReadOnly));
    }

    [TestMethod]
    public void StreamThatStartsWithTheClass_IsDecoded()
    {
        byte[] data = [.. new Guid(CommandButton).ToByteArray(), .. Convert.FromHexString(CommandButtonData)];

        Assert.AreEqual("Caption CommandButton", Decode(CommandButton, data)["Caption"]);
    }

    [TestMethod]
    public void Storage_IsReadFromItsStream()
    {
        byte[] data = Convert.FromHexString(CommandButtonData);

        Assert.AreEqual("Caption CommandButton", Decode(CommandButton, Storage("contents", data), ActiveXPersistence.Storage)["Caption"]);
        Assert.IsEmpty(Decode(CommandButton, Storage("other", data), ActiveXPersistence.Storage));
        Assert.IsEmpty(Decode(CommandButton, data, ActiveXPersistence.Storage));
        Assert.IsEmpty(Decode(CommandButton, data, ActiveXPersistence.Unknown));
        Assert.IsEmpty(Decode("6BF52A52-394A-11D3-B153-00C04F79FAA6", data));
    }

    [TestMethod]
    public void DamagedData_DecodesToNothingOrToAControl_AndNeverFails()
    {
        byte[] data = Convert.FromHexString(CommandButtonData);
        for (int length = 0; length < data.Length - 3; length++)
        {
            Assert.IsEmpty(Decode(CommandButton, data[..length]), "Cut at " + length);
        }

        string[] classes = [CommandButton, TextBox, Label, ScrollBar, SpinButton, Image];
        for (int index = 0; index < data.Length; index++)
        {
            byte[] changed = [.. data];
            changed[index] = 0xFF;
            foreach (string classId in classes)
            {
                _ = Decode(classId, changed);
            }
        }
    }

    [TestMethod]
    public void ControlOfASlide_ShowsItsPropertiesReadOnly_AndItsPartIsKept()
    {
        byte[] binary = Storage("contents", Convert.FromHexString(CommandButtonData));
        byte[] deck = ActiveXControlMappingTests.Deck(ActiveXControlMappingTests.Ocx(string.Empty, "persistStorage", " r:id=\"rId1\"", "{" + CommandButton + "}"), binary);
        Presentation presentation = ObjectDecks.Load(deck);
        ActiveXControl control = presentation.Slides[0].Controls.Single();

        Assert.AreEqual("Caption CommandButton", control.Properties.Single(static property => property.Name == "Caption").Value);
        Assert.IsTrue(control.Properties.All(static property => property.IsReadOnly));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => control.SetProperty("Caption", "x"));
        control.Name = "Renamed";

        byte[] saved = ObjectDecks.Save(presentation);

        CollectionAssert.AreEqual(binary, ObjectDecks.Part(saved, "ppt/activeX/activeX1.bin"));
        CollectionAssert.AreEqual(ObjectDecks.Part(deck, "ppt/activeX/activeX1.xml"), ObjectDecks.Part(saved, "ppt/activeX/activeX1.xml"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void DeckOfPowerPoint_HasEveryControlDecoded()
    {
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Fixture("activex-forms-properties"));

        foreach (Slide slide in presentation.Slides)
        {
            Assert.HasCount(11, slide.Controls);
            Assert.IsTrue(slide.Controls.All(static control => control.Properties.Any(static property => property.Name == "Size")));
        }
    }
}
