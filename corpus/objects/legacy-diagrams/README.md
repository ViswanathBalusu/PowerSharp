# Legacy diagrams

Diagrams of Office 2003 and earlier are a `p:graphicFrame` with `com:legacyDrawing@spid` that names a VML group of the drawing part (spec 15 section 4.10).

There is no deck here yet. PowerPoint 16.0 build 20625 cannot make one (`Shapes.AddDiagram` answers "The method or operation is not implemented"), and no other source that the clean-room rules allow has one.

The tests write the markup by hand after ECMA-376 Part 4 (`v:group@editas`, `ST_EditAs`), see `tests/PowerSharp.Tests/Formats/Pptx/Objects/LegacyDiagramMappingTests.cs`.

A deck that a team member made with PowerPoint 2003 or earlier and saved as PPTX is welcome: it confirms the recognition rule and the VML that the converter reads.
