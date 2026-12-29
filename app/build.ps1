param([string]$Output='release')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System','System.Core','System.Xaml','System.Xml','System.Xml.Linq','System.Web.Extensions','System.Net.Http','System.IO.Compression','System.IO.Compression.FileSystem','System.Security','System.Windows.Forms','WPF\WindowsBase','WPF\PresentationFramework','WPF\PresentationCore') | ForEach-Object {"/reference:$fx\$_.dll"}
New-Item -ItemType Directory -Force -Path "$root\$Output" | Out-Null
$files=(Get-ChildItem $PSScriptRoot -Filter '*.cs').FullName
$icon=@()
if(Test-Path -LiteralPath "$PSScriptRoot\Shiye.ico"){$icon=@("/win32icon:$PSScriptRoot\Shiye.ico")}
& "$fx\csc.exe" @icon /nologo /codepage:65001 /target:winexe /optimize+ /platform:x64 "/out:$root\$Output\Shiye.exe" $refs $files
if($LASTEXITCODE){throw 'Build failed'}
