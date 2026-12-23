// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Tests.Formats.Ppt.Text;
using static PowerSharp.Tests.Formats.Ppt.Timing.TimeRecords;

namespace PowerSharp.Tests.Formats.Ppt.Timing;

/// <summary>The transitions of a .ppt file (T22.14.05, FR-PPT-205 to FR-PPT-208), read from records written byte by byte.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TransitionReaderTests
{
    private const int Manual = 1;
    private const int Sound = 0x10;
    private const int Loop = 0x40;
    private const int StopSound = 0x100;
    private const int Automatic = 0x400;

    private static byte[] Atom(byte effect, byte direction = 0, int flags = Manual, byte speed = 2, uint time = 0, uint sound = 0)
    {
        return PptRecords.Atom(0x03F9, new ByteWriter().U32(time, sound).U8(direction, effect).U16(flags).U8(speed, 0, 0, 0).ToArray());
    }

    private static string Load(byte[] atom, out PptDeck deck, params byte[][] documentRecords)
    {
        deck = Deck([Shape()], atom);
        deck.DocumentRecords.AddRange(documentRecords);
        return Markup(Saved(deck.Load(), "transition"));
    }

    // Each row is what PowerPoint wrote for the effect when it converted the deck ppt-transitions.
    [TestMethod]
    [Requirement("FR-PPT-205")]
    [DataRow(0, 0, "<cut/>")]
    [DataRow(0, 1, "<cut thruBlk='1'/>")]
    [DataRow(0, 2, "")]
    [DataRow(1, 0, "<random/>")]
    [DataRow(2, 0, "<blinds dir='vert'/>")]
    [DataRow(2, 1, "<blinds/>")]
    [DataRow(3, 0, "<checker/>")]
    [DataRow(3, 1, "<checker dir='vert'/>")]
    [DataRow(4, 0, "<cover/>")]
    [DataRow(4, 1, "<cover dir='u'/>")]
    [DataRow(4, 2, "<cover dir='r'/>")]
    [DataRow(4, 3, "<cover dir='d'/>")]
    [DataRow(4, 4, "<cover dir='lu'/>")]
    [DataRow(4, 5, "<cover dir='ru'/>")]
    [DataRow(4, 6, "<cover dir='ld'/>")]
    [DataRow(4, 7, "<cover dir='rd'/>")]
    [DataRow(5, 0, "<dissolve/>")]
    [DataRow(6, 0, "<fade thruBlk='1'/>")]
    [DataRow(7, 0, "<pull/>")]
    [DataRow(7, 5, "<pull dir='ru'/>")]
    [DataRow(8, 0, "<randomBar/>")]
    [DataRow(8, 1, "<randomBar dir='vert'/>")]
    [DataRow(9, 4, "<strips/>")]
    [DataRow(9, 5, "<strips dir='ru'/>")]
    [DataRow(9, 6, "<strips dir='ld'/>")]
    [DataRow(9, 7, "<strips dir='rd'/>")]
    [DataRow(10, 0, "<wipe/>")]
    [DataRow(10, 1, "<wipe dir='u'/>")]
    [DataRow(10, 2, "<wipe dir='r'/>")]
    [DataRow(10, 3, "<wipe dir='d'/>")]
    [DataRow(11, 0, "<zoom/>")]
    [DataRow(11, 1, "<zoom dir='in'/>")]
    [DataRow(13, 0, "<split/>")]
    [DataRow(13, 1, "<split dir='in'/>")]
    [DataRow(13, 2, "<split orient='vert'/>")]
    [DataRow(13, 3, "<split orient='vert' dir='in'/>")]
    [DataRow(17, 0, "<diamond/>")]
    [DataRow(18, 0, "<plus/>")]
    [DataRow(19, 0, "<wedge/>")]
    [DataRow(20, 0, "<push/>")]
    [DataRow(20, 3, "<push dir='d'/>")]
    [DataRow(21, 0, "<comb/>")]
    [DataRow(21, 1, "<comb dir='vert'/>")]
    [DataRow(22, 0, "<newsflash/>")]
    [DataRow(23, 0, "<fade/>")]
    [DataRow(26, 1, "<wheel spokes='1'/>")]
    [DataRow(26, 4, "<wheel/>")]
    [DataRow(26, 8, "<wheel spokes='8'/>")]
    [DataRow(27, 0, "<circle/>")]
    public void Effect_MapsToItsElement(int effect, int direction, string expected)
    {
        string markup = Load(Atom((byte)effect, (byte)direction), out PptDeck deck);

        // A page with the settings of a transition that does nothing needs no element.
        Assert.AreEqual(expected.Length == 0 ? "none" : "<transition>" + expected + "</transition>", markup);
        CollectionAssert.DoesNotContain(deck.Codes, "PS2206");
    }

    [TestMethod]
    [Requirement("FR-PPT-207")]
    [DataRow(Manual, 0, 0u, "<transition spd='slow'><fade/></transition>")]
    [DataRow(Manual, 1, 0u, "<transition spd='med'><fade/></transition>")]
    [DataRow(0, 2, 0u, "<transition advClick='0'><fade/></transition>")]
    [DataRow(Manual, 2, 2500u, "<transition><fade/></transition>", DisplayName = "a time that does not count")]
    [DataRow(Manual | Automatic, 2, 2500u, "<transition advTm='2500'><fade/></transition>")]
    [DataRow(Automatic, 2, 0u, "<transition advClick='0' advTm='0'><fade/></transition>")]
    [DataRow(Manual | StopSound, 2, 0u, "<transition><fade/><sndAc><endSnd/></sndAc></transition>")]
    public void SpeedAndAdvance_AreAttributes(int flags, int speed, uint time, string expected)
    {
        Assert.AreEqual(expected, Load(Atom(23, 0, flags, (byte)speed, time), out _));
    }

    [TestMethod]
    [Requirement("FR-PPT-207")]
    [DataRow(Sound, "<stSnd><snd embed='")]
    [DataRow(Sound | Loop, "<stSnd loop='1'><snd embed='")]
    public void Sound_IsTheOneOfTheCollection(int flags, string expected)
    {
        byte[] sounds = PptRecords.Container(
            0x07E4,
            5,
            PptRecords.Atom(0x07E5, PptRecords.U32(10)),
            PptRecords.Container(
                0x07E6, 0, PptRecords.CString(0, "ding.wav"), PptRecords.CString(1, ".WAV"), PptRecords.CString(2, "7"), PptRecords.Atom(0x07E7, "RIFF\0\0\0\0WAVE"u8.ToArray())));

        string markup = Load(Atom(23, 0, Manual | flags, 2, 0, 7), out _, sounds);

        Assert.Contains(expected, markup);
        Assert.Contains("name='ding.wav'", markup);
    }

    [TestMethod]
    [Requirement("FR-PPT-207")]
    public void Sound_ThatIsNotThere_IsLeftOut()
    {
        Assert.AreEqual("<transition><fade/></transition>", Load(Atom(23, 0, Manual | Sound, 2, 0, 9), out _));
    }

    [TestMethod]
    [Requirement("FR-PPT-206")]
    [DataRow(99)]
    [DataRow(12)]
    public void UnknownEffect_KeepsTheRecord(int effect)
    {
        PptDeck deck = Deck([Shape()], Atom((byte)effect));
        using Presentation presentation = deck.Load();

        Assert.IsNull(presentation.Slides[0].Transition);
        CollectionAssert.Contains(deck.Codes, "PS2206");
        Assert.IsTrue(!presentation.PreservedContent.IsEmpty);
    }

    [TestMethod]
    [Requirement("FR-PPT-205")]
    public void SlideWithoutTheRecord_HasNoTransition()
    {
        Assert.AreEqual("none", Markup(Saved(Deck([Shape()]).Load(), "transition")));
    }

    [TestMethod]
    [Requirement("FR-PPT-208")]
    public void Master_HasATransition()
    {
        var deck = new PptDeck(Atom(20, 1));
        deck.AddSlide(SlideId, PptDeck.SlideAtom(16, PptDeck.MasterId, 7), null, PptDeck.Drawing(Shape()));

        Presentation presentation = deck.Load();

        Assert.AreEqual("<transition><push dir='u'/></transition>", Markup(Saved(presentation, "transition", "ppt/slideMasters/slideMaster1.xml")));
        Assert.AreEqual("none", Markup(Saved(presentation, "transition")));
    }

    [TestMethod]
    [Requirement("FR-PPT-208")]
    public void TitleMaster_GivesItsLayoutATransition()
    {
        var deck = new PptDeck();
        deck.AddTitleMaster(0x80000001, PptDeck.SlideAtom(2, PptDeck.MasterId, 7, PptDeck.CenterTitle, PptDeck.SubTitle), PptDeck.Drawing(Shape()), Atom(5));
        deck.AddSlide(SlideId, PptDeck.SlideAtom(0, 0x80000001, 7), null, PptDeck.Drawing(Shape()));

        using Presentation presentation = deck.Load();

        Assert.IsNotNull(presentation.Slides[0].Layout!.Transition);
    }

    [TestMethod]
    [Requirement("FR-PPT-205")]
    [Requirement("FR-PPT-207")]
    public void RealDeck_HasTheTransitionsOfThePowerPointConversion()
    {
        TimingPairs.AssertEqual("ppt-transitions", TimingPairs.Transition);
    }
}
