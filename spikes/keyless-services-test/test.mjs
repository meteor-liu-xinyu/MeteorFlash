// 实测 pot 社区插件里的「免配置」在线翻译服务是否仍可用（2026-12-14，本机网络）
// 用法: node test.mjs
import crypto from 'node:crypto';

const TEXT_EN = 'Hello, world! The weather is nice today.';
const TEXT_ZH = '今天天气不错，我们去公园散步吧。';

async function req(name, fn) {
  const t0 = Date.now();
  try {
    const out = await fn();
    const ms = Date.now() - t0;
    console.log(`[OK]   ${name} (${ms}ms) -> ${JSON.stringify(out).slice(0, 140)}`);
    return { name, ok: true, ms, out };
  } catch (e) {
    const ms = Date.now() - t0;
    console.log(`[FAIL] ${name} (${ms}ms) -> ${String(e?.message || e).slice(0, 200)}`);
    return { name, ok: false, ms, err: String(e?.message || e) };
  }
}

const J = (r) => r.json();
const T = (ms = 9000) => AbortSignal.timeout(ms);

const tests = [
  ['火山翻译(crx)', async () => {
    const r = await fetch('https://translate.volcengine.com/crx/translate/v1', {
      method: 'POST', headers: { 'content-type': 'application/json' }, signal: T(),
      body: JSON.stringify({ source_language: 'en', target_language: 'zh', text: TEXT_EN }),
    });
    const d = await J(r);
    if (!r.ok || !d.translation) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d.translation;
  }],
  ['腾讯交互翻译(transmart)', async () => {
    const r = await fetch('https://transmart.qq.com/api/imt', {
      method: 'POST', signal: T(),
      headers: {
        'Content-Type': 'application/json',
        'user-agent': 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/110.0.0.0 Safari/537.36',
        referer: 'https://transmart.qq.com/zh-CN/index',
      },
      body: JSON.stringify({
        header: { fn: 'auto_translation', client_key: 'browser-chrome-110.0.0-Mac OS-df4bd4c5-a65d-44b2-a40f-42f34f3535f2-1677486696487' },
        type: 'plain', model_category: 'normal',
        source: { lang: 'en', text_list: [TEXT_EN] }, target: { lang: 'zh' },
      }),
    });
    const d = await J(r);
    if (!r.ok || !d.auto_translation) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d.auto_translation.join('\n').trim();
  }],
  ['彩云小译', async () => {
    const r = await fetch('https://interpreter.cyapi.cn/v1/translator', {
      method: 'POST', signal: T(),
      headers: {
        'Content-Type': 'application/json',
        'x-authorization': 'token ssdj273ksdiwi923bsd9',
        'user-agent': 'caiyunInterpreter/5 CFNetwork/1404.0.5 Darwin/22.3.0',
      },
      body: JSON.stringify({
        source: TEXT_EN, detect: true, os_type: 'ios', device_id: 'F1F902F7-1780-4C88-848D-71F35D88A602',
        trans_type: 'en2zh', media: 'text', request_id: Date.now() % 1000000000, user_id: '', dict: true,
      }),
    });
    const d = await J(r);
    if (!r.ok || !d.target) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d.target;
  }],
  ['腾讯翻译君(wxapp)', async () => {
    const q = new URLSearchParams({
      source: 'I18N', target: 'I18N', sourceText: TEXT_EN, platform: 'WeChat_APP',
      guid: 'oqdgX0SIwhvM0TmqzTHghWBvfk22', candidateLangs: 'en|zh',
    });
    const r = await fetch('https://wxapp.translator.qq.com/api/translate?' + q, {
      method: 'GET', signal: T(),
      headers: {
        'User-Agent': 'Mozilla/5.0 (iPhone; CPU iPhone OS 16_3_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 MicroMessenger/8.0.32(0x18002035) NetType/WIFI Language/zh_TW',
        'Content-Type': 'application/json',
        Referer: 'https://servicewechat.com/wxb1070eabc6f9107e/117/page-frame.html',
      },
    });
    const d = await J(r);
    if (!r.ok || !d.targetText) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d.targetText;
  }],
  ['Papago(naver)', async () => {
    const form = new URLSearchParams({ source: 'en', target: 'zh-CN', text: TEXT_EN, dict: 'false', useGlossary: 'false', honorific: 'false' });
    const r = await fetch('https://papago.naver.com/api/text/translation', {
      method: 'POST', signal: T(),
      headers: { 'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8' },
      body: form.toString(),
    });
    const d = await J(r);
    if (!r.ok || typeof d.translatedText !== 'string') throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d.translatedText;
  }],
  ['有道(webtranslate)', async () => {
    const mysticTime = Date.now().toString();
    const sign = crypto.createHash('md5').update(`client=fanyideskweb&mysticTime=${mysticTime}&product=webfanyi&key=Vy4EQ1uwPkUoqvcP1nIu6WiAjxFeA3Y3`).digest('hex');
    const form = new URLSearchParams({
      i: TEXT_EN, from: 'en', to: 'zh-CHS', dictResult: 'true', keyid: 'webfanyi', sign,
      client: 'fanyideskweb', product: 'webfanyi', appVersion: '1.0.0', vendor: 'web',
      pointParam: 'client,mysticTime,product', mysticTime, keyfrom: 'fanyi.web',
    });
    const r = await fetch('https://dict.youdao.com/webtranslate', {
      method: 'POST', signal: T(),
      headers: {
        'user-agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36',
        origin: 'https://fanyi.youdao.com', referer: 'https://fanyi.youdao.com/',
        cookie: 'OUTFOX_SEARCH_USER_ID=123456789@1.2.3.4; OUTFOX_SEARCH_USER_ID_NCOO=123456789.123456789',
        'content-type': 'application/x-www-form-urlencoded',
      },
      body: form.toString(),
    });
    const txt = await r.text();
    if (!r.ok) throw new Error(r.status + ' ' + txt.slice(0, 120));
    const key = crypto.createHash('md5').update('ydsecret://query/key/B*RGygVywfNBwpmBaZg*WT7SIOUP2T0C9WHMZN39j^DAdaZhAnxvGcCY6VYFwnHl').digest();
    const iv = crypto.createHash('md5').update('ydsecret://query/iv/C@lZe2YzHtZ2CYgaXKSVfsb7Y4QWHjITPPZ0nQp87fBeJ!Iv6v^6fvi2WN@bYpJ4').digest();
    const dec = crypto.createDecipheriv('aes-128-cbc', key, iv);
    const b64 = txt.replace(/-/g, '+').replace(/_/g, '/');
    const json = JSON.parse(Buffer.concat([dec.update(Buffer.from(b64, 'base64')), dec.final()]).toString('utf8').trim());
    if (json.translateResult) return json.translateResult.map((p) => p.map((x) => x.tgt).join('')).join('\n');
    throw new Error('no translateResult: ' + JSON.stringify(json).slice(0, 120));
  }],
  ['百度(hjfile 代理)', async () => {
    const form = new URLSearchParams({ content: TEXT_EN });
    const r = await fetch('http://res.d.hjfile.cn/v10/dict/translation/en/en', {
      method: 'POST', signal: T(),
      headers: {
        Origin: 'http://res.d.hjfile.cn', Referer: 'http://res.d.hjfile.cn/app/trans',
        'User-Agent': 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/109.0.0.0 Safari/537.36',
        'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8',
        Cookie: 'HJ_UID=390f25c7-c9f3-b237-f639-62bd23cd431f; HJC_USRC=uzhi; HJC_NUID=1',
      },
      body: form.toString(),
    });
    const d = await J(r);
    if (!r.ok || !d?.data?.content) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d.data.content;
  }],
  ['MOJi辞書(日→中)', async () => {
    const r = await fetch('https://api.mojidict.com/parse/functions/union-api', {
      method: 'POST', signal: T(),
      headers: { 'Content-Type': 'application/json;charset=UTF-8' },
      body: JSON.stringify({
        functions: [{ name: 'search-all', params: { text: '食べる', types: [102, 106, 103] } }],
        _ClientVersion: 'js3.4.1', _ApplicationId: 'E62VyFVLMiW7kvbtVq3p', g_os: 'PCWeb',
        g_ver: 'v4.8.8.20240829', _InstallationId: '1b2822a6-ede5-43e3-addb-00003642f992',
      }),
    });
    const d = await J(r);
    const sr = d?.result?.results?.['search-all']?.result;
    if (!r.ok || !sr) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return (sr.word?.searchResult || []).slice(0, 2).map((x) => x.title + ' | ' + String(x.excerpt).slice(0, 30));
  }],
  ['Free Dictionary API', async () => {
    const r = await fetch('https://api.dictionaryapi.dev/api/v2/entries/en/hello', { signal: T() });
    const d = await J(r);
    if (!r.ok || !Array.isArray(d)) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d[0].word + ' / ' + (d[0].meanings?.[0]?.definitions?.[0]?.definition || '').slice(0, 60);
  }],
  ['LibreTranslate 默认实例(atomjump)', async () => {
    const r = await fetch('https://translate.atomjump.com/translate', {
      method: 'POST', signal: T(),
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ q: TEXT_EN, source: 'en', target: 'zh', format: 'text' }),
    });
    const d = await J(r);
    if (!r.ok || !d.translatedText) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d.translatedText;
  }],
  ['SimplyTranslate', async () => {
    const r = await fetch('https://api.simplytranslate.ai/translate', {
      method: 'POST', signal: T(),
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ text: TEXT_EN, from: 'en', to: 'zh' }),
    });
    const d = await J(r);
    if (!r.ok || d.error || !d.result) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d.result;
  }],
  ['pot 内置 Lingva (lingva.pot-app.com)', async () => {
    const r = await fetch(`https://lingva.pot-app.com/api/v1/en/zh/${encodeURIComponent(TEXT_EN)}`, { signal: T() });
    const d = await J(r);
    if (!r.ok || !d.translation) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d.translation;
  }],
  ['pot 内置 Google(gtx)', async () => {
    const q = new URLSearchParams({ client: 'gtx', sl: 'en', tl: 'zh-CN', hl: 'zh-CN', ie: 'UTF-8', oe: 'UTF-8', otf: '1', ssel: '0', tsel: '0', kc: '7', q: TEXT_EN });
    const dt = 'dt=at&dt=bd&dt=ex&dt=ld&dt=md&dt=qca&dt=rw&dt=rm&dt=ss&dt=t';
    const r = await fetch(`https://translate.google.com/translate_a/single?${dt}&${q}`, { signal: T(), headers: { 'content-type': 'application/json' } });
    const d = await J(r);
    if (!r.ok || !Array.isArray(d)) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return Array.isArray(d[0]) ? d[0].map((x) => x[0]).join('') : JSON.stringify(d).slice(0, 80);
  }],
  ['pot 内置 Bing(edge token)', async () => {
    const tr = await fetch('https://edge.microsoft.com/translate/auth', {
      signal: T(),
      headers: { 'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/113.0.0.0 Safari/537.36 Edg/113.0.1774.42' },
    });
    const token = await tr.text();
    if (!tr.ok || !token) throw new Error('token failed ' + tr.status);
    const r = await fetch('https://api-edge.cognitive.microsofttranslator.com/translate?from=en&to=zh-Hans&api-version=3.0&includeSentenceLength=true', {
      method: 'POST', signal: T(),
      headers: { authorization: 'Bearer ' + token, 'content-type': 'application/json' },
      body: JSON.stringify([{ Text: TEXT_EN }]),
    });
    const d = await J(r);
    if (!r.ok || !d?.[0]?.translations?.[0]?.text) throw new Error(r.status + ' ' + JSON.stringify(d).slice(0, 120));
    return d[0].translations[0].text;
  }],
];

const results = [];
for (const [name, fn] of tests) results.push(await req(name, fn));
console.log('\n=== summary ===');
for (const r of results) console.log(`${r.ok ? 'OK  ' : 'FAIL'} ${r.name}${r.ok ? ' ' + r.ms + 'ms' : ' :: ' + r.err.slice(0, 100)}`);
