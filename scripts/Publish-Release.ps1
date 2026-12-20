param(
    [string]$AssetDirectory,
    [switch]$SelfTest
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Version.ps1')
$Repository = 'arevvv/command-ring'
$HistoricalTag = 'v1.0.0'
$HistoricalCommit = '5c649239b5fc9121c9114ef3e03c7901a76ed991'
$HistoricalZip = '6f5b1c1d30f84b0a23b00f66d69758512d5e7c155110d54f06a99d79928aacee'

function Get-PublishDecision([version]$Version, [string]$Commit, [object[]]$Releases, [string]$TagCommit) {
    $tag = "v$($Version.ToString(3))"
    $zip = "CommandRing-$($Version.ToString(3))-win-x64.zip"
    $existing = @($Releases | Where-Object tag_name -CEQ $tag)
    if ($existing.Count -gt 1) { throw "Ambiguous releases for $tag." }

    if ($existing.Count -eq 1) {
        $release = $existing[0]
        if ($release.draft -or $release.prerelease) { throw "$tag exists as a draft or pre-release; no automated changes made." }
        $assets = @($release.assets | Where-Object { $_.state -eq 'uploaded' -and $_.size -gt 0 })
        $binaries = @($assets | Where-Object name -CEQ $zip)
        if ($binaries.Count -ne 1) { throw "$tag has no complete portable ZIP; inspect the release manually." }

        if ($tag -ceq $HistoricalTag) {
            # This release predates the workflow and has no separate checksum asset.
            if ($TagCommit -ne $HistoricalCommit -or $binaries[0].size -ne 26883 -or
                ($binaries[0].digest -and $binaries[0].digest -ne "sha256:$HistoricalZip")) {
                throw 'The historical v1.0.0 release does not match the recorded tag and ZIP.'
            }
            return 'skip-historical'
        }
        if ($TagCommit -ne $Commit) { throw "$tag already belongs to a different commit; bump VERSION instead." }
        if (@($assets | Where-Object name -CEQ "$zip.sha256").Count -ne 1) {
            throw "$tag has no complete checksum asset; inspect the release manually."
        }
        return 'skip-existing'
    }

    if ($tag -ceq $HistoricalTag) { throw 'v1.0.0 is reserved for the historical release and will not be recreated.' }
    $latest = $null
    foreach ($release in $Releases) {
        if ($release.draft -or $release.prerelease -or $release.tag_name -cnotmatch '^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') { continue }
        $other = ConvertTo-CommandRingVersion -Text $release.tag_name.Substring(1)
        if ($null -eq $latest -or $other -gt $latest) { $latest = $other }
    }
    if ($latest -and $Version -le $latest) { throw "$tag is not newer than published v$latest; no release was changed." }
    if ($TagCommit -and $TagCommit -ne $Commit) { throw "Existing tag $tag points to a different commit; it will not be moved." }

    if ($TagCommit) { return 'publish-with-tag' }
    'create-tag-and-publish'
}

if ($SelfTest) {
    function Test-Decision([string]$Name, [scriptblock]$Run, [string]$Expected) {
        $got = try { & $Run } catch { 'blocked' }
        if ($got -cne $Expected) { throw "Policy test '$Name': expected '$Expected', got '$got'." }
        Write-Host "PASS $Name"
    }
    $a = 'a' * 40
    $b = 'b' * 40
    $historical = [pscustomobject]@{
        tag_name='v1.0.0'; draft=$false; prerelease=$false
        assets=@([pscustomobject]@{name='CommandRing-1.0.0-win-x64.zip';state='uploaded';size=26883;digest="sha256:$HistoricalZip"})
    }
    $complete = [pscustomobject]@{
        tag_name='v1.1.0'; draft=$false; prerelease=$false
        assets=@(
            [pscustomobject]@{name='CommandRing-1.1.0-win-x64.zip'; state='uploaded'; size=1}
            [pscustomobject]@{name='CommandRing-1.1.0-win-x64.zip.sha256'; state='uploaded'; size=1}
        )
    }
    Test-Decision 'preserves historical release at a different source SHA' {
        Get-PublishDecision ([version]'1.0.0') $a @($historical) $HistoricalCommit
    } 'skip-historical'
    Test-Decision 'will not recreate historical release' {
        Get-PublishDecision ([version]'1.0.0') $a @() $null
    } 'blocked'
    Test-Decision 'lower version rejected across published stable release list' {
        Get-PublishDecision ([version]'1.0.1') $a @($complete,$historical) $null
    } 'blocked'
    Test-Decision 'newer version creates pinned tag' {
        Get-PublishDecision ([version]'1.10.0') $a @($complete,$historical) $null
    } 'create-tag-and-publish'
    Test-Decision 'matching tag from interrupted run can resume' {
        Get-PublishDecision ([version]'1.10.0') $a @($complete) $a
    } 'publish-with-tag'
    Test-Decision 'different tag target is never moved' {
        Get-PublishDecision ([version]'1.10.0') $a @($complete) $b
    } 'blocked'
    Test-Decision 'complete release on same commit is idempotent' {
        Get-PublishDecision ([version]'1.1.0') $a @($complete) $a
    } 'skip-existing'
    Test-Decision 'same version on another commit is not overwritten' {
        Get-PublishDecision ([version]'1.1.0') $a @($complete) $b
    } 'blocked'
    $complete.draft = $true
    Test-Decision 'draft must be inspected manually' {
        Get-PublishDecision ([version]'1.1.0') $a @($complete) $a
    } 'blocked'
    $complete.draft = $false
    $complete.assets = @($complete.assets[0])
    Test-Decision 'incomplete release must be inspected manually' {
        Get-PublishDecision ([version]'1.1.0') $a @($complete) $a
    } 'blocked'
    Test-Decision 'invalid version is rejected' { ConvertTo-CommandRingVersion '1.02.3' } 'blocked'
    Test-Decision 'Windows version overflow is rejected' { ConvertTo-CommandRingVersion '65535.0.0' } 'blocked'
    return
}

if ($env:GITHUB_REPOSITORY -cne $Repository -or $env:GITHUB_REF -cne 'refs/heads/main' -or
    $env:GITHUB_SHA -notmatch '\A[0-9a-f]{40}\z' -or
    $env:GITHUB_EVENT_NAME -notin 'push','workflow_dispatch' -or
    ($env:GITHUB_EVENT_NAME -eq 'workflow_dispatch' -and $env:COMMAND_RING_PUBLISH -cne 'true') -or
    [string]::IsNullOrWhiteSpace($env:GH_TOKEN) -or [string]::IsNullOrWhiteSpace($AssetDirectory)) {
    throw 'Only an authorized release job at the verified main commit may publish.'
}

$root = Split-Path -Parent $PSScriptRoot
$checkedOut = & git -C $root rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or "$checkedOut".Trim() -ne $env:GITHUB_SHA) { throw 'Release checkout does not match the workflow SHA.' }
$sha = $env:GITHUB_SHA.ToLowerInvariant()
$version = Get-CommandRingVersion
$tag = "v$($version.ToString(3))"
$zipName = "CommandRing-$($version.ToString(3))-win-x64.zip"
$zip = Join-Path $AssetDirectory $zipName
$sum = "$zip.sha256"
$files = @(Get-ChildItem -LiteralPath $AssetDirectory -Force)
if ($files.Count -ne 2 -or !(Test-Path -LiteralPath $zip -PathType Leaf) -or !(Test-Path -LiteralPath $sum -PathType Leaf)) {
    throw 'Build artifact must contain exactly the expected ZIP and checksum.'
}
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
if ([IO.File]::ReadAllText($sum).Trim() -cne "$hash  $zipName") { throw 'Build artifact checksum mismatch.' }

