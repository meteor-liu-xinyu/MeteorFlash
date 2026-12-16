import crypto from 'node:crypto';
const T=(ms=12000)=>AbortSignal.timeout(ms);
for (const TEXT of ['Hello world','The quick brown fox jumps over the lazy dog.','今天天气不错']){
  const from=/[\u4e00-\u9fff]/.test(TEXT)?'zh-CHS':'en', to=from==='en'?'zh-CHS':'en';
  const mt=Date.now().toString();
  const sign=crypto.createHash('md5').update(`client=fanyideskweb&mysticTime=${mt}&product=webfanyi&key=Vy4EQ1uwPkUoqvcP1nIu6WiAjxFeA3Y3`).digest('hex');
  const form=new URLSearchParams({i:TEXT,from,to,dictResult:'true',keyid:'webfanyi',sign,client:'fanyideskweb',product:'webfanyi',appVersion:'1.0.0',vendor:'web',pointParam:'client,mysticTime,product',mysticTime:mt,keyfrom:'fanyi.web'});
  const r=await fetch('https://dict.youdao.com/webtranslate',{method:'POST',signal:T(),headers:{'user-agent':'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36',origin:'https://fanyi.youdao.com',referer:'https://fanyi.youdao.com/',cookie:`OUTFOX_SEARCH_USER_ID=${Math.floor(Math.random()*1e8)}@1.2.3.4; OUTFOX_SEARCH_USER_ID_NCOO=${Math.random()*1e8}.${Math.random()*1e8}`,'content-type':'application/x-www-form-urlencoded'},body:form.toString()});
  const txt=await r.text();
  let s='';
  try{
    const key=crypto.createHash('md5').update('ydsecret://query/key/B*RGygVywfNBwpmBaZg*WT7SIOUP2T0C9WHMZN39j^DAdaZhAnxvGcCY6VYFwnHl').digest();
    const iv=crypto.createHash('md5').update('ydsecret://query/iv/C@lZe2YzHtZ2CYgaXKSVfsb7Y4QWHjITPPZ0nQp87fBeJ!Iv6v^6fvi2WN@bYpJ4').digest();
    const dec=crypto.createDecipheriv('aes-128-cbc',key,iv);
    s=Buffer.concat([dec.update(Buffer.from(txt.replace(/-/g,'+').replace(/_/g,'/'),'base64')),dec.final()]).toString('utf8').trim();
  }catch(e){s='DECRYPT_ERR '+e.message+' raw='+txt.slice(0,80)}
  console.log(TEXT,'=>',s.slice(0,260));
}
