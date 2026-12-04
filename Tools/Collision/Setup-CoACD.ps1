param([Parameter(Mandatory=$true)][string]$Python)
$ErrorActionPreference = 'Stop'
$collisionFolder = [IO.Path]::GetFullPath($PSScriptRoot)
$environmentPython = Join-Path $collisionFolder '.venv/Scripts/python.exe'
if (-not (Test-Path -LiteralPath $environmentPython)) {
    & $Python -m venv (Join-Path $collisionFolder '.venv')
    if ($LASTEXITCODE -ne 0) { throw 'Creazione ambiente Python non riuscita.' }
}
& $environmentPython -m pip install --disable-pip-version-check --no-cache-dir --only-binary=:all: -r (Join-Path $collisionFolder 'requirements.txt')
if ($LASTEXITCODE -ne 0) { throw 'Installazione CoACD non riuscita.' }
& $environmentPython -c 'import coacd, numpy, fast_simplification; print("CoACD pronto")'
if ($LASTEXITCODE -ne 0) { throw 'Verifica CoACD non riuscita.' }
