param([switch]$Apply)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$taskExpected = $taskRoot
if (-not (Test-Path -LiteralPath (Join-Path $taskRoot 'ProjectSettings/ProjectVersion.txt')) -or -not (Test-Path -LiteralPath (Join-Path $taskRoot 'Assets'))) { throw 'Expected a Unity project root' }
$taskAutomatic = Join-Path $taskRoot '.git'
$taskManual = Join-Path $taskRoot '.git-manual'
if (Test-Path -LiteralPath $taskManual) {
    if (Test-Path -LiteralPath $taskAutomatic) { throw 'Both repository paths exist; refusing to merge them' }
    Write-Output 'Manual Git mode is already active.'
    exit 0
}
if (-not (Test-Path -LiteralPath $taskAutomatic -PathType Container)) { throw 'Expected a standalone .git directory' }
if ((Get-Item -LiteralPath $taskAutomatic).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing a linked Git directory' }
if ((Resolve-Path -LiteralPath $taskAutomatic).Path -ne (Join-Path $taskExpected '.git')) { throw 'Unexpected source path' }
if ([IO.Path]::GetFullPath($taskManual) -ne (Join-Path $taskExpected '.git-manual')) { throw 'Unexpected destination path' }
foreach ($taskChild in @('worktrees','modules')) {
    $taskChildPath = Join-Path $taskAutomatic $taskChild
    if ((Test-Path -LiteralPath $taskChildPath) -and @(Get-ChildItem -LiteralPath $taskChildPath -Force).Count -gt 0) {
        throw "Linked worktrees or submodules need separate handling: $taskChild"
    }
}
$taskHead = [IO.File]::ReadAllText((Join-Path $taskAutomatic 'HEAD'))
$taskIndexHash = (Get-FileHash -LiteralPath (Join-Path $taskAutomatic 'index') -Algorithm SHA256).Hash
$taskConfigHash = (Get-FileHash -LiteralPath (Join-Path $taskAutomatic 'config') -Algorithm SHA256).Hash
if (-not $Apply) {
    [pscustomobject]@{Action='Preserve repository, disable automatic discovery';
        From=$taskAutomatic; To=$taskManual; Head=$taskHead.Trim();
        GitFilesDeleted=0; ProjectFilesMoved=0} | ConvertTo-Json
    exit 0
}
# Stop only this repository's filesystem-monitor daemon before the rename.
& git "--git-dir=$taskAutomatic" "--work-tree=$taskRoot" -c "safe.directory=$taskRoot" -c core.fsmonitor=false fsmonitor--daemon stop
if ($LASTEXITCODE -ne 0) { throw 'Could not stop this repository filesystem monitor' }
Move-Item -LiteralPath $taskAutomatic -Destination $taskManual -ErrorAction Stop
if (Test-Path -LiteralPath $taskAutomatic) { throw 'Automatic repository path still exists' }
if ([IO.File]::ReadAllText((Join-Path $taskManual 'HEAD')) -ne $taskHead) { throw 'HEAD verification failed' }
if ((Get-FileHash -LiteralPath (Join-Path $taskManual 'index') -Algorithm SHA256).Hash -ne $taskIndexHash) { throw 'Index verification failed' }
if ((Get-FileHash -LiteralPath (Join-Path $taskManual 'config') -Algorithm SHA256).Hash -ne $taskConfigHash) { throw 'Config verification failed' }
# These temporary exclusions are no longer needed: Git is invoked explicitly.
# Preserve any unrelated local rules, removing only our marked block.
$taskExcludePath = Join-Path $taskManual 'info\exclude'
if (Test-Path -LiteralPath $taskExcludePath) {
    $taskText = [IO.File]::ReadAllText($taskExcludePath)
    $taskPattern = '(?ms)^# BEGIN local LFS disk-growth mitigation 2026-10-03\r?\n.*?^# END local LFS disk-growth mitigation\r?\n?'
    $taskRestored = [regex]::Replace($taskText,$taskPattern,'')
    [IO.File]::WriteAllText($taskExcludePath,$taskRestored,[Text.UTF8Encoding]::new($false))
}
[pscustomobject]@{ManualModeActive=$true; AutomaticRepositoryPresent=$false;
    PreservedRepository=$taskManual; Head=$taskHead.Trim();
    HeadIndexConfigVerified=$true; TemporaryExclusionsRemoved=$true} | ConvertTo-Json
