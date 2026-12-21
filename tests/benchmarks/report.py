from score import *
from html import escape as esc
from collections import defaultdict
from statistics import median
def load(p):
    return [json.loads(l) for l in Path(p).read_text(encoding='utf-8-sig').splitlines()]
models={'xo':'X-ASR 整句','xs':'X-ASR 流式 480 ms','qw':'Qwen3-ASR 0.6B','fun':'Fun-ASR Nano','sv':'Nano 编码器版','para':'Paraformer 流式','old':'原版 Zipformer 14M'}
main={k:load(next(W.glob('main-'+k+'-*.jsonl'))) for k in models}
stress={k:load(W/f'noise-{k}.jsonl') for k in models}
assert all(len(v)==20 for v in main.values()) and all(len(v)==10 for v in stress.values())
for k in models:
    for r,v in zip(main[k],stress[k]):
        assert r['id']==v['id'] and ed(norm(r['ref']),norm(v['hyp']))==v['err']
out=['''<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>中文短句转写 · 本机横测</title>
<style>
*{box-sizing:border-box}body{margin:0;font:15px/1.65 "Microsoft YaHei UI",sans-serif;color:#1b2931;background:#f6f8f7}main{max-width:1060px;margin:auto;padding:44px 38px 64px}header{border-top:4px solid #086457;padding-top:18px}h1{font-size:clamp(25px,4.7vw,38px);margin:9px 0;line-height:1.35;letter-spacing:-.5px}h2{font-size:21px;margin:34px 0 7px}p{margin:7px 0 14px}small,.meta{color:#52656d;font-size:13px}.meta{letter-spacing:.7px}b,a{color:#086457}div.grid{overflow:auto;background:white;border:1px solid #dbe3e1;border-radius:10px}table{border-collapse:collapse;width:100%;white-space:nowrap;font-variant-numeric:tabular-nums}td,th{padding:10px 14px;text-align:right;border-bottom:1px solid #e3e9e8}th{font-size:13px;color:#53646c;background:#edf2f0}tr:last-child td{border-bottom:0}td:first-child,th:first-child{text-align:left}tr.pick{color:#055749;background:#e3f4ed;font-weight:600}details{background:white;padding:12px 16px;border-bottom:1px solid #dbe3e1}summary{cursor:pointer;font-weight:600}summary:hover{color:#086457}details p{margin:5px 0 12px}details[open] summary{margin-bottom:12px}summary small{float:right;font-weight:400}mark{background:#ffecd7;color:#8b3906}section{margin:14px 0 17px;border-left:3px solid #62b5a1;padding-left:15px}footer{margin-top:28px;color:#516368;font-size:13px}a{margin-right:10px} @media(max-width:640px){main{padding:26px 13px}td,th{padding:8px 10px;font-size:13px}summary small{display:block;float:none}}@media print{body{background:white}main{padding:0}.grid{font-size:12px}td,th{padding:5px}details{break-inside:avoid}}
</style><main><header><div class="meta">2026.12.14　 /　 Windows 11　 /　 i5-12500H　 /　 CPU · INT8</div>
<h1>中文短句转写，停下来要等多久？</h1>
<p>在本机测试的 7 组配置里，<b>X-ASR 整句版</b>最适合优先保证中文准确率。需要看到实时字幕时，<b>480 ms 流式版</b>能更快交付最后几个字。480 ms 指模型分块长度。</p></header>
<h2>把速度和错字放在一起看</h2><p>前三列数字是字符错误数，越少越好。等待时间按 20 段主测试统计，包含模型收尾，未计键盘、系统采音和剪贴板。</p>
<div class="grid"><table><tr><th>模型配置</th><th>面试题 / 466 字</th><th>公开录音 / 292 字</th><th>加噪题 / 466 字</th><th>中位等待</th><th>28.8 秒长题</th></tr>''']
for k,m in models.items():
    d=main[k]
    cells=[m,sum(r['err'] for r in d[:10]),sum(r['err'] for r in d[10:]),sum(r['err'] for r in stress[k]),f"{median(r['tail'] for r in d):,.0f} ms",f"{d[9]['tail']:,.0f} ms"]
    out.append('<tr class="'+('pick' if k=='xo' else '')+'">'+''.join(f'<td>{v}</td>' for v in cells)+'</tr>')
