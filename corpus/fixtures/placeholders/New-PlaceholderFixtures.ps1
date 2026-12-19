# Makes the PowerPoint-saved decks of the placeholder fixture set (T07.02.07, TR-DOM-002) with the object model of PowerPoint.
#
# It is written for the wrapper that runs one script against a hidden PowerPoint of its own:
#   & Invoke-PowerPoint.ps1 -ScriptPath New-PlaceholderFixtures.ps1 -ArgumentList <output folder>
# $app is the PowerPoint Application object and $out the folder that receives the decks. Every deck has
# Presentation.RemovePersonalInformation set before it is saved, so that the files carry no name. The decks that
# New-PatchedFixtures.ps1 patches are saved here too, with the prefix "base-"; they are inputs of that script and
# are not part of the fixture set.
#
# The output of PowerPoint is not byte for byte reproducible (it writes the time of the save), so the committed
# files are the record; this script records how they were made.
param($app, $out)

$ErrorActionPreference = 'Stop'

function Find-Layout($pres, [string]$name) {
    foreach ($l in $pres.SlideMaster.CustomLayouts) { if ($l.Name -eq $name) { return $l } }
    throw "No layout named $name"
}

function Remove-Layouts($pres, [string[]]$keep) {
    # Only layouts that no slide uses can be deleted; the fixtures keep the layouts they need and drop the rest.
    $names = @(foreach ($l in $pres.SlideMaster.CustomLayouts) { $l.Name })
    foreach ($n in $names) {
        if ($keep -notcontains $n) { (Find-Layout $pres $n).Delete() }
    }
}

function Find-Shape($shapes, [string]$name) {
    foreach ($s in $shapes) { if ($s.Name -eq $name) { return $s } }
    throw "No shape named $name"
}

function Set-Text($shape, [string]$text) {
    if ($shape.HasTextFrame) { $shape.TextFrame.TextRange.Text = $text }
}

function Set-HeaderFooter($slide, [bool]$footer, [bool]$date, [bool]$number) {
    $hf = $slide.HeadersFooters
    if ($footer) { $hf.Footer.Visible = -1; $hf.Footer.Text = 'Footer' }
    if ($date) { $hf.DateAndTime.Visible = -1; $hf.DateAndTime.UseFormat = 0; $hf.DateAndTime.Text = 'Fixed date' }
    if ($number) { $hf.SlideNumber.Visible = -1 }
}

function Save-Deck($pres, [string]$name) {
    $pres.RemovePersonalInformation = -1
    $pres.SaveAs((Join-Path $out $name), 24)   # ppSaveAsOpenXMLPresentation
    $pres.Close()
}

# A custom layout with one placeholder of each type that PowerPoint can add to a layout: the whole body class of spec 07 section 6.1.
function Add-AllTypesLayout($pres, [string]$name) {
    $m = $pres.SlideMaster
    $lay = $m.CustomLayouts.Add($m.CustomLayouts.Count + 1)
    $lay.Name = $name
    # ppPlaceholderSubtitle 4, Picture 18, OrgChart 11 (SmartArt, dgm), MediaClip 10, VerticalBody 6, Body 2,
    # Bitmap 9 (clipArt), Chart 8, VerticalObject 17, Table 12, Object 7.
    $top = 120
    foreach ($t in 4, 18, 11, 10, 6, 2, 9, 8, 17, 12, 7) {
        [void]$lay.Shapes.AddPlaceholder($t, 30 + (($top % 5) * 10), $top, 120, 40)
        $top += 30
    }
    return $lay
}

# ---------------------------------------------------------------------------------------------------------------
# ph-index-match: the standard case. Every slide placeholder is the one that PowerPoint made from its layout, so it
# binds by index; every layout placeholder binds to the master by the type class (title and centered title, every
# member of the body class, date, footer, slide number); notes slides bind to the notes master by type.
# ---------------------------------------------------------------------------------------------------------------
$p = $app.Presentations.Add(0)
$m = $p.SlideMaster
[void](Add-AllTypesLayout $p 'All Placeholder Types')

