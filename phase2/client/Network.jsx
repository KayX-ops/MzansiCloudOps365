import React,{useEffect,useState} from "react";
import {routedLab} from "./network-template.mjs";
import "./network.css";

function Field({title,children}) { return <label>{title}{children}</label> }
function Form({children,submit,action}) {
  return <form className="net-form" onSubmit={e=>{e.preventDefault();submit(Object.fromEntries(new FormData(e.currentTarget)))}}>{children}<button>{action}</button></form>;
}
const byId = rows => Object.fromEntries(rows.map(r=>[r.id,r]));
function Diagram({assets,config,selected,select,trace}) {
  const ports=byId(config.ports);
  const linked=new Set(config.ports.map(p=>p.device));
  // Follow the selected journey so a long edge does not pass behind an unrelated node.
  const order=new Set([...(trace?.forward.path.map(h=>h.device)??[]),...linked,selected]);
  const inventory=byId(assets);
  const nodes=Array.from(order,id=>inventory[id]).filter(Boolean);
  const positions=new Map(nodes.map((a,i)=>{
    const row=Math.floor(i/3);
    const column=row%2===0 ? i%3 : 2-i%3;
    return [a.id,{x:115+column*215,y:60+row*125}];
  }));
  const path=new Set(trace?.forward.path.map(h=>h.device));
  const edges=new Set(trace?.forward.path.slice(1).map((h,i)=>[trace.forward.path[i].device,h.device].sort().join("/")));
  const height=Math.max(120,Math.ceil(nodes.length/3)*125);
  return <div className="fabric"><svg viewBox={`0 0 670 ${height}`} aria-label="Simulated network topology">
    {config.links.map(l=>{const a=ports[l.a].device,b=ports[l.b].device;const start=positions.get(a),end=positions.get(b);
      return <line key={l.a} x1={start.x} y1={start.y} x2={end.x} y2={end.y} className={!l.up?"failed":edges.has([a,b].sort().join("/"))?"traced":""}><title>{l.up?"Connected":"Failed link"}</title></line>})}
    {nodes.map(a=>{const {x,y}=positions.get(a.id);return <g role="button" tabIndex="0" aria-label={a.name} aria-pressed={selected===a.id} key={a.id} transform={`translate(${x} ${y})`} className={path.has(a.id)?"visited":""} onClick={()=>select(a.id)} onKeyDown={e=>{if(e.key==="Enter"||e.key===" "){e.preventDefault();select(a.id)}}}>
      <rect x="-93" y="-31" width="186" height="62" rx="9"/><circle cx="-78" cy="-12" r="4" fill={a.state==="Offline"?"#e35a58":"#1ba18d"}/><text x="-66" y="-8">{a.kind}</text><text className="device-name" x="-78" y="16">{a.name.length>22?a.name.slice(0,20)+"…":a.name}</text><title>{a.name} · {a.state}</title></g>})}
  </svg></div>;
}

