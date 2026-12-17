$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $opts = @('/nologo','/optimize+','/platform:anycpu','/codepage:65001','/r:System.Core.dll','/r:System.Windows.Forms.dll','/r:System.Management.dll','/r:System.Drawing.dll')
    & .\icon.ps1
    & $compiler @opts /win32icon:scanner.ico /target:winexe /out:..\ScanFolder.exe Main.cs Sharing.cs Accounts.cs
    if ($LASTEXITCODE) { throw 'EXE compilation failed' }
    & $compiler @opts /win32icon:scanner.ico /target:exe /main:ScanFolder.Tests /out:Checks.exe Main.cs Sharing.cs Accounts.cs Tests.cs
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
} finally { Pop-Location }
