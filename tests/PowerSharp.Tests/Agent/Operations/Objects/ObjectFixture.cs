// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectKit;

namespace PowerSharp.Tests.Agent.Operations.Objects;

internal static class ObjectKit
{
    internal static OperationTestKit Kit { get; } = new(new OperationEngine(OperationRegistry.Core));
}

/// <summary>A deck with a second slide and two sections, and the checks every object operation passes: dry run, one undo step, and rollback.</summary>
internal sealed class ObjectFixture
{
    internal const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    public ObjectFixture()
    {
        Deck = new ShapeDeck();
        Presentation = Deck.Presentation;
        Other = Presentation.Slides.Add(Deck.Layout);
        First = Presentation.Sections.Add("First", Deck.Slide);
        Second = Presentation.Sections.Add("Second", Other);

        // Made on first use, so make them before a batch is compared with the state before it.
        _ = Presentation.Images.Count + Presentation.Media.Count;
        _ = Presentation.Blobs;
        _ = Presentation.Images.Add(Convert.FromBase64String(Png));
        _ = OleEmbeddingFactory.Icon(Presentation, "object", null, default);
    }

    public ShapeDeck Deck { get; }

    public Presentation Presentation { get; }

    public Slide Slide => Deck.Slide;

    public Slide Other { get; }

    public Section First { get; }

    public Section Second { get; }

    public string Parent => ElementRef.Of(Slide).ToString();

    public static MediaSourceSpecJson Picture => new() { DataUri = "data:image/png;base64," + Png };

    public static MediaSourceSpecJson TextSource(string text)
    {
        return new MediaSourceSpecJson { DataUri = "data:application/octet-stream;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) };
    }

    public static string SectionRef(int number)
    {
        return "section:" + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public static BoundsJson Box(long x, long y, long width, long height)
    {
        return BoundsJson.Create(LengthJson.FromEmu(x), LengthJson.FromEmu(y), LengthJson.FromEmu(width), LengthJson.FromEmu(height));
    }

    public string State()
    {
        return string.Join(";", Slide.Shapes.Shapes.Select(static shape => shape.Name + " " + shape.Transform + " " + Describe(shape)));
    }

    /// <summary>Dry run equal to the real run, one undo step, and a rejected batch without a trace.</summary>
    public static void DryRunUndoAndRollback(Func<ObjectFixture, DeckOperation> operation)
    {
        var dry = new ObjectFixture();
        var real = new ObjectFixture();
        _ = operation(dry);
        _ = Kit.DryRunEqualsRealRun(dry.Presentation, real.Presentation, ApplyOptions.Default, operation(real));

        var fixture = new ObjectFixture();
        DeckOperation made = operation(fixture);
        string before = fixture.State();
        _ = Kit.Apply(fixture.Presentation, made).Applied();
        Assert.AreNotEqual(before, fixture.State());
        Assert.IsNotNull(fixture.Presentation.History!.Undo());
        Assert.AreEqual(before, fixture.State());

        var rejected = new ObjectFixture();
        DeckOperation last = operation(rejected);
        _ = Kit.RollsBack(rejected.Presentation, last, new SetRotationOperation { Target = "slide:999/shape:1", Degrees = 1 });
    }

    public OpError SingleError(DeckOperation operation)
    {
        ApplyResult result = Kit.RollsBack(Presentation, operation).Result;
        Assert.AreEqual(1, result.Errors.Count, string.Join("; ", result.Errors));
        Assert.IsFalse(string.IsNullOrEmpty(result.Errors[0].Hint));
        return result.Errors[0];
    }

    public T Single<T>()
        where T : Shape
    {
        return Slide.Shapes.Shapes.OfType<T>().Single();
    }

    private static string Describe(Shape shape)
    {
        return shape switch
        {
            OleObjectFrame ole => ole.ProgId + " " + ole.ObjectName + " " + ole.DisplayAsIcon + " " + ole.Source.GetType().Name + " " + ole.Preview?.Blip?.GetHashCode(),
            ZoomFrame zoom => zoom.ImageKind + " " + zoom.ReturnToParent + " " + zoom.TransitionDuration + " " + (zoom is SlideZoomFrame slideZoom ? ElementRef.Of(slideZoom.Target).ToString() : string.Empty) + (zoom as SectionZoomFrame)?.Target.Name,
            SummaryZoomFrame summary => string.Join(",", summary.Items.Select(static item => item.Target.Name + " " + item.ReturnToParent)),
            InkShape ink => string.Join(",", ink.Traces.Select(static trace => trace.Brush.Width + " " + trace.Points.Count)),
            _ => string.Empty,
        };
    }
}
