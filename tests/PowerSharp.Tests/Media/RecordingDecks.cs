// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media;

/// <summary>A slide with a narration sound, a presenter video and an inserted sound, the first two marked with p15:isNarration.</summary>
internal static class RecordingDecks
{
    private const string Marker = "<p:ext uri=\"{42D2F446-02D8-4167-A562-619A0277C38B}\"><p15:isNarration xmlns:p15=\"http://schemas.microsoft.com/office/powerpoint/2012/main\" val=\"1\"/></p:ext>";

    public static byte[] Deck()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(2), Length.FromInches(1));
        presentation.Slides[0].Shapes.Shapes.AddAudio(new byte[] { 1 }, bounds, "audio/mp4").Name = "Narration";
        presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 2 }, bounds, "video/mp4").Name = "Presenter";
        presentation.Slides[0].Shapes.Shapes.AddAudio(new byte[] { 3 }, bounds, "audio/mp4").Name = "Music";
        return ObjectDecks.Edit(ObjectDecks.Save(presentation), static slide => Mark(slide, 2));
    }

    // Puts the marker into the application extension list of the first count pictures.
    private static string Mark(string slide, int count)
    {
        int from = 0;
        for (int i = 0; i < count; i++)
        {
            int at = slide.IndexOf("</p:extLst></p:nvPr>", from, StringComparison.Ordinal);
            slide = slide.Insert(at, Marker);
            from = at + Marker.Length + 1;
        }

        return slide;
    }
}
