function ConvertTo-CommandRingVersion {
    param([Parameter(Mandatory)][string]$Text)
    # Stable SemVer only: Windows assembly versions also need three bounded integers.
    $match = [regex]::Match($Text, '\A(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z')
    if (!$match.Success) { throw [FormatException]::new('VERSION must contain stable SemVer X.Y.Z (no leading zeros).') }
    $parts = @(
        [int]$match.Groups[1].Value
        [int]$match.Groups[2].Value
        [int]$match.Groups[3].Value
    )
    if (@($parts | Where-Object { $_ -gt 65534 }).Count -ne 0) {
        throw [FormatException]::new('Each VERSION component must be at most 65534 for Windows assembly metadata.')
    }
    [version]::new($parts[0], $parts[1], $parts[2])
}

function Get-CommandRingVersion {
    $root = Split-Path -Parent $PSScriptRoot
    $path = Join-Path $root 'VERSION'
    $file = Get-Item -LiteralPath $path
    if ($file.Length -gt 64) { throw [FormatException]::new('VERSION is too long.') }
    ConvertTo-CommandRingVersion -Text ([IO.File]::ReadAllText($path).Trim())
}
