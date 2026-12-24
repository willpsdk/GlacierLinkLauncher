$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$files = (Get-ChildItem "$PSScriptRoot\launcher\*.cs" -File).FullName
$output = Join-Path ([IO.Path]::GetTempPath()) ("GlacierCheck-" + [Guid]::NewGuid().ToString('N') + '.dll')
try {
    & $compiler /nologo /platform:x64 /target:library "/out:$output" /r:System.Security.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.CSharp.dll @files "$PSScriptRoot\BundleInfo.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
    Write-Output 'Launcher source compiled successfully.'
} finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
