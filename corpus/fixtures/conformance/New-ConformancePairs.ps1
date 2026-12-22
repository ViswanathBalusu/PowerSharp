# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Saves each deck twice with PowerPoint, from the same open presentation: Transitional (format 24) and Strict (format 38) (T21.06.04, FR-PPTX-180).
# Run through a script that passes a PowerPoint Application and an output folder: & New-ConformancePairs.ps1 $app $out
# The decks stay out of git (FR-TST-040); add them to the corpus with the manual tags conformance-pair:<deck> and conformance-form:<transitional|strict>.
# PowerPoint has no format for the first edition of ECMA-376: the test makes that form from the Transitional file.
param($app, $out)

function Save-Pair($p, $name) {
    $p.RemovePersonalInformation = -1
    $p.SaveAs("$out\conformance-$name-transitional.pptx", 24)
    $p.RemovePersonalInformation = -1
    $p.SaveAs("$out\conformance-$name-strict.pptx", 38)
    $p.Close()
}

# Text: a title and a body with levels, spacing in percent and points, bullets, tabs, run formatting and a hyperlink; notes; a table.
$p = $app.Presentations.Add(0)
$s = $p.Slides.Add(1, 2)
$s.Shapes.Item(1).TextFrame.TextRange.Text = 'Conformance classes'
$t = $s.Shapes.Item(2).TextFrame.TextRange
$t.Text = "First level`rSecond level`rNumbered`rRight"
$t.Paragraphs(2).IndentLevel = 2
$t.Paragraphs(2).ParagraphFormat.SpaceWithin = 1.25
$t.Paragraphs(3).ParagraphFormat.Bullet.Type = 2
$t.Paragraphs(3).ParagraphFormat.Bullet.RelativeSize = 0.8
$t.Paragraphs(4).ParagraphFormat.Alignment = 3
$t.Paragraphs(4).ParagraphFormat.LineRuleBefore = 0
$t.Paragraphs(4).ParagraphFormat.SpaceBefore = 18
$t.Paragraphs(1).Font.Bold = -1
$t.Paragraphs(1).Font.Size = 30
$t.Paragraphs(1).Characters(1, 5).Font.Color.RGB = 0x3366CC
$t.Paragraphs(1).Characters(1, 5).ActionSettings.Item(1).Hyperlink.Address = 'https://example.com/'
$s.NotesPage.Shapes.Placeholders.Item(2).TextFrame.TextRange.Text = 'Notes of the first slide'
$s = $p.Slides.Add(2, 12)
$table = $s.Shapes.AddTable(3, 3, 72, 72, 480, 160).Table
$table.Cell(1, 1).Merge($table.Cell(1, 2))
$table.Cell(1, 1).Shape.TextFrame.TextRange.Text = 'Merged'
$table.Cell(2, 3).Shape.Fill.ForeColor.RGB = 0x00CCFF
Save-Pair $p 'text'

# Drawing: rotation, flips, adjustments, gradient, transparency, dashes, shadow, glow, reflection, bevel, a freeform, a group, a glued connector, WordArt, a transition,
# a custom show, a section and an animation.
$p = $app.Presentations.Add(0)
$s = $p.Slides.Add(1, 12)
$a = $s.Shapes.AddShape(5, 60, 60, 160, 90)
$a.Rotation = 30
$a.Adjustments.Item(1) = 0.3
$a.Fill.TwoColorGradient(1, 1)
$a.Fill.GradientStops.Item(1).Transparency = 0.25
$a.Line.DashStyle = 4
$a.Line.Weight = 2.25
$a.Shadow.Type = 21
$b = $s.Shapes.AddShape(33, 320, 60, 160, 90)
$b.Flip(0)
$b.Fill.ForeColor.ObjectThemeColor = 6
$b.Fill.ForeColor.Brightness = 0.4
$b.Fill.Transparency = 0.5
$b.Glow.Radius = 8
$b.Reflection.Type = 3
$b.ThreeD.BevelTopType = 3
$c = $s.Shapes.AddConnector(2, 0, 0, 10, 10)
$c.ConnectorFormat.BeginConnect($a, 4)
$c.ConnectorFormat.EndConnect($b, 2)
$c.Line.EndArrowheadStyle = 2
$f = $s.Shapes.BuildFreeform(0, 100, 300)
$f.AddNodes(0, 0, 200, 260)
$f.AddNodes(1, 0, 220, 300, 260, 340, 180, 380)
$f.AddNodes(0, 0, 100, 300)
[void]$f.ConvertToShape()
$g1 = $s.Shapes.AddShape(9, 400, 260, 80, 80)
$g2 = $s.Shapes.AddTextbox(1, 500, 260, 120, 40)
$g2.TextFrame.TextRange.Text = 'In a group'
[void]$s.Shapes.Range(@($g1.Name, $g2.Name)).Group()
$w = $s.Shapes.AddTextEffect(0, 'WordArt', 'Arial', 40, 0, 0, 400, 420)
$w.TextFrame2.TextRange.Font.Fill.ForeColor.ObjectThemeColor = 5
$s.SlideShowTransition.EntryEffect = 1793
$s.SlideShowTransition.AdvanceOnTime = -1
$s.SlideShowTransition.AdvanceTime = 3.5
[void]$s.TimeLine.MainSequence.AddEffect($a, 10)
$s2 = $p.Slides.Add(2, 1)
$s2.Shapes.Item(1).TextFrame.TextRange.Text = 'Second'
$s2.FollowMasterBackground = 0
$s2.Background.Fill.ForeColor.RGB = 0xF0E0D0
[void]$p.SlideShowSettings.NamedSlideShows.Add('Reverse', @($s2.SlideID, $s.SlideID))
[void]$p.SectionProperties.AddBeforeSlide(1, 'All')
Save-Pair $p 'drawing'

# Guides: where PowerPoint puts guides at known positions (TR-DOM-012); the master has its default guides.
$p = $app.Presentations.Add(0)
$s = $p.Slides.Add(1, 12)
[void]$p.Guides.Add(1, 100)
[void]$p.Guides.Add(2, 123.5)
[void]$p.Guides.Add(2, 300.25)
foreach ($i in 1..$p.Guides.Count) { "guide $i orientation $($p.Guides.Item($i).Orientation) at $($p.Guides.Item($i).Position) pt" }
Save-Pair $p 'guides'
