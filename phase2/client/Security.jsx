import React,{useState,useEffect} from "react";
import "./security.css";

const levels=["Critical","High","Medium","Low"];
const states=["Open","Investigating","Contained","Resolved"];
const fmt=t=>new Date(t).toLocaleString();
function elapsed(seconds){
  if(seconds==null)return "—";
  if(seconds<60)return seconds.toFixed(1)+" s";
  if(seconds<3600)return (seconds/60).toFixed(1)+" min";
  return (seconds/3600).toFixed(1)+" h";
}
function Badge({value}){return <span className={"soc-badge "+value.toLowerCase()}>{value}</span>}
function Options({values}){return values.map(v=><option key={v}>{v}</option>)}
function Summary({m,assetName}){
  return <><div className="metrics">{[["Security events",m.totalEvents],["Active alerts",m.activeAlerts],["Failed sign-ins",m.failedSignIns],["Affected assets",m.assets.length],["Mean time to detect",elapsed(m.mttdSeconds)],["Mean time to acknowledge",elapsed(m.mttaSeconds)],["Mean time to resolve",elapsed(m.mttrSeconds)]].map(([k,v])=><article key={k}><small>{k}</small><strong>{v}</strong></article>)}</div>
    <div className="insights"><section className="panel"><h2>Incidents by severity</h2>{levels.map(s=><div className="measure" key={s}><Badge value={s}/><meter aria-label={s} value={m.severity[s]} max={Math.max(1,...Object.values(m.severity))}/><b>{m.severity[s]}</b></div>)}</section>
    <section className="panel"><h2>Incident status</h2>{states.map(s=><div className="net-row" key={s}><span>{s}</span><b>{m.status[s]}</b></div>)}</section></div>
    <section className="panel"><h2>Incident trend · 7 days UTC</h2><div className="scroll"><table><thead><tr>{["Day","Opened","Investigating","Contained","Resolved"].map(t=><th key={t}>{t}</th>)}</tr></thead><tbody>{m.trend.map(d=><tr key={d.day}><td>{d.day}</td>{["opened","investigating","contained","resolved"].map(k=><td key={k}>{d[k]}</td>)}</tr>)}</tbody></table></div></section>
    <section className="panel"><h2>Affected infrastructure</h2>{m.assets.length?m.assets.map(id=><div className="net-row" key={id}>{assetName(id)}</div>):<p>No assets linked to alert evidence.</p>}</section></>;
}
function EventDetail({event,assetName}){
  return <section className="soc-detail"><h3>{event.description}</h3><dl>{[["Provenance",event.origin],["Source",event.source],["Event ID",event.eventId],["Category",event.category],["Recorded time",fmt(event.at)],["Severity",event.severity],["User",event.subject],["Asset",event.assetId&&assetName(event.assetId)],["Source IP",event.sourceIp],["Destination IP",event.destinationIp]].filter(([,v])=>v).map(([k,v])=><React.Fragment key={k}><dt>{k}</dt><dd>{v}</dd></React.Fragment>)}</dl></section>
}
function CaseEditor({item,model,canWrite,submit,showEvent}){
  const allowed={Open:["Investigating"],Investigating:["Contained","Resolved"],Contained:["Resolved"],Resolved:[]};
  const alert=model.alerts.find(a=>a.id===item.alertId);
  return <section className="soc-detail"><h3>{alert.title}</h3><p>{item.status} · {item.assignee||"Unassigned"} · {item.classification} · {item.severity}</p>
    <h4>Investigation timeline</h4>{item.timeline.map((t,i)=><div className="event" key={i}><div><b>{t.action}</b><small>{fmt(t.at)} · {t.actor}</small>{t.note&&<p>{t.note}</p>}{t.evidence&&<button className="link" onClick={()=>showEvent(t.evidence)}>View referenced event</button>}</div></div>)}
    {canWrite&&<form key={item.revision} className="net-form" onSubmit={e=>{e.preventDefault();const f=Object.fromEntries(new FormData(e.currentTarget));submit({...f,revision:item.revision,assignee:f.assignee||null,evidence:f.evidence||null})}}>
      <label>Status<select name="status" defaultValue={item.status}><Options values={[item.status,...allowed[item.status]]}/></select></label>
      <label>Severity<select name="severity" defaultValue={item.severity}><Options values={levels}/></select></label><label>Classification<select name="classification" defaultValue={item.classification}><Options values={model.classes}/></select></label>
      <label>Assignee<select name="assignee" defaultValue={item.assignee||""}><option value="">Unassigned</option><Options values={model.members}/></select></label>
      <label>Evidence reference<select name="evidence"><option value="">Optional event</option>{[...new Set([...alert.evidence,...model.events.map(e=>e.id)])].map(id=><option key={id} value={id}>{model.events.find(e=>e.id===id)?.eventId||id}</option>)}</select></label>
      <label>Investigation note<textarea name="note" maxLength="800" rows="2"/></label><button>Save investigation</button></form>}</section>
}
export default function Security({api,base,assets,canWrite,expired}){
  const [model,M]=useState(null),[tab,T]=useState("Dashboard"),[busy,B]=useState(false),[err,E]=useState(""),[msg,notice]=useState("");
  const [alertId,A]=useState(""),[caseId,C]=useState(""),[detail,D]=useState(null),[events,V]=useState([]),[sample,S]=useState(""),[format,F]=useState("JSON");
  const url=base+"soc";
  const assetName=id=>assets.find(a=>a.id===id)?.name||"Historical asset · "+id;
  function display(m){M(m);V(m.events)}
  async function reload(){display(await api(url))}
  async function run(fn){B(true);E("");notice("");try{await fn()}catch(e){if(e.status===401)expired();else E(e.message)}finally{B(false)}}
  useEffect(()=>{let active=true;api(url).then(m=>{if(active)display(m)}).catch(e=>{if(active){if(e.status===401)expired();else E(e.message)}});return()=>{active=false}},[url,assets]);
  function write(path,data,success,after){return run(async()=>{const result=await api(url+path,data);await reload();notice(typeof success==="function"?success(result):success);after?.(result)})}
  function showEvent(id){return run(async()=>D(await api(url+"/events/"+id)))}
  if(!model)return <section className="panel" role={err?"alert":"status"}>{err||"Loading security operations…"}</section>;
  const alert=model.alerts.find(a=>a.id===alertId),item=model.incidents.find(i=>i.id===caseId);
  const linked=alert&&model.incidents.find(i=>i.alertId===alert.id);
  const tabs=["Dashboard","Events","Alerts","Incidents","Detection rules",...(canWrite?["Event intake"]:[])];
  return <div className="soc"><div className="net-tabs" aria-label="Security views">{tabs.map(t=><button key={t} aria-pressed={t===tab} onClick={()=>{T(t);D(null);notice("");E("")}}>{t}</button>)}</div>
    {err&&<p role="alert">{err}</p>}{msg&&<p role="status">{msg}</p>}
    <fieldset disabled={busy}><legend className="sr-only">{tab}</legend>
    {tab==="Dashboard"&&<><p className="source">{model.metrics.auditEvents} application audit events · {model.metrics.totalEvents-model.metrics.auditEvents} simulated or imported sample events</p><Summary m={model.metrics} assetName={assetName}/></>}
    {tab==="Events"&&<section className="panel"><h2>Security event log</h2><div className="scroll"><table><thead><tr>{["Time","Provenance","Category","Severity","Evidence"].map(x=><th key={x}>{x}</th>)}</tr></thead><tbody>{events.map(e=><tr key={e.id}><td>{fmt(e.at)}</td><td>{e.origin}</td><td>{e.category}</td><td><Badge value={e.severity}/></td><td><button className="link" onClick={()=>D(e)}>{e.eventId}</button></td></tr>)}</tbody></table></div>{events.length<model.metrics.totalEvents&&<button className="quiet" onClick={()=>run(async()=>V([...events,...await api(url+"/events?skip="+events.length)]))}>Load more events</button>}</section>}
    {tab==="Alerts"&&<section className="panel"><h2>Correlated alerts</h2>{model.alerts.length===0&&<p>No detections yet.</p>}{model.alerts.map(a=><div className="net-row" key={a.id}><span><b>{a.title}</b><small>{fmt(a.detected)} · {a.evidence.length} evidence records · {model.incidents.find(i=>i.alertId===a.id)?.status||"Awaiting investigation"}</small></span><Badge value={a.severity}/><button className="quiet" onClick={()=>{A(a.id);D(null)}}>Investigate</button></div>)}
      {alert&&<div className="soc-detail"><h3>{alert.title}</h3><p>{alert.technique?"MITRE ATT&CK "+alert.technique+" · ":""}First event {fmt(alert.firstEvent)} · Detected {fmt(alert.detected)}</p><div className="net-row">{alert.evidence.map((id,i)=><button key={id} className="link" onClick={()=>showEvent(id)}>Evidence {i+1}</button>)}</div>
      {linked?<button onClick={()=>{C(linked.id);T("Incidents");D(null)}}>View incident</button>:canWrite&&<form className="net-form" onSubmit={e=>{e.preventDefault();const f=Object.fromEntries(new FormData(e.currentTarget));write("/incidents",{alertId:alert.id,classification:f.classification,assignee:f.assignee||null},"Incident opened.",i=>{C(i.id);T("Incidents");D(null)})}}><label>Classification<select name="classification"><Options values={model.classes}/></select></label><label>Assign to<select name="assignee"><option value="">Unassigned</option><Options values={model.members}/></select></label><button>Create incident</button></form>}</div>}</section>}
    {tab==="Incidents"&&<section className="panel"><h2>Incident response</h2>{model.incidents.length===0&&<p>Open an investigation from a correlated alert.</p>}{model.incidents.map(i=><div className="net-row" key={i.id}><span>{model.alerts.find(a=>a.id===i.alertId)?.title}<small>{i.status} · {i.assignee||"Unassigned"}</small></span><Badge value={i.severity}/><button className="quiet" onClick={()=>{C(i.id);D(null)}}>Open case</button></div>)}{item&&<CaseEditor {...{item,model,canWrite,showEvent}} submit={f=>write("/incidents/"+item.id,f,"Investigation saved.")}/>}</section>}
    {tab==="Detection rules"&&<section className="panel"><h2>Correlation policy</h2>{model.rules.map(r=><form key={[r.category,r.threshold,r.minutes,r.severity].join("/")} className="net-form" onSubmit={e=>{e.preventDefault();const f=Object.fromEntries(new FormData(e.currentTarget));write("/rules",{category:r.category,threshold:+f.count,minutes:+f.minutes,severity:f.severity},"Rule saved.")}}><strong>{r.title}</strong><label>Threshold<input disabled={!canWrite} type="number" name="count" min={["AuthSuccess","NetworkObservation"].includes(r.category)?2:1} max="100" required defaultValue={r.threshold}/></label><label>Window (minutes)<input disabled={!canWrite} type="number" name="minutes" min="1" max="1440" required defaultValue={r.minutes}/></label><label>Severity<select disabled={!canWrite} name="severity" defaultValue={r.severity}><Options values={levels}/></select></label>{canWrite&&<button>Save rule</button>}</form>)}</section>}
    {tab==="Event intake"&&canWrite&&<><section className="panel"><h2>Synthetic scenario</h2><form className="net-form" onSubmit={e=>{e.preventDefault();const f=Object.fromEntries(new FormData(e.currentTarget));write("/scenarios",{name:f.scenario,assetId:f.asset||null},r=>r.accepted+" simulated events recorded.")}}><label>Scenario<select name="scenario"><Options values={model.scenarios}/></select></label><label>Associated asset<select name="asset"><option value="">None</option>{assets.map(a=><option value={a.id} key={a.id}>{a.name}</option>)}</select></label><button>Record scenario</button></form></section>
    <section className="panel"><h2>Import normalized sample logs</h2><form className="net-form" onSubmit={e=>{e.preventDefault();write("/import",{format,content:sample},r=>r.accepted+" new sample events recorded.")}}><label>Format<select value={format} onChange={e=>F(e.target.value)}><option>JSON</option><option>CSV</option></select></label><label>Sample file<input type="file" accept=".csv,.json" onChange={e=>{const f=e.target.files[0];if(f)run(async()=>{if(f.size>100000)throw Error("Choose a sample under 100 KB.");S(await f.text());F(f.name.toLowerCase().endsWith(".csv")?"CSV":"JSON")})}}/></label><label className="sample-text">Sample records<textarea required rows="6" value={sample} onChange={e=>S(e.target.value)} placeholder={'[{"eventId":"demo-1","timestamp":"2026-01-01T12:00:00Z","source":"Sample","category":"AuthFailure","severity":"Medium","user":"lab-user"}]'}/></label><button>Import sample</button></form></section></>}
    {detail&&<EventDetail event={detail} assetName={assetName}/>}</fieldset></div>
}
