import React,{useState,useEffect} from "react";
import "./hub.css";

export function Portal({Brand,api,run,session,busy,error,toggle}){
 const [challenge,setChallenge]=useState(false),[recovery,setRecovery]=useState(false);
 const [show,reveal]=useState(false),[username,setUsername]=useState("");
 const hint={jhb:"Johannesburg",pta:"Pretoria",cpt:"Cape Town"}[username.toLowerCase().split(".")[0]];
 function enter(e){
   e.preventDefault();
   const data=Object.fromEntries(new FormData(e.currentTarget));
   run(async()=>{
     const response=await api("session",{...data,recovery});
     if(response?.requiresCode){setChallenge(true);reveal(false);return}
     await session()
   })
 }
 return <main className="gateway">
 <svg className="atlas" aria-hidden="true" viewBox="0 0 1400 820" preserveAspectRatio="xMidYMid slice">
 {Array.from({length:32},(_,i)=><path key={i} d={`M -40 ${170+i*15} C 290 ${60+i*6} 210 ${660+i*14} 620 ${510+i*15} S 1130 ${-140+i*22} 1480 ${120+i*19}`}/>)}
 <path className="rail" d="M-20 210H162L309 357H520 M890 530H1090L1220 400H1450 M-10 713H190L355 548H505 M950 300H1110L1350 60"/>
 {[[162,210],[309,357],[1090,530],[1220,400],[190,713],[1110,300]].map(([x,y])=><g key={x}><circle cx={x} cy={y} r="17"/><circle cx={x} cy={y} r="5" fill="#ffcf44"/></g>)}
 </svg>
 <div className="gatebar"><Brand/>{toggle}</div>
 <section className="gatecard">
 <div className="gateflag"><span>IDENTITY & ACCESS</span><b>V2</b></div>
 <h1>{challenge?recovery?"Recover access":"Verify sign-in":"Welcome back"}</h1>
 <p>{challenge?recovery?"Enter one unused recovery code.":"Enter the six digits from your authenticator app.":"Sign in to your organisation’s workspace."}</p>
 <form onSubmit={enter}>
 <div hidden={challenge}>
 <label>Username<input autoComplete="username" name="username" required maxLength={256} value={username} onChange={e=>setUsername(e.target.value)}/></label>
 {hint&&<small>Lab account prefix · {hint}</small>}
 <label>Password<span className="secretline"><input name="password" required autoComplete="current-password" maxLength={256} type={show?"text":"password"}/><button type="button" className="quiet" onClick={()=>reveal(!show)}>{show?"Hide":"Show"}</button></span></label>
 </div>
 {challenge&&<><small>{username}</small><label>{recovery?"Recovery code":"Authenticator code"}<input key={String(recovery)} autoFocus name="code" required autoComplete="one-time-code" inputMode={recovery?"text":"numeric"} maxLength={recovery?64:6}/></label></>}
 {error&&<p role="alert">{error}</p>}
 <button className="proceed" disabled={busy}>{busy?"Please wait…":challenge?"Verify":"Sign in"}<span aria-hidden="true">→</span></button>
 {challenge?<div className="bar"><button type="button" className="link" onClick={()=>setRecovery(!recovery)}>{recovery?"Use authenticator":"Use recovery code"}</button><button type="button" className="link" onClick={()=>{setChallenge(false);setRecovery(false)}}>Back</button></div>:
 <details><summary>Need help signing in?</summary>For a seeded lab account, use the Windows launcher’s CopyPasswordFor option. For other accounts, contact your administrator. A recovery code replaces the second factor only.</details>}
 </form></section>
 <div className="gatefoot">SOUTH AFRICA &nbsp; / &nbsp; LOCAL LAB <span>Access attempts are logged</span></div>
 </main>
}

const roles=["Employee","NetworkEngineer","SecurityAnalyst","HelpDeskTechnician","ITAdministrator"];
function Role({value,onChange,disabled}){
 return <select aria-label="Workspace role" name="role" disabled={disabled} value={value} onChange={onChange}>{roles.map(r=><option key={r} value={r}>{r.replace(/([a-z])([A-Z])/g,"$1 $2")}</option>)}</select>
}
function Timeline({events}){
 const failed=events.filter(e=>["Failed","LockedOut"].includes(e.outcome)&&Date.now()-Date.parse(e.occurredAt)<900000);
 return <section className="panel"><h2>Access history</h2><small>Latest {events.length} events · local time</small>
 {failed.length>=3&&<p role="alert">{failed.length} failed or locked sign-ins in the last 15 minutes among these records. Review the accounts below.</p>}
 {events.map((e,i)=><div className="event" key={i}><span>{e.name&&<small>{e.name}</small>}{e.outcome}</span><time>{new Date(e.occurredAt).toLocaleString()}</time></div>)}</section>
}

