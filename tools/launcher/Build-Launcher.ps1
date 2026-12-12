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
$art = Join-Path $root 'unity/Assets/StreamingAssets/DollFight/Interface'
$work = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N')))
try {
    $baker = Join-Path $work.FullName 'Brand.exe'
    $icon = Join-Path $work.FullName 'DollFight.ico'
    & $csc /nologo /target:winexe /optimize+ $references "/out:$baker" $crane (Join-Path $PSScriptRoot 'Brand.cs')
    if ($LASTEXITCODE) { throw 'Brand compilation failed' }
    $process = Start-Process -FilePath $baker -ArgumentList ('"' + $art + '" "' + $icon + '"') -Wait -PassThru -WindowStyle Hidden
    if ($process.ExitCode) { throw 'Artwork generation failed' }
    & $csc /nologo /target:winexe /optimize+ $references "/win32icon:$icon" "/out:$Destination\DollFight.exe" $crane (Join-Path $PSScriptRoot 'Launcher.cs')
    if ($LASTEXITCODE) { throw 'Launcher compilation failed' }
    $data = Join-Path $root 'outputs/arcade-select/DollFight_Data'
    if (!$SkipPlayerSync -and (Test-Path -LiteralPath $data)) {
        $dest = New-Item -ItemType Directory -Path (Join-Path $data 'StreamingAssets/DollFight/Interface') -Force
        foreach ($file in (Get-ChildItem -LiteralPath $art -File | Where-Object { $_.Extension -in '.png','.json' }).Name) {
            Copy-Item -LiteralPath (Join-Path $art $file) -Destination $dest.FullName
        }
    }
} finally {
    foreach ($file in $baker, $icon) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    Remove-Item -LiteralPath $work.FullName
}
