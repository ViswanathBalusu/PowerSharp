// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="AnimateMotionBehavior"/>, <see cref="SlidePoint"/>, <see cref="CommandBehavior"/> and
/// <see cref="MediaCommand"/> (T20.05.05, chapter 20 section 3.5, FR-ANI-068, FR-ANI-072, FR-ANI-810, SR-ANI-067, SR-ANI-069).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-068")]
[Requirement("FR-ANI-072")]
public sealed class MotionCommandBehaviorTests
{
    // ---- The motion behavior ----

    [TestMethod]
    public void NewMotionBehavior_DeclaresNothing_AndIsALeafBehavior()
    {
        var behavior = new AnimateMotionBehavior();

        Assert.IsNull(behavior.Origin);
        Assert.IsNull(behavior.OriginToken);
        Assert.IsNull(behavior.Path);
        Assert.IsNull(behavior.PathEditMode);
        Assert.IsNull(behavior.PathEditModeToken);
        Assert.IsNull(behavior.PathRotation);
        Assert.IsNull(behavior.PointTypes);
        Assert.IsNull(behavior.ByPoint);
        Assert.IsNull(behavior.FromPoint);
        Assert.IsNull(behavior.ToPoint);
        Assert.IsNull(behavior.RotationCenter);
        Assert.IsInstanceOfType<BehaviorNode>(behavior);
        Assert.IsFalse(behavior.IsContainer);
        Assert.AreEqual(TimeValue.Indefinite, behavior.DefaultDuration);
    }

    [TestMethod]
    [DataRow(MotionOrigin.Parent, "parent")]
    [DataRow(MotionOrigin.Layout, "layout")]
    public void Origin_MapsToItsToken(MotionOrigin value, string token)
    {
        var behavior = new AnimateMotionBehavior { Origin = value };

        Assert.AreEqual(value, behavior.Origin);
        Assert.AreEqual(token, behavior.OriginToken);

        var fromFile = new AnimateMotionBehavior();
        fromFile.SetOriginFromToken(token);

        Assert.AreEqual(value, fromFile.Origin);
        Assert.AreEqual(token, fromFile.OriginToken);
    }

    [TestMethod]
    [DataRow(MotionPathEditMode.Relative, "relative")]
    [DataRow(MotionPathEditMode.Fixed, "fixed")]
    public void PathEditMode_MapsToItsToken(MotionPathEditMode value, string token)
    {
        var behavior = new AnimateMotionBehavior { PathEditMode = value };

        Assert.AreEqual(value, behavior.PathEditMode);
        Assert.AreEqual(token, behavior.PathEditModeToken);

        var fromFile = new AnimateMotionBehavior();
        fromFile.SetPathEditModeFromToken(token);

        Assert.AreEqual(value, fromFile.PathEditMode);
        Assert.AreEqual(token, fromFile.PathEditModeToken);
    }

    [TestMethod]
    public void MotionEnumerations_KeepUnknownTokens_AndRejectBadValues()
    {
        var behavior = new AnimateMotionBehavior();

        behavior.SetOriginFromToken("Layout");
        behavior.SetPathEditModeFromToken("free");

        Assert.AreEqual(MotionOrigin.Unknown, behavior.Origin);
        Assert.AreEqual("Layout", behavior.OriginToken);
        Assert.AreEqual(MotionPathEditMode.Unknown, behavior.PathEditMode);
        Assert.AreEqual("free", behavior.PathEditModeToken);

        behavior.Origin = MotionOrigin.Unknown;
        Assert.AreEqual("Layout", behavior.OriginToken);

        behavior.Origin = MotionOrigin.Parent;
        behavior.PathEditMode = MotionPathEditMode.Fixed;

        Assert.ThrowsExactly<ArgumentException>(() => behavior.Origin = MotionOrigin.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => behavior.PathEditMode = MotionPathEditMode.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.Origin = (MotionOrigin)9);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.PathEditMode = (MotionPathEditMode)(-2));
        Assert.ThrowsExactly<ArgumentNullException>(() => behavior.SetOriginFromToken(null!));

        behavior.Origin = null;
        behavior.PathEditMode = null;

