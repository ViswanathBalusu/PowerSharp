# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the reference deck and renders of the text visual tests in PowerPoint (T11.24.01, spec 11 TR-TXT-016). Run through Invoke-PowerPoint.ps1:
#   & Invoke-PowerPoint.ps1 -ScriptPath New-TextFeatureDeck.ps1 -ArgumentList <output folder>
param($app, $out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$deck = $app.Presentations.Add(0)
$deck.PageSetup.SlideWidth = 960
$deck.PageSetup.SlideHeight = 540
$fonts = $deck.SlideMaster.Theme.ThemeFontScheme
$fonts.MajorFont.Item(1).Name = 'Arial'
$fonts.MinorFont.Item(1).Name = 'Arial'

function Add-Text($slide, $left, $top, $width, $height, $text, $size) {
    $shape = $slide.Shapes.AddTextbox(1, $left, $top, $width, $height)
    $shape.TextFrame.WordWrap = -1
    $shape.TextFrame.AutoSize = 0
    $shape.Height = $height
    $shape.TextFrame.TextRange.Text = $text
    $shape.TextFrame.TextRange.Font.Size = $size
    $shape
}
function Set-Link($range, $address) { $range.ActionSettings.Item(1).Hyperlink.Address = $address }

# 1. Plain text: what the smoothing of glyphs alone costs.
$slide = $deck.Slides.Add(1, 12)
$null = Add-Text $slide 60 60 800 60 'Plain text of the same size as on the other slides' 28
$bold = Add-Text $slide 60 140 800 60 'Bold text beside regular text' 28
$bold.TextFrame.TextRange.Characters(1, 9).Font.Bold = -1
$null = Add-Text $slide 60 220 800 200 "Small text in two lines, 18 points,`rand its second paragraph" 18

# 2. Hyperlinks: alone, inside a run, bold, with a color and an underline of their own.
$slide = $deck.Slides.Add(2, 12)
$shape = Add-Text $slide 60 60 800 60 'A link that fills its paragraph' 28
Set-Link $shape.TextFrame.TextRange 'https://example.com/a'
$shape = Add-Text $slide 60 140 800 60 'Text with a link in the middle' 28
Set-Link $shape.TextFrame.TextRange.Characters(13, 4) 'https://example.com/b'
$shape = Add-Text $slide 60 220 800 60 'Bold link, red link' 28
$shape.TextFrame.TextRange.Characters(1, 4).Font.Bold = -1
$shape.TextFrame.TextRange.Characters(12, 8).Font.Color.RGB = 255
Set-Link $shape.TextFrame.TextRange.Characters(1, 9) 'https://example.com/c'
Set-Link $shape.TextFrame.TextRange.Characters(12, 8) 'https://example.com/d'

# 3. Highlight: over a word, over two sizes, over a line break.
$slide = $deck.Slides.Add(3, 12)
$shape = Add-Text $slide 60 60 800 60 'One word is highlighted here' 28
$shape.TextFrame2.TextRange.Characters(5, 4).Font.Highlight.RGB = 65535
$shape = Add-Text $slide 60 140 800 80 'Small and large together' 20
$shape.TextFrame2.TextRange.Characters(1, 15).Font.Highlight.RGB = 65280
$shape.TextFrame.TextRange.Characters(11, 5).Font.Size = 40
$shape = Add-Text $slide 60 260 260 160 'This highlighted text is long enough to need three lines' 24
$shape.TextFrame2.TextRange.Font.Highlight.RGB = 16776960

# 4. Empty paragraphs of a list: no bullet, and a line of the size of the paragraph.
$slide = $deck.Slides.Add(4, 12)
$shape = Add-Text $slide 60 60 400 400 "First`r`rThird`r`rFifth" 24
$shape.TextFrame.TextRange.ParagraphFormat.Bullet.Visible = -1
$shape.TextFrame.TextRange.ParagraphFormat.Bullet.Character = 8226
$shape.TextFrame.TextRange.Paragraphs(4).Font.Size = 48
$shape = Add-Text $slide 500 60 400 400 "One`r`rTwo`rThree" 24
$shape.TextFrame.TextRange.ParagraphFormat.Bullet.Visible = -1
$shape.TextFrame.TextRange.ParagraphFormat.Bullet.Type = 2
$shape.TextFrame.TextRange.ParagraphFormat.Bullet.Style = 3

# 5. Fields: the slide number in text and as a footer, a footer text and a date that does not change.
$slide = $deck.Slides.Add(5, 12)
$shape = Add-Text $slide 60 60 800 60 'This is slide ' 28
$null = $shape.TextFrame.TextRange.Characters(14, 1).InsertSlideNumber()
$slide.HeadersFooters.SlideNumber.Visible = -1
$slide.HeadersFooters.Footer.Visible = -1
$slide.HeadersFooters.Footer.Text = 'Footer text'
$slide.HeadersFooters.DateAndTime.Visible = -1
$slide.HeadersFooters.DateAndTime.UseFormat = 0
$slide.HeadersFooters.DateAndTime.Text = '1 March 2026'

# 6. Gradient and pattern fills over text of several runs and lines.
$slide = $deck.Slides.Add(6, 12)
$shape = Add-Text $slide 60 40 800 90 'Gradient across runs' 60
$shape.TextFrame2.TextRange.Font.Bold = -1
$shape.TextFrame.TextRange.Characters(10, 6).Font.Italic = -1
$fill = $shape.TextFrame2.TextRange.Font.Fill
$fill.TwoColorGradient(2, 1)
$fill.ForeColor.RGB = 255
$fill.BackColor.RGB = 16711680
$shape = Add-Text $slide 60 160 420 180 'Two lines of a gradient' 60
$shape.TextFrame2.TextRange.Font.Bold = -1
$fill = $shape.TextFrame2.TextRange.Font.Fill
$fill.TwoColorGradient(1, 1)
$fill.ForeColor.RGB = 32768
$fill.BackColor.RGB = 65535
$shape = Add-Text $slide 60 380 800 90 'Pattern' 66
$shape.TextFrame2.TextRange.Font.Bold = -1
$fill = $shape.TextFrame2.TextRange.Font.Fill
$fill.Patterned(22)
$fill.ForeColor.RGB = 8388608
$fill.BackColor.RGB = 13434879

# 7. Placeholders without text: neither the prompt of the layout nor that of the master shows.
$slide = $deck.Slides.Add(7, 4)
$slide.Shapes.Item(1).TextFrame.TextRange.Text = 'The other placeholders are empty'

$deck.RemovePersonalInformation = -1
$deck.SaveAs("$out\text-visual-features.pptx", 24)
$renders = "$out\text-visual-features-renders"
New-Item -ItemType Directory -Force $renders | Out-Null
foreach ($slide in $deck.Slides) { $slide.Export(("{0}\slide{1}.png" -f $renders, $slide.SlideIndex), 'PNG', 1280, 720) }
$deck.Close()
Remove-Item "$out\text-visual-features-renders.zip" -ErrorAction SilentlyContinue
[IO.Compression.ZipFile]::CreateFromDirectory($renders, "$out\text-visual-features-renders.zip")
"made"
