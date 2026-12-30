$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
function Invoke-DotNetChecked {
    & dotnet @args
    if($LASTEXITCODE -ne 0){throw "dotnet $args exited $LASTEXITCODE"}
}

$root=(Get-Location).Path
$out=Join-Path $root 'dist'
[IO.Directory]::CreateDirectory($out) | Out-Null
$stage=Join-Path $out ([guid]::NewGuid().ToString())
$zip=Join-Path $out 'NetMeter-v0.2-win-x64.zip'
$tmp="$stage.zip"
$dbName='dbip-country-lite-2026-12.mmdb'
$expected='83D74F5DDEDE7AA8A842E4025318F5428E06DB969593A9210B92C80B17C09C1D'
$db=Join-Path $root $dbName
Add-Type -AssemblyName System.IO.Compression.FileSystem
$previous=$env:NETMETER_RELEASE_DB
# Per-build key, used only to bind the file list to this build, not to authenticate the publisher.
$signer=[System.Security.Cryptography.RSACng]::new(2048)
try {
    if(!(Test-Path -LiteralPath $db)){
        $db=Join-Path $out $dbName
        if(!(Test-Path -LiteralPath $db)){
            $client=[Net.WebClient]::new()
            try { $bytes=$client.DownloadData("https://download.db-ip.com/free/$dbName.gz") }
            finally { $client.Dispose() }
            $gz=[IO.Compression.GZipStream]::new([IO.MemoryStream]::new($bytes),[IO.Compression.CompressionMode]::Decompress)
            $buffer=[IO.MemoryStream]::new()
            try {
                $chunk = [byte[]]::new(65536)
                while (($read = $gz.Read($chunk,0,$chunk.Length)) -gt 0) {
                    if ($buffer.Length + $read -gt 8412283) { throw "Unexpected DB-IP size" }
                    $buffer.Write($chunk,0,$read)
                }
                $buffer.Position=0
                if((Get-FileHash -InputStream $buffer).Hash -ne $expected){throw 'Unexpected DB-IP download'}
                [IO.File]::WriteAllBytes($db,$buffer.ToArray())
            } finally { $gz.Dispose(); $buffer.Dispose() }
        }
    }
    if((Get-FileHash -LiteralPath $db).Hash -ne $expected){throw "Unexpected database $db"}
    $env:NETMETER_RELEASE_DB=$db
    Invoke-DotNetChecked restore NetMeter.slnx -r win-x64 --locked-mode
    Invoke-DotNetChecked build NetMeter.slnx -c Release --no-restore
    Invoke-DotNetChecked test Tests/Tests.csproj -c Release --no-build --no-restore
    $publicKey=[BitConverter]::ToString($signer.ExportParameters($false).Modulus).Replace("-","")
    Invoke-DotNetChecked publish "-p:StartupPublicKey=$publicKey" NetMeter/NetMeter.csproj -c Release -r win-x64 --self-contained true --no-restore -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -o $stage
    $frameworks=(Get-Content (Join-Path $stage "NetMeter.runtimeconfig.json") -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks
    if($frameworks.Count -ne 2 -or ($frameworks | Where-Object { [version]$_.version -lt [version]"10.0.16" })){throw "Unpatched runtime"}
    Copy-Item -LiteralPath 'licenses' -Destination $stage -Recurse
    Copy-Item -LiteralPath 'USER-GUIDE.txt',$db -Destination $stage
    $files=[ordered]@{}
    foreach($file in Get-ChildItem -LiteralPath $stage -File -Recurse){
        $name=$file.FullName.Substring($stage.Length+1).Replace("\","/")
        $files[$name]=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    $manifest=[Text.Encoding]::UTF8.GetBytes(($files | ConvertTo-Json -Compress))
    $signature=$signer.SignData($manifest,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes((Join-Path $stage "startup-files.json"),$manifest)
    [IO.File]::WriteAllBytes((Join-Path $stage "startup-files.sig"),$signature)
    [IO.Compression.ZipFile]::CreateFromDirectory($stage,$tmp,[IO.Compression.CompressionLevel]::Optimal,$false)
    $archive=[IO.Compression.ZipFile]::OpenRead($tmp)
    try{
        foreach($file in 'NetMeter.exe','coreclr.dll','PresentationFramework.dll','NetMeter.dll','SharpPcap.dll','USER-GUIDE.txt','licenses/Components.txt','licenses/DB-IP.txt','startup-files.json','startup-files.sig',$dbName){
            if(!$archive.GetEntry($file) -and !$archive.GetEntry($file.Replace('/','\'))){throw "Missing $file"}
        }
        foreach($entry in $archive.Entries){
            if($entry.FullName -ceq $dbName){
                $stream=$entry.Open()
                try{if((Get-FileHash -InputStream $stream).Hash -ne $expected){throw 'Invalid bundled MMDB'}}
                finally{$stream.Dispose()}
            }elseif($entry.Name -match '(\.mmdb|\.db.*|\.pdb|\.key|\.pcap.*|wpcap.dll|packet.dll|settings.json|npcap.*)$' -and $entry.Name -ne 'MaxMind.Db.dll'){throw "Unexpected file $entry"}
        }
        Write-Host "Verified $($archive.Entries.Count) files"
    }finally{$archive.Dispose()}
    Move-Item -LiteralPath $tmp -Destination $zip -Force
    $hash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    "$hash  $(Split-Path $zip -Leaf)" | Set-Content "$zip.sha256" -Encoding ASCII
    Write-Host "$zip $hash"
}finally{
    $signer.Dispose()
    $env:NETMETER_RELEASE_DB=$previous
    if((Test-Path -LiteralPath $stage) -and ((Resolve-Path -LiteralPath $stage).Path -eq $stage) -and ((Split-Path $stage -Parent) -eq $out)){
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
