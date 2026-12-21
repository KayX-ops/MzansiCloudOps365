# Run from a second Windows PowerShell while the V2 development host is running.
$ErrorActionPreference='Stop'
$base='https://localhost:7443/api'
$headers=@{'X-CloudOps-Request'='1'}
function Invoke-LabLogin([string]$Name) {
  $cred=Import-Clixml -LiteralPath "$PSScriptRoot\.local\credentials-0\$Name.xml"
  $body=@{username=$Name;password=$cred.GetNetworkCredential().Password} | ConvertTo-Json
  $session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
  $reply=Invoke-RestMethod "$base/session" -Method Post -Headers $headers -WebSession $session -Body $body -ContentType 'application/json'
  if($reply.requiresCode){throw 'Use a fresh, unenrolled V2 lab for these tests.'}
  return $session
}
function Assert-LabDenied($Session,[string]$Route,[int]$Status){
 try {Invoke-RestMethod "$base/$Route" -WebSession $Session | Out-Null}
 catch {if([int]$_.Exception.Response.StatusCode -eq $Status){return};throw}
 throw "Unexpected access to $Route"
}
$admin=Invoke-LabLogin 'jhb.admin'
$other=Invoke-LabLogin 'jhb.admin'
$viewer=Invoke-LabLogin 'jhb.viewer'
$jhb='10000000-0000-4000-8000-000000000001'
$pta='10000000-0000-4000-8000-000000000002'
$team=Invoke-RestMethod "$base/access/$jhb/team" -WebSession $admin
if($team.members.Count -lt 2){throw 'Expected at least two Johannesburg members'}
Assert-LabDenied $viewer "access/$jhb/team" 404
Assert-LabDenied $admin "access/$pta/team" 404
Assert-LabDenied $admin "workspaces/$pta" 404
Invoke-RestMethod "$base/session/logout-all" -WebSession $admin -Method Post -Headers $headers | Out-Null
Assert-LabDenied $other 'access/me' 401
Invoke-RestMethod "$base/access/me" -WebSession $viewer | Out-Null
Invoke-RestMethod "$base/session/logout" -WebSession $viewer -Method Post -Headers $headers | Out-Null
Write-Host 'PASS: team permissions, tenant isolation, session revocation and unaffected viewer.'
