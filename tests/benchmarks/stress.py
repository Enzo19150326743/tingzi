from runasr import *
import subprocess as sub
noisy=[]
rng=np.random.default_rng(518)
for name,ref,x in list(samples())[:10]:
    # 15dB SNR relative to whole utterance, with a low bit-rate voice encode/decode.
    z=np.clip(x+np.sqrt(np.mean(x*x))*10**(-15/20)*rng.normal(size=len(x)),-1,1).astype('<f4')
    def ff(args,data):
        return sub.run(['ffmpeg','-v','error','-nostdin']+args,input=data,stdout=sub.PIPE,check=True).stdout
    og=ff(['-f','f32le','-ar','16000','-ac','1','-i','pipe:0','-c:a','libopus','-b:a','16k','-application','voip','-f','ogg','pipe:1'],z.tobytes())
    y=np.frombuffer(ff(['-i','pipe:0','-ar','16000','-ac','1','-f','f32le','pipe:1'],og),'<f4').copy()
    noisy.append((name,ref,y))
OUT.mkdir(exist_ok=True)
for key in (sys.argv[1:] or ['xo']):
    if key not in ('old','xs','xo','para','sv','fun','qw'):raise ValueError(key)
    r=recognizer(key,1 if key=='old' else 4)
    stream=key in ('old','xs','para')
    errs=0
    with open(OUT/f'noise-{key}.jsonl','w',encoding='utf-8') as out:
        for name,ref,x in noisy:
            h,tt,tm=decode(r,x,stream)
            err=ed(norm(ref),norm(h))
            errs+=err
            print(json.dumps(dict(id=name,hyp=h,err=err,ms=tm),ensure_ascii=False),file=out,flush=True)
        print(key,errs,flush=True)
    if key=='fun':
        name,ref,x=list(samples())[9]
        f=np.flatnonzero(abs(x)>.002)
        for label,y in [('original',x),('trimmed',x[:f[-1]+800]),('two_parts',[x[:16000*14],x[16000*14:]])]:
            txt=''.join(decode(r,z,False)[0] for z in (y if isinstance(y,list) else [y]))
            print(label,ed(norm(ref),norm(txt)),txt,flush=True)
    del r
