# Only -ReplaceClipboard changes the system clipboard.
param([switch]$ReplaceClipboard)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$folder = Join-Path "$PWD\.work" ("portable test-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder -Force | Out-Null
Copy-Item -LiteralPath "$PWD\dist\3DGeometryExporter.exe" -Destination $folder
$env:Path = "$env:WINDIR\System32;$env:WINDIR"
$env:TEMP = "$PWD\.work"
$env:TMP = $env:TEMP
function Find-GeometryControl([string]$Id) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    $control = $main.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    if (!$control) { throw "Missing control $Id" }
    return $control
}
function Invoke-GeometryButton([string]$Id) {
    (Find-GeometryControl $Id).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 130
}
function Get-GeometryValue([string]$Id) {
    return (Find-GeometryControl $Id).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
}
function Test-GeometryClipboard {
    Add-Type -AssemblyName PresentationCore
    Invoke-GeometryButton 'Copy'
    if ((Find-GeometryControl 'Status').Current.Name -ne 'PNG copied') { throw 'PNG copy failed' }
    foreach ($format in 'PNG','image/png') {
        $data = [System.Windows.Clipboard]::GetData($format)
        if (!$data) { throw "Missing clipboard format $format" }
        $frame = [System.Windows.Media.Imaging.BitmapFrame]::Create($data)
        if ($frame.PixelWidth -ne 1050 -or $frame.PixelHeight -ne 1050 -or [math]::Abs($frame.DpiX - 144) -gt .1) {
            throw "Wrong size or density for $format"
        }
    }
    $bmp = [System.Windows.Clipboard]::GetImage()
    if (!$bmp -or $bmp.PixelWidth -ne 1050 -or $bmp.PixelHeight -ne 1050) { throw 'Windows bitmap paste failed' }
    Write-Output 'PASS   Windows PNG, image/png and bitmap fallback at 1050 x 1050, 144 DPI'
    Invoke-GeometryButton 'SvgMode'
    (Get-GeometryValue 'Theta').SetValue('65')
    (Get-GeometryValue 'Phi').SetValue('45')
    (Get-GeometryValue 'SizeBox').SetValue('350')
    Invoke-GeometryButton 'Copy'
    if ((Find-GeometryControl 'Status').Current.Name -ne 'SVG copied') { throw 'SVG copy failed' }
    foreach ($format in 'image/x-inkscape-svg','image/svg+xml','SVG Image') {
        if (![System.Windows.Clipboard]::ContainsData($format)) { throw "Missing clipboard format $format" }
    }
    (Get-GeometryValue 'SizeBox').SetValue('800')
    Invoke-GeometryButton 'Library'
    Invoke-GeometryButton 'ReadClip'
    if ((Get-GeometryValue 'SizeBox').Current.Value -ne '350') { throw 'Could not reopen scene from clipboard' }
    Write-Output 'PASS   Windows SVG formats and scene recovery'
    (Get-GeometryValue 'Phi').SetValue('-32')
    (Get-GeometryValue 'Theta').SetValue('71.25')
}
function Wait-GeometryWindow {
    $query = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id)
    do {
        Start-Sleep -Milliseconds 120
        $editor = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Children, $query)
    } while ($null -eq $editor -and $timer.Elapsed.TotalSeconds -lt 20 -and !$app.HasExited)
    if ($null -eq $editor) { throw "No release window. Exit code $($app.ExitCode)" }
    return $editor
}
foreach ($pass in 1,2) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $app = Start-Process -FilePath "$folder\3DGeometryExporter.exe" -WorkingDirectory $folder -PassThru -WindowStyle Hidden
    try {
        $main = Wait-GeometryWindow
        $status = Find-GeometryControl 'Status'
        if ($status.Current.Name -ne 'Ready') { throw "Startup error $($status.Current.Name)" }
        Write-Output ("Launch {0} reached Ready in {1} ms" -f $pass,$timer.ElapsedMilliseconds)
        if ($pass -eq 1) {
            Invoke-GeometryButton 'Library'
            Invoke-GeometryButton 'OffsetExample'
            (Get-GeometryValue 'Theta').SetValue('71.25')
            (Get-GeometryValue 'Phi').SetValue('-32')
            Invoke-GeometryButton 'Theme'
            Invoke-GeometryButton 'Pin'
            Invoke-GeometryButton 'PngMode'
            (Get-GeometryValue 'DpiBox').SetValue('144')
            if ((Find-GeometryControl 'PngSize').Current.Name -notmatch '^1050 . 1050 px$') { throw 'PNG dimensions' }
            if ($ReplaceClipboard) { Test-GeometryClipboard }
            Invoke-GeometryButton 'SvgMode'
            (Get-GeometryValue 'Theta').SetValue('190')
            if ((Find-GeometryControl 'Copy').Current.IsEnabled) { throw 'Copy still enabled after invalid angle' }
            (Get-GeometryValue 'Theta').SetValue('71.25')
            if ($status.Current.Name -ne 'Ready') { throw 'Did not recover from invalid input' }
        } else {
            if ((Get-GeometryValue 'Theta').Current.Value -ne '71.25' -or (Get-GeometryValue 'Phi').Current.Value -ne '-32') {
                throw 'Camera settings were not restored'
            }
            Invoke-GeometryButton 'PngMode'
            if ((Get-GeometryValue 'DpiBox').Current.Value -ne '144') { throw 'DPI was not restored' }
        }
        Invoke-GeometryButton 'Close'
        if (!$app.WaitForExit(10000) -or $app.ExitCode -ne 0) { throw 'Did not close normally' }
        $files = @(Get-ChildItem -LiteralPath $folder -Force)
        if ($files.Count -ne 2) { throw 'Unexpected files in portable directory' }
        [xml]$xml = Get-Content -LiteralPath "$folder\3DGeometryExporter.settings.xml" -Raw -Encoding UTF8
        if ($xml.settings.scene.item.Count -ne 7 -or $xml.settings.dark -ne 'true' -or $xml.settings.pin -ne 'true') {
            throw 'Settings or object count did not survive a round trip'
        }
    } finally {
        if (!$app.HasExited) {
            $app.CloseMainWindow() | Out-Null
            if (!$app.WaitForExit(5000)) { $app.Kill() }
        }
    }
}
Write-Output 'PASS   Isolated EXE, live edits, settings and relaunch'
