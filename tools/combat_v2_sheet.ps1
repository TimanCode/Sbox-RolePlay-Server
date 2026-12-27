param([int]$Size=820)
Add-Type -AssemblyName System.Drawing
$dir=Join-Path $PSScriptRoot '../../workbench/out'
$source=Join-Path $dir 'combat_v2_frames'
$labels=@(
    'DC-15A   /   Trigger hand','DC-15S   /   Trigger hand','DC-17   /   Trigger hand','Z-6   /   Rear control',
    'DC-15A   /   Fore-end','DC-15S   /   Fore-end','Z-6   /   Carry handle','DC-15S   /   Carbine',
    'DC-15A   /   Front','DC-15A   /   Profile','DC-15A   /   Sight line','DC-17   /   Aim',
    'DC-15S   /   Front','DC-15S   /   Profile','DC-15S   /   Sight line','Dual DC-17   /   Aim',
    'Walk   /   01','Walk   /   07','Walk   /   13','Bacta bandage   /   Top',
    'Run   /   01','Run   /   08','Run   /   15','Bacta spray   /   Tank',
    'Z-6   /   Lower   0.80 s','Z-6   /   Plant   1.40 s','Z-6   /   Seat cell   2.73 s','Z-6   /   Raise   3.83 s',
    'Bacta bandage   /   Cradle','Bacta spray   /   Grip','Z-6   /   Remove cell   1.90 s','Z-6   /   Return   4.30 s',
    'Idle   /   Right','Bacta injector   /   Grip','DC-15A   /   Right','DC-17   /   Right',
    'Idle   /   Left','Bacta injector   /   Both hands','DC-15A   /   Left','DC-17   /   Left'
)
function Save-CombatSheet([string]$file,[int[]]$ids){
    $step=$Size+[int]($Size*.013)
    $row=$step+[int]($Size*.087)
    $bmp=[System.Drawing.Bitmap]::new(4*$step+($step-$Size),$row*($ids.Count/4)+($step-$Size))
    $g=[System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::FromArgb(11,21,32))
    $g.InterpolationMode='HighQualityBicubic'
    $g.TextRenderingHint='AntiAliasGridFit'
    $font=[System.Drawing.Font]::new('Segoe UI', [float]($Size*.025), [System.Drawing.FontStyle]::Bold)
    for($i=0;$i -lt $ids.Count;$i++){
        $id=$ids[$i]
        $tile=@(Get-ChildItem $source -Filter ('{0:00}_*.png' -f $id))
        if($tile.Count -ne 1){throw "Missing or duplicate tile $id"}
        $x=($i%4)*$step+$step-$Size
        $y=[int]([Math]::Floor($i/4)*$row+$step-$Size)
        $im=[System.Drawing.Image]::FromFile($tile[0].FullName)
        $g.DrawImage($im,[System.Drawing.Rectangle]::new($x,$y,$Size,$Size))
        $im.Dispose()
        $g.DrawString(('{0:00}' -f ($i+1)),$font,[System.Drawing.Brushes]::DeepSkyBlue,$x+($Size*.02),$y+$Size*1.017)
        $g.DrawString($labels[$id-1],$font,[System.Drawing.Brushes]::White,$x+($Size*.10),$y+$Size*1.017)
    }
    $bmp.Save((Join-Path $dir $file),[System.Drawing.Imaging.ImageFormat]::Png)
    $font.Dispose()
    $g.Dispose()
    $bmp.Dispose()
}
Save-CombatSheet 'clone_combat_fixes_v2_proof.png' ((1..19)+@(31,21,22,23,32,20,29,24,30,25,26,27,28))
Save-CombatSheet 'clone_cadet_hands_fix_proof.png' (33..40)
