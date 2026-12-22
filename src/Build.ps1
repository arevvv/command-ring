param(
    [string]$Destination = (Join-Path $PSScriptRoot 'bin'),
    [string]$Compiler = '',
    [switch]$Validate
)
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts\Version.ps1')
$version = (Get-CommandRingVersion).ToString(3)
$assembly = "$version.0"

function Find-CommandRingCompiler {
    # GitHub's windows-2022 image has VS 2022 Enterprise under Program Files.
    # Check installed files first; a failed VS Setup query must not block a working compiler.
    $relative = 'MSBuild\Current\Bin\Roslyn\csc.exe'
    $programFilesX86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
    $programFiles = @($env:ProgramW6432, $env:ProgramFiles, $programFilesX86) |
        Where-Object { $_ } | Select-Object -Unique
    $roots = @(if ($env:VSINSTALLDIR) { $env:VSINSTALLDIR })
    foreach ($directory in $programFiles) {
        $vsRoot = Join-Path $directory 'Microsoft Visual Studio'
        $roots += Join-Path $vsRoot '2022\Enterprise'
        if (Test-Path -LiteralPath $vsRoot -PathType Container) {
            $editions = Get-ChildItem -LiteralPath $vsRoot -Directory |
                Where-Object { $_.Name -match '^[0-9]{1,4}$' } |
                Sort-Object { [int]$_.Name } -Descending |
                ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Directory }
            $roots += @($editions | ForEach-Object FullName)
        }
    }

    $tried = @()
    foreach ($root in ($roots | Select-Object -Unique)) {
        $path = Join-Path $root $relative
        $tried += $path
        if (Test-Path -LiteralPath $path -PathType Leaf) { return $path }
    }

    $vswhere = @(if ($programFilesX86) { Join-Path $programFilesX86 'Microsoft Visual Studio\Installer\vswhere.exe' })
    $vswhere += @(Get-Command vswhere.exe -CommandType Application -ErrorAction SilentlyContinue |
        ForEach-Object Path)
    foreach ($tool in ($vswhere | Select-Object -Unique)) {
        if (!(Test-Path -LiteralPath $tool -PathType Leaf)) { continue }
        try {
            # Convert nonzero native status into a diagnostic, not a fatal PowerShell error.
            $PSNativeCommandUseErrorActionPreference = $false
            $result = @(& $tool -products '*' -requires Microsoft.Component.MSBuild -property installationPath 2>&1)
            $status = $LASTEXITCODE
            if ($status -ne 0) {
                Write-Warning "vswhere exit code $status ($tool): $($result -join ' ')"
                continue
            }
            foreach ($install in $result) {
                if ($install -isnot [string] -or !$install.Trim()) { continue }
                $path = Join-Path $install.Trim() $relative
                $tried += $path
                if (Test-Path -LiteralPath $path -PathType Leaf) { return $path }
            }
        }
        catch { Write-Warning "vswhere discovery failed ($tool): $($_.Exception.Message)" }
    }

    # VS developer shells may put Roslyn on PATH. Do not select the legacy .NET Framework compiler.
    $command = Get-Command csc.exe -CommandType Application -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -match '\\Roslyn\\csc\.exe$' } | Select-Object -First 1
    if ($command) { return $command.Path }
    throw "Roslyn csc.exe was not found. Set -Compiler to your local Roslyn csc.exe. Checked: $($tried -join '; ')"
}

if (!$Compiler) { $Compiler = Find-CommandRingCompiler }
if (!(Test-Path -LiteralPath $Compiler -PathType Leaf)) { throw "Compiler not found: $Compiler" }
Write-Host "Compiler: $Compiler"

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
        "/lib:$fx\WPF",'/r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Runtime.Serialization.dll,System.IO.Compression.dll',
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
