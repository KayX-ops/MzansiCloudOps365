import { spawn } from "node:child_process";
import { readFile, mkdtemp, mkdir } from "node:fs/promises";
import { join } from "node:path";
import { setTimeout as wait } from "node:timers/promises";
import { fileURLToPath } from "node:url";
import assert from "node:assert/strict";

await mkdir(new URL("./.local/",import.meta.url), {recursive:true});
const profile = await mkdtemp(fileURLToPath(new URL("./.local/portfolio-", import.meta.url)));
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
  const base=new URL("../docs/index.html",import.meta.url).href;
  async function size(width,height){await send("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:1,mobile:true});}
  await size(1400,940);
  await send('Page.navigate',{url:base});
  await until("!!document.querySelector('.preview img')?.naturalWidth");

  for(const page of ['inventory','topology','security','login']){
    await js("document.querySelector('[data-page="+page+"]').click()");
    await until("document.getElementById('screen').complete && document.getElementById('screen').naturalWidth > 0");
    assert.ok(await js("document.getElementById('full').href.endsWith('/"+page+".png')"));
  }
  for(const [id,result] of [['route','Reply stopped'],['wire','Request stopped'],['reset','Echo reply']]){
    assert.equal(await js("document.querySelector('#"+id+"').click();document.querySelector('#verdict').textContent"),result);
  }
  for(const file of ['index.html','guide.html']){
    await send('Page.navigate',{url:new URL(file,base).href});
    await until("document.readyState==='complete' && location.href.endsWith('"+file+"') && !!document.querySelector('main')");
    for(const width of [1440,768,390,320]){
      await size(width,844);
      await until('document.documentElement.scrollWidth<=innerWidth');
    }
  }
  console.log("PASS: gallery, failure, return route, reset and both pages at 1440, 768, 390 and 320 px.");
} catch (error) {
  console.log("Browser verification failed: "+error.message);
  process.exitCode=1;
} finally {
  if(socket?.readyState===WebSocket.OPEN){socket.send(JSON.stringify({id:99999,method:"Browser.close"}));socket.close()}
  else edge.kill();
}
