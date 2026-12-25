# Saves one small presentation with a password in PowerPoint (T32.17.03, FR-SEC-030).
#
# A script for the PowerPoint wrapper of the reference runner, which gives it a hidden Application object as its first parameter:
#
#   Invoke-PowerPoint.ps1 -ScriptPath save-encrypted-in-powerpoint.ps1 -ArgumentList <output.pptx>, <password>
#
# On a runner whose maintainer configured an escrow certificate (corpus/security/certificate-encryption/manifest.json) PowerPoint adds a certificate key
# encryptor to the file. The password is a made-up test value. The script never changes a certificate store, a registry value or an Office setting; it
# closes what it opened.
param($app, $path, $password)
$ErrorActionPreference = 'Stop'

$presentation = $app.Presentations.Add(0)
try {
    $slide = $presentation.Slides.Add(1, 11)   # title only
    $slide.Shapes.Item(1).TextFrame.TextRange.Text = 'PowerSharp encryption fixture'
    $presentation.Password = $password
    $presentation.RemovePersonalInformation = -1
    $presentation.SaveAs($path, 24)
}
finally {
    $presentation.Close()
}
"$([IO.Path]::GetFileName($path)): saved"
