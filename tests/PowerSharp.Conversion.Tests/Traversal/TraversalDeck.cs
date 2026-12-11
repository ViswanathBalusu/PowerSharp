// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Shapes;

namespace PowerSharp.Conversion.Tests.Traversal;

/// <summary>
/// Builds decks for the traversal tests. The document model has no public way yet to add a slide, a master, a layout, a notes slide
/// or a shape (the typed <c>Add…</c> operations arrive with E07 and E09), and this project is not granted access to the internals of
/// <c>PowerSharp</c>. The builder therefore reaches the same internal members that the format readers use, by reflection. When the
/// public operations exist, only this file changes.
/// </summary>
internal static class TraversalDeck
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static Presentation NewPresentation()
    {
        return Presentation.Create();
    }

    internal static Slide AddSlide(Presentation presentation, bool hidden = false)
    {
        Slide slide = Construct<Slide>(presentation);
        AssignNewId(presentation, slide);
        Attach(presentation.Slides, slide);
        slide.Hidden = hidden;
        return slide;
    }

    internal static SlideMaster AddMaster(Presentation presentation, int layoutCount, string name)
    {
        SlideMaster master = Construct<SlideMaster>(presentation);
        master.Name = name;
        AssignNewId(presentation, master);
        for (int i = 0; i < layoutCount; i++)
        {
            SlideLayout layout = Construct<SlideLayout>(presentation);
            layout.Name = name + "/layout" + i;
            AssignNewId(presentation, layout);
            Attach(master.Layouts, layout);
        }

        Attach(presentation.Masters, master);
        return master;
    }

    /// <summary>Creates a notes slide that is not linked to a slide; the tests hand it to the traversal through its sources.</summary>
    internal static NotesSlide NewNotesSlide(Presentation presentation, string name)
    {
        NotesSlide notes = Construct<NotesSlide>(presentation);
        notes.Name = name;
        return notes;
    }

    internal static AutoShape AddShape(SlideBase page, string name)
    {
        return AddShape(page.Shapes.Shapes, name);
    }

    internal static AutoShape AddShape(ShapeCollection into, string name)
    {
        AutoShape shape = Construct<AutoShape>();
        shape.Name = name;
        into.Add(shape);
        return shape;
    }

    internal static GroupShape AddGroup(SlideBase page, string name)
    {
        return AddGroup(page.Shapes.Shapes, name);
    }

    internal static GroupShape AddGroup(ShapeCollection into, string name)
    {
        GroupShape group = Construct<GroupShape>();
        group.Name = name;
        into.Add(group);
        return group;
    }

    private static T Construct<T>(params object[] arguments)
        where T : class
    {
        return (T)Activator.CreateInstance(typeof(T), Any, binder: null, arguments, culture: null)!;
    }

    private static void AssignNewId(Presentation presentation, SlideBase page)
    {
        object ids = typeof(Presentation).GetProperty("PageIds", Any)!.GetValue(presentation)!;
        _ = ids.GetType().GetMethod("AssignNewId", Any)!.Invoke(ids, [page]);
    }

    private static void Attach(object collection, object item)
    {
        _ = collection.GetType().GetMethod("AttachLast", Any)!.Invoke(collection, [item]);
    }
}
