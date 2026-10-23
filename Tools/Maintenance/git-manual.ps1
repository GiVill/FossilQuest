param([Parameter(ValueFromRemainingArguments=$true)][string[]]$GitArguments)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$taskRepository = Join-Path $taskRoot '.git-manual'
if (-not (Test-Path -LiteralPath (Join-Path $taskRepository 'HEAD'))) { throw 'Manual repository is not available' }
if (Test-Path -LiteralPath (Join-Path $taskRoot '.git')) { throw 'Automatic .git detection has been restored; inspect before continuing' }
if (-not $GitArguments -or $GitArguments.Count -eq 0) {
    Write-Output 'Git is manual for this project. Supply a Git command explicitly.'
    Write-Output 'Example: & .\Tools\Maintenance\git-manual.ps1 status --short'
    exit 0
}
& git "--git-dir=$taskRepository" "--work-tree=$taskRoot" -c "safe.directory=$taskRoot" -c core.fsmonitor=false @GitArguments
exit $LASTEXITCODE
