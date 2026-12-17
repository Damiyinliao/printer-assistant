$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $opts = @('/nologo','/optimize+','/platform:anycpu','/codepage:65001','/r:System.Core.dll','/r:System.Windows.Forms.dll','/r:System.Management.dll','/r:System.Drawing.dll')
    $sdk = Join-Path $PSScriptRoot 'sdk'
    New-Item -ItemType Directory -Path $sdk -Force | Out-Null
    $pkg = Join-Path $sdk 'sdk.zip'
    if(!(Test-Path $pkg)){
        Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.3405.78/microsoft.web.webview2.1.0.3405.78.nupkg' -OutFile $pkg
    }
    if((Get-FileHash $pkg).Hash -ne 'D035807B2AABA871E8C014759626F566E96934E6CE6F0587056EE81D5228C373'){throw 'SDK hash mismatch'}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip=[IO.Compression.ZipFile]::OpenRead($pkg)
    try {
        foreach($key in 'Core','WinForms','x86','x64'){
            $id="Microsoft.Web.WebView2.$key"
            if($key -like 'x*'){
                $entry="runtimes/win-$key/native/WebView2Loader.dll"
                $id=if($key -eq 'x86'){'loader32'}else{'loader64'}
            }else{
                $entry="lib/net462/$id.dll"
                $opts+="/r:sdk\$id.dll"
            }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($entry),"$sdk\$id.dll",$true)
            $opts+="/resource:sdk\$id.dll,$id"
        }
    }finally{$zip.Dispose()}
    $opts+=@('/r:System.Web.Extensions.dll','/resource:..\Aurora-SMB\edit.js,edit.js','/resource:fill.js,fill.js')
    & .\icon.ps1
    & $compiler @opts /win32icon:scanner.ico /target:winexe /out:..\ScanFolder.exe Bundle.cs Printer.cs Main.cs Sharing.cs Accounts.cs
    if ($LASTEXITCODE) { throw 'EXE compilation failed' }
    & $compiler @opts /win32icon:scanner.ico /target:exe /main:ScanFolder.Tests /out:Checks.exe Bundle.cs Printer.cs Main.cs Sharing.cs Accounts.cs Tests.cs BrowserTest.cs
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
} finally { Pop-Location }
