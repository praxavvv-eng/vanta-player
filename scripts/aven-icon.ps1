Add-Type -AssemblyName System.Drawing
$root = Join-Path $PSScriptRoot '../assets'
$sizes=16,20,24,32,40,48,64,128,256,512
foreach($size in $sizes){
 $bitmap=[Drawing.Bitmap]::new($size,$size)
 $g=[Drawing.Graphics]::FromImage($bitmap)
 $g.SmoothingMode='AntiAlias'
 $g.ScaleTransform(($size/24.0),($size/24.0))
 foreach($piece in @(@{ink='#F4F5F7';points=1,21,10,3,15,3,6,21},@{ink='#AEB4BE';points=10,21,13,15,16,15,14.5,12,17,7,24,21})){
 $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($piece.ink))
 $pts=for($i=0;$i -lt $piece.points.Length;$i+=2){[Drawing.PointF]::new($piece.points[$i],$piece.points[$i+1])}
 $g.FillPolygon($brush,[Drawing.PointF[]]$pts)
 $brush.Dispose()
 }
 $bitmap.Save((Join-Path $root "aven-$size.png"),[Drawing.Imaging.ImageFormat]::Png)
 $g.Dispose()
 $bitmap.Dispose()
}
$writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $root 'aven.ico')))
$icons=$sizes | Where-Object {$_ -le 256}
$writer.Write([int16]0)
$writer.Write([int16]1)
$writer.Write([int16]$icons.Count)
$offset=6+16*$icons.Count
foreach($size in $icons){
 $writer.Write([byte]($size%256))
 $writer.Write([byte]($size%256))
 $writer.Write([int16]0)
 $writer.Write([int16]1)
 $writer.Write([int16]32)
 $bytes=[IO.File]::ReadAllBytes((Join-Path $root "aven-$size.png"))
 $writer.Write([int]$bytes.Length)
 $writer.Write([int]$offset)
 $offset+=$bytes.Length
}
foreach($size in $icons){$writer.Write([IO.File]::ReadAllBytes((Join-Path $root "aven-$size.png")))}
$writer.Dispose()
