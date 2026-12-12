# Invoked by Test-Operations inside its authenticated local QA host.
$networkUrl="$base/network"
$inventory=@(Call $admin "$base/assets" 200)
$configText=($inventory | ConvertTo-Json -Compress) | node --input-type=module -e "import {routedLab} from './phase2/client/network-template.mjs';let s='';for await(const c of process.stdin)s+=c;console.log(JSON.stringify(routedLab(JSON.parse(s))));"
if($LASTEXITCODE){throw 'Network fixture could not use QA inventory'}
$original=Call $admin $networkUrl 200
$script:revision=$original.revision
function Save-Net($config,$status=200){
 $result=Call $admin $networkUrl $status @{config=$config;revision=$script:revision}
 if($status -eq 200){$script:revision=$result.revision}
}
function Fixture {return ($configText | ConvertFrom-Json)}
function Echo-Net($cfg,$expected,$reason=''){
 $src=$cfg.ports[0].id
 $r=Call $viewer "$networkUrl/probe?source=$src&destination=10.30.0.10" 200
 Check ($r.success -eq $expected -and $r.reason.Contains($reason)) "Unexpected simulated result: $($r.reason)"
 return $r
}
$extra=$null
try{
 $cfg=Fixture
 Call $empty $networkUrl 401
 Call $other $networkUrl 404
 Call $other $networkUrl 404 @{revision=$script:revision;config=$cfg}
 Call $viewer $networkUrl 403 @{revision=$script:revision;config=$cfg}
 Save-Net $cfg
 Call $admin $networkUrl 409 @{revision=$original.revision;config=$cfg}
 $r=Echo-Net $cfg $true
 Check ($r.forward.path.Count -eq 5 -and $r.forward.path[2].decision.Contains('Static 10.30.0.0/24') -and $r.reply.path[1].decision.Contains('Static 0.0.0.0/0')) 'Forwarding path or return default route mismatch'
 $view=Call $viewer $networkUrl 200
 Check ($view.ranges[1].network -eq '192.0.2.0' -and $view.ranges[1].broadcast -eq '192.0.2.3' -and $view.ranges[1].first -eq '192.0.2.1' -and $view.ranges[1].last -eq '192.0.2.2') 'IPv4 range mismatch'
 $cfg.subnets+=@{vlan=10;cidr='198.51.100.0/31'},@{vlan=10;cidr='198.51.100.2/32'}
 Save-Net $cfg
 $view=Call $viewer $networkUrl 200
 Check ($view.ranges[3].last -eq '198.51.100.1' -and $view.ranges[4].first -eq $view.ranges[4].last) 'Point-to-point or host prefix mismatch'
 foreach($invalid in '10.10.0.1/24','192.0.2.0/33','999.0.0.0/8','10.10.0.0/25'){
  $cfg=Fixture; $cfg.subnets+=@{vlan=10;cidr=$invalid};Save-Net $cfg 400
 }
 $cfg=Fixture; $cfg.ports[0].address='10.10.0.1';Save-Net $cfg 400
 $cfg=Fixture; $cfg.ports[0].address='10.10.0.255';Save-Net $cfg 400
 $cfg=Fixture; $cfg.ports[1].mode='trunk';$cfg.ports[1].vlans=@(10,999);Save-Net $cfg 400
 $foreignAsset=@(Call $other "operations/$foreign/assets" 200)[0]
 $cfg=Fixture; $cfg.ports[0].device=$foreignAsset.id;Save-Net $cfg 400
 $cfg=Fixture; $cfg.ports[1].vlans=@(20);Save-Net $cfg;$null=Echo-Net $cfg $false 'unreachable'
 $cfg=Fixture; $cfg.ports[0].gateway='10.10.0.99';Save-Net $cfg;$null=Echo-Net $cfg $false 'unreachable'
 $cfg=Fixture; $cfg.routes=@($cfg.routes[1]);Save-Net $cfg;$null=Echo-Net $cfg $false 'No usable route'
 $cfg=Fixture; $cfg.routes=@($cfg.routes[0]);Save-Net $cfg;$null=Echo-Net $cfg $false 'Return path'
 $cfg=Fixture; $cfg.routes+=@{device=$cfg.ports[6].device;cidr='10.30.0.10/32';nextHop='192.0.2.1'}
 Save-Net $cfg;$r=Echo-Net $cfg $false 'Routing loop'
 Check (($r.forward.path.decision -join ' ').Contains('/32')) 'Longest prefix selection failed'
 $cfg=Fixture; $cfg.ports[3].enabled=$false;Save-Net $cfg;$null=Echo-Net $cfg $false
 $cfg=Fixture; $cfg.links[0].up=$false;Save-Net $cfg;$null=Echo-Net $cfg $false
 $d=Call $admin "$base/dashboard" 200
 Check ($d.networkAlerts.Count -ge 2 -and $d.activity[0].action -eq 'Link failure') 'Monitored path/link dashboard integration failed'
 $cfg.links[0].up=$true;Save-Net $cfg;$null=Echo-Net $cfg $true
 $extra=Call $admin "$base/assets" 200 @{name='QA transit switch';kind='Switch';location='QA'}
 $newPorts=foreach($label in 'Uplink','Downlink'){@{id=[guid]::NewGuid().ToString();device=$extra.id;name=$label;mode='access';vlans=@(10);address='';gateway='';enabled=$true}}
 $cfg.ports+=$newPorts;$cfg.ports[2].mode='trunk';$newPorts[0].mode='trunk';$newPorts[0].vlans=@(10,20)
 $cfg.links[1].b=$newPorts[0].id;$cfg.links+=@{a=$newPorts[1].id;b=$cfg.ports[3].id;up=$true}
 Save-Net $cfg;$null=Echo-Net $cfg $true
 $newPorts[0].vlans=@(20);Save-Net $cfg;$null=Echo-Net $cfg $false
 $cfg=Fixture;Save-Net $cfg
 # Change only QA fixtures that can be returned to their prior state by Recovery.
 $temporary=Call $admin "$base/assets" 200 @{name='QA forwarding router';kind='Router';location='QA'}
 try {
  $cfg.ports[3].device=$temporary.id;$cfg.ports[4].device=$temporary.id;$cfg.routes[0].device=$temporary.id;Save-Net $cfg
  $baseline=Echo-Net $cfg $true
  foreach($scenario in 'High latency','Packet loss','Device outage','Recovery'){
   $temporary=Call $admin "$base/assets/$($temporary.id)/simulate" 200 @{scenario=$scenario;revision=$temporary.revision}
   $r=Echo-Net $cfg ($scenario -ne 'Device outage')
   if($scenario -eq 'High latency'){Check ($r.roundTripMs -gt $baseline.roundTripMs) 'Simulated latency failed'}
   if($scenario -eq 'Packet loss'){Check ($r.lossPercent -gt 0) 'Modeled delivery loss failed'}
  }
 }finally{Save-Net (Fixture);$null=Call $admin "$base/assets/$($temporary.id)/remove" 200 @{revision=$temporary.revision}}
 Save-Net @{vlans=@();subnets=@();ports=@();links=@();routes=@();watches=@()}
 $qaCredential=Import-Clixml -LiteralPath "$PSScriptRoot\.local\credentials-1\jhb.admin.xml"
 $qaCredential.GetNetworkCredential().Password | node "$PSScriptRoot\Test-UI.mjs"
 if($LASTEXITCODE){throw 'Browser workflow failed'}
 Write-Output 'PASS: IPv4, VLANs, trunks, longest prefix, default route, return path, routing loop, outages, recovery, isolation, monitoring and topology browser workflow.'
}finally{
 $latest=Call $admin $networkUrl 200
 $script:revision=$latest.revision
 Save-Net $original.config
 if($extra){$null=Call $admin "$base/assets/$($extra.id)/remove" 200 @{revision=$extra.revision}}
}
