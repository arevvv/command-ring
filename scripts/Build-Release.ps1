param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Compiler = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Version.ps1')
$root = Split-Path -Parent $PSScriptRoot
$version = (Get-CommandRingVersion).ToString(3)

$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw 'The release output directory must be new.' }
New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$payload = Join-Path $OutputDirectory 'payload'
$assets = Join-Path $OutputDirectory 'assets'
New-Item -ItemType Directory -Path $payload,$assets | Out-Null
$build = & (Join-Path $root 'src\Build.ps1') -Destination $payload -Compiler $Compiler
if ($build.Version -ne $version) { throw 'Compiled version does not match VERSION.' }

$exe = Join-Path $payload 'CommandRing.exe'
$guide = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Release-Readme.txt') -Raw
$readme = Join-Path $payload 'README.txt'
[IO.File]::WriteAllText($readme, $guide.Replace('@VERSION@', $version), [Text.UTF8Encoding]::new($true))

# Verify the actual PE machine reads AMD64, not just the requested compiler switch.
$stream = [IO.File]::OpenRead($exe)
$reader = [IO.BinaryReader]::new($stream)
try {
    if ($reader.ReadUInt16() -ne 0x5a4d -or $stream.Length -lt 128) { throw 'Missing executable PE DOS header.' }
    $stream.Position = 0x3c
    $offset = $reader.ReadInt32()
    if ($offset -lt 64 -or $offset -gt $stream.Length - 6) { throw 'Invalid PE offset.' }
    $stream.Position = $offset
    if ($reader.ReadUInt32() -ne 0x00004550 -or $reader.ReadUInt16() -ne 0x8664) { throw 'Build is not AMD64.' }
}
finally { $reader.Dispose() }

Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $payload 'LICENSE')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$name = "CommandRing-$version-win-x64.zip"
$zip = Join-Path $assets $name
[IO.Compression.ZipFile]::CreateFromDirectory($payload, $zip)
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    if ((@($archive.Entries | ForEach-Object FullName | Sort-Object) -join ',') -cne 'CommandRing.exe,LICENSE,README.txt') {
        throw 'Portable ZIP must contain only CommandRing.exe, LICENSE and README.txt.'
    }
    foreach ($original in $exe,$readme,(Join-Path $payload 'LICENSE')) {
        $entry = $archive.GetEntry((Split-Path -Leaf $original)).Open()
        try {
            if ((Get-FileHash -InputStream $entry).Hash -cne (Get-FileHash -LiteralPath $original).Hash) {
                throw 'Archive payload does not match the verified executable and guide.'
            }
        }
        finally { $entry.Dispose() }
    }
}
finally { $archive.Dispose() }

$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$checksum = "$zip.sha256"
[IO.File]::WriteAllText($checksum, "$hash  $name" + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
[pscustomobject]@{ Version=$version; ZipPath=$zip; ChecksumPath=$checksum; Sha256=$hash }
