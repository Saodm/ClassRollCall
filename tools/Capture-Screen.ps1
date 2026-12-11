Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$out = $args[0]
$shot = New-Object System.Drawing.Bitmap([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width, [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Height)
$g = [System.Drawing.Graphics]::FromImage($shot)
$g.CopyFromScreen(0, 0, 0, 0, $shot.Size)
$g.Dispose()
$shot.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$shot.Dispose()
Write-Host "saved $out"
