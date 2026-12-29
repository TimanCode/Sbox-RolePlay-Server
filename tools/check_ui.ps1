$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/..").Path
$cli = Join-Path $env:FACEPUNCH_ENGINE 'bin/managed/sbox-cli.exe'
$editor = & $cli --call editor_status | ConvertFrom-Json
if ($editor.Paths.ProjectRoot.TrimEnd('\') -ne $root -or !$editor.LastCompileSucceeded -or $editor.IsCompiling) {
    throw 'Open this project in s&box and wait for a successful compile.'
}

$code = Join-Path $root 'Code'
$paths = Get-ChildItem $code -Recurse -Filter '*.razor.scss' | ForEach-Object {
    '"' + $_.FullName.Substring($code.Length).Replace('\', '/') + '"'
}
if (!$paths) { throw 'No panel styles found.' }
$palette = Get-Content "$code/UI/Palette.scss" -Raw
$styles = Get-ChildItem $code -Recurse -Filter '*.scss'
foreach ($file in $styles) {
    foreach ($token in [regex]::Matches([IO.File]::ReadAllText($file.FullName), '\$rp-[\w-]+').Value) {
        if (!$palette.Contains($token + ':')) { throw "$file uses undefined $token" }
    }
}

# Parse each panel with the game's own stylesheet loader.
$body = 'var paths = new[] {' + ($paths -join ',') + '}; return paths.Select(p => { var s = Sandbox.UI.StyleSheet.FromFile(p); return new { path = p, rules = s.Nodes.Count, palette = s.IncludedFiles.Any(x => x.EndsWith("/ui/palette.scss", StringComparison.OrdinalIgnoreCase)), font = s.ReplaceVariables("$rp-font") }; }).ToArray();'
$json = (@{code=$body} | ConvertTo-Json -Compress).Replace('\"','\u0022').Replace(' ','\u0020').Replace('"','\"')
$result = & $cli --call run_csharp $json | ConvertFrom-Json
$result | Format-Table -AutoSize
if ($result.Count -ne $paths.Count -or ($result | Where-Object { !$_.palette -or !$_.rules -or $_.font -eq '$rp-font' })) {
    throw 'A panel failed to load the shared theme.'
}
