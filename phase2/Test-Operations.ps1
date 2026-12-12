# Runs only against a new process connected to the isolated QA catalog.
$ErrorActionPreference='Stop'
& "$PSScriptRoot\Start-Development.ps1" -TestCatalog -BuildOnly
$api=Join-Path $PSScriptRoot 'Api'
$env:MZANSI_PHASE2_TEST='1'
$url='https://localhost:7453'
if ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Where({$_.Port -eq 7453})) {throw 'QA port is occupied'}
$hostProcess=Start-Process dotnet -ArgumentList @('bin\soc-qa\Operations.dll','--urls',$url) -WorkingDirectory $api -PassThru -WindowStyle Hidden -RedirectStandardOutput "$PSScriptRoot\.local\qa.log" -RedirectStandardError "$PSScriptRoot\.local\qa-errors.log"
function Call($session,$path,$expected,$body=$null){
 $options=@{Uri="$url/api/$path";WebSession=$session;UseBasicParsing=$true;MaximumRedirection=0;ErrorAction='Stop';TimeoutSec=20}
 if($null -ne $body){$options.Method='POST';$options.ContentType='application/json; charset=utf-8';$options.Headers=@{'X-CloudOps-Request'='1'};$options.Body=[Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $body -Depth 12 -Compress))}
 try{$r=Invoke-WebRequest @options;$status=[int]$r.StatusCode}catch{
  if(!$_.Exception.Response){throw "QA transport failure at $path ($($_.Exception.GetType().Name), $($_.Exception.Status)). Host exited: $($hostProcess.HasExited)"}
  $status=[int]$_.Exception.Response.StatusCode
 }
 if($status -ne $expected){throw "$path returned $status, expected $expected"}
 if($expected -eq 200){return (ConvertFrom-Json -InputObject $r.Content)}
}
function SignIn($name){
 $session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
 $cred=Import-Clixml -LiteralPath "$PSScriptRoot\.local\credentials-1\$name.xml"
 Call $session 'session' 204 @{username=$name;password=$cred.GetNetworkCredential().Password}
 return $session
}
function Check($condition,$message){if(!$condition){throw $message}}
try{
 for($i=0;$i -lt 40;$i++){if($hostProcess.HasExited){throw 'QA host exited'};try{Invoke-WebRequest "$url/" -UseBasicParsing -TimeoutSec 2|Out-Null;break}catch{Start-Sleep -Milliseconds 500}}
 $empty=New-Object Microsoft.PowerShell.Commands.WebRequestSession
 $own='10000000-0000-4000-8000-000000000001'
 $foreign='10000000-0000-4000-8000-000000000002'
 $base="operations/$own"
 Call $empty "$base/dashboard" 401
 $admin=SignIn 'jhb.admin'
 $csrfStatus=0
 # Windows PowerShell retains the sign-in request's headers in the WebRequestSession.
 $null=$admin.Headers.Remove('X-CloudOps-Request')
 try{
  $null=Invoke-WebRequest "$url/api/session/logout" -Method Post -WebSession $admin -UseBasicParsing -ContentType 'application/json' -Body '{}'
 }catch{$csrfStatus=[int]$_.Exception.Response.StatusCode}
 Check ($csrfStatus -eq 403) 'A missing anti-CSRF header must be denied'
 $cookies=$admin.Cookies.GetCookies([uri]$url)
 Check ($cookies['__Host-CloudOpsPhase2QA'].HttpOnly -and $cookies['__Host-CloudOpsPhase2QA'].Secure) 'Session cookie protections missing'
 Check ($null -ne $cookies['__Host-CloudOpsPhase2QA'] -and $null -eq $cookies['__Host-CloudOpsPhase2']) 'QA must use a dedicated session cookie'
 $viewer=SignIn 'jhb.viewer'
 $other=SignIn 'pta.admin'
 $cape=SignIn 'cpt.admin'
 $null=Call $cape 'operations/10000000-0000-4000-8000-000000000003/dashboard' 200
 $data=@{name='qa-'+[guid]::NewGuid().ToString('N');kind='Network service';location='QA'}
 Call $other "$base/assets" 404
 Call $other "$base/assets" 404 $data
 Call $viewer "$base/assets" 403 $data
 $before=Call $admin "$base/dashboard" 200
 $asset=Call $admin "$base/assets" 200 $data
 $path="$base/assets/$($asset.id)"
 $foreignPath="operations/$foreign/assets/$($asset.id)"
 $null=Call $other "$foreignPath/edit" 404 $data
 $data.revision=$asset.revision
 $data.location='Edited lab'
 $asset=Call $admin "$path/edit" 200 $data
 Call $admin "$path/edit" 409 $data
 $found=@(Call $admin "$base/assets?kind=Network%20service&search=$($data.name)" 200)
 Check ($found.Count -eq 1 -and $found[0].location -eq 'Edited lab') 'Search/edit failed'
 foreach($event in 'High latency','Packet loss','Device outage','Service interruption','Recovery'){
  $change=@{revision=$asset.revision;scenario=$event}
  Call $viewer "$path/simulate" 403 $change
  Call $other "$foreignPath/simulate" 404 $change
  $asset=Call $admin "$path/simulate" 200 $change
  $d=Call $admin "$base/dashboard" 200
  Check ($d.total -eq $before.total+1 -and $d.activity[0].action -eq $event) 'Dashboard/activity mismatch'
  if($event -in 'High latency','Packet loss'){
   $device=Call $admin "$base/assets?search=$($data.name)" 200
   Check ($device.latency -eq 180 -and $d.alerts -eq $before.alerts+1 -and $d.healthy -eq $before.healthy) 'Impaired device health or alert mismatch'
   if($event -eq 'Packet loss'){Check ($device.loss -eq 12) 'Packet loss telemetry mismatch'}
  }
  if($event -eq 'Device outage'){Check ($d.offline -eq $before.offline+1) 'Outage metric mismatch'}
  if($event -eq 'Service interruption'){Check ($d.availability -lt 100) 'Availability mismatch'}
  if($event -eq 'Recovery'){Check ($d.alerts -eq $before.alerts) 'Recovery mismatch'}
 }
 Call $other "$foreignPath/remove" 404 @{revision=$asset.revision}
 $null=Call $admin "$path/remove" 200 @{revision=$asset.revision}
 $d=Call $admin "$base/dashboard" 200
 Check ($d.total -eq $before.total -and $d.activity[0].action -eq 'Removed') 'Removal failed'
 & "$PSScriptRoot\Test-Security.ps1"
 & "$PSScriptRoot\Test-Network.ps1"
 Call $admin 'session/logout' 204 @{}
 Call $admin "$base/dashboard" 401
 Write-Output 'PASS: tenant-scoped CRUD, search, roles, foreign IDs, stale updates, five simulations, metrics, activity and logout.'

}finally{if(!$hostProcess.HasExited){$hostProcess.Kill();$hostProcess.WaitForExit()};$hostProcess.Dispose()}
