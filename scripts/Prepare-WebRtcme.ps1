[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$source = Join-Path $root '.webrtcme-src'
$patch = Join-Path $root 'BabyPhone/patches/webrtcme-android-fixes.patch'
$revision = 'a0940963aea28cc6f1b6fbea2c1383ac44d74794'

if (Test-Path -LiteralPath $source) {
    throw "Expected a fresh checkout, but $source already exists."
}

git clone --quiet https://github.com/melihercan/WebRTCme.git $source
if ($LASTEXITCODE -ne 0) { throw 'Could not clone WebRTCme.' }

git -C $source checkout --quiet --detach $revision
if ($LASTEXITCODE -ne 0) { throw "Could not check out WebRTCme revision $revision." }

git -C $source apply --check $patch
if ($LASTEXITCODE -ne 0) { throw 'The Android WebRTCme patch does not apply.' }

git -C $source apply $patch
if ($LASTEXITCODE -ne 0) { throw 'Could not apply the Android WebRTCme patch.' }
