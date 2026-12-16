const T=(ms=12000)=>AbortSignal.timeout(ms);
const UA='Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36 Edg/141.0.0.0';
async function show(n,f){try{const t=Date.now();const v=await f();console.log('[OK]',n,Date.now()-t+'ms',JSON.stringify(v).slice(0,140));}catch(e){console.log('[FAIL]',n,e.message.slice(0,140));}}
await show('edge zh->en', async()=>{
  const r=await fetch('https://edge.microsoft.com/translate/translatetext?from=zh-Hans&to=en',{method:'POST',signal:T(),headers:{'content-type':'application/json','User-Agent':UA,'accept':'*/*','accept-language':'zh-CN,zh;q=0.9,en;q=0.8'},body:JSON.stringify(['今天天气不错，我们去公园散步吧。'])});
  const t=await r.text(); if(!r.ok) throw new Error(r.status+' '+t.slice(0,100)); return JSON.parse(t);
});
await show('edge zh->ja', async()=>{
  const r=await fetch('https://edge.microsoft.com/translate/translatetext?from=zh-Hans&to=ja',{method:'POST',signal:T(),headers:{'content-type':'application/json','User-Agent':UA},body:JSON.stringify(['今天天气不错'])});
  const t=await r.text(); if(!r.ok) throw new Error(r.status+' '+t.slice(0,100)); return JSON.parse(t);
});
await show('volcengine zh->en', async()=>{
  const r=await fetch('https://translate.volcengine.com/crx/translate/v1',{method:'POST',signal:T(),headers:{'content-type':'application/json'},body:JSON.stringify({source_language:'zh',target_language:'en',text:'今天天气不错，我们去公园散步吧。'})});
  const d=await r.json(); if(!d.translation) throw new Error(JSON.stringify(d).slice(0,120)); return d.translation;
});
await show('volcengine auto->zh', async()=>{
  const r=await fetch('https://translate.volcengine.com/crx/translate/v1',{method:'POST',signal:T(),headers:{'content-type':'application/json'},body:JSON.stringify({source_language:'auto',target_language:'zh',text:'Good morning, everyone.'})});
  const d=await r.json(); return d.translation||JSON.stringify(d).slice(0,100);
});
await show('tatoeba', async()=>{
  const r=await fetch('https://tatoeba.org/eng/api_v0/search?query=hello&from=en&to=zh&has_audio=no&sort=relevance',{signal:T()});
  const d=await r.json(); if(!r.ok||!d.results) throw new Error(r.status); return {n:d.results.length, first:(d.results[0]?.text||'').slice(0,60)};
});
