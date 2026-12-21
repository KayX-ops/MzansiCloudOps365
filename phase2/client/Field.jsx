import React,{useEffect,useRef} from "react";

const paths=[
 "M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z",
 "M3 4h18v6H3z M3 14h18v6H3z M6 7h2 M6 17h2",
 "M2 12h5l3-9 4 18 3-9h5",
 "M9 3h6v5H9z M2 16h6v5H2z M16 16h6v5h-6z M12 8v4 M5 16v-4h14v4",
 "M12 2L3 6v5q0 7 9 11 9-4 9-11V6z M8 12l3 3 5-6",
 "M16 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0 M4 21a8 7 0 0 1 16 0",
 "M12 8a4 4 0 1 1-8 0 4 4 0 1 1 8 0 M2 20a6 6 0 0 1 12 0 M16 4q7 4 0 8 M17 14q5 1 5 6"
];
export function Glyph({index}){
 return <svg aria-hidden="true" width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeLinecap="round" strokeLinejoin="round" strokeWidth="1.65"><path d={paths[index]}/></svg>
}

export function Field({paused,quiet=false}){
 const ref=useRef(null);
 useEffect(()=>{
  const canvas=ref.current;
  if(!canvas || !window.CanvasRenderingContext2D || !window.matchMedia || !window.ResizeObserver)return;
  const ctx=canvas.getContext("2d");
  if(!ctx)return;
  const media=window.matchMedia("(prefers-reduced-motion: reduce)");
  let width,height,frame,last=0,t=0,px=-1,py=-1;
  const tau=Math.PI*2, count=quiet?45:100;
  const seeds=Array.from({length:count},(_,i)=>({
   x:(i*.618034)%1,y:(i*.414214)%1,z:.5+.5*Math.sin(i*31),gold:i%5===0
  }));
  function draw(){
   ctx.clearRect(0,0,width,height);
   const points=seeds.map(({x,y,z,gold},i)=>{
    let a=x*width+Math.cos(t+i)*32*z,b=y*height+Math.sin(t*.7+i*3)*42*z;
    const d=px<0?Infinity:Math.hypot(a-px,b-py);
    const pull=Math.max(0,1-d/185);
    a+=(px-a)*pull*.36;b+=(py-b)*pull*.36;
    return {a,b,z,gold,pull}
   });
   const reach=Math.min(210,Math.max(92,Math.sqrt(width*height/count)*1.6));
   for(const [i,{a,b,z,gold,pull}] of points.entries()){
    const ink=gold?"#ffd357":"#63bcff";
    for(let j=0;j<i;j++){
     const p=points[j],d=Math.hypot(a-p.a,b-p.b);
     if(d>=reach)continue;
     ctx.globalAlpha=(1-d/reach)*(.58+pull*.4);
     ctx.strokeStyle=ink;ctx.beginPath();ctx.moveTo(a,b);ctx.lineTo(p.a,p.b);ctx.stroke()
    }
    ctx.globalAlpha=.45+z*.55;
    const r=1+2*z+pull*3;
    ctx.fillStyle=ink;ctx.shadowColor=ink;ctx.shadowBlur=9;
    ctx.beginPath();ctx.arc(a,b,r,0,tau);ctx.fill();ctx.shadowBlur=0;
    if(!quiet && i%7===0){
     const size=15+z*46,glow=ctx.createRadialGradient(a,b,0,a,b,size);
     glow.addColorStop(0,ink+"05");glow.addColorStop(.89,ink+"19");glow.addColorStop(1,ink+"66");
     ctx.fillStyle=glow;ctx.beginPath();ctx.arc(a,b,size,0,tau);ctx.fill();
     ctx.strokeStyle="#def3ff99";ctx.beginPath();ctx.arc(a,b,size*.95,3.6,4.45);ctx.stroke()
    }
   }
   ctx.globalAlpha=1
  }
  function resize(){
   width=canvas.clientWidth;height=canvas.clientHeight;
   const scale=Math.min(1.5,window.devicePixelRatio||1);
   canvas.width=width*scale;canvas.height=height*scale;ctx.setTransform(scale,0,0,scale,0,0);draw()
  }
  function tick(now){
   if(now-last>=(quiet?64:32)){
    t+=Math.min(100,now-last)*(quiet ? .00023:.00058);last=now;draw()
   }
   frame=requestAnimationFrame(tick)
  }
  function move(e){
   const box=canvas.getBoundingClientRect();px=e.clientX-box.left;py=e.clientY-box.top
  }
  function reset(){px=py=-1}
  function sync(){
   cancelAnimationFrame(frame);reset();resize();
   if(!paused&&!media.matches&&!document.hidden)frame=requestAnimationFrame(tick)
  }
  const observer=new ResizeObserver(resize);observer.observe(canvas);
  media.addEventListener("change",sync);document.addEventListener("visibilitychange",sync);
  window.addEventListener("pointermove",move);document.addEventListener("pointerleave",reset);sync();
  return ()=>{
   observer.disconnect();cancelAnimationFrame(frame);media.removeEventListener("change",sync);
   document.removeEventListener("visibilitychange",sync);window.removeEventListener("pointermove",move);
   document.removeEventListener("pointerleave",reset)
  }
 },[paused,quiet]);
 return <canvas ref={ref} className="constellation" aria-hidden="true"/>
}
