param(
  [string]$Destination = (Join-Path $PSScriptRoot 'bin'),
  [string]$Compiler = '',
  [switch]$Validate
)
$ErrorActionPreference = 'Stop'
if (!$Compiler) {
    $provided = Get-Command csc.exe -ErrorAction SilentlyContinue
    if ($provided) { $Compiler = $provided.Source }
    if (!$Compiler) {
        $vs = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
        if (Test-Path -LiteralPath $vs) {
            $candidate = & $vs -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
            if ($candidate) { $Compiler = $candidate }
        }
    }
}
if (!$Compiler -or !(Test-Path -LiteralPath $Compiler)) { throw 'Set -Compiler to a local Roslyn csc.exe (Visual Studio Build Tools).' }
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path -LiteralPath "$fx\WPF\PresentationFramework.dll")) { throw '.NET Framework 4.8 with WPF is required.' }
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$out = Join-Path $Destination 'CommandRing.exe'
$flags = @('/nologo','/target:winexe','/platform:x64','/langversion:10','/deterministic','/optimize+','/codepage:65001',"/out:$out", "/pathmap:$PSScriptRoot=src",
    "/lib:$fx\WPF",'/r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Runtime.Serialization.dll',
    "/win32manifest:$PSScriptRoot\app.manifest","/win32icon:$PSScriptRoot\ring.ico")
if ($Validate) { $flags += '/define:VALIDATE' }
$code = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
& $Compiler @flags @code
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)" }
Get-Item -LiteralPath $out | Select-Object FullName,Length