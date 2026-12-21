"""Create only synthetic & public test mixes in .build, never from captured audio."""
from pathlib import Path
from array import array
import json, wave, subprocess, sys, tempfile, random, math
root=Path(__file__).resolve().parents[2]
out=root/'.build'/'macos'/'cases'
out.mkdir(exist_ok=True,parents=True)
records=[]
def load(path):
    with wave.open(str(path)) as w:
        assert (w.getnchannels(),w.getframerate(),w.getsampwidth())==(1,16000,2)
        a=array('h');a.frombytes(w.readframes(w.getnframes()));return a
def add(name,x,ref,group):
    with wave.open(str(out/(name+'.wav')),'wb') as w:
        w.setnchannels(1);w.setframerate(16000);w.setsampwidth(2);w.writeframes(x.tobytes())
    records.append(dict(id=name,ref=ref,group=group,seconds=len(x)/16000))
def trim(a,tail=800):
    idx=[i for i,v in enumerate(a) if abs(v)>30]
    return a[max(0,idx[0]-320):idx[-1]+tail]
def tight(a):
    # Compress long gaps to 40 ms without clipping the adjacent voiced frames.
    result=array('h'); quiet=0
    for i in range(0,len(a),160):
        f=a[i:i+160]
        quiet=quiet+1 if max(map(abs,f))<22 else 0
        if quiet<=4: result.extend(f)
    return result
def voice(text,rate,person='Tingting'):
    with tempfile.TemporaryDirectory() as t:
        src=Path(t)/'src.aiff';dst=Path(t)/'out.wav'
        subprocess.run(['say','-v',person,'-r',str(rate),'-o',str(src),text],check=True)
        subprocess.run(['afconvert','-f','WAVE','-d','LEI16@16000',str(src),str(dst)],check=True)
        return load(dst)
bank={}
for line in (root/'tests/benchmarks/baseline/main-xo-4.jsonl').read_text().splitlines():
    d=json.loads(line);k=d['id']; x=load(root/'tests/samples'/(k+'.wav'))
    bank[k]=(x,d['ref'])
    add(k,x,d['ref'],'question' if k.startswith('q') else 'public')
extra=[
'假设你负责的新用户引导上线了两周，注册人数增加了百分之十五，但是第二天回来的人反而少了。你准备先看哪些数据，怎么判断是不是这次改动造成的？',
'如果商家申诉说自己的商品被误判了，但是这个商品已经有不少用户投诉，你会先找哪些证据？假如最后确认确实是系统误判，你会如何处理已经受到影响的订单？',
'假如你现在只能招一个人，一个候选人很会分析数据，但是沟通经验不多，另一个特别擅长跨部门协作，但是不太会写代码，你准备怎么选？',
'请你解释一下订单量增长和销售额增长有什么区别。假设转化率从百分之三变成了百分之五，提升了多少个百分点？如果只允许看一个指标，你会选什么？',
'你能说一个你亲手做过的用户研究吗？我想了解你当时为什么要做这次研究，从哪里找到的用户，具体问了几个问题。最后，你收集的意见有没有改变产品的设计？',
'你前面说的是去年第三季度，对吗？不好意思，我重新说一下，我想问的是今年第二季度，具体从四月到六月这三个月，和去年同期相比发生了什么变化？',
'Can you explain how you would measure success for a new product and what you would do if your first experiment failed?',
'比如说平台的 GMV 连续三周下降，你会从哪些方面去分析？如果想做一个 AB 实验，还需要注意哪些风险？']
for i,t in enumerate(extra):
    k='new'+str(i)
    x=voice(t,[211,228,248,236,205,255,175,222][i],'Samantha' if i==6 else 'Tingting')
    bank[k]=(x,t);add(k,trim(x),t,'new')
for i,(keys,gap,kind) in enumerate([
 ('q2 q6 q9',360,'pause'), ('new0 new1 new4',230,'pause'), ('q1 q0 new5 q4',800,'pause'),
 ('q9 new2 q8 new3',420,'pause'),('new1 new3',0,'rapid'),('q2 q6 q8',0,'rapid'),
 ('new4 q9 new0 new5',0,'rapid'),('q9 q6 q2 new4 new1',0,'rapid'),
 ('q2 q6 q9',260,'low'),('new0 q8 new2',220,'noise'),('q1 q3 q4 q5 q7 q8',180,'noise')]):
    x=array('h');ref=''
    for key in keys.split():
        if x:x.extend([0]*int(gap*16))
        z,t=bank[key];x.extend(trim(z,320));ref+=t
    if kind=='rapid':x=tight(x)
    if kind=='low':x=array('h',(int(v*0.026) for v in x))
    if kind=='noise':
        rng=random.Random(i);x=array('h',(min(32767,max(-32768,int(v+rng.gauss(0,52)))) for v in x))
    add('mix%02d'%i,x,ref,kind)
(out/'refs.json').write_text(json.dumps(records,ensure_ascii=False))
print(len(records),'cases',sum(d['seconds'] for d in records),'seconds')
