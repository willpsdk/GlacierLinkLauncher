param([string]$PlayerFile="$env:LOCALAPPDATA\GlacierLink\eos.dat")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Security
Set-Location $PSScriptRoot\..
$hash=(Get-FileHash build\Bundle.zip).Hash
$sha=[Security.Cryptography.SHA256]::Create()
function Hex([byte[]]$d){[BitConverter]::ToString($sha.ComputeHash($d)).Replace('-','').ToLowerInvariant()}
"static class BuildInfo {public const string Bundle=""$hash"";}"|Set-Content build\BuildInfo.cs -Encoding ascii
$client=(Get-Content launcher\player-client.txt -TotalCount 1).Trim()
$file=Join-Path $PWD "build\player.tmp"
$raw=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($PlayerFile),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
$values=[Text.Encoding]::ASCII.GetString($raw).Split([char]10)
if($values.Count -ne 5 -or (Hex ([Text.Encoding]::ASCII.GetBytes($values[3]))) -cne $client){throw "Unexpected player client"}
$aes=[Security.Cryptography.Aes]::Create();$aes.Key=$sha.ComputeHash([Text.Encoding]::ASCII.GetBytes("GlacierLink/player/$hash"));$aes.GenerateIV()
$values=$null
try{
$sealed=$aes.CreateEncryptor().TransformFinalBlock($raw,0,$raw.Length)
[IO.File]::WriteAllBytes($file,[byte[]]($aes.IV+$sealed))
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /target:winexe /optimize+ /win32icon:launcher\GL.ico '/out:build\Glacier Link Launcher.exe' /resource:build\player.tmp,player /resource:launcher\banner.jpg,banner.jpg /resource:build\Bundle.zip,Bundle.zip /resource:build\GameCheck.dll,GameCheck.dll /r:System.Security.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.CSharp.dll launcher\*.cs build\BuildInfo.cs
if($LASTEXITCODE){throw 'Launcher compilation failed'}

}finally{[Array]::Clear($raw,0,$raw.Length);Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue}
