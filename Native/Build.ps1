$ErrorActionPreference = 'Stop'
$compiler = Get-Command 'g++.exe' -CommandType Application | Select-Object -First 1 -ExpandProperty Source
if ((& $compiler -dumpmachine) -ne 'x86_64-w64-mingw32') {
    throw 'Building the Explorer extension requires x64 MinGW-w64.'
}

$output = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$compilerArgs = @(
    '-std=c++20', '-Wall', '-Wextra', '-O2', '-shared', '-static', '-DUNICODE', '-D_UNICODE',
    '-o', (Join-Path $output 'RobocopyGui.Explorer.dll'), (Join-Path $PSScriptRoot 'ExplorerPaste.cpp'),
    '-luuid', '-lole32', '-lshell32', '-luser32', '-ladvapi32'
)
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "Explorer extension build failed with exit code $LASTEXITCODE."
}
