// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using static PowerSharp.Tests.Formats.Ppt.Timing.TimeRecords;

namespace PowerSharp.Tests.Formats.Ppt.Timing;

/// <summary>The extended timing tree of a .ppt file (T22.14.01, FR-PPT-200, FR-PPT-204), read from records written byte by byte.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExtTimeNodeReaderTests
{
    private const string Whole = "<tgtEl><spTgt spid='2050'/></tgtEl>";

    private static XElement? Load(out PptDeck deck, params byte[][] nodes)
    {
        deck = Deck([Shape()], Tag(Root(nodes)));
        return Saved(deck.Load(), "timing");
    }

    // The markup of the behavior below the root, without the time node that all of these tests share.
    private static string BehaviorMarkup(byte[] node)
    {
        XElement? timing = Load(out PptDeck deck, node);
        CollectionAssert.DoesNotContain(deck.Codes, "PS2215");
        XElement list = timing!.Descendants().First(static e => e.Name.LocalName == "childTnLst");
        return Markup(list.Elements().Single()).Replace("<cTn id='2' dur='500'/>", "*", StringComparison.Ordinal);
    }

    private static uint Bits(float value)
    {
        return BitConverter.SingleToUInt32Bits(value);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Animate_HasItsKeyPoints()
    {
        byte[] values = PptRecords.Container(
            0xF13F,
            0,
            PptRecords.Atom(0xF143, PptRecords.U32(0)),
            String(0, "#ppt_x-1"),
            PptRecords.Atom(0xF143, PptRecords.U32(1000)),
            String(0, "#ppt_x"),
            String(1, "$*2"));

        string markup = BehaviorMarkup(BehaviorNode(0xF12B, 0xF134, PptRecords.U32(1, 8 | 16 | 32, 1), Target(), ["ppt_x"], null, values));

        Assert.AreEqual(
            "<anim calcmode='lin' valueType='num'><cBhvr>*" + Whole + "<attrNameLst><attrName>ppt_x</attrName></attrNameLst></cBhvr><tavLst><tav tm='0'><val><strVal val='#ppt_x-1'/></val></tav>"
            + "<tav tm='100000' fmla='$*2'><val><strVal val='#ppt_x'/></val></tav></tavLst></anim>",
            markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Animate_HasByFromAndTo()
    {
        string markup = BehaviorMarkup(BehaviorNode(0xF12B, 0xF134, PptRecords.U32(0, 7, 0), Target(), ["ppt_w"], null, String(1, "a"), String(2, "b"), String(3, "c")));

        Assert.Contains("<anim by='a' from='b' to='c'>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Color_HasSchemeColorAndDirection()
    {
        // fByUsed, fFromUsed and fToUsed; by = HSL with half a turn, from = RGB, to = the accent of slot 5.
        byte[] body = PptRecords.U32(7, 1, 128, 0, 0xFFFFFF01, 0, 255, 128, 0, 2, 5, 0, 0);

        string markup = BehaviorMarkup(BehaviorNode(0xF12C, 0xF135, body, Target(), ["fillcolor"], [Integer(4, 1), Integer(5, 0)]));

        Assert.StartsWith("<animClr clrSpc='hsl' dir='cw'>", markup);
        Assert.Contains("<by><hsl h='10842353' s='0' l='-100000'/></by><from><srgbClr val='FF8000'/></from><to><schemeClr val='accent2'/></to>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    [DataRow(0u, "in")]
    [DataRow(1u, "out")]
    public void Effect_HasItsFilter(uint transition, string expected)
    {
        string markup = BehaviorMarkup(BehaviorNode(0xF12D, 0xF136, PptRecords.U32(3, transition), Target(), null, null, String(1, "wipe(left)")));

        Assert.AreEqual("<animEffect transition='" + expected + "' filter='wipe(left)'><cBhvr>*" + Whole + "</cBhvr></animEffect>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Motion_HasPathAngleAndCenter()
    {
        byte[] body = PptRecords.U32(8 | 16, 0, 0, 0, 0, 0, 0, 2);

        string markup = BehaviorMarkup(BehaviorNode(
            0xF12E, 0xF137, body, Target(), ["ppt_x", "ppt_y"], [Flag(3, true), Number(7, 90), Number(8, 12.5f), Number(9, 0), String(10, "AA")], String(1, "M 0 0 L 0.25 0 E")));

        Assert.StartsWith("<animMotion origin='layout' path='M 0 0 L 0.25 0 E' pathEditMode='relative' rAng='5400000' ptsTypes='AA'>", markup);
        Assert.Contains("<rCtr x='12500' y='0'/>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Rotation_IsInDegrees()
    {
        string markup = BehaviorMarkup(BehaviorNode(0xF12F, 0xF138, PptRecords.U32(1, Bits(360), 0, 0, 0), Target(), ["r"]));

        Assert.StartsWith("<animRot by='21600000'>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Scale_IsInPercent()
    {
        string markup = BehaviorMarkup(BehaviorNode(0xF130, 0xF139, PptRecords.U32(1 | 4 | 8, Bits(150), Bits(50.5f), 0, 0, Bits(100), Bits(80), 1), Target(), ["ppt_w"]));

        Assert.StartsWith("<animScale zoomContents='1'>", markup);
        Assert.Contains("<by x='150000' y='50500'/><to x='100000' y='80000'/>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Set_HasItsValue()
    {
        string markup = BehaviorMarkup(BehaviorNode(0xF131, 0xF13A, PptRecords.U32(1, 0), Target(), ["style.visibility"], null, String(1, "visible")));

        Assert.AreEqual(
            "<set><cBhvr>*" + Whole + "<attrNameLst><attrName>style.visibility</attrName></attrNameLst></cBhvr><to><strVal val='visible'/></to></set>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Command_HasItsKind()
    {
        string markup = BehaviorMarkup(BehaviorNode(0xF132, 0xF13B, PptRecords.U32(3, 2), Target(), null, null, String(1, "0")));

        Assert.AreEqual("<cmd type='verb' cmd='0'><cBhvr>*" + Whole + "</cBhvr></cmd>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    [DataRow(2u, 0u, 4u, "<txEl><pRg st='0' end='0'/></txEl>", DisplayName = "the first paragraph with its end")]
    [DataRow(2u, 4u, 7u, "<txEl><pRg st='1' end='1'/></txEl>", DisplayName = "the last paragraph")]
    [DataRow(2u, 1u, 2u, "<txEl><charRg st='1' end='2'/></txEl>", DisplayName = "one character")]
    [DataRow(6u, uint.MaxValue, uint.MaxValue, "<bg/>")]
    [DataRow(8u, uint.MaxValue, uint.MaxValue, "<txEl><charRg st='4294967295' end='4294967295'/></txEl>")]
    public void Target_NamesAPartOfTheShape(uint part, uint first, uint second, string expected)
    {
        string markup = BehaviorMarkup(BehaviorNode(0xF131, 0xF13A, PptRecords.U32(1, 0), Target(ShapeId, part, 1, first, second), ["style.visibility"], null, String(1, "visible")));

        Assert.Contains("<tgtEl><spTgt spid='2050'>" + expected + "</spTgt></tgtEl>", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Node_HasPropertiesModifiersConditionsAndIteration()
    {
        // tmPct, forwards, by letter, 10%: all four fields are used.
        byte[] iterate = PptRecords.Atom(0xF140, PptRecords.U32(Bits(10), 2, 1, 1, 15));
        byte[] inner = BehaviorNode(0xF131, 0xF13A, PptRecords.U32(1, 0), Target(), ["style.visibility"], null, String(1, "visible"));
        byte[] node = Node(
            ParallelNode,
            3,
            1,
            2000,
            PropertyList(Integer(0x09, 10), Integer(0x0A, 4), Integer(0x0B, 1), Integer(0x13, 2), Integer(0x14, 2)),
            Modifier(0, 3),
            Modifier(3, 0.5f),
            Modifier(4, 0.25f),
            Modifier(5, 1),
            iterate,
            Condition(1, 0, 0, 0, 500),
            Condition(2, 2, 4, 1, 0),
            inner);

        string markup = Markup(Load(out _, node)!.Descendants().Single(static e => (string?)e.Attribute("id") == "2"));

        Assert.StartsWith("<cTn id='2' ", markup);
        foreach (string attribute in s_attributes)
        {
            Assert.Contains(" " + attribute, markup);
        }

        Assert.Contains(
            "<stCondLst><cond delay='500'/></stCondLst><endCondLst><cond evt='end' delay='0'><tn val='1'/></cond></endCondLst><iterate type='lt'><tmPct val='10000'/></iterate><childTnLst><set>",
            markup);
    }

    private static readonly string[] s_attributes =
    [
        "presetID='10'", "presetClass='entr'", "presetSubtype='4'", "dur='2000'", "repeatCount='3000'", "accel='50000'", "decel='25000'", "autoRev='1'", "restart='always'", "fill='hold'",
        "grpId='2'", "nodeType='withEffect'",
    ];

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void Sequence_HasItsActionsAndConditions()
    {
        byte[] sequence = Node(
            SequenceNode,
            null,
            null,
            -1,
            PropertyList(Integer(0x14, 4)),
            PptRecords.Atom(0xF141, PptRecords.U32(1, 1, 0, 0, 3)),
            Condition(4, 1, 10, 0, 0, PageTarget()),
            Condition(3, 1, 9, 0, 0, PageTarget()));

        string markup = BehaviorMarkup(sequence);

        Assert.AreEqual(
            "<seq concurrent='1' nextAc='seek'><cTn id='2' dur='indefinite' nodeType='mainSeq'/><prevCondLst><cond evt='onPrev' delay='0'><tgtEl><sldTgt/></tgtEl></cond></prevCondLst>"
            + "<nextCondLst><cond evt='onNext' delay='0'><tgtEl><sldTgt/></tgtEl></cond></nextCondLst></seq>",
            markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    [DataRow(0u, "audio")]
    [DataRow(4u, "video")]
    public void Media_HasVolumeAndSlides(uint part, string expected)
    {
        byte[] media = Node(MediaNode, 3, null, -1, PropertyList(Integer(0x02, 1), Integer(0x0F, 3), Number(0x16, 0.8f), Flag(0x12, true), Flag(0x17, true)), Target(ShapeId, part));

        Assert.AreEqual(
            "<" + expected + "><cMediaNode vol='80000' mute='1' numSld='3' showWhenStopped='0'><cTn id='2' fill='hold' dur='indefinite' display='0'/>" + Whole + "</cMediaNode></" + expected + ">",
            BehaviorMarkup(media));
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    public void SubEffect_IsAChildOfTheSecondList()
    {
        byte[] hide = BehaviorNode(0xF131, 0xF13A, PptRecords.U32(1, 0), Target(), ["style.visibility"], null, String(1, "hidden"));
        byte[] sub = PptRecords.Container(0xF145, 1, hide[8..]);
        byte[] effect = Node(ParallelNode, 3, null, null, sub);

        string markup = BehaviorMarkup(effect);

        Assert.StartsWith("<par><cTn id='2' fill='hold'><subTnLst><set>", markup);
    }

    private static byte[] Deep(int count)
    {
        byte[] node = Node(ParallelNode, null, null, null);
        for (int i = 0; i < count; i++)
        {
            node = Node(ParallelNode, null, null, null, node);
        }

        return node;
    }

    public static IEnumerable<object[]> InvalidTrees()
    {
        yield return ["a node without its atom", PptRecords.Container(0xF144, 1)];
        yield return ["a node of an unknown type", Node(9, null, null, null)];
        yield return ["a behavior node without a behavior", Node(BehaviorType, null, null, null)];
        yield return ["a behavior without what all behaviors have", Node(BehaviorType, null, null, null, PptRecords.Container(0xF131, 0, PptRecords.Atom(0xF13A, PptRecords.U32(1, 0))))];
        yield return ["a shape that is not there", BehaviorNode(0xF131, 0xF13A, PptRecords.U32(1, 0), Target(999), ["r"], null, String(1, "0"))];
        yield return ["a condition for a node that is not there", Node(ParallelNode, null, null, null, Condition(1, 2, 4, 77, 0))];
        yield return ["a tree that is too deep", Deep(50)];
    }

    [TestMethod]
    [Requirement("FR-PPT-204")]
    [DynamicData(nameof(InvalidTrees))]
    public void InvalidTree_IsLeftOutWithPs2215(string what, byte[] node)
    {
        XElement? timing = Load(out PptDeck deck, node);

        Assert.AreEqual("none", Markup(timing), what);
        CollectionAssert.Contains(deck.Codes, "PS2215", what);
    }

    [TestMethod]
    [Requirement("FR-PPT-204")]
    public void InvalidTree_MakesRoomForTheOldSettings()
    {
        PptDeck deck = Deck([Shape(settings: Settings(0x0A, 2))], Tag(Root(Node(9, null, null, null))));

        string markup = Markup(Saved(deck.Load(), "timing"));

        Assert.Contains("presetID='22' presetClass='entr' presetSubtype='8'", markup);
        CollectionAssert.Contains(deck.Codes, "PS2215");
    }

    [TestMethod]
    [Requirement("FR-PPT-200")]
    [DataRow("ppt-animation")]
    public void RealDeck_HasTheTimingsOfThePowerPointConversion(string name)
    {
        TimingPairs.AssertEqual(name);
    }
}