out.append('''</table></div><p class="meta">每组先预热，再依次转写。流式模型用 10 ms 音频块预先处理，结束时补入 1 秒数字静音并立即解码。整句模型在结束时处理全段。原版保持 1 线程，新配置均设 4 线程。单轮计时会随机器负载波动。</p>
<section>Fun-ASR Nano 在 28.8 秒的干净长题上提前结束，单题产生 82 处错误，前 9 题合计 0 处。原音频复测仍有 82 处错误，拆成两段后为 0。这是当前推理配置在这一题的表现。</section>
<h2>说完立刻停，和自然停顿有什么区别？</h2><p>把合成句尾静音缩到约 50 ms，模拟音频送完就停。前两列耗时只计模型收尾，每题取 3 次中位数。最后一列另用隔离剪贴板验证提前识别。未接入真实按键和声卡。</p>''')
times=defaultdict(list)
for ln in (W/'tight-model.log').read_text(encoding='utf-8-sig').splitlines():
    if ln.startswith(('xo ','xs ')):
        k,q,rep,t,err=ln.split()
        times[k,q].append(float(t))
assert sum(map(len,times.values()))==18
out.append('<div class="grid"><table><tr><th>测试题（原始时长）</th><th>流式收尾</th><th>整句识别</th><th>利用尾部静音，含复制¹</th></tr>')
for r in load(W/'pace.jsonl')[:3]:
    q=r['id']
    out.append(f"""<tr><td>第 {int(q[1:])+1} 题 · {main['xo'][int(q[1:])]['dur']:.1f} 秒</td><td>{median(times['xs',q]):.0f} ms</td><td>{median(times['xo',q]):.0f} ms</td><td>{r['ms']:.2f} ms</td></tr>""")
out.append('''</table></div><p class="meta">¹ 另做的原速模拟，每题仅一次，写入隔离剪贴板后读回核对。原音频末尾有约 0.67–0.77 秒静音，检测到 180 ms 安静时预先识别，重新说话即作废，最后只复制一次。计时从模拟停止开始，不包括句尾停顿本身。几乎没有尾部静音的公开片段 far_5 未命中预计算，耗时 244 ms。</p>
<h2>逐题看差异</h2><p>点击查看模型原文。数字为该题字符错误数，斜线前后分别是干净版和加噪版。</p>''')
for i,r in enumerate(main['old'][:10]):
    out.append(f'<details><summary><small>{r["dur"]:.1f} 秒</small>第 {i+1} 题　{esc(r["ref"][:18])}{"…" if len(r["ref"])>18 else ""}</summary><b>参考文本</b><p>{esc(r["ref"])}</p>')
    for k,m in models.items():
        a,b=main[k][i],stress[k][i]
        out.append(f'<b>{m}</b>　<small>{a["err"]} / {b["err"]} 处</small><p>{esc(a["hyp"])}</p>')
        if a['hyp']!=b['hyp']:out.append(f'<p class="meta">加噪后　{esc(b["hyp"])}</p>')
    out.append('</details>')
out.append('''<h2>如何看待这次小样本</h2>
<p>10 道面试题由 Windows 本地中文语音合成。加噪版复用相同题目，混入 15 dB 信噪比白噪声，再用 16 kbps Opus 语音模式编解码。公开样例来自 FunASR，含 4 段远场口语和 6 段专业内容。样例有来源偏差，均非用户真实面试录音。</p>
<p>字符错误数是参考文本变成转写文本的最少增、删、替换次数。统一字符宽度、英文字母大小写和“8／八”，去除标点、空格和音效标注。各组均未设热词，未用外部模型纠错。Nano 编码器版使用 sherpa-onnx 的 SenseVoice 接口，与完整 Fun-ASR Nano 分开测试。</p>
<footer>运行环境为 sherpa-onnx 2.0.4。未启用 CUDA。<br>
<a href="https://k2-fsa.github.io/sherpa/onnx/x-asr/index.html">X-ASR 各版本</a>
<a href="https://huggingface.co/csukuangfj/sherpa-onnx-funasr-nano-int8-2025-12-30/blob/main/test_wavs/README.md">公开样本和参考文本</a>
<a href="https://k2-fsa.github.io/sherpa/onnx/qwen3-asr/pretrained.html">Qwen3-ASR</a>
<a href="https://huggingface.co/FunAudioLLM/Fun-ASR-Nano-2512">Fun-ASR Nano</a>
<a href="https://k2-fsa.github.io/sherpa/onnx/pretrained_models/online-paraformer/paraformer-models.html">Paraformer</a>
</footer></main></html>''')
(W.parents[2]/'docs'/'中文短句转写横测.html').write_text(''.join(out),encoding='utf-8')
