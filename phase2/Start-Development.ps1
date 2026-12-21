[CmdletBinding()]
param([switch]$NewOrganization,[switch]$TestCatalog,[switch]$BuildOnly,[switch]$Review,[ValidateSet('jhb.admin','pta.admin','cpt.admin','jhb.viewer','pta.viewer','cpt.viewer')][string]$CopyPasswordFor)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot\..").Path
$env:DOTNET_CLI_HOME="$root\.local\dotnet"
$env:NUGET_PACKAGES="$root\.local\packages"
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
$env:npm_config_cache="$root\.local\npm"
$env:MZANSI_PHASE2_TEST=if($TestCatalog){'1'}else{'0'}
$directory=Join-Path $PSScriptRoot ('.local\credentials-'+$env:MZANSI_PHASE2_TEST)
[void][IO.Directory]::CreateDirectory($directory)
if($CopyPasswordFor){
 $cred=Import-Clixml -LiteralPath (Join-Path $directory "$CopyPasswordFor.xml")
 Set-Clipboard -Value $cred.GetNetworkCredential().Password
 return
}
$port=if($TestCatalog){7453}else{7443}
$target=if($TestCatalog){'bin\soc-qa'}else{'bin\release-dev'}
function Show-ReviewLogin {
 $reviewCredential=Import-Clixml -LiteralPath (Join-Path $directory 'jhb.admin.xml')
 Set-Clipboard -Value $reviewCredential.GetNetworkCredential().Password
 Write-Host "Open https://localhost:$port and sign in as jhb.admin. Its synthetic password is on your clipboard."
}
if(!$BuildOnly -and [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Where({$_.Port -eq $port})){
 $owners=@(Get-NetTCPConnection -State Listen -LocalPort $port | Select-Object -ExpandProperty OwningProcess -Unique)
 $expected=Join-Path $PSScriptRoot "Api\$target\Operations.dll"
 if($owners.Count -eq 1){
  $process=Get-CimInstance Win32_Process -Filter "ProcessId=$($owners[0])"
  $accepted=Join-Path $PSScriptRoot 'Api\bin\soc-dev\Operations.dll'
  if(!$TestCatalog -and $process.Name -eq 'dotnet.exe' -and $process.CommandLine.Contains($accepted) -and $process.CommandLine.TrimEnd().EndsWith("--urls https://localhost:7443")){
   Write-Host 'The accepted Phase 4 host is running. Stop that host before launching the release candidate.'
   if($Review){Show-ReviewLogin}
   return
  }
  if($process.Name -eq 'dotnet.exe' -and $process.CommandLine.Contains($expected) -and $process.CommandLine.TrimEnd().EndsWith("--urls https://localhost:$port")){
   if($Review){Show-ReviewLogin}else{Write-Host "Already running at https://localhost:$port"}
   return
  }
 }
 throw "Port $port is occupied by another host. Stop that development host before launching."
}
Push-Location "$PSScriptRoot\Api"
try {
 $client=Join-Path $PSScriptRoot 'client'
 $lockHash=(Get-FileHash -LiteralPath "$client\package-lock.json").Hash
 $marker=Join-Path $client 'node_modules\.installed-lock'
 if(!(Test-Path -LiteralPath $marker) -or (Get-Content -LiteralPath $marker -Raw).Trim() -ne $lockHash){
  npm.cmd --prefix $client ci --ignore-scripts --no-fund --no-update-notifier
  if($LASTEXITCODE){throw 'Client restore failed'}
  Set-Content -LiteralPath $marker -Value $lockHash
 }
 node "$PSScriptRoot\client\build.mjs"
 if($LASTEXITCODE){throw 'Client build failed'}
 dotnet build Operations.csproj -c Release -m:1 -p:UseSharedCompilation=false -o $target
 if($LASTEXITCODE){throw 'API build failed'}
 $app=(Resolve-Path (Join-Path $target 'Operations.dll')).Path
 $dbName=if($TestCatalog){'MzansiPhase2QA'}else{'MzansiPhase2Dev'}
 $existingCatalog=Test-Path (Join-Path $PSScriptRoot ".local\data\$dbName*.mdf")
 try {
  foreach($city in 'jhb','pta','cpt'){foreach($role in 'admin','viewer'){
   $name="$city.$role"
   $path=Join-Path $directory "$name.xml"
   if(!(Test-Path -LiteralPath $path)){
    if($existingCatalog){throw "Existing catalog requires the original encrypted credential file for $name."}
    $password=ConvertTo-SecureString (([guid]::NewGuid().ToString('N'))+'aA!') -AsPlainText -Force
    [Management.Automation.PSCredential]::new($name,$password) | Export-Clixml -LiteralPath $path
   }
   $cred=Import-Clixml -LiteralPath $path
   [Environment]::SetEnvironmentVariable("P2_${city}_$role",$cred.GetNetworkCredential().Password)
  }}
  if($NewOrganization){
   if($TestCatalog){throw 'Use the development catalog to create an organisation.'}
   $env:MZANSI_V2_NEW_ORG=Read-Host 'Organisation name'
   if([string]::IsNullOrWhiteSpace($env:MZANSI_V2_NEW_ORG)){throw 'Enter an organisation name.'}
   $env:MZANSI_V2_OWNER=Read-Host 'New administrator username'
   $sec=Read-Host 'New lab password (14+ characters, mixed case, number and symbol)' -AsSecureString
   $env:MZANSI_V2_SECRET=([Management.Automation.PSCredential]::new('local',$sec)).GetNetworkCredential().Password
  }
  dotnet $app --init
  if($LASTEXITCODE){throw 'Development initialization failed'}
 } finally {
  $env:MZANSI_V2_NEW_ORG=$null
  $env:MZANSI_V2_OWNER=$null
  $env:MZANSI_V2_SECRET=$null
  foreach($city in 'jhb','pta','cpt'){foreach($role in 'admin','viewer'){[Environment]::SetEnvironmentVariable("P2_${city}_$role",$null)}}
 }
 if(!$BuildOnly){
  if($Review){Show-ReviewLogin}
  dotnet $app --urls "https://localhost:$port"
  if($LASTEXITCODE){throw 'Development host exited unsuccessfully'}
 }
} finally {Pop-Location}
