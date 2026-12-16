import json, sys, time, numpy as np, onnxruntime as ort

TOK = json.load(open('models/en-zh/tokenizer.json', encoding='utf-8'))
vocab_list = TOK['model']['vocab']
piece2id = {}
scores = []
for i, (p, s) in enumerate(vocab_list):
    piece2id[p] = i
    scores.append(float(s))
unk_id = TOK['model']['unk_id']   # 2
eos_id = 0
pad_id = 65000
max_piece = max(len(p) for p in piece2id)

def encode(text, add_target_lang=True):
    text = ' '.join(text.split())
    # Metaspace: replace spaces with ▁, add prefix space
    s = '▁' + text.replace(' ', '▁')
    n = len(s)
    # Viterbi unigram
    best = [(-1e18, -1, -1)] * (n + 1)
    best[0] = (0.0, 0, 0)
    min_score = min(scores) - 10.0
    for i in range(n):
        if best[i][0] <= -1e17: continue
        for j in range(i + 1, min(n, i + max_piece) + 1):
            piece = s[i:j]
            pid = piece2id.get(piece)
            if pid is not None:
                sc = best[i][0] + scores[pid]
                if sc > best[j][0]:
                    best[j] = (sc, i, pid)
        # unknown single char
        sc = best[i][0] + min_score
        if sc > best[i + 1][0]:
            best[i + 1] = (sc, i, unk_id)
    ids = []
    j = n
    while j > 0:
        _, i, pid = best[j]
        ids.append(pid)
        j = i
    ids.reverse()
    if add_target_lang:
        ids = [piece2id['>>cmn_Hans<<']] + ids
    ids.append(eos_id)
    return ids

def decode(ids):
    out = []
    for i in ids:
        if i in (eos_id, pad_id): continue
        p = vocab_list[i][0]
        if p.startswith('>>') and p.endswith('<<'): continue
        out.append(p)
    s = ''.join(out).replace('▁', ' ').strip()
    return s

sess_enc = ort.InferenceSession('models/en-zh/encoder_model_quantized.onnx', providers=['CPUExecutionProvider'])
sess_dec = ort.InferenceSession('models/en-zh/decoder_model_quantized.onnx', providers=['CPUExecutionProvider'])
dec_in_names = [i.name for i in sess_dec.get_inputs()]

def translate(text, max_new=120):
    ids = encode(text)
    print('src ids', ids[:12], 'len', len(ids), 'tokens', [vocab_list[i][0] for i in ids[:10]])
    inp = np.array([ids], dtype=np.int64)
    mask = np.ones_like(inp)
    hidden = sess_enc.run(None, {'input_ids': inp, 'attention_mask': mask})[0]
    cur = [pad_id]
    out_ids = []
    for step in range(max_new):
        dec = np.array([cur], dtype=np.int64)
        feeds = {'input_ids': dec, 'encoder_hidden_states': hidden, 'encoder_attention_mask': mask}
        logits = sess_dec.run(None, feeds)[0]
        nxt = int(np.argmax(logits[0, -1, :]))
        if nxt == eos_id: break
        out_ids.append(nxt)
        cur.append(nxt)
    return decode(out_ids)

if __name__ == '__main__':
    texts = sys.argv[1:] or ['Hello, world!', 'The weather is nice today, let\'s go for a walk in the park.', 'Machine translation runs offline on your computer.']
    for t in texts:
        st = time.time()
        try:
            r = translate(t)
            print(f'>> {t}\n<< {r}  ({time.time()-st:.2f}s)\n')
        except Exception as e:
            import traceback; traceback.print_exc(); print('ERR', e)
