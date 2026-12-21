import React,{useState,useEffect} from "react";
import {createRoot} from "react-dom/client";
import "./style.css";
import Network from "./Network.jsx";
import Security from "./Security.jsx";

import {Portal,Access,Pulse} from "./Hub.jsx";
import {Field,Glyph} from "./Field.jsx";
import "./orbit.css";
const kinds=["Router","Switch","Firewall","Physical server","Virtual machine","Cloud resource","Network service","Endpoint"];
const scenarios=["Device outage","High latency","Packet loss","Service interruption","Recovery"];
async function api(path,body) {
  const options=body===undefined?{}:{method:"POST",headers:{"Content-Type":"application/json","X-CloudOps-Request":"1"},body:JSON.stringify(body)};
  const res=await fetch("/api/"+path,options);
  if(!res.ok && (res.status===400||res.status===409)){const detail=await res.clone().json().catch(()=>null);if(detail?.error)throw Object.assign(new Error(detail.error),{status:res.status})}
  if(!res.ok) throw Object.assign(new Error(res.status===401?"Sign-in unsuccessful or session expired.":res.status===403?"Your role cannot perform this action.":res.status===404?"This resource is no longer available.":res.status===409?"This record changed. Refresh before trying again.":res.status===400?"Check the form values and selected scenario.":"Request unavailable. Please try again."),{status:res.status});
  return res.status===204?null:res.json();
}
function Brand(){return <div className="brand"><b aria-hidden="true">M</b><span>Mzansi <strong>CloudOps</strong><small>365</small></span></div>}
function App(){
  const [spaces,setSpaces]=useState(null),[tenant,T]=useState(""),[name,N]=useState(""),[busy,B]=useState(true),[error,E]=useState(""),[theme,H]=useState(localStorage.getItem("p2-theme")||"light");
  useEffect(()=>{document.documentElement.dataset.theme=theme;localStorage.setItem("p2-theme",theme)},[theme]);
  async function session(){const [list,p]=await Promise.all([api("workspaces"),api("profile")]); N(p.name);T(list[0]?.id||"");setSpaces(list)}
  async function run(fn,initial=false){B(true);E("");try{await fn()}catch(e){if(e.status===401)setSpaces(null);if(!(initial&&e.status===401))E(e.message)}finally{B(false)}}
  useEffect(()=>{run(session,true)},[]);
  const [paused,pause]=useState(()=>localStorage.getItem("p2-motion")==="off");
  useEffect(()=>{localStorage.setItem("p2-motion",paused?"off":"on")},[paused]);
  const toggle=<div className="display-options"><button type="button" className="quiet motion-button" onClick={()=>pause(!paused)}>{paused?"Play motion":"Pause motion"}</button><button className="quiet" onClick={()=>H(theme==="light"?"dark":"light")}>{theme==="light"?"Dark theme":"Light theme"}</button></div>;
  if(spaces===null)return <Portal {...{Brand,api,run,session,busy,error,toggle,paused}}/>;
  return <Console key={tenant} {...{spaces,tenant,name,toggle,paused,error,busy}} switchTenant={T} logout={all=>run(async()=>{await api(all===true?"session/logout-all":"session/logout",{});setSpaces(null)})} expired={()=>{setSpaces(null);E("Session expired. Please sign in again.")}}/>;
}
function Console({spaces,tenant,name,toggle,paused,error,busy,switchTenant,logout,expired}){
 const [page,P]=useState("Overview"),[summary,S]=useState(null),[assets,A]=useState([]),[working,W]=useState(false),[problem,F]=useState(""),[search,Q]=useState(""),[kind,K]=useState(""),[editor,D]=useState(null),[selected,U]=useState(""),[scenario,V]=useState("Device outage"),[collapsed,C]=useState(false);
 const space=spaces.find(x=>x.id===tenant),canWrite=["TenantAdministrator","ITAdministrator","NetworkEngineer"].includes(space?.role);
 const base="operations/"+tenant+"/";
 async function refresh(){const [s,a]=await Promise.all([api(base+"dashboard"),api(base+"assets")]);S(s);A(a);U(id=>a.some(x=>x.id===id)?id:a[0]?.id||"")}
 async function run(fn){W(true);F("");try{await fn()}catch(e){if(e.status===401)expired();else F(e.message)}finally{W(false)}}
 useEffect(()=>{if(tenant)run(refresh)},[tenant]);
 async function change(path,body){await api(base+path,body);D(null);await refresh()}
 const current=assets.find(a=>a.id===selected),shown=assets.filter(a=>(!kind||a.kind===kind)&&(a.name+" "+a.location).toLowerCase().includes(search.toLowerCase()));
 const navigation=["Overview","Inventory","Simulation","Network","Security","Account",...(space?.role==="TenantAdministrator"?["Team"]:[])];
 return <div data-motion={paused?"off":"on"} className={"shell "+(collapsed?"collapsed":"")}><Field quiet paused={paused}/><aside><Brand/><nav aria-label="Workspace">{navigation.map((v,i)=><button key={v} aria-label={v} aria-current={page===v?"page":undefined} title={v} onClick={()=>{P(v);D(null)}}><Glyph index={i}/><span>{v}</span></button>)}</nav><button className="fold" onClick={()=>C(!collapsed)} aria-label="Toggle sidebar">{collapsed?"»":"« Collapse"}</button></aside><div className="right"><header><label className="org">Organization<select value={tenant} onChange={e=>switchTenant(e.target.value)}>{spaces.map(w=><option key={w.id} value={w.id}>{w.name}</option>)}</select></label><div className="profile"><span>{name}<small>{space?.role.replace(/([a-z])([A-Z])/g,"$1 $2")}</small></span>{toggle}<button className="quiet" disabled={busy} onClick={()=>logout(false)}>Sign out</button>
<button className="quiet revoke" disabled={busy} onClick={()=>{
  if(window.confirm("Sign out of all sessions for "+name+", including this one? You will need to sign in again.")) logout(true)
}}>Sign out everywhere</button></div></header><main className="content" key={page}><div className="heading"><div><p className="crumb">Workspace / {page}</p><h1>{page==="Overview"?"Operations overview":page==="Inventory"?"Infrastructure inventory":page==="Network"?"Network workspace":page==="Security"?"Security operations":page==="Account"?"Account security":page==="Team"?"Team access":"Monitoring simulation"}</h1></div>{tenant&&!["Account","Team"].includes(page)&&<button className="quiet" disabled={working} onClick={()=>run(refresh)}>↻ Refresh</button>}</div>
 {(problem||error)&&<p role="alert">{problem||error}</p>}{working&&<p role="status">Loading workspace…</p>}{!tenant&&<p>No active memberships.</p>}
 {["Account","Team"].includes(page)&&<Access key={page} {...{tenant,expired,api,name}} team={page==="Team"}/>}
 {page==="Overview"&&summary&&space&&<><Pulse {...{summary,assets,space,api}} open={P}/><p className="source">Simulated telemetry · Current snapshot</p><div className="metrics">{[["Infrastructure assets",summary.total],["Online devices",summary.online],["Offline devices",summary.offline],["Active alerts",summary.alerts],["Service availability",summary.availability==null?"—":summary.availability+"%"],["Healthy resources",summary.healthy+" / "+summary.total],["Mean latency",summary.latency==null?"—":summary.latency+" ms"]].map(([label,value])=><article key={label}><small>{label}</small><strong>{value}</strong></article>)}</div><div className="insights"><section className="panel"><h2>Fleet composition</h2>{kinds.map(k=>{const count=assets.filter(a=>a.kind===k).length;return <div className="measure" key={k}><span>{k}</span><meter aria-label={k} min="0" max={Math.max(1,assets.length)} value={count}/><b>{count}</b></div>})}</section><section className="panel"><h2>Active alerts</h2>{summary.networkAlerts?.map((msg,i)=><div className="event" key={i}><i>▲</i>{msg}</div>)}{summary.alerts===0?<p className="empty">All resources are healthy.</p>:assets.filter(a=>a.state!=="Online"||a.loss>0||a.latency>=100).map(a=><div className="event" key={a.id}><i>▲</i><div><b>{a.name}</b><small>{[a.state!=="Online"&&a.state,a.loss>0&&a.loss+"% packet loss",a.latency>=100&&a.latency+" ms latency"].filter(Boolean).join(" · ")}</small></div></div>)}</section></div><section className="panel"><h2>Recent activity</h2>{summary.activity.length===0?<p>No activity yet.</p>:summary.activity.map(e=><div className="event" key={e.id}><i>●</i><div><b>{e.assetName}</b><small>{e.action} · {e.actor}</small></div><time>{new Date(e.at).toLocaleString()}</time></div>)}</section></>}
 {page==="Inventory"&&<section className="panel"><div className="bar"><input aria-label="Search inventory" placeholder="Search name or location" value={search} onChange={e=>Q(e.target.value)}/><select aria-label="Filter asset type" value={kind} onChange={e=>K(e.target.value)}><option value="">All types</option>{kinds.map(k=><option key={k}>{k}</option>)}</select>{canWrite&&<button onClick={()=>D({name:"",kind:kinds[0],location:""})}>+ Add asset</button>}</div>
 {editor&&<form key={editor.id||"new"} className="edit" onSubmit={e=>{e.preventDefault();const fields=Object.fromEntries(new FormData(e.currentTarget));run(()=>change(editor.id?"assets/"+editor.id+"/edit":"assets",{...fields,revision:editor.revision||"00000000-0000-0000-0000-000000000000"}))}}><h2>{editor.id?"Edit asset":"New asset"}</h2><label>Name<input name="name" defaultValue={editor.name} maxLength="120" required/></label><label>Type<select name="kind" defaultValue={editor.kind}>{kinds.map(k=><option key={k}>{k}</option>)}</select></label><label>Location<input name="location" defaultValue={editor.location} maxLength="120" required/></label><button disabled={working}>Save asset</button> <button type="button" className="quiet" onClick={()=>D(null)}>Cancel</button></form>}
 <div className="scroll"><table><thead><tr>{["Asset","Type","Location","State",""].map((x,i)=><th key={i}>{x}</th>)}</tr></thead><tbody>{shown.map(a=><tr key={a.id}><td><b>{a.name}</b></td><td>{a.kind}</td><td>{a.location}</td><td>{a.state}</td><td>{canWrite&&<><button className="link" onClick={()=>D(a)}>Edit</button><button className="link" disabled={working} onClick={()=>{if(confirm("Remove "+a.name+"?"))run(()=>change("assets/"+a.id+"/remove",{revision:a.revision}))}}>Remove</button></>}</td></tr>)}</tbody></table></div>{shown.length===0&&<p>No matching assets.</p>}</section>}
 {page==="Security"&&tenant&&<Security {...{base,api,assets,expired}} canWrite={["TenantAdministrator","ITAdministrator"].includes(space?.role)}/>}
 {page==="Network"&&tenant&&<Network {...{base,api,assets,canWrite,refresh,expired}}/>}
 {page==="Simulation"&&<section className="panel"><h2>Simulated telemetry</h2><p>Apply a scenario to a development asset. Changes appear in the overview and activity log.</p><label>Asset<select value={selected} onChange={e=>{U(e.target.value);V("Device outage")}}>{assets.map(a=><option key={a.id} value={a.id}>{a.name}</option>)}</select></label>{current&&<p>{current.state} · {current.latency} ms · {current.loss}% packet loss</p>}<label>Scenario<select value={scenario} onChange={e=>V(e.target.value)}>{scenarios.filter(s=>s!=="Service interruption"||current?.kind==="Network service").map(s=><option key={s}>{s}</option>)}</select></label>{canWrite?<button disabled={working||!current} onClick={()=>run(()=>change("assets/"+selected+"/simulate",{revision:current.revision,scenario}))}>Apply simulation</button>:<p>Read-only workspace access.</p>}</section>}
 </main></div></div>
}
createRoot(document.getElementById("root")).render(<App/>);
