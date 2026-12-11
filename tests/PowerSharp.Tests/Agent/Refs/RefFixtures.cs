// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>Small presentations and a text shape for the tests of the ref aliases, canonical refs and text ranges (T38.01.03 to T38.01.05).</summary>
internal static class RefFixtures
{
    private static readonly Guid s_seed = new("6c1f0a3e-2b7d-4e58-9a41-d3e5f7081b26");

    internal static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    internal static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    internal static (SlideMaster Master, SlideLayout Layout) AddMasterAndLayout(Presentation presentation)
    {
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        return (master, layout);
    }

    internal static TextShape AddTextShape(SlideBase page, string? name = null)
    {
        var shape = new TextShape();
        page.Shapes.Shapes.Add(shape);
        if (name is not null)
        {
            shape.Name = name;
        }

        return shape;
    }

    internal static string Id(uint id)
    {
        return id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    internal sealed class TextShape : Shape, ITextBodyOwner
    {
        private TextBody? _textBody;

        public override ShapeKind Kind => ShapeKind.TextBox;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }
}