export function Access({api,tenant,team,expired,name}){
 const path=team?"access/"+tenant+"/team":"access/me";
 const [data,set]=useState(null),[busy,wait]=useState(false),[error,fail]=useState(""),[key,setup]=useState(""),[codes,save]=useState(null),[notice,say]=useState("");
 async function run(fn){
   wait(true);fail("");say("");
   try{await fn()}catch(e){if(e.status===401)expired();else fail(e.message)}finally{wait(false)}
 }
 const load=async()=>set(await api(path));
 useEffect(()=>{run(load)},[path]);
 function submit(e){
   e.preventDefault();const form=e.currentTarget,values=Object.fromEntries(new FormData(form));
   run(async()=>{
     if(team){await api(path,values);form.reset();say("Account created in this organisation.");await load();return}
     const r=await api("access/factor",values);
     if(r.key){setup(r.key);return}
     save(r.codes);setup("");form.reset();await load()
   })
 }
 return <><div className="bar"><button disabled={busy} className="quiet" onClick={()=>run(load)}>Update history</button>{busy&&"Working…"}{notice&&<span role="status">{notice}</span>}</div>
 {error&&<p role="alert">{error}</p>}
 {data&&<div className="hubgrid"><div>
 {team?<><section className="panel scroll"><h2>Organisation members</h2>
 {data.members.map(m=><div className="event" key={m.id}><div><b>{m.userName}</b><small>{m.twoFactorEnabled?"MFA enabled":"Password only"}</small></div>
 {m.self||m.role==="TenantAdministrator"?<span>{m.role}</span>:<Role value={m.role} disabled={busy} onChange={e=>{
 const role=e.target.value;if(window.confirm("Change "+m.userName+" to "+role+" and end their sessions?"))run(async()=>{await api(path,{role,id:m.id});say("Role changed.");await load()})
 }}/> }</div>)}</section>
 <form className="panel" onSubmit={submit}><h2>Create local account</h2>
 <label>Username<input name="username" maxLength={60} required autoComplete="off"/></label>
 <label>Initial password<input name="password" type="password" autoComplete="new-password" minLength={14} required/></label>
 <small>Use 14 or more characters with uppercase, lowercase, a number and a symbol. Use synthetic credentials only.</small>
 <label>Role<Role/></label><button disabled={busy}>Create account</button></form></>:
 <section className="panel"><p className="crumb">{name}</p><h2>Authenticator app</h2>
 {codes?<><h3>Save these one-time recovery codes</h3><p>Keep them offline. They won’t appear again. Each replaces one authenticator challenge.</p>
 <div className="codegrid">{codes.map(c=><code key={c}>{c}</code>)}</div><button onClick={()=>save(null)}>I saved my codes</button></>:
 data.enabled?<p>Two-step sign-in is active. Your next sign-in requires your authenticator or a recovery code.</p>:
 <form onSubmit={submit}><p>Verify your password to pair an authenticator. Starting setup invalidates older sessions and unfinished setup keys.</p>
 <label>Current password<input name="password" type="password" autoComplete="current-password" required/></label>
 {key&&<><p>In your authenticator app, add a time-based account for {name}. Enter this private key manually.</p><code className="pairkey">{key}</code>
 <label>Six-digit code<input name="code" inputMode="numeric" autoComplete="one-time-code" required pattern="[0-9]{6}"/></label></>}
 <button disabled={busy}>{key?"Enable two-step sign-in":"Set up authenticator"}</button></form>}
 </section>}</div><Timeline events={data.events}/></div>}</>
}

export function Pulse({summary,assets,space,open,api}){
 const [status,set]=useState(null);
 useEffect(()=>{let live=true;api("access/me").then(v=>{if(live)set(v)}).catch(()=>{});return()=>{live=false}},[assets]);
 const ratio=summary.total?Math.round(100*summary.online/summary.total):0;
 return <section className="pulse"><div><p>WORKSPACE &nbsp; / &nbsp; {space.name}</p>
 <h2>{summary.alerts?summary.alerts+" active alerts":"No active alerts"}</h2>
 <div className="bar"><button onClick={()=>open("Network")}>Explore network →</button>
 <button onClick={()=>open("Account")}>{status?status.enabled?"MFA active · View history":"Set up MFA":"Account security"}</button>
 <button onClick={()=>open("Security")}>Investigate</button></div></div>
 <svg viewBox="0 0 132 132" role="img" aria-label={ratio+" percent online"}><circle cx="66" cy="66" r="55" fill="none" stroke="#ffffff26" strokeWidth="9"/>
 <circle cx="66" cy="66" r="55" fill="none" stroke="#ffcf44" strokeWidth="9" pathLength="100" strokeDasharray={ratio+" 100"} transform="rotate(-90 66 66)"/>
 <text x="66" y="66" textAnchor="middle" fill="white" fontSize="26">{ratio}%</text><text x="66" y="84" textAnchor="middle" fill="white" fontSize="11">ONLINE</text></svg></section>
}