$s1 = $p.Slides.AddSlide(1, (Find-Layout $p 'Title Slide'))
Set-Text $s1.Shapes(1) 'Title slide'
Set-Text $s1.Shapes(2) 'Subtitle'
Set-HeaderFooter $s1 $true $true $true
# A notes page made before the header and footer of the notes master are switched on has only the three standard placeholders.
Set-Text $s1.NotesPage.Shapes.Placeholders(2) 'Notes of slide 1'

$nh = $p.NotesMaster.HeadersFooters
$nh.Header.Visible = -1; $nh.Header.Text = 'Notes header'
$nh.Footer.Visible = -1; $nh.Footer.Text = 'Notes footer'
$nh.DateAndTime.Visible = -1; $nh.DateAndTime.UseFormat = 0; $nh.DateAndTime.Text = 'Fixed date'
$nh.SlideNumber.Visible = -1

$s2 = $p.Slides.AddSlide(2, (Find-Layout $p 'All Placeholder Types'))
Set-Text $s2.Shapes(1) 'Every placeholder type'
Set-HeaderFooter $s2 $true $true $true
Set-Text $s2.NotesPage.Shapes.Placeholders(2) 'Notes of slide 2'

$s3 = $p.Slides.AddSlide(3, (Find-Layout $p 'Comparison'))
Set-Text $s3.Shapes(1) 'Comparison'
Set-Text $s3.NotesPage.Shapes.Placeholders(2) 'Notes of slide 3'

$s4 = $p.Slides.AddSlide(4, (Find-Layout $p 'Picture with Caption'))
Set-Text $s4.Shapes(1) 'Picture with caption'
$s5 = $p.Slides.AddSlide(5, (Find-Layout $p 'Vertical Title and Text'))
Set-Text $s5.Shapes(1) 'Vertical title'
Remove-Layouts $p @('Title Slide', 'Comparison', 'Picture with Caption', 'Vertical Title and Text', 'All Placeholder Types')
Save-Deck $p 'ph-index-match.pptx'

# ---------------------------------------------------------------------------------------------------------------
# ph-orphan: placeholders that PowerPoint itself left without a layout counterpart. When a layout changes under a
# slide, or a layout placeholder is deleted, PowerPoint keeps the slide placeholder that holds content and gives it
# the index 4294967295 (and a transform of its own). A placeholder that PowerPoint re-linked keeps an index.
# ---------------------------------------------------------------------------------------------------------------
$p = $app.Presentations.Add(0)
$m = $p.SlideMaster

# 1: the content placeholder is orphaned when the layout changes to one without it; title and footer stay bound.
$s = $p.Slides.AddSlide(1, (Find-Layout $p 'Title and Content'))
Set-Text $s.Shapes(1) 'Kept title'
Set-Text $s.Shapes(2) 'Orphaned content'
Set-HeaderFooter $s $true $false $false
$s.CustomLayout = (Find-Layout $p 'Title Only')

# 2: every placeholder is orphaned when the layout changes to Blank.
$s = $p.Slides.AddSlide(2, (Find-Layout $p 'Title and Content'))
Set-Text $s.Shapes(1) 'Orphaned title'
Set-Text $s.Shapes(2) 'Orphaned content'
$s.CustomLayout = (Find-Layout $p 'Blank')

# 3: one of two content placeholders of a layout is deleted after the slide was made, and another one is added.
$lay = $m.CustomLayouts.Add($m.CustomLayouts.Count + 1); $lay.Name = 'Deleted and Added'
$a = $lay.Shapes.AddPlaceholder(7, 60, 150, 300, 200); $a.Name = 'Content A'
$b = $lay.Shapes.AddPlaceholder(7, 400, 150, 300, 200); $b.Name = 'Content B'
$s = $p.Slides.AddSlide(3, $lay)
Set-Text $s.Shapes(1) 'Layout placeholder deleted'
Set-Text $s.Shapes(2) 'From the deleted placeholder'
Set-Text $s.Shapes(3) 'From the kept placeholder'
$lay.Shapes('Content A').Delete()
$c = $lay.Shapes.AddPlaceholder(7, 111, 222, 300, 200); $c.Name = 'Content C'

