param(
    [string[]]$Items,
    [switch]$Apply,
    [string]$Blender = $env:BLENDER_EXE
)
$ErrorActionPreference = 'Stop'
if (!$Blender) {
    $cmd = Get-Command blender.exe -ErrorAction SilentlyContinue
    if ($cmd) { $Blender = $cmd.Source }
    else { $Blender = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Blender\blender.exe" }
}
$arguments = @('--background','--factory-startup','--disable-autoexec','--python-exit-code','1',
    '--python', "$PSScriptRoot/render.py", '--')
if ($Apply) { $arguments += '--apply' }
& $Blender @arguments @Items
if ($LASTEXITCODE) { throw "Blender failed ($LASTEXITCODE)" }
