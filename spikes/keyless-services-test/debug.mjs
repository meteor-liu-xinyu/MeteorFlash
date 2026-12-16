import crypto from 'node:crypto';
const T=(ms=12000)=>AbortSignal.timeout(ms);
const TEXT='Hello, world! The weather is nice today.';
// 1) youdao
try{
  const mt=Date.now().toString();
  const sign=crypto.createHash('md5').update(`client=fanyideskweb&mysticTime=${mt}&product=webfanyi&key=Vy4EQ1uwPkUoqvcP1nIu6WiAjxFeA3Y3`).digest('hex');
  const form=new URLSearchParams({i:TEXT,from:'en',to:'zh-CHS',dictResult:'true',keyid:'webfanyi',sign,client:'fanyideskweb',product:'webfanyi',appVersion:'1.0.0',vendor:'web',pointParam:'client,mysticTime,product',mysticTime:mt,keyfrom:'fanyi.web'});
  const r=await fetch('https://dict.youdao.com/webtranslate',{method:'POST',signal:T(),headers:{'user-agent':'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36',origin:'https://fanyi.youdao.com',referer:'https://fanyi.youdao.com/',cookie:'OUTFOX_SEARCH_USER_ID=123456789@1.2.3.4; OUTFOX_SEARCH_USER_ID_NCOO=123456789.123456789','content-type':'application/x-www-form-urlencoded'},body:form.toString()});
  const txt=await r.text();
  console.log('youdao http',r.status,'len',txt.length,'head',txt.slice(0,80));
  if(r.ok){
    const key=crypto.createHash('md5').update('ydsecret://query/key/B*RGygVywfNBwpmBaZg*WT7SIOUP2T0C9WHMZN39j^DAdaZhAnxvGcCY6VYFwnHl').digest();
    const iv=crypto.createHash('md5').update('ydsecret://query/iv/C@lZe2YzHtZ2CYgaXKSVfsb7Y4QWHjITPPZ0nQp87fBeJ!Iv6v^6fvi2WN@bYpJ4').digest();
    const dec=crypto.createDecipheriv('aes-128-cbc',key,iv);
    const b64=txt.replace(/-/g,'+').replace(/_/g,'/');
    const s=Buffer.concat([dec.update(Buffer.from(b64,'base64')),dec.final()]).toString('utf8').trim();
    console.log('youdao decrypted:',s.slice(0,400));
  }
}catch(e){console.log('youdao ERR',e.message)}
// 2) yandex
try{
  const r=await fetch(`https://translate.yandex.net/api/v1/tr.json/translate?id=${crypto.randomUUID().replaceAll('-','')}-0-0&srv=android`,{method:'POST',signal:T(),headers:{'Content-Type':'application/x-www-form-urlencoded'},body:new URLSearchParams({source_lang:'en',target_lang:'zh',text:TEXT}).toString()});
  console.log('yandex http',r.status,(await r.text()).slice(0,200));
}catch(e){console.log('yandex ERR',e.message)}
// 3) bing dict api
try{
  const r=await fetch('https://www.bing.com/api/v6/dictionarywords/search?q=hello&appid=371E7B2AF0F9B84EC491D731DF90A55719C7D209&mkt=zh-cn&pname=bingdict',{signal:T()});
  const t=await r.text(); console.log('bingdict http',r.status,'len',t.length,t.slice(0,120));
}catch(e){console.log('bingdict ERR',e.message)}
// 4) bing web translator scrape
try{
  const r=await fetch('https://www.bing.com/translator',{signal:T(),headers:{'user-agent':'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36'}});
  const html=await r.text();
  const m=html.match(/params_AbusePreventionHelper\s*=\s*\[([^\]]+)\]/);
  const ig=html.match(/IG:"([0-9A-F]+)"/); const iid=html.match(/data-iid="([^"]+)"/);
  console.log('bing web',r.status,'len',html.length,'helper',m?m[1].slice(0,60):null,'IG',ig?ig[1]:null,'iid',iid?iid[1]:null);
}catch(e){console.log('bing web ERR',e.message)}
// 5) simplytranslate with origin
try{
  const r=await fetch('https://api.simplytranslate.ai/translate',{method:'POST',signal:T(),headers:{'Content-Type':'application/json','Origin':'https://simplytranslate.org','Referer':'https://simplytranslate.org/'},body:JSON.stringify({text:TEXT,from:'en',to:'zh'})});
  console.log('simplytranslate http',r.status,(await r.text()).slice(0,160));
}catch(e){console.log('simplytranslate ERR',e.message)}
// 6) simplytranslate frontend api
try{
  const r=await fetch('https://simplytranslate.org/api/translate',{method:'POST',signal:T(),headers:{'Content-Type':'application/json','Origin':'https://simplytranslate.org','Referer':'https://simplytranslate.org/'},body:JSON.stringify({engine:'google',from:'en',to:'zh',text:TEXT})});
  console.log('simplytranslate.org http',r.status,(await r.text()).slice(0,160));
}catch(e){console.log('simplytranslate.org ERR',e.message)}