export default function Network({base,api,assets,canWrite,refresh,expired}) {
  const [zoom,scale]=useState(1),[focus,filter]=useState("");
  const [view,setView]=useState(null),[device,select]=useState(""),[tab,setTab]=useState("Interfaces"),[editing,edit]=useState("");
  const [error,fail]=useState(""),[busy,work]=useState(false),[trace,setTrace]=useState(null),[method,setMethod]=useState("Ping");
  const selected=assets.find(a=>a.id===device)||assets[0];
  useEffect(()=>{let alive=true;api(base+"network").then(v=>{if(alive){setView(v);setTrace(null)}}).catch(e=>{if(alive){if(e.status===401)expired();else fail(e.message)}});return ()=>{alive=false}},[base,assets]);
  async function run(fn){work(true);fail("");try{await fn()}catch(e){if(e.status===401)expired();else fail(e.message)}finally{work(false)}}
  if(!view)return <section className="panel" role={error?"alert":"status"}>{error||"Loading network configuration…"}</section>;
  const n=view.config, devices=byId(assets),ports=byId(n.ports);
  const name=id=>devices[id]?.name||"Device",portName=id=>ports[id]?name(ports[id].device)+" / "+ports[id].name:"";
  const local=n.ports.filter(p=>p.device===selected?.id),current=local.find(p=>p.id===editing);
  function save(config){return run(async()=>{await api(base+"network",{revision:view.revision,config});edit("");setTrace(null);await refresh()})}
  const replace=(key,rows)=>save({...n,[key]:rows});
  const remove=(key,i)=>replace(key,n[key].filter((_,j)=>i!==j));
  const actions=(key,i)=>canWrite&&<button className="link" onClick={()=>remove(key,i)}>Remove</button>;
  function portSave(f){
    const port={id:current?.id||crypto.randomUUID(),device:selected.id,name:f.name.trim(),mode:f.mode,vlans:f.vlans.split(",").map(s=>Number(s.trim())),enabled:f.enabled==="on",address:f.address.trim(),gateway:f.gateway.trim()};
    return replace("ports",current?n.ports.map(p=>p.id===port.id?port:p):[...n.ports,port]);
  }
  const addressed=n.ports.filter(p=>p.address);
  return <div className="network-work"><section className="panel"><div className="net-heading"><div><p className="source">Simulated WAN</p><h2>Network topology</h2></div>
    {canWrite&&!Object.values(n).some(rows=>rows.length)&&<button disabled={busy} onClick={()=>{try{save(routedLab(assets))}catch(e){fail(e.message)}}}>Build example network</button>}</div>
    <div className="bar"><label>Find a device<input type="search" value={focus} onChange={e=>filter(e.target.value)} placeholder="Name or location"/></label>
    <button className="quiet" disabled={zoom<=1} onClick={()=>scale(zoom-.5)}>−</button>
    <button className="quiet" onClick={()=>scale(1)}>{zoom*100}% · Reset</button>
    <button className="quiet" disabled={zoom>=3} onClick={()=>scale(zoom+.5)}>+</button>
    <span>{n.links.filter(l=>l.up).length} / {n.links.length} links up</span></div>
    {focus&&<div className="bar">{assets.filter(a=>(a.name+" "+a.location).toLowerCase().includes(focus.toLowerCase())).map(a=><button key={a.id} className="quiet" onClick={()=>{select(a.id);edit("");setTab("Interfaces");filter("")}}>{a.name}</button>)}</div>}
    <div className="mapwindow"><div className={"zoom"+zoom*10}><Diagram assets={assets} config={n} selected={selected?.id} select={id=>{select(id);edit("");setTab("Interfaces")}} trace={trace}/></div></div>
    <Field title="Inspect device"><select value={selected?.id||""} onChange={e=>{select(e.target.value);edit("")}}>{assets.map(a=><option key={a.id} value={a.id}>{a.name} · {a.state}</option>)}</select></Field>
  </section>
  {error&&<p role="alert">{error}</p>}
  <section className="panel"><div className="net-tabs">{["Interfaces","Address plan","Links","Routes","Diagnostics"].map(t=><button key={t} aria-pressed={tab===t} onClick={()=>setTab(t)}>{t}</button>)}</div>
  <fieldset disabled={busy}><legend>{tab}</legend>
  {tab==="Interfaces"&&<><h3>{selected?.name} interfaces</h3>{local.map(p=><div key={p.id} className="net-row"><span><b>{p.name}</b> · {p.mode} · VLAN {p.vlans.join(", ")}<small>{p.address||"Unnumbered"} · Admin {p.enabled?"up":"down"} · Operational {view.operational[p.id]?"up":"down"}</small></span>{canWrite&&<><button className="quiet" onClick={()=>edit(p.id)}>Edit</button><button className="link" onClick={()=>replace("ports",n.ports.map(q=>q.id===p.id?{...q,enabled:!q.enabled}:q))}>{p.enabled?"Shut down":"Enable"}</button><button className="link" onClick={()=>replace("ports",n.ports.filter(q=>q.id!==p.id))}>Remove</button></>}</div>)}
    {canWrite&&selected&&<div key={selected.id+editing}><Form submit={portSave} action={current?"Save interface":"Add interface"}>
      <Field title="Interface name"><input name="name" required maxLength="64" defaultValue={current?.name}/></Field><Field title="Port mode"><select name="mode" defaultValue={current?.mode}><option>access</option>{selected.kind==="Switch"&&<option>trunk</option>}</select></Field>
      <Field title="VLAN IDs (comma separated)"><input name="vlans" required defaultValue={current?.vlans.join(",")||n.vlans[0]?.number}/></Field>
      <Field title="IPv4 address"><input name="address" defaultValue={current?.address}/></Field><Field title="Default gateway"><input name="gateway" defaultValue={current?.gateway}/></Field>
      <Field title="Administratively enabled"><input type="checkbox" name="enabled" defaultChecked={current?.enabled??true}/></Field></Form>{current&&<button className="link" onClick={()=>edit("")}>Cancel edit</button>}</div>}</>}
  {tab==="Address plan"&&<><h3>VLANs</h3>{n.vlans.map((v,i)=><div className="net-row" key={v.number}><span>{v.number} · {v.name}</span>{actions("vlans",i)}</div>)}
    {canWrite&&<Form action="Add VLAN" submit={f=>replace("vlans",[...n.vlans,{number:Number(f.number),name:f.name}])}><Field title="VLAN number"><input type="number" min="1" max="4094" name="number" required/></Field><Field title="VLAN name"><input name="name" maxLength="64" required/></Field></Form>}
    <h3>IPv4 subnets</h3>{n.subnets.map((s,i)=><div className="net-row" key={s.vlan+s.cidr}><span><b>{s.cidr}</b> · VLAN {s.vlan}<small>Network {view.ranges[i].network} · Broadcast {view.ranges[i].broadcast} · Hosts {view.ranges[i].first} – {view.ranges[i].last}</small></span>{actions("subnets",i)}</div>)}
    {canWrite&&<Form action="Add subnet" submit={f=>replace("subnets",[...n.subnets,{vlan:Number(f.vlan),cidr:f.cidr}])}><Field title="VLAN"><select name="vlan">{n.vlans.map(v=><option key={v.number} value={v.number}>{v.name}</option>)}</select></Field><Field title="Network CIDR"><input required name="cidr" placeholder="192.0.2.0/30"/></Field></Form>}</>}
  {tab==="Links"&&<>{n.links.map((l,i)=><div key={l.a} className="net-row"><span>{portName(l.a)} ↔ {portName(l.b)}<small>{l.up?"Connected":"Failed"}</small></span>{canWrite&&<button className="quiet" onClick={()=>replace("links",n.links.map((q,j)=>i===j?{...q,up:!q.up}:q))}>{l.up?"Fail link":"Recover link"}</button>}{actions("links",i)}</div>)}
    {canWrite&&<Form action="Connect ports" submit={f=>replace("links",[...n.links,{a:f.a,b:f.b,up:true}])}>{["a","b"].map((side,i)=><Field key={side} title={i?"Second port":"First port"}><select required name={side}><option value="">Select free port</option>{n.ports.filter(p=>!n.links.some(l=>l.a===p.id||l.b===p.id)).map(p=><option key={p.id} value={p.id}>{portName(p.id)}</option>)}</select></Field>)}</Form>}</>}
  {tab==="Routes"&&<><h3>Connected networks</h3>{n.ports.filter(p=>p.address).map(p=><div className="net-row" key={p.id}>{portName(p.id)} · {p.address} · VLAN {p.vlans[0]}</div>)}
    <h3>Static routing table</h3>{n.routes.map((r,i)=><div className="net-row" key={r.device+r.cidr}>{name(r.device)} · {r.cidr} via {r.nextHop}{actions("routes",i)}</div>)}
    {canWrite&&<Form action="Add route" submit={f=>replace("routes",[...n.routes,f])}><Field title="Forwarding device"><select name="device">{assets.filter(a=>["Router","Firewall"].includes(a.kind)).map(a=><option value={a.id} key={a.id}>{a.name}</option>)}</select></Field><Field title="Destination CIDR"><input name="cidr" required placeholder="0.0.0.0/0"/></Field><Field title="Next hop"><input name="nextHop" required/></Field></Form>}</>}
  {tab==="Diagnostics"&&<><Form action="Run diagnostic" submit={f=>run(async()=>{setMethod(f.method);setTrace(await api(base+"network/probe?"+new URLSearchParams({source:f.source,destination:f.destination})))})}>
    <Field title="Diagnostic"><select name="method"><option>Ping</option><option>Traceroute</option></select></Field><Field title="Source interface"><select required name="source" defaultValue={n.watches[0]?.source}>{addressed.map(p=><option key={p.id} value={p.id}>{portName(p.id)} · {p.address}</option>)}</select></Field>
    <Field title="Destination IPv4"><input name="destination" required defaultValue={n.watches[0]?.destination}/></Field></Form>
    {trace&&<div className="net-result" role="status"><h3>{trace.reason}</h3><p>{trace.lossPercent}% modeled loss · {trace.roundTripMs==null?"No round trip":trace.roundTripMs+" ms RTT"}</p>{method==="Traceroute"&&<ol>{trace.forward.path.filter(h=>!h.decision.startsWith("Bridge")).map((h,i)=><li key={i}>{h.name} / {h.via} · {h.decision}</li>)}</ol>}</div>}
    <h3>Monitored paths</h3>{n.watches.map((w,i)=><div className="net-row" key={i}>{portName(w.source)} → {w.destination}{actions("watches",i)}</div>)}{canWrite&&<Form action="Monitor path" submit={f=>replace("watches",[...n.watches,f])}><Field title="Monitor source"><select name="source">{addressed.map(p=><option value={p.id} key={p.id}>{portName(p.id)}</option>)}</select></Field><Field title="Monitor destination"><input name="destination" required/></Field></Form>}</>}
  </fieldset></section></div>;
}