function Call-Api([string[]]$Arguments) {
    $lines = & gh api @Arguments
    if ($LASTEXITCODE -ne 0) { throw 'GitHub API request failed; check the Actions log.' }
    $lines
}

function Read-TagCommit([string]$Name) {
    $matches = @((Call-Api @("repos/$Repository/git/matching-refs/tags/$Name") | ConvertFrom-Json) |
        Where-Object ref -CEQ "refs/tags/$Name")
    if ($matches.Count -eq 0) { return $null }
    if ($matches.Count -ne 1) { throw "Ambiguous Git tag: $Name." }
    $object = $matches[0].object
    for ($i = 0; $i -lt 5; $i++) {
        if ($object.sha -notmatch '\A[0-9a-f]{40}\z') { throw "Unexpected Git object for $Name." }
        if ($object.type -eq 'commit') { return $object.sha }
        if ($object.type -ne 'tag') { throw "$Name does not point to a commit." }
        $object = ((Call-Api @("repos/$Repository/git/tags/$($object.sha)")) | ConvertFrom-Json).object
    }
    throw "Too many nested tag objects for $Name."
}

$releases = @(Call-Api @('--paginate', "repos/$Repository/releases?per_page=100", '--jq', '.[] | {tag_name,draft,prerelease,assets:[.assets[]|{name,state,size,digest}]}') |
    ForEach-Object { ConvertFrom-Json -InputObject $_ })
$tagCommit = Read-TagCommit $tag
$decision = Get-PublishDecision $version $sha $releases $tagCommit
if ($decision -like 'skip-*') {
    Write-Host "$tag already exists and is complete. Its tag and assets were not changed ($decision)."
    if ($env:GITHUB_STEP_SUMMARY) { Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value "Skipped ${tag}: the existing release was not modified." }
    return
}

# Ordinary main commits may follow a version bump. Never publish a commit removed from main.
$comparison = (Call-Api @("repos/$Repository/compare/$sha...main")) | ConvertFrom-Json
if ($comparison.status -notin 'ahead','identical') { throw 'The workflow commit is no longer an ancestor of main.' }
if ($decision -eq 'create-tag-and-publish') {
    $null = Call-Api @('-X','POST',"repos/$Repository/git/refs",'-f',"ref=refs/tags/$tag",'-f',"sha=$sha")
}
if ((Read-TagCommit $tag) -ne $sha) { throw "Before publication, $tag no longer points at $sha." }

# A pinned existing tag is required. No replace, upload --clobber, or move operation is used.
& gh release create $tag $zip $sum --repo $Repository --verify-tag --title "Кольцо команд $($version.ToString(3))" --generate-notes
if ($LASTEXITCODE -ne 0) { throw 'Release creation failed. The pinned tag is retained; inspect for an incomplete release before retrying.' }
if ((Read-TagCommit $tag) -ne $sha) { throw "After publication, $tag does not point at $sha. Inspect the release." }
if ($env:GITHUB_STEP_SUMMARY) {
    Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value "[Released $tag](https://github.com/$Repository/releases/tag/$tag) from commit $sha."
}
