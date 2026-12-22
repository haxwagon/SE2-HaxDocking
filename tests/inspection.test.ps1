# Exercise the actual embedded resources and deserializer without running SE2.
param([string]$Plugin=(Join-Path $PSScriptRoot '../Plugin/bin/Debug/HaxMechanical.dll'))
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Plugin).Path))
$modelType=$assembly.GetType('HaxMechanical.InspectionModel',$true)
$flags=[Reflection.BindingFlags]'NonPublic,Instance'
$ctor=$modelType.GetConstructor($flags,$null,[type[]]@([string]),$null)
$files=Get-ChildItem "$PSScriptRoot/../models/blocks/*/*.blend"
if($files.Count -ne 4){throw 'Expected 4 inspection models'}
foreach($file in $files){
    $model=$ctor.Invoke([object[]]@([string]$file.BaseName))
    $frames=$modelType.GetField('Frames',$flags).GetValue($model)
    $parts=$modelType.GetField('Parts',$flags).GetValue($model)
    if(($frames -eq 1) -ne ($file.BaseName -eq 'SystemProjector')){throw "Unexpected animation in $file"}
    $triangles=($parts | ForEach-Object { $_.Faces.Length } | Measure-Object -Sum).Sum
    # The layered port geometry adds 528 triangles to the largest collar.
    $budget = if($file.BaseName -eq 'WalkthroughTelescoping'){51000}else{50000}
    if($triangles -lt 1000 -or $triangles -gt $budget){throw "Unexpected triangle count for $file"}
    if($frames -gt 1 -and !($parts | Where-Object {$_.Poses[0] -ne $_.Poses[[math]::Floor($frames/2)]})){throw "No motion in $file"}
    "PASS $($file.BaseName) · $frames samples · $triangles triangles"
}

