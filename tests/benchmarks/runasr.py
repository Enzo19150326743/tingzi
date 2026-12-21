from score import *
import sys, time, wave, os
os.environ.setdefault('OPENBLAS_NUM_THREADS', '1')
import numpy as np
import sherpa_onnx as so
BASE=Path(__file__).resolve().parent
ROOT=BASE.parent.parent
OUT=BASE/"results"
def folder(prefix):
    if prefix=='x-asr-zip':
        return ROOT/"app"/"model"
    path=next((p for p in (BASE/"models").glob("sherpa-onnx-"+prefix+"*") if p.is_dir()), None)
    if path is None:
        raise FileNotFoundError(f"未安装此候选模型 {prefix}，正式版请使用 xo")
    return path
def read(file):
    with wave.open(str(file)) as w:
        assert w.getnchannels()==1 and w.getsampwidth()==2
        x=np.frombuffer(w.readframes(w.getnframes()),'<i2').astype(np.float32)/32768
        if w.getframerate()!=16000: raise ValueError("16kHz audio required")
        return x
def samples():
    for ln in (W/"main-xo-4.jsonl").read_text(encoding="utf8").splitlines():
        info=json.loads(ln)
        k=info["id"]
        folder=BASE.parent/"samples"
        yield k,info["ref"],read(folder/(k+".wav"))
def recognizer(key,threads):
    kw=dict(num_threads=threads,provider='cpu')
    if key=='old':
        f=folder("streaming-zipformer-zh-14M")
        return so.OnlineRecognizer.from_transducer(tokens=str(f/"tokens.txt"),encoder=str(f/"encoder-epoch-99-avg-1.int8.onnx"),decoder=str(f/"decoder-epoch-99-avg-1.onnx"),joiner=str(f/"joiner-epoch-99-avg-1.int8.onnx"),**kw)
    if key=='para':
        f=folder('streaming-paraformer')
        return so.OnlineRecognizer.from_paraformer(tokens=str(f/'tokens.txt'),encoder=str(f/'encoder.int8.onnx'),decoder=str(f/'decoder.int8.onnx'),**kw)
    if key in ['xs','xo']:
        f=folder('x-asr-480' if key=='xs' else 'x-asr-zip')
        def get(n):return str(next(f.glob(n+'*.onnx')))
        cls=so.OnlineRecognizer if key=='xs' else so.OfflineRecognizer
        return cls.from_transducer(tokens=str(f/'tokens.txt'),encoder=get('encoder'),decoder=get('decoder'),joiner=get('joiner'),**kw)
    if key=='sv':
        f=folder('sense-voice')
        return so.OfflineRecognizer.from_sense_voice(model=str(f/'model.int8.onnx'),tokens=str(f/'tokens.txt'),language='zh',use_itn=True,**kw)
    if key=='fun':
        f=folder('funasr-nano')
        return so.OfflineRecognizer.from_funasr_nano(encoder_adaptor=str(f/'encoder_adaptor.int8.onnx'),llm=str(f/'llm.int8.onnx'),embedding=str(f/'embedding.int8.onnx'),tokenizer=str(f/'Qwen3-0.6B'),max_new_tokens=256,**kw)
    if key=='qw':
        f=folder('qwen3')
        return so.OfflineRecognizer.from_qwen3_asr(conv_frontend=str(f/'conv_frontend.onnx'),encoder=str(f/'encoder.int8.onnx'),decoder=str(f/'decoder.int8.onnx'),tokenizer=str(f/'tokenizer'),max_new_tokens=256,**kw)
def decode(r,x,stream,tail=1.0):
    a=time.perf_counter()
    s=r.create_stream()
    if stream:
        for i in range(0,len(x),160):
            s.accept_waveform(16000,x[i:i+160])
            while r.is_ready(s):r.decode_stream(s)
        b=time.perf_counter()
        s.accept_waveform(16000,np.zeros(round(16000*tail),np.float32))
        s.input_finished()
        while r.is_ready(s):r.decode_stream(s)
        text=r.get_result(s)
    else:
        b=a
        s.accept_waveform(16000,x)
        r.decode_stream(s)
        text=s.result.text
    end=time.perf_counter()
    return text,round((end-a)*1000,1),round((end-b)*1000,1)
def run(key,threads,mode):
    stream=key in ('old','xs','para')
    batch=list(samples())
    assert len(batch)==20,len(batch)
    print(key,threads,mode,flush=True)
    a=time.perf_counter()
    r=recognizer(key,threads)
    print('load',round(time.perf_counter()-a,2),flush=True)
    decode(r,batch[0][2],stream)
    if mode=='tune':batch=[batch[1],batch[2]]
    if mode=='low':batch=batch[:3]
    OUT.mkdir(exist_ok=True)
    with open(OUT/f'{mode}-{key}-{threads}.jsonl','w',encoding='utf-8') as out:
        for name,ref,x in batch:
            if mode=='low':
                f=np.flatnonzero(abs(x)>.005)
                x=x[f[0]:f[-1]+1]*np.float32(10**(-18/20))
            hyp,total,tail=decode(r,x,stream)
            err=ed(norm(ref),norm(hyp))
            row=dict(key=key,threads=threads,id=name,dur=round(len(x)/16000,3),total=total,tail=tail,err=err,n=len(norm(ref)),ref=ref,hyp=hyp)
            print(json.dumps(row,ensure_ascii=False),file=out,flush=True)
            print(name,total,tail,err,hyp[:110],flush=True)
if __name__=='__main__':
    import argparse
    parser=argparse.ArgumentParser()
    parser.add_argument("model",nargs="?",default="xo",choices=("xo","xs","old","para","qw","fun","sv"))
    parser.add_argument("threads",nargs="?",type=int,default=2,choices=range(1,17))
    parser.add_argument("mode",nargs="?",default="main",choices=("main","low","tune"))
    a=parser.parse_args()
    run(a.model,a.threads,a.mode)
