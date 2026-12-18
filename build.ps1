$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $sources = @("M110VoiceBridge.cs","ICoder.cs","LzmaBase.cs","LzmaDecoder.cs","LzOutWindow.cs","RangeCoder.cs","RangeCoderBit.cs","RangeCoderBitTree.cs")
    $dist = New-Item -ItemType Directory -Path "bin" -Force
    $temp = New-Item -ItemType Directory -Path (Join-Path $dist.FullName ([Guid]::NewGuid().ToString("N")))
    $exe = Join-Path $temp.FullName "M110VoiceBridge.exe"
    & $compiler /nologo /codepage:65001 /platform:x64 /target:winexe /win32icon:mic.ico "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
    $v = [Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
    if ($env:GITHUB_REF_TYPE -eq "tag" -and $env:GITHUB_REF_NAME -ne "v$v") { throw "Tag must be v$v" }
    Copy-Item -LiteralPath "安装与使用.txt" -Destination (Join-Path $temp.FullName "先读我.txt")
    (Get-FileHash $exe -Algorithm SHA256).Hash + "  M110VoiceBridge.exe" | Set-Content (Join-Path $temp.FullName "SHA256.txt") -Encoding ascii
    $zip = Join-Path $dist.FullName "M110VoiceBridge-$v-Win-x64.zip"
    Compress-Archive -Path (Join-Path $temp.FullName "*") -DestinationPath $zip -Force
    Write-Output $zip
} finally { Pop-Location }
