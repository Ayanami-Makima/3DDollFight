param([string] $Destination = "", [switch] $SkipPlayerSync)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if (!$Destination) { $Destination = $root }
$Destination = (New-Item -ItemType Directory -Path $Destination -Force).FullName
$crane = Join-Path $PSScriptRoot 'PaperCrane.cs'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$references = @('PresentationFramework', 'PresentationCore', 'WindowsBase') | ForEach-Object {
    '/reference:' + (Join-Path $framework "WPF/$_.dll")
}
$references += '/reference:System.Xaml.dll'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Install Visual Studio C++ x64 build tools with a Windows SDK to build the standalone entry point.' }
$dev = Join-Path $vs 'Common7/Tools/VsDevCmd.bat'
$art = Join-Path $root 'unity/Assets/StreamingAssets/DollFight/Interface'
$work = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N')))
try {
    $baker = Join-Path $work.FullName 'Brand.exe'
    $icon = Join-Path $work.FullName 'DollFight.ico'
    & $csc /nologo /target:winexe /optimize+ $references "/out:$baker" $crane (Join-Path $PSScriptRoot 'Brand.cs') (Join-Path $PSScriptRoot 'DuelPrint.cs') (Join-Path $PSScriptRoot 'PaperPrint.cs')
    if ($LASTEXITCODE) { throw 'Brand compilation failed' }
    $process = Start-Process -FilePath $baker -ArgumentList ('"' + $art + '" "' + $icon + '"') -Wait -PassThru -WindowStyle Hidden
    if ($process.ExitCode) { throw 'Artwork generation failed' }
    & $csc /nologo /target:winexe /optimize+ $references "/win32icon:$icon" "/out:$Destination\DollFight.exe" $crane (Join-Path $PSScriptRoot 'Launcher.cs')
    if ($LASTEXITCODE) { throw 'Launcher compilation failed' }
    # Only the build machine needs the Windows SDK. The additional entry
    # point uses the same signed UnityPlayer.dll and data as the stock player.
    $player = if ($SkipPlayerSync) { Join-Path $Destination 'Game' } elseif (Test-Path -LiteralPath (Join-Path $root 'Game')) { Join-Path $root 'Game' } else { Join-Path $root 'outputs/arcade-select' }
    New-Item -ItemType Directory -Path $player -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Standalone.cpp') -Destination $work.FullName
    Push-Location $work.FullName
    try {
        '1 ICON "DollFight.ico"' | Set-Content -LiteralPath 'Standalone.rc' -Encoding ASCII
        & cmd.exe /d /c ('call "' + $dev + '" -arch=x64 -no_logo && rc.exe /nologo Standalone.rc && cl.exe /nologo /MT /O2 /EHsc /std:c++17 /Fe:DollFightHost.exe Standalone.cpp Standalone.res /link /SUBSYSTEM:WINDOWS user32.lib gdi32.lib')
        if ($LASTEXITCODE) { throw 'Standalone player entry point compilation failed' }
        Copy-Item -LiteralPath 'DollFightHost.exe' -Destination $player -Force
    } finally { Pop-Location }
    $data = Join-Path $player 'DollFight_Data'
    if (!$SkipPlayerSync -and (Test-Path -LiteralPath $data)) {
        $dest = New-Item -ItemType Directory -Path (Join-Path $data 'StreamingAssets/DollFight/Interface') -Force
        foreach ($file in (Get-ChildItem -LiteralPath $art -File | Where-Object { $_.Extension -in '.png','.json' }).Name) {
            Copy-Item -LiteralPath (Join-Path $art $file) -Destination $dest.FullName
        }
    }
} finally {
    Get-ChildItem -LiteralPath $work.FullName -File | Remove-Item -Force
    Remove-Item -LiteralPath $work.FullName
}
