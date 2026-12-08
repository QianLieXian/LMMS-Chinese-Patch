param(
    [Parameter(Mandatory)][string]$QtDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Version = "1.0.0"
)
$ErrorActionPreference = "Stop"
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Expected a release number such as 1.0.0." }
$qt = (Resolve-Path -LiteralPath $QtDirectory).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $out | Out-Null
$build = Join-Path $out "LMMS-Chinese-Patch-v$Version"
$tools = Join-Path $build 'tools'
$locale = Join-Path $build 'locale'
New-Item -ItemType Directory -Force -Path $tools, $locale | Out-Null
$files = 'lupdate.exe','lrelease.exe','Qt6Core.dll','Qt6Qml.dll','Qt6QmlCompiler.dll','Qt6Network.dll'
foreach ($name in $files) {
    Copy-Item -LiteralPath (Join-Path $qt $name) -Destination $tools -Force
}

Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'catalog'),(Join-Path $PSScriptRoot 'licenses'),(Join-Path $PSScriptRoot 'src') -Recurse -Destination $build -Force
foreach ($name in 'README.md','LICENSE','Install-LMMS-Chinese.bat','Build-Release.ps1') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $build -Force
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs').FullName
$binary = Join-Path $build 'LMMS-Chinese-Setup.exe'
& $compiler /nologo /langversion:5 /warnaserror+ /codepage:65001 /optimize+ /target:winexe /platform:x64 "/out:$binary" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.Linq.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:Microsoft.CSharp.dll $sources
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed." }

$langFiles = [ordered]@{'zh_CN.ts'='zh_CN.qm'; 'qtbase_zh_CN.ts'='qt_zh_CN.qm'; 'en.ts'='en.qm'}
foreach ($source in $langFiles.Keys) {
    $inputPath = Join-Path $PSScriptRoot "catalog/$source"
    $outputPath = Join-Path $locale $langFiles[$source]
    & (Join-Path $tools 'lrelease.exe') -nounfinished $inputPath -qm $outputPath
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $outputPath)) {
        throw "Failed to compile $source."
    }
}

$archive = Join-Path $out "LMMS-Chinese-Patch-v$Version-Windows-x64.zip"
Compress-Archive -LiteralPath $build -DestinationPath $archive -Force
$sha = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
"$sha  $([IO.Path]::GetFileName($archive))" | Set-Content -LiteralPath "$archive.sha256" -Encoding ascii
Get-Item -LiteralPath $archive
