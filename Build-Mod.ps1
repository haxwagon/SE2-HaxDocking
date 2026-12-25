#requires -Version 7.0
[CmdletBinding()]
param([string]$SdkRoot, [switch]$FullSdk)
$ErrorActionPreference = 'Stop'
if (!$SdkRoot) {
    $game = (& "$PSScriptRoot/Plugin/tools/find-game.ps1" -First | Select-Object -First 1) -split '\|'
    if ($game[0] -eq 'Steam') {
        $common = Split-Path (Split-Path $game[1])
        $SdkRoot = Join-Path $common 'Space Engineers 2 - Mod SDK'
    }
}
if (!$SdkRoot -or !(Test-Path "$SdkRoot/Editor/VRage.ContentPipeline.Builder.dll")) {
    throw 'Supply -SdkRoot pointing to the installed Space Engineers 2 - Mod SDK folder.'
}
$SdkRoot = (Resolve-Path $SdkRoot).Path
$editor = Join-Path $SdkRoot 'Editor'
$source = Get-Item "$PSScriptRoot/Mod/*/*.vrgproj"
$name = $source.BaseName
$build = Join-Path $PSScriptRoot ('bin/build-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$package = Join-Path $build $name
$project = Join-Path $package "$name.vrgproj"
$tool = "$PSScriptRoot/bin/tool"
$reference = "$SdkRoot/GameData"

dotnet build "$PSScriptRoot/tools/ContentBuilder/ContentBuilder.csproj" "-p:EditorDir=$editor" -o $tool --nologo -v:q -p:NuGetAudit=false
if ($LASTEXITCODE) { throw 'Failed to build the local SDK host.' }
New-Item -ItemType Directory -Path $package | Out-Null
foreach ($entry in @($source.Name, 'Assets.meta', 'Assets')) {
    Copy-Item -LiteralPath (Join-Path $source.DirectoryName $entry) -Destination $package -Recurse
}
# Local -projectPaths builds load at startup. English strings must be present
# before TextManager initializes. Keep the editable World project usable for
# late-mounted mods, which cannot push another Core definition set.
$localeMeta = Join-Path $package "Assets/HaxDocking_Locale.def.meta"
$locale = Get-Content -LiteralPath $localeMeta -Raw | ConvertFrom-Json -AsHashtable
$locale.'$Value'.InternalItems = @($locale.'$Value'.InternalItems | Where-Object { !$_.DefinitionSetName }) + @(
    [ordered]@{ '$Type'='VRage:Keen.VRage.ContentPipeline.Definitions.DefinitionSetItem'; DefinitionSetName='Core' }
)
$locale | ConvertTo-Json -Depth 64 | Set-Content -LiteralPath $localeMeta -Encoding utf8NoBOM
$startupProject = Get-Content -LiteralPath $project -Raw | ConvertFrom-Json -AsHashtable
$startupProject.'$Value'.DefinitionSetNames = @('World','Core')
$startupProject | ConvertTo-Json -Depth 64 | Set-Content -LiteralPath $project -Encoding utf8NoBOM
if (!$FullSdk) {
    # A clean copy of the SDK templates and materials needed for inheritance avoids
    # re-indexing the entire game. These inputs stay outside the mod's package.
    $reference = Join-Path $build 'References'
    function Copy-SdkInput([string]$RelativePath) {
        $file = Join-Path $reference $RelativePath
        if (Test-Path -LiteralPath $file) { return }
        $null = New-Item -ItemType Directory -Path (Split-Path $file) -Force
        Copy-Item -LiteralPath "$SdkRoot/GameData/$RelativePath" -Destination $file
    }
    foreach ($base in 'Engine','Vanilla') {
        Copy-SdkInput "$base/$base.vrgproj"
        Copy-SdkInput "$base/Assets.meta"
        $null = New-Item -ItemType Directory "$reference/$base/Assets"
    }
    foreach ($file in Get-Content "$PSScriptRoot/tools/sdk-inputs.txt") {
        Copy-SdkInput $file
        Copy-SdkInput "$file.meta"
        $parent = Split-Path $file
        while ($parent -and (Split-Path $parent -Leaf) -ne 'Assets') {
            if (Test-Path "$SdkRoot/GameData/$parent.meta") { Copy-SdkInput "$parent.meta" }
            $parent = Split-Path $parent
        }
        $compiled = $file -replace '/Assets/','/Content/' -replace '\.partialdef$','.def'
        if (Test-Path "$SdkRoot/GameData/$compiled") { Copy-SdkInput $compiled }
    }
}
$opts = @('--project',$project,'--globalProjectDirs',$reference,'--globalAssemblyDirs',$editor,'--verbose')
function Invoke-Pipeline([string]$Stage, [string[]]$Extra) {
    $log = "$build/$Stage.log"
    Write-Host "Running SDK $Stage for $name. Log at $log"
    & dotnet "$tool/ContentBuilder.dll" $editor @opts @Extra *> $log
    if ($LASTEXITCODE -or (Select-String -Path $log -Pattern '(?:fail|crit|error): ' -Quiet)) {
        throw "SDK $Stage failed. See $log"
    }
}
$pathBefore = $env:PATH
try {
    $env:PATH = "$editor\runtimes\win-x64\native;$editor;$env:PATH"
    Invoke-Pipeline 'build'
    Invoke-Pipeline 'cache' @('--generateCaches','--metadata')
} finally {
    $env:PATH = $pathBefore
}
function Assert-Output([string]$File) {
    $path = Join-Path "$package/Content" $File
    if (!(Test-Path -LiteralPath $path -PathType Leaf) -or !(Get-Item -LiteralPath $path).Length) {
        throw "Missing SDK output $path. See $build/build.log"
    }
}
$blocks = @(Get-ChildItem "$package/Assets" -Directory)
$motionCount = 0
foreach ($block in $blocks) {
    $key = $block.Name
    if ($key -match '^(Rotor|Transfer)') { continue }
    Assert-Output "$key/Geometry/$key.vrm"
    if ($key -eq 'SmallDock') {
        foreach ($part in 'Block','Binding','Model','Server','Client','ServerComposition','ClientComposition','Placement','Breakable'){
            Assert-Output "SmallDock/SmallDock_$part.def"
        }
        foreach ($part in 'Housing','SmallDockFractured','Stage1','Stage2','Stage3','Stage4','Stage5','Stage6','Stage7','Stage8','Stage9','SmallLamp','CompactLamp','WalkLamp','SmallLampBase','CompactLampBase','WalkLampBase'){
            Assert-Output "SmallDock/Geometry/$part.vrm"
        }
        $motionCount+=9
        continue
    }
    if ($key -match '^(Compact|Walkthrough)Arm(Head)?$') {
        foreach ($part in 'Block','Binding','Model','Server','Client','ServerComposition','ClientComposition','Kind','Breakable'){
            Assert-Output "$key/${key}_$part.def"
        }
        Assert-Output "$key/Geometry/${key}Fractured.vrm"
        if ($key.EndsWith('Head')) {
            $last = if ($key -eq 'WalkthroughArmHead') { 7 } else { 3 }
            foreach ($n in 0..$last) { Assert-Output "$key/Geometry/Iris$n.vrm" }
        }
        if (!$key.EndsWith('Head')) {
            Assert-Output "$key/${key}_Piston.def"
            Assert-Output "$key/${key}_Collider.def"
            $count = 4
            foreach ($n in 1..$count) {
                Assert-Output "$key/Geometry/${key}S$n.vrm"
                Assert-Output "$key/${key}S${n}_Part.def"
            }
        }
        continue
    }
    $motion = @(Get-ChildItem "$package/Assets/$key/Geometry/Motion" -Filter '*.model')
    $expected = if ($key.EndsWith('Telescoping')) { 11 } elseif ($key.StartsWith('Compact')) { 22 } else { 50 }
    if ($motion.Count -ne $expected) { throw "Incomplete $key animation models" }
    foreach ($part in $motion) {
        Assert-Output "$key/Geometry/Motion/$($part.BaseName).vrm"
        $motionCount++
    }
    foreach ($part in 'Block','Binding','Model','Server','Client','ServerComposition','ClientComposition','Kind') {
        Assert-Output "$key/$($key)_$part.def"
    }
}
Assert-Output "CompactFixed/CompactFixed_Group.def"
Assert-Output "SmallDock/SmallDock_Icon.png"
foreach ($part in 'Park','ParkLit','Spin','SpinLit'){Assert-Output "Transfer/$part.vrm"}
foreach ($base in 'RotorSmall','RotorMedium','RotorLarge','RotorFly') {
    Assert-Output "$base/$($base)_Hinge.def"
    foreach ($key in $base,($base+'Head')) {
        foreach ($part in 'Server','Client','ServerComposition','ClientComposition','Binding','Model','Block','Kind') {
            Assert-Output "$key/$($key)_$part.def"
        }
        foreach ($suffix in '_Foundation','_Assembly','') {
            Assert-Output "$key/Geometry/$($key)$suffix.vrm"
        }
        Assert-Output "$key/$($key)_Icon.png"
    }
}
foreach($type in 'Walk','Fly'){
    foreach($part in 'Gate','GateLit','Deck','Jamb'){ Assert-Output "Transfer/$type$part.vrm" }
}
Assert-Output "RotorSmall/RotorSmall_Group.def"
Assert-Output "HaxDocking_Locale.def"
Assert-Output "SharedPlacement.def"
Assert-Output "WalkthroughSize.def"
Assert-Output "WalkthroughConnector.def"
Assert-Output 'definitionsets.vrb'
Assert-Output 'contentcache.vrb'
$warnings = 0
foreach ($meta in Get-ChildItem "$package/Assets" -Recurse -Filter '*.meta') {
    $doc = Get-Content $meta.FullName -Raw | ConvertFrom-Json -AsHashtable
    foreach ($item in $doc.'$Value'.InternalItems) {
        foreach ($problem in $item.Problems) {
            if ($problem.Severity -eq 'Warning') { $warnings++ }
            if ($problem.Severity -in 'Error','Fatal') { throw "SDK error in $($meta.FullName). See $build/build.log" }
        }
    }
}
if ($warnings) { Write-Warning "$warnings SDK warnings. Review $build/build.log before using this build." }
Write-Host "Verified $($blocks.Count) block models and $motionCount animated parts, block and menu definitions and both caches."
Write-Output $project
