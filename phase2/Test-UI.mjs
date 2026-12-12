import { spawn } from "node:child_process";
import { readFile, mkdtemp, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { setTimeout as wait } from "node:timers/promises";
import { fileURLToPath } from "node:url";
import assert from "node:assert/strict";

let password = "";
for await (const chunk of process.stdin) password += chunk;
password = password.trimEnd(); // QA launcher generates alphanumeric credentials ending in punctuation.
const profile = await mkdtemp(fileURLToPath(new URL("./.local/browser-", import.meta.url)));
const edge = spawn(join(process.env["ProgramFiles(x86)"],"Microsoft/Edge/Application/msedge.exe"),
  ["--headless","--disable-gpu","--no-first-run","--disable-background-networking","--remote-debugging-port=0",
    "--user-data-dir="+profile,"about:blank"], {stdio:"ignore",windowsHide:true});
let socket;
try {
  let port;
  for(let i=0;i<100&&!port;i++){
    try{port=Number((await readFile(join(profile,"DevToolsActivePort"),"utf8")).split("\n")[0])}catch{await wait(200)}
  }
  assert.ok(port,"QA browser did not start");
  const tabs=await (await fetch("http://127.0.0.1:"+port+"/json/list")).json();
  socket=new WebSocket(tabs.find(t=>t.type==="page").webSocketDebuggerUrl);
  await new Promise((ok,fail)=>{socket.onopen=ok;socket.onerror=fail});
  const pending=new Map();let id=0;
  socket.onmessage=({data})=>{const r=JSON.parse(data);if(pending.has(r.id)){pending.get(r.id)(r);pending.delete(r.id)}};
  async function send(method,params={}){const key=++id;const reply=new Promise(ok=>pending.set(key,ok));socket.send(JSON.stringify({id:key,method,params}));const r=await reply;assert.ok(!r.error,method);return r.result}
  async function js(expression){const r=await send("Runtime.evaluate",{expression,returnByValue:true});assert.ok(!r.exceptionDetails,"UI evaluation failed");return r.result.value}
  async function until(expression){for(let i=0;i<100;i++){if(await js(expression))return;await wait(100)}throw Error("Timed out waiting for UI state: "+expression)}
  async function click(label){
    const button="Array.from(document.querySelectorAll('button:enabled')).find(b=>b.textContent.trim()==="+JSON.stringify(label)+")";
    await until("!!"+button);
    await js(button+".click()");
  }
  async function nav(label){await js("document.querySelector('nav [aria-label="+label+"]').click()")}
  async function capture(page){
    if(process.env.MZANSI_CAPTURE !== "1") return;
    const {data}=await send("Page.captureScreenshot",{format:"png"});
    await writeFile(new URL("./.local/"+page+".png",import.meta.url),Buffer.from(data,"base64"));
  }
  await send("Emulation.setDeviceMetricsOverride",{width:1440,height:930,deviceScaleFactor:1,mobile:false});
  await send("Page.navigate",{url:"https://localhost:7453"});
  await until("!!document.querySelector('form button:not(:disabled)')");
  await capture("login");
  await js("document.querySelector('[name=username]').value='jhb.admin';document.querySelector('[name=password]').value="+JSON.stringify(password)+";document.querySelector('form').requestSubmit()");
  password="";
  await until("document.body.textContent.includes('Fleet composition')");
  await capture("overview");
  await click("Dark theme");await until("document.documentElement.dataset.theme==='dark'");
  await nav("Network");await click("Build example network");
  await until("document.querySelectorAll('.fabric line').length===4");
  await send("Page.reload");await until("document.body.textContent.includes('Fleet composition')");
  await nav("Network");await click("Address plan");
  await until("document.body.textContent.includes('192.0.2.3')");
  await click("Diagnostics");await click("Run diagnostic");
  await until("document.querySelector('.net-result')?.textContent.includes('Echo reply')");
  await js("document.querySelector('[name=method]').value='Traceroute'");
  await click("Run diagnostic");await until("document.querySelectorAll('.net-result li').length===4");
  await until("!!document.querySelector('.fabric line.traced')");
  await capture("topology");
  await click("Links");await click("Fail link");await until("document.querySelector('.net-row small')?.textContent==='Failed'");
  await click("Diagnostics");await click("Run diagnostic");await until("document.querySelector('.net-result')?.textContent.includes('100%')");
  await click("Links");await click("Recover link");await until("document.querySelector('.net-row small')?.textContent==='Connected'");
  await click("Diagnostics");await click("Run diagnostic");await until("document.querySelector('.net-result')?.textContent.includes('Echo reply')");
  await nav("Inventory");await until("document.querySelectorAll('tbody tr').length>=7");
  await capture("inventory");
  await click("+ Add asset");
  const name="browser-"+Date.now();
  await js("document.querySelector('[name=name]').value="+JSON.stringify(name)+";document.querySelector('[name=location]').value='Browser QA';document.querySelector('.edit').requestSubmit()");
  await until("document.querySelector('tbody').textContent.includes("+JSON.stringify(name)+")");
  await nav("Security");await click("Event intake");
  const dom=await send("DOM.getDocument");
  const file=await send("DOM.querySelector",{nodeId:dom.root.nodeId,selector:".soc input[type=file]"});
  await send("DOM.setFileInputFiles",{nodeId:file.nodeId,files:[fileURLToPath(new URL("./samples/soc-events.csv",import.meta.url))]});
  await until("document.querySelector('.sample-text textarea')?.value.includes('review-auth-3')");
  await click("Import sample");await until("document.body.textContent.includes('new sample events recorded')");
  await js("document.querySelector('[name=scenario]').value='Endpoint malware signal';const asset=document.querySelector('[name=asset]');asset.value=Array.from(asset.options).find(o=>o.textContent==="+JSON.stringify(name)+").value");
  await click("Record scenario");await until("document.body.textContent.includes('simulated events recorded')");
  await click("Alerts");await click("Investigate");await click("Evidence 1");
  await until("document.querySelector('.soc-detail dl')?.textContent.includes('Simulation')");
  await click("Create incident");
  await until("!!document.querySelector('[name=status]')");
  for(const status of ["Investigating","Contained","Resolved"]){
    await js("document.querySelector('[name=status]').value="+JSON.stringify(status)+";document.querySelector('[name=note]').value='Reviewed synthetic endpoint evidence.'");
    await click("Save investigation");await until("document.querySelector('.soc-detail')?.textContent.includes("+JSON.stringify("Status: "+status)+")");
  }
  await click("Dashboard");await until("document.body.textContent.includes('Mean time to resolve')");
  await capture("security");
  await nav("Simulation");
  await js("const s=document.querySelector('.panel select');s.value=Array.from(s.options).find(o=>o.textContent==="+JSON.stringify(name)+").value;s.dispatchEvent(new Event('change',{bubbles:true}))");
  await click("Apply simulation");await until("document.querySelector('.panel').textContent.includes('Offline')");
  await nav("Overview");await until("document.querySelector('.insights').textContent.includes("+JSON.stringify(name)+")");
  await send("Emulation.setDeviceMetricsOverride",{width:390,height:844,deviceScaleFactor:1,mobile:true});
  await until("document.documentElement.scrollWidth<=window.innerWidth");
  await nav("Inventory");
  await js("window.confirm=()=>true;Array.from(document.querySelectorAll('tr')).find(tr=>tr.textContent.includes("+JSON.stringify(name)+")).querySelector('button:last-child').click()");
  await until("!document.querySelector('tbody').textContent.includes("+JSON.stringify(name)+")");
  await click("Sign out");await until("!!document.querySelector('input[name=password]')");
  console.log("PASS: trusted HTTPS browser sign-in, dashboard, theme, inventory, simulation, mobile layout, removal and logout.");
} catch (error) {
  console.log("Browser verification failed: "+error.message);
  process.exitCode=1;
} finally {
  if(socket?.readyState===WebSocket.OPEN){socket.send(JSON.stringify({id:99999,method:"Browser.close"}));socket.close()}
  else edge.kill();
}
