const T=(ms=15000)=>AbortSignal.timeout(ms);
const UA='Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36';
const r=await fetch('https://www.bing.com/translator',{signal:T(),headers:{'user-agent':UA,'accept-language':'zh-CN,zh;q=0.9,en;q=0.8'}});
const cookies=(r.headers.getSetCookie?.()||[]).map(c=>c.split(';')[0]).join('; ');
const html=await r.text();
const m=html.match(/params_AbusePreventionHelper\s*=\s*\[([^\]]+)\]/);
const ig=html.match(/IG:"([0-9A-F]+)"/); const iid=html.match(/data-iid="([^"]+)"/);
const parts=m[1].split(',');
const key=parts[0].trim(), token=parts[1].trim().replace(/^"|"$/g,'');
const iidv=(iid?.[1]||'translator.5023');
for (const url of [
  `https://www.bing.com/ttranslatev3?isVertical=1&&IG=${ig[1]}&IID=${iidv}`,
  `https://www.bing.com/ttranslatev3?isVertical=1&IG=${ig[1]}&IID=${iidv}`,
]) {
  const body=`fromLang=auto-detect&text=${encodeURIComponent('Hello, world! The weather is nice today.')}&to=zh-Hans&token=${encodeURIComponent(token)}&key=${key}`;
  const tr=await fetch(url,{method:'POST',signal:T(),headers:{'user-agent':UA,'content-type':'application/x-www-form-urlencoded','referer':'https://www.bing.com/translator','cookie':cookies,'origin':'https://www.bing.com','accept':'*/*'},body});
  const txt=await tr.text();
  console.log('status',tr.status,'len',txt.length,'ctype',tr.headers.get('content-type'),'body',txt.slice(0,300));
}
