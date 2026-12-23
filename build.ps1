param([switch]$Test, [switch]$DesktopTest)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Push-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$iconTool = Join-Path $PSScriptRoot 'tests\MakeIcon.exe'
$testTool = Join-Path $PSScriptRoot 'tests\KeyLume.Check.exe'
try {
    $common = @('/nologo','/codepage:65001','/platform:anycpu','/optimize+','/warn:4','/warnaserror+')
    & $compiler @common "/out:$iconTool" 'tests\MakeIcon.cs' 'src\Art.cs'
    if ($LASTEXITCODE) { throw 'Icon compiler failed.' }
    & $iconTool 'src\KeyLume.ico'
    if ($LASTEXITCODE) { throw 'Icon generation failed.' }
    $flags = $common + @(
        "/reference:$framework\WPF\PresentationFramework.dll",
        "/reference:$framework\WPF\PresentationCore.dll",
        "/reference:$framework\WPF\WindowsBase.dll",
        "/reference:$framework\System.Xaml.dll",
        '/resource:src\Settings.xaml,KeyLume.Settings.xaml',
        '/win32manifest:src\KeyLume.manifest','/win32icon:src\KeyLume.ico'
    )
    $sources = @(Get-ChildItem -LiteralPath 'src' -Filter '*.cs' | Select-Object -ExpandProperty FullName)
    & $compiler @flags '/target:winexe' '/out:键语灯.exe' @sources
    if ($LASTEXITCODE) { throw 'KeyLume compiler failed.' }
    Get-Item -LiteralPath '键语灯.exe' | Select-Object FullName,Length
    if ($Test -or $DesktopTest) {
        & $compiler @flags "/out:$testTool" '/main:KeyLume.Check' @sources 'tests\Check.cs'
        if ($LASTEXITCODE) { throw 'Test compiler failed.' }
        if ($DesktopTest) { & $testTool '--desktop' } else { & $testTool }
        if ($LASTEXITCODE) { throw 'Checks failed.' }
    }
} finally {
    foreach ($helper in @($iconTool,$testTool)) {
        if (Test-Path -LiteralPath $helper) { Remove-Item -LiteralPath $helper -Force }
    }
    Pop-Location
}
