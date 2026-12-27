param([int]$Size=450)
Add-Type -AssemblyName System.Drawing
$dir=Join-Path $PSScriptRoot '../../workbench/out'
$labels=@('UNARMED','DC-17    /    PISTOL','DUAL DC-17    /    REX','DC-15A    /    RIFLE','DC-15A    /    ADS','Z-6    /    HEAVY HIP','RPS-6    /    LAUNCHER','BACTA    /    THROW','PLASMA CUTTER','INJECTOR    /    USE','DC-15A    /    JUMP','DC-15A    /    RELOAD','DATAPAD','DC-17    /    RECOIL','Z-6    /    SUPPORT','RPS-6    /    ADS')
$gap=[int]($Size/80)
$cell=$Size+$gap
$row=$cell+[int]($Size*.094)
$bmp=New-Object System.Drawing.Bitmap (4*$cell+$gap),(4*$row+$gap)
$g=[System.Drawing.Graphics]::FromImage($bmp)
$g.Clear([System.Drawing.Color]::FromArgb(11,21,32))
$g.InterpolationMode='HighQualityBicubic'
$g.TextRenderingHint='AntiAliasGridFit'
$font=New-Object System.Drawing.Font 'Segoe UI',($Size*.026),([System.Drawing.FontStyle]::Bold)
$i=0
foreach($file in Get-ChildItem (Join-Path $dir clone_combat) -Filter "*.png" | Sort-Object Name){
 $x=($i%4)*$cell+$gap
 $y=[Math]::Floor($i/4)*$row+$gap
 $im=[System.Drawing.Image]::FromFile($file.FullName)
 $g.DrawImage($im,[System.Drawing.Rectangle]::new($x,$y,$Size,$Size))
 $im.Dispose()
 $g.DrawString(('{0:00}' -f ($i+1)),$font,[System.Drawing.Brushes]::DeepSkyBlue,$x+($Size*.02),$y+$Size*1.019)
 $g.DrawString($labels[$i],$font,[System.Drawing.Brushes]::White,$x+($Size*.104),$y+$Size*1.019)
 $i++
}
if($i -ne 16){throw "Missing views: $i"}
$file=if($Size -eq 1200){'clone_weapon_animgraph_proof.png'}else{'cccontact.png'}
$bmp.Save((Join-Path $dir $file),[System.Drawing.Imaging.ImageFormat]::Png)
$font.Dispose()
$g.Dispose()
$bmp.Dispose()
