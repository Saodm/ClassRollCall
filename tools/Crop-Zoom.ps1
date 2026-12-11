Add-Type -AssemblyName System.Drawing
$src = $args[0]; $out = $args[1]
$X = [int]$args[2]; $Y = [int]$args[3]; $W = [int]$args[4]; $H = [int]$args[5]
$Scale = [double]$args[6]
$img = [System.Drawing.Image]::FromFile($src)
$crop = New-Object System.Drawing.Bitmap($W, $H)
$g = [System.Drawing.Graphics]::FromImage($crop)
$g.DrawImage($img, (New-Object System.Drawing.Rectangle(0, 0, $W, $H)), (New-Object System.Drawing.Rectangle($X, $Y, $W, $H)), [System.Drawing.GraphicsUnit]::Pixel)
$g.Dispose()
$big = New-Object System.Drawing.Bitmap(([int]($W * $Scale)), ([int]($H * $Scale)))
$g2 = [System.Drawing.Graphics]::FromImage($big)
$g2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g2.DrawImage($crop, 0, 0, $big.Width, $big.Height)
$g2.Dispose()
$big.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$big.Dispose(); $crop.Dispose(); $img.Dispose()
Write-Host "cropped -> $out"
