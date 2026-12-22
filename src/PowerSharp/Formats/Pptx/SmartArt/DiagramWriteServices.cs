// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Gives the writers of the diagram parts the services of the shape writers, which write the formatting, the text and the kept content of the parts.</summary>
internal static class DiagramWriteServices
{
    /// <summary>Creates the services for one part.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="state">What the read of the shapes kept, or <see langword="null"/>.</param>
    /// <returns>The services.</returns>
    public static ShapeWriteServices Create(PptxXmlWriter writer, PreservedXmlEmitter emitter, ShapeReadState? state = null)
    {
        var seams = new ShapeTreeWriteSeams();
        state ??= new ShapeReadState();
        var session = new PageWriteSession(
            writer,
            emitter,
            AlternateContentLayout.Empty.PrepareSave(CommonSlideDataMapper.DefaultCanonical, writer.Scope, writer.PartName),
            ExtensionListHandler.Default,
            PagePartLayout.Empty,
            new ShapeTreeWriter(seams, state));
        return new ShapeWriteServices(session, seams, state);
    }
}
