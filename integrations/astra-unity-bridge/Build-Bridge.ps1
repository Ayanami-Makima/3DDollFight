param(
    [string]$Sdk = $env:ASTRA_SDK_ROOT,
    [string]$LabEnv = $env:ASTRA_LAB_ENV
)
$ErrorActionPreference = 'Stop'
if (-not $LabEnv) { $LabEnv = Join-Path $PSScriptRoot '..\lab-env' }
if (-not $Sdk) { $Sdk = Join-Path $LabEnv 'astra\sdk' }
if (-not (Test-Path -LiteralPath (Join-Path $Sdk 'include\astra\capi\astra.h'))) {
    throw 'Set ASTRA_SDK_ROOT to the Astra SDK directory containing include, lib and bin.'
}
$Sdk = (Resolve-Path -LiteralPath $Sdk).Path
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$cmake = Get-Command cmake.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
if (-not $cmake -and (Test-Path -LiteralPath $vswhere)) {
    $cmake = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe' |
        Select-Object -First 1
}
if (-not $cmake) { $cmake = Join-Path $LabEnv 'cmake\tools\bin\cmake.exe' }
if (-not (Test-Path -LiteralPath $cmake)) { throw 'Install CMake and Visual Studio C++ x64 build tools.' }

$build = Join-Path $PSScriptRoot 'build'
$native = Join-Path $PSScriptRoot 'native'
$output = Join-Path $build 'bin\Release'
& $cmake -S $native -B $build -A x64 "-DASTRA_ROOT=$Sdk"
if ($LASTEXITCODE -ne 0) { throw 'Bridge configuration failed.' }
& $cmake --build $build --config Release --parallel 4
if ($LASTEXITCODE -ne 0) { throw 'Bridge build failed.' }

$runtime = Join-Path $Sdk 'bin'
Get-ChildItem -LiteralPath $runtime -File -Filter '*.dll' |
    Copy-Item -Destination $output -Force
foreach ($name in @('OpenNI.ini', 'orbbec.ini', 'astra.toml', 'Inconsolata.otf', 'Plugins')) {
    Copy-Item -LiteralPath (Join-Path $runtime $name) -Destination $output -Recurse -Force
}
Write-Host "Bridge ready: $output\AstraUnityBridge.exe"