# 4: the footer placeholder of a layout is deleted and added again, which gives it a new index; PowerPoint follows it.
$lay = $m.CustomLayouts.Add($m.CustomLayouts.Count + 1); $lay.Name = 'Footer Added Again'
$s = $p.Slides.AddSlide(4, $lay)
Set-Text $s.Shapes(1) 'Footer placeholder replaced'
Set-HeaderFooter $s $true $true $true
$lay.Shapes('Footer Placeholder 3').Delete()
[void]$lay.Shapes.AddPlaceholder(15, 318, 500, 324, 27)

# 5: the title of a layout is deleted after the slide was made.
$lay = $m.CustomLayouts.Add($m.CustomLayouts.Count + 1); $lay.Name = 'Title Deleted'
$s = $p.Slides.AddSlide(5, $lay)
Set-Text $s.Shapes(1) 'Layout title deleted'
$lay.Shapes('Title 1').Delete()

# 6: the body and content placeholders of a comparison are orphaned together.
$s = $p.Slides.AddSlide(6, (Find-Layout $p 'Comparison'))
Set-Text $s.Shapes(1) 'Comparison title'
Set-Text $s.Shapes(2) 'Left heading'
Set-Text $s.Shapes(3) 'Left content'
Set-Text $s.Shapes(4) 'Right heading'
Set-Text $s.Shapes(5) 'Right content'
$s.CustomLayout = (Find-Layout $p 'Title Only')
Remove-Layouts $p @('Title and Content', 'Title Only', 'Blank', 'Comparison', 'Deleted and Added', 'Footer Added Again', 'Title Deleted')
Save-Deck $p 'ph-orphan.pptx'

# ---------------------------------------------------------------------------------------------------------------
# ph-master-without-body-footer: the slide master has no body and no footer placeholder, so the layout placeholders
# of the body class and the footers have no parent; title, date and slide number keep theirs.
# ---------------------------------------------------------------------------------------------------------------
$p = $app.Presentations.Add(0)
$m = $p.SlideMaster
$s = $p.Slides.AddSlide(1, (Find-Layout $p 'Title and Content'))
Set-Text $s.Shapes(1) 'Master without body and footer'
Set-HeaderFooter $s $true $true $true
Find-Shape $m.Shapes 'Text Placeholder 2' | ForEach-Object { $_.Delete() }
Find-Shape $m.Shapes 'Footer Placeholder 4' | ForEach-Object { $_.Delete() }
Remove-Layouts $p @('Title Slide', 'Title and Content', 'Title Only')
Save-Deck $p 'ph-master-without-body-footer.pptx'

# ---------------------------------------------------------------------------------------------------------------
# ph-notes-master-without-header-footer: the notes master has no header and no footer placeholder, so the notes
# slide placeholders of those types have no parent.
# ---------------------------------------------------------------------------------------------------------------
$p = $app.Presentations.Add(0)
$nh = $p.NotesMaster.HeadersFooters
$nh.Header.Visible = -1; $nh.Header.Text = 'Notes header'
$nh.Footer.Visible = -1; $nh.Footer.Text = 'Notes footer'
$nh.DateAndTime.Visible = -1; $nh.DateAndTime.UseFormat = 0; $nh.DateAndTime.Text = 'Fixed date'
$nh.SlideNumber.Visible = -1
$s = $p.Slides.AddSlide(1, (Find-Layout $p 'Title Only'))
Set-Text $s.Shapes(1) 'Notes master without header and footer'
Set-Text $s.NotesPage.Shapes.Placeholders(2) 'Notes'
foreach ($shape in @($p.NotesMaster.Shapes)) {
    if ($shape.PlaceholderFormat.Type -in 14, 15) { $shape.Delete() }
}
Remove-Layouts $p @('Title Only')
Save-Deck $p 'ph-notes-master-without-header-footer.pptx'

