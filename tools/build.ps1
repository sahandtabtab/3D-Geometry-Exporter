param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
foreach ($folder in '.work','build','dist') {
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
}
$env:TEMP = "$PWD\.work"
$env:TMP = $env:TEMP
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'WindowsBase','PresentationCore','PresentationFramework' | ForEach-Object { "/reference:$framework\WPF\$_.dll" }
$refs += 'System','System.Core','System.Xaml','System.Xml','System.Xml.Linq','System.Windows.Forms','System.Drawing' |
    ForEach-Object { "/reference:$_.dll" }
$options = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/resource:LICENSE,LICENSE.txt','/resource:licenses\Latex-Exporter.txt,Latex-Exporter.txt')
if (Test-Path -LiteralPath src\Main.xaml) { $options += '/resource:src\Main.xaml,Main.xaml' }
if ($Test) {
    $options += '/target:exe','/main:GeometryExporter.Tests','/out:build\Tests.exe'
    $files = @('src\*.cs','tests\*.cs')
} else {
    & "$framework\csc.exe" $refs /nologo /platform:x64 /out:build\Icon.exe tools\Icon.cs
    if ($LASTEXITCODE) { throw 'Icon compiler failed.' }
    & .\build\Icon.exe
    if ($LASTEXITCODE) { throw 'Icon rendering failed.' }
    $options += '/target:winexe','/main:GeometryExporter.Program','/win32icon:build\app.ico','/out:dist\3DGeometryExporter.exe'
    $files = @('src\*.cs')
}
& "$framework\csc.exe" $refs $options $files
if ($LASTEXITCODE) { throw 'Compilation failed.' }
if ($Test) {
    & .\build\Tests.exe
    if ($LASTEXITCODE) { throw 'Tests failed.' }
} else {
    Get-Item dist\3DGeometryExporter.exe | Select-Object FullName, Length
}
