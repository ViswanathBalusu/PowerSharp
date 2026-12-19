# Makes the PowerPoint-written encryption fixtures of corpus/security (T32.01.09, T32.02.06).
#
# Run it through the PowerPoint wrapper of the reference runner: Invoke-PowerPoint.ps1 -ScriptPath make-encryption-fixtures.ps1 -ArgumentList <outputFolder>.
# It writes <outputFolder>\ooxml-agile\*.pptx and <outputFolder>\ppt-rc4\*.ppt. The decks are small and made on purpose by the PowerSharp team; the
# passwords are made-up test values that corpus/security/*/manifest.json records. Personal information is removed before every save.
#
# What this build of PowerPoint (16.0, build 20625, Office Home & Business 2019 retail) honours, measured with Presentation.SetPasswordEncryptionOptions
# (see the manifests): AES options are refused ("Failed"), the RC4 options are accepted and have no effect on a PPT (always 128 bits with the Enhanced
# provider, document properties in plain text, fDocProps set), and none have any effect on a PPTX (always agile SHA-512/AES-256). So the script does not
# call SetPasswordEncryptionOptions; it saves with Presentation.Password only.
param($app, $out)
$ErrorActionPreference = 'Stop'

function New-FixturePicture($path) {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object System.Drawing.Bitmap 96, 64
    for ($x = 0; $x -lt 96; $x++) { for ($y = 0; $y -lt 64; $y++) {
        $bmp.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, ($x * 2) % 256, ($y * 4) % 256, (($x + $y) * 3) % 256)) } }
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

function Set-DocProp($presentation, $name, $value) {
    $props = $presentation.BuiltInDocumentProperties
    $bf = [System.Reflection.BindingFlags]
    $item = [System.__ComObject].InvokeMember('Item', $bf::GetProperty, $null, $props, @($name))
    [void][System.__ComObject].InvokeMember('Value', $bf::SetProperty, $null, $item, @($value))
}

function New-FixtureDeck($app, $picture) {
    $p = $app.Presentations.Add(0)
    $s1 = $p.Slides.Add(1, 11)   # title only
    $s1.Shapes.Item(1).TextFrame.TextRange.Text = 'PowerSharp encryption fixture'
    $r = $s1.Shapes.AddShape(1, 60, 200, 260, 90)
    $r.TextFrame.TextRange.Text = 'Rectangle with text'
    [void]$s1.Shapes.AddPicture($picture, 0, -1, 400, 200, 192, 128)
    $s2 = $p.Slides.Add(2, 12)   # blank
    $t = $s2.Shapes.AddTextbox(1, 60, 60, 400, 50)
    $t.TextFrame.TextRange.Text = 'Second slide'
    $s2.NotesPage.Shapes.Placeholders.Item(2).TextFrame.TextRange.Text = 'Speaker notes of the fixture'
    Set-DocProp $p 'Title' 'PowerSharp encryption fixture'
    Set-DocProp $p 'Subject' 'Encryption test'
    Set-DocProp $p 'Keywords' 'powersharp, encryption'
    Set-DocProp $p 'Comments' 'Made for the PowerSharp test corpus'
    Set-DocProp $p 'Author' 'PowerSharp team'
    return $p
}

$agile = Join-Path $out 'ooxml-agile'
$rc4 = Join-Path $out 'ppt-rc4'
New-Item -ItemType Directory -Force $agile, $rc4 | Out-Null
$pic = Join-Path $out 'fixture-picture.png'
New-FixturePicture $pic

$auml = [string][char]0xE4; $ouml = [string][char]0xF6; $euro = [string][char]0x20AC
$files = @(
    @((Join-Path $agile 'agile-sha512-aes256-ascii-password.pptx'), 24, 'PowerSharp-Test-Agile-1'),
    @((Join-Path $agile 'agile-sha512-aes256-unicode-password.pptx'), 24, "P${auml}ssw${ouml}rd-${euro}-Agile-2"),
    @((Join-Path $rc4 'rc4-128-ascii-password.ppt'), 1, 'PowerSharp-Test-Rc4-1'),
    @((Join-Path $rc4 'rc4-128-unicode-password.ppt'), 1, "P${auml}ssw${ouml}rd-${euro}-Rc4-2"),
    @((Join-Path $rc4 'plain-twin.ppt'), 1, $null)
)
foreach ($f in $files) {
    $p = New-FixtureDeck $app $pic
    if ($f[2]) { $p.Password = $f[2] }
    $p.RemovePersonalInformation = -1
    $p.SaveAs($f[0], $f[1])
    $p.Close()
    "$([IO.Path]::GetFileName($f[0])): saved"
}
Remove-Item $pic

