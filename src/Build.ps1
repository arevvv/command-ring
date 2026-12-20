param(
    [string]$Destination = (Join-Path $PSScriptRoot 'bin'),
    [string]$Compiler = '',
    [switch]$Validate
)
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts\Version.ps1')
$version = (Get-CommandRingVersion).ToString(3)
$assembly = "$version.0"

if (!$Compiler) {
    $vs = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vs) {
        $Compiler = & $vs -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\Roslyn\csc.exe' |
            Select-Object -First 1
        if ($LASTEXITCODE -ne 0) { throw 'vswhere failed.' }
    }
}
if (!$Compiler -or !(Test-Path -LiteralPath $Compiler -PathType Leaf)) {
    throw 'Set -Compiler to a local Roslyn csc.exe (Visual Studio Build Tools) or make Visual Studio discoverable via vswhere.'
}

$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path -LiteralPath "$fx\WPF\PresentationFramework.dll")) { throw '.NET Framework 4.8 with WPF is required.' }
$Destination = [IO.Path]::GetFullPath($Destination)
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$out = Join-Path $Destination 'CommandRing.exe'
$generated = Join-Path $Destination ('.command-ring-version-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $generated | Out-Null

try {
    $versionSource = Join-Path $generated 'Version.g.cs'
    $manifestPath = Join-Path $generated 'app.manifest'
    $attributes = @"
[assembly: System.Reflection.AssemblyVersion("$assembly")]
[assembly: System.Reflection.AssemblyFileVersion("$assembly")]
[assembly: System.Reflection.AssemblyInformationalVersion("$version")]
"@
    [IO.File]::WriteAllText($versionSource, $attributes, [Text.UTF8Encoding]::new($false))
    $manifest = [xml][IO.File]::ReadAllText((Join-Path $PSScriptRoot 'app.manifest'))
    $identity = $manifest.SelectSingleNode('/*[local-name()="assembly"]/*[local-name()="assemblyIdentity"]')
    if (!$identity) { throw 'The Windows manifest has no assembly identity.' }
    $identity.SetAttribute('version', $assembly)
    $manifest.Save($manifestPath)

    $flags = @('/nologo','/target:winexe','/platform:x64','/langversion:10','/deterministic','/optimize+','/codepage:65001',
        "/out:$out", "/pathmap:$PSScriptRoot=src,$generated=generated",
        "/lib:$fx\WPF",'/r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Runtime.Serialization.dll',
        "/win32manifest:$manifestPath","/win32icon:$PSScriptRoot\ring.ico")
    if ($Validate) { $flags += '/define:VALIDATE' }
    $code = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
    & $Compiler @flags @code $versionSource
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)" }

    $output = Get-Item -LiteralPath $out
    if ($output.VersionInfo.FileVersion -ne $assembly -or $output.VersionInfo.ProductVersion -ne $version) {
        throw "Unexpected Windows version metadata: FileVersion=$($output.VersionInfo.FileVersion); ProductVersion=$($output.VersionInfo.ProductVersion)."
    }
    [pscustomobject]@{ FullName=$output.FullName; Length=$output.Length; Version=$version }
}
finally {
    foreach ($path in @($versionSource, $manifestPath)) {
        if ($path -and (Test-Path -LiteralPath $path -PathType Leaf)) {
            Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue
        }
    }
    # Non-recursive: never remove anything other than our empty, GUID-named generated directory.
    try { [IO.Directory]::Delete($generated, $false) } catch [IO.IOException] { }
}