        Assert.IsNull(behavior.OriginToken);
        Assert.IsNull(behavior.PathEditModeToken);
    }

    [TestMethod]
    public void Path_IsTheParsedPath_WrittenWithItsOwnText()
    {
        var path = MotionPath.Parse("m0,0 L 0.25 0 e");
        var behavior = new AnimateMotionBehavior { Path = path };

        Assert.AreSame(path, behavior.Path);
        Assert.AreEqual("m0,0 L 0.25 0 e", behavior.Path.ToString());

        var equal = MotionPath.Parse("m 0 0 L 0.25 0 e");
        Assert.AreEqual(path, equal);
        behavior.Path = equal;
        Assert.AreSame(equal, behavior.Path, "An equal path with other text replaces the text to write.");

        behavior.Path = null;
        Assert.IsNull(behavior.Path);
    }

    [TestMethod]
    public void PathRotation_AllowsNegativeAndMultiTurnAngles()
    {
        var behavior = new AnimateMotionBehavior { PathRotation = Angle.FromDegrees(-90) };

        Assert.AreEqual(-5_400_000, behavior.PathRotation!.Value.Units);

        behavior.PathRotation = Angle.FromDegrees(720 + 45);

        Assert.AreEqual(765.0, behavior.PathRotation.Value.Degrees);

        behavior.PathRotation = null;

        Assert.IsNull(behavior.PathRotation);
    }

    [TestMethod]
    public void PointTypes_AreKeptVerbatim_EvenWhenTheyDoNotMatchThePath()
    {
        var behavior = new AnimateMotionBehavior
        {
            Path = MotionPath.Parse("M 0 0 L 1 1 E"),
            PointTypes = "AAAAZ??",
        };

        Assert.AreEqual("AAAAZ??", behavior.PointTypes);

        behavior.PointTypes = string.Empty;

        Assert.AreEqual(string.Empty, behavior.PointTypes, "An empty value is declared, not absent.");
    }

    [TestMethod]
    public void Points_AreSlideFractions_AndMustBeFinite()
    {
        var behavior = new AnimateMotionBehavior
        {
            ByPoint = new SlidePoint(0.25, -0.5),
            FromPoint = new SlidePoint(0, 0),
            ToPoint = new SlidePoint(1.5, 2),
            RotationCenter = new SlidePoint(0.125, 0),
        };

        Assert.AreEqual(new SlidePoint(0.25, -0.5), behavior.ByPoint);
        Assert.AreEqual(SlidePoint.Zero, behavior.FromPoint, "A declared point at the origin is not an absent point.");
        Assert.AreEqual(new SlidePoint(1.5, 2), behavior.ToPoint);
        Assert.AreEqual(new SlidePoint(0.125, 0), behavior.RotationCenter);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.ByPoint = new SlidePoint(double.NaN, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.FromPoint = new SlidePoint(0, double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.ToPoint = new SlidePoint(double.NegativeInfinity, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.RotationCenter = new SlidePoint(0, double.NaN));
        Assert.AreEqual(new SlidePoint(0.25, -0.5), behavior.ByPoint, "A rejected value leaves the point as it was.");

        behavior.ByPoint = null;
        behavior.FromPoint = null;
        behavior.ToPoint = null;
        behavior.RotationCenter = null;

        Assert.IsNull(behavior.ByPoint);
        Assert.IsNull(behavior.FromPoint);
        Assert.IsNull(behavior.ToPoint);
        Assert.IsNull(behavior.RotationCenter);
    }

    [TestMethod]
    public void MotionBehavior_CarriesTheCommonBehaviorData_WithoutHidingIt()
    {
        var behavior = new AnimateMotionBehavior { By = "raw-by", Additive = BehaviorAdditive.Sum, ByPoint = new SlidePoint(1, 1) };

        Assert.AreEqual("raw-by", behavior.By);
        Assert.AreEqual(BehaviorAdditive.Sum, behavior.Additive);
        Assert.AreEqual(new SlidePoint(1, 1), behavior.ByPoint);
    }

    [TestMethod]
    public void MotionBehavior_ChangesArePresentationMutations()
    {
        using var presentation = Presentation.Create();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        var behavior = new AnimateMotionBehavior();
        slide.GetOrCreateTiming().Root.Timing.Children.Add(behavior);

        long version = presentation.Version;
        behavior.Origin = MotionOrigin.Layout;
        behavior.PathEditMode = MotionPathEditMode.Relative;
        behavior.PathRotation = Angle.Quarter;
        behavior.PointTypes = "A";
        behavior.ByPoint = new SlidePoint(0.5, 0.5);
        behavior.Path = MotionPath.Parse("M 0 0 E");
        Assert.AreEqual(version + 6, presentation.Version);

        behavior.Origin = MotionOrigin.Layout;
        behavior.PathRotation = Angle.Quarter;
        behavior.PointTypes = "A";
        behavior.ByPoint = new SlidePoint(0.5, 0.5);
        behavior.Path = behavior.Path;
        Assert.AreEqual(version + 6, presentation.Version, "Assigning the value a property holds changes nothing.");
    }

    // ---- The slide point ----

    [TestMethod]
    public void SlidePoint_ConvertsToAndFromThePercentagesOfAFile()
    {
        // p:rCtr x="12500" y="-25000" is the point (0.125, -0.25) of the slide.
        var point = SlidePoint.FromRatios(new Ratio(12_500), new Ratio(-25_000));

        Assert.AreEqual(0.125, point.X);
        Assert.AreEqual(-0.25, point.Y);

        (Ratio x, Ratio y) = point.ToRatios();

        Assert.AreEqual(new Ratio(12_500), x);
        Assert.AreEqual(new Ratio(-25_000), y);

        foreach (int units in new[] { 0, 1, -1, 99_999, 100_000, 123_457, -2_147_483_647, 2_000_000_000 })
        {
            Assert.AreEqual(new Ratio(units), SlidePoint.FromRatios(new Ratio(units), Ratio.Zero).ToRatios().X, $"{units} units survive the trip through a fraction.");
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlidePoint(double.NaN, 0).ToRatios());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlidePoint(0, double.PositiveInfinity).ToRatios());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlidePoint(1e10, 0).ToRatios());
    }

    [TestMethod]
    public void SlidePoint_IsAValue_WithAnInvariantText()
    {
        Assert.AreEqual(default, SlidePoint.Zero);
        Assert.IsTrue(new SlidePoint(1, -1).IsFinite);
        Assert.IsFalse(new SlidePoint(double.NaN, 0).IsFinite);
        Assert.IsFalse(new SlidePoint(0, double.NegativeInfinity).IsFinite);
        Assert.AreEqual(new SlidePoint(0.25, 0.5), new SlidePoint(0.25, 0.5));
        Assert.AreEqual(new SlidePoint(0, 0), new SlidePoint(-0.0, 0), "Negative zero is zero.");
        Assert.AreNotEqual(new SlidePoint(0.25, 0.5), new SlidePoint(0.5, 0.25));

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("de-DE");

            Assert.AreEqual("(0.25, -0.5)", new SlidePoint(0.25, -0.5).ToString());
            Assert.AreEqual("(0.1, 1E-05)", new SlidePoint(0.1, 0.00001).ToString());
            Assert.AreEqual("(0, 0)", SlidePoint.Zero.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ---- The command behavior ----

    [TestMethod]
    public void NewCommandBehavior_DeclaresNothing_AndLastsZeroByDefault()
    {
        var behavior = new CommandBehavior();

        Assert.IsNull(behavior.Kind);
        Assert.IsNull(behavior.KindToken);
        Assert.IsNull(behavior.Command);
        Assert.IsNull(behavior.VerbIndex);
        Assert.IsFalse(behavior.TryGetMediaCommand(out MediaCommand command));
        Assert.AreEqual(default, command);
        Assert.IsInstanceOfType<BehaviorNode>(behavior);
        Assert.IsFalse(behavior.IsContainer);
        Assert.AreEqual(TimeValue.Zero, behavior.DefaultDuration, "A command without dur lasts 0 (spec 20 section 6.1).");
        Assert.AreEqual(TimeValue.Zero, behavior.Timing.GetEffective().Duration.Value);
        Assert.IsFalse(behavior.Timing.GetEffective().Duration.IsDeclared);

        behavior.Timing.Duration = TimeValue.FromMilliseconds(250);
        Assert.AreEqual(TimeValue.FromMilliseconds(250), behavior.Timing.GetEffective().Duration.Value);
    }

    [TestMethod]
    [DataRow(CommandKind.Event, "evt")]
    [DataRow(CommandKind.Call, "call")]
    [DataRow(CommandKind.Verb, "verb")]
    public void Kind_MapsToItsToken(CommandKind value, string token)
    {
        var behavior = new CommandBehavior { Kind = value, Command = "x" };

        Assert.AreEqual(value, behavior.Kind);
        Assert.AreEqual(token, behavior.KindToken);
        Assert.AreEqual("x", behavior.Command);

        var fromFile = new CommandBehavior();
        fromFile.SetKindFromToken(token);

        Assert.AreEqual(value, fromFile.Kind);
        Assert.AreEqual(token, fromFile.KindToken);
    }

    [TestMethod]
    public void Kind_KeepsUnknownTokens_AndRejectsBadValues()
    {
        var behavior = new CommandBehavior();

        behavior.SetKindFromToken("Call");

        Assert.AreEqual(CommandKind.Unknown, behavior.Kind);
        Assert.AreEqual("Call", behavior.KindToken);
        behavior.Kind = CommandKind.Unknown;
        Assert.AreEqual("Call", behavior.KindToken);
        behavior.Kind = CommandKind.Verb;
        Assert.ThrowsExactly<ArgumentException>(() => behavior.Kind = CommandKind.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.Kind = (CommandKind)7);
        Assert.ThrowsExactly<ArgumentNullException>(() => behavior.SetKindFromToken(null!));
        behavior.Kind = null;
        Assert.IsNull(behavior.KindToken);
    }

    [TestMethod]
    public void Command_IsRawTextKeptVerbatim()
    {
        var behavior = new CommandBehavior { Command = " playFrom(0.0) " };

        Assert.AreEqual(" playFrom(0.0) ", behavior.Command);

        behavior.Command = string.Empty;
        Assert.AreEqual(string.Empty, behavior.Command, "An empty command is declared, not absent.");

        behavior.Command = null;
        Assert.IsNull(behavior.Command);
    }

    [TestMethod]
    public void VerbCommand_CarriesTheOleVerbIndex()
    {
        var behavior = new CommandBehavior { Kind = CommandKind.Verb, Command = "2" };

        Assert.AreEqual(2, behavior.VerbIndex);

        behavior.Command = "0";
        Assert.AreEqual(0, behavior.VerbIndex);
        behavior.Command = "007";
        Assert.AreEqual(7, behavior.VerbIndex);
        behavior.Command = "2147483647";
        Assert.AreEqual(int.MaxValue, behavior.VerbIndex);

        foreach (string text in new[] { "-1", "+1", "1.0", " 1", "1 ", "one", string.Empty, "2147483648", "99999999999", "\u0661" })
        {
            behavior.Command = text;
            Assert.IsNull(behavior.VerbIndex, text);
        }

        behavior.Command = null;
        Assert.IsNull(behavior.VerbIndex);

        behavior.Command = "3";
        behavior.Kind = CommandKind.Call;
        Assert.IsNull(behavior.VerbIndex, "Only a verb command has a verb index.");
        behavior.Kind = null;
        Assert.IsNull(behavior.VerbIndex);
    }

    [TestMethod]
    public void CallCommand_ExposesTheMediaCommand()
    {
        var behavior = new CommandBehavior { Kind = CommandKind.Call, Command = "playFrom(2.5)" };

        Assert.IsTrue(behavior.TryGetMediaCommand(out MediaCommand command));
        Assert.AreEqual(MediaCommand.PlayFrom(2.5), command);

        behavior.Command = "togglePause";
        Assert.IsTrue(behavior.TryGetMediaCommand(out command));
        Assert.AreEqual(MediaCommand.TogglePause, command);

        behavior.Command = "explode";
        Assert.IsFalse(behavior.TryGetMediaCommand(out command));
        Assert.AreEqual(default, command);

        behavior.Command = null;
        Assert.IsFalse(behavior.TryGetMediaCommand(out _));

        behavior.Command = "play";
        behavior.Kind = CommandKind.Event;
        Assert.IsFalse(behavior.TryGetMediaCommand(out _), "Only a call command is a media command.");
        behavior.Kind = CommandKind.Verb;
        Assert.IsFalse(behavior.TryGetMediaCommand(out _));
    }

    [TestMethod]
    public void CommandBehavior_ChangesArePresentationMutations()
    {
        using var presentation = Presentation.Create();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        var behavior = new CommandBehavior();
        slide.GetOrCreateTiming().Root.Timing.Children.Add(behavior);

        long version = presentation.Version;
        behavior.Kind = CommandKind.Call;
        behavior.Command = "stop";
        Assert.AreEqual(version + 2, presentation.Version);
        behavior.Kind = CommandKind.Call;
        behavior.Command = "stop";
        Assert.AreEqual(version + 2, presentation.Version);
    }

    // ---- The media command ----

    [TestMethod]
    [DataRow("play", MediaCommandKind.Play)]
    [DataRow("pause", MediaCommandKind.Pause)]
    [DataRow("stop", MediaCommandKind.Stop)]
    [DataRow("togglePause", MediaCommandKind.TogglePause)]
    [DataRow("resume", MediaCommandKind.Resume)]
    public void TryParse_RecognizesTheNamedCommands(string text, MediaCommandKind kind)
    {
        Assert.IsTrue(MediaCommand.TryParse(text, out MediaCommand command));
        Assert.AreEqual(kind, command.Kind);
        Assert.AreEqual(0, command.Seconds);
        Assert.AreEqual(text, command.ToString(), "The canonical text of a named command is its word.");
        Assert.IsTrue(MediaCommand.TryParse(text.AsSpan(), out MediaCommand fromSpan));
        Assert.AreEqual(command, fromSpan);
    }

    [TestMethod]
    public void NamedCommands_AreAlsoStaticMembers_AndThePlayCommandIsTheDefault()
    {
        Assert.AreEqual(MediaCommandKind.Play, MediaCommand.Play.Kind);
        Assert.AreEqual(default, MediaCommand.Play);
        Assert.AreEqual(MediaCommandKind.Pause, MediaCommand.Pause.Kind);
        Assert.AreEqual(MediaCommandKind.Stop, MediaCommand.Stop.Kind);
        Assert.AreEqual(MediaCommandKind.TogglePause, MediaCommand.TogglePause.Kind);
        Assert.AreEqual(MediaCommandKind.Resume, MediaCommand.Resume.Kind);
        Assert.AreNotEqual(MediaCommand.Pause, MediaCommand.Stop);
        Assert.AreEqual("play", default(MediaCommand).ToString());
    }

    [TestMethod]
    [DataRow("playFrom(0.0)", 0.0, "playFrom(0.0)")]
    [DataRow("playFrom(0)", 0.0, "playFrom(0.0)")]
    [DataRow("playFrom(12.34)", 12.34, "playFrom(12.34)")]
    [DataRow("playFrom(2.)", 2.0, "playFrom(2.0)")]
    [DataRow("playFrom(.5)", 0.5, "playFrom(0.5)")]
    [DataRow("playFrom(007.50)", 7.5, "playFrom(7.5)")]
    [DataRow("playFrom(1e3)", 1000.0, "playFrom(1000.0)")]
    [DataRow("playFrom(1.5E-3)", 0.0015, "playFrom(0.0015)")]
    [DataRow("playFrom(2E+2)", 200.0, "playFrom(200.0)")]
    public void TryParse_RecognizesPlayFromWithItsSeconds(string text, double seconds, string canonical)
    {
        Assert.IsTrue(MediaCommand.TryParse(text, out MediaCommand command));
        Assert.AreEqual(MediaCommandKind.PlayFrom, command.Kind);
        Assert.AreEqual(seconds, command.Seconds);
        Assert.AreEqual(canonical, command.ToString());
        Assert.AreEqual(command, MediaCommand.PlayFrom(seconds));
        Assert.IsTrue(MediaCommand.TryParse(canonical, out MediaCommand again));
        Assert.AreEqual(command, again, "The canonical text parses to an equal command.");
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("Play")]
    [DataRow("PLAY")]
    [DataRow("togglepause")]
    [DataRow("play ")]
    [DataRow(" play")]
    [DataRow("play()")]
    [DataRow("play;")]
    [DataRow("playFrom")]
    [DataRow("playFrom()")]
    [DataRow("playFrom(")]
    [DataRow("playFrom(1")]
    [DataRow("playFrom(1))")]
    [DataRow("playfrom(1)")]
    [DataRow("PlayFrom(1)")]
    [DataRow("playFrom(-1)")]
    [DataRow("playFrom(+1)")]
    [DataRow("playFrom( 1)")]
    [DataRow("playFrom(1 )")]
    [DataRow("playFrom(1,5)")]
    [DataRow("playFrom(1.2.3)")]
    [DataRow("playFrom(.)")]
    [DataRow("playFrom(e1)")]
    [DataRow("playFrom(1e)")]
    [DataRow("playFrom(1e+)")]
    [DataRow("playFrom(0x10)")]
    [DataRow("playFrom(NaN)")]
    [DataRow("playFrom(Infinity)")]
    [DataRow("playFrom(1e999)")]
    [DataRow("playFrom(\u0661)")]
    [DataRow("pausee")]
    [DataRow("resume now")]
    [DataRow("stop\0")]
    public void TryParse_RejectsEverythingElse(string text)
    {
        Assert.IsFalse(MediaCommand.TryParse(text, out MediaCommand command), text);
        Assert.AreEqual(default, command);
    }

    [TestMethod]
    public void TryParse_RejectsNull()
    {
        Assert.IsFalse(MediaCommand.TryParse((string?)null, out MediaCommand command));
        Assert.AreEqual(default, command);
    }

    [TestMethod]
    public void PlayFrom_ChecksItsSeconds_AndFoldsNegativeZero()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MediaCommand.PlayFrom(-0.001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MediaCommand.PlayFrom(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MediaCommand.PlayFrom(double.PositiveInfinity));
        Assert.AreEqual(MediaCommand.PlayFrom(0), MediaCommand.PlayFrom(-0.0));
        Assert.AreEqual("playFrom(0.0)", MediaCommand.PlayFrom(-0.0).ToString());
        Assert.AreEqual(double.MaxValue, MediaCommand.PlayFrom(double.MaxValue).Seconds);
        Assert.AreNotEqual(MediaCommand.PlayFrom(1), MediaCommand.PlayFrom(2));
        Assert.AreNotEqual(MediaCommand.Play, MediaCommand.PlayFrom(0));
    }

    [TestMethod]
    public void PlayFrom_RoundTripsEverySecondsValueThroughItsText()
    {
        foreach (double seconds in new[] { 0.1, 1.0 / 3.0, 59.999, 3600, 1e-7, 1e21, double.Epsilon, double.MaxValue, 123456789.123456789 })
        {
            var command = MediaCommand.PlayFrom(seconds);

            Assert.IsTrue(MediaCommand.TryParse(command.ToString(), out MediaCommand again), command.ToString());
            Assert.AreEqual(command, again, command.ToString());
            Assert.AreEqual(seconds, again.Seconds);
        }
    }

    [TestMethod]
    public void MediaCommand_DoesNotDependOnTheCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "de-DE", "tr-TR", "ar-SA" })
            {
                CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo(name);

                Assert.IsTrue(MediaCommand.TryParse("playFrom(2.5)", out MediaCommand command), name);
                Assert.AreEqual(2.5, command.Seconds);
                Assert.AreEqual("playFrom(2.5)", command.ToString());
                Assert.IsFalse(MediaCommand.TryParse("playFrom(2,5)", out _));
                Assert.IsFalse(MediaCommand.TryParse("PLAY", out _));
                Assert.IsTrue(MediaCommand.TryParse("togglePause", out _));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