# ---------------------------------------------------------------------------------------------------------------
# The decks that New-PatchedFixtures.ps1 patches (see that script). PowerPoint cannot make these cases.
# ---------------------------------------------------------------------------------------------------------------

# base-fallback: slide placeholders whose index the patch changes to one that the layout does not have.
$p = $app.Presentations.Add(0)
$s = $p.Slides.AddSlide(1, (Find-Layout $p 'Title and Content'))
Set-Text $s.Shapes(1) 'Title'
Set-Text $s.Shapes(2) 'Content'
Set-HeaderFooter $s $true $true $true
$s = $p.Slides.AddSlide(2, (Find-Layout $p 'Title Slide'))
Set-Text $s.Shapes(1) 'Centered title'
Set-Text $s.Shapes(2) 'Subtitle'
$s = $p.Slides.AddSlide(3, (Find-Layout $p 'Title Only'))
Set-Text $s.Shapes(1) 'Title on a layout without one'
$s.CustomLayout = (Find-Layout $p 'Blank')
# A second slide on the content layout: the patch gives its title the type of the title class that the layout does not use.
$s = $p.Slides.AddSlide(4, (Find-Layout $p 'Title and Content'))
Set-Text $s.Shapes(1) 'Title of the other member of the class'
Set-Text $s.Shapes(2) 'Content'
Remove-Layouts $p @('Title Slide', 'Title and Content', 'Title Only', 'Blank')
Save-Deck $p 'base-fallback.pptx'

# base-first-in-z-order: layouts that the patch gives duplicate indexes and a second title.
$p = $app.Presentations.Add(0)
$s = $p.Slides.AddSlide(1, (Find-Layout $p 'Two Content'))
Set-Text $s.Shapes(1) 'Two content'
Set-Text $s.Shapes(2) 'Left'
Set-Text $s.Shapes(3) 'Right'
$s = $p.Slides.AddSlide(2, (Find-Layout $p 'Title Only'))
Set-Text $s.Shapes(1) 'Title found by index'
$s = $p.Slides.AddSlide(3, (Find-Layout $p 'Title Only'))
Set-Text $s.Shapes(1) 'Title found by type'
Remove-Layouts $p @('Two Content', 'Title Only')
Save-Deck $p 'base-first-in-z-order.pptx'

# base-header-slide-image: a layout that the patch gives a header and a slide image placeholder.
$p = $app.Presentations.Add(0)
$s = $p.Slides.AddSlide(1, (Find-Layout $p 'Title Only'))
Set-Text $s.Shapes(1) 'Layout with header and slide image'
Remove-Layouts $p @('Title Only')
Save-Deck $p 'base-header-slide-image.pptx'

# base-cameo: a layout with one content placeholder, which the patch turns into a cameo placeholder.
$p = $app.Presentations.Add(0)
$m = $p.SlideMaster
$lay = $m.CustomLayouts.Add($m.CustomLayouts.Count + 1); $lay.Name = 'Cameo Layout'
$o = $lay.Shapes.AddPlaceholder(7, 60, 150, 300, 200); $o.Name = 'Content Placeholder'
$s = $p.Slides.AddSlide(1, $lay)
Set-Text $s.Shapes(1) 'Cameo placeholder'
Set-Text $s.Shapes(2) 'Content'
$s = $p.Slides.AddSlide(2, $lay)
Set-Text $s.Shapes(1) 'Second slide'
Set-Text $s.Shapes(2) 'Content'
Remove-Layouts $p @('Cameo Layout')
Save-Deck $p 'base-cameo.pptx'
'done'

