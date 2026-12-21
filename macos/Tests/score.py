"""Same normalization & character edit distance as tests/benchmarks/score.py."""
from pathlib import Path
import json,statistics,sys,math,collections,importlib.util
root=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('tingzi_score',root/'tests/benchmarks/score.py')
sc=importlib.util.module_from_spec(spec);spec.loader.exec_module(sc)
folder=root/'.build'/'macos'
refs={r['id']:r for r in json.loads((folder/'cases/refs.json').read_text())}
rows=collections.defaultdict(dict)
for path in (sys.argv[1:] or ['fixed','auto']):
    for line in (folder/(path+'.jsonl')).read_text().splitlines():
        x=json.loads(line);k=x['id'];r=refs[k]
        a,b=sc.norm(r['ref']),sc.norm(x['text'])
        x.update(err=sc.ed(a,b),n=len(a),group=r['group'])
        rows[x['mode']][k]=x
print('method | subset | count | errors / reference | CER | median, P90 projected tail ms')
for mode,items in rows.items():
    for label in ['all','<=30','question','public','new','mix','rapid']:
        def matches(x):
            return label=='all' or label==x['group'] or (label=='<=30' and x['seconds']<=30) or (label=='mix' and x['id'].startswith('mix'))
        data=[v for v in items.values() if matches(v)]
        if not data:continue
        latency=sorted(d['tailMS'] for d in data)
        err,n=sum(x['err'] for x in data),sum(x['n'] for x in data)
        print(f'{mode:12} {label:10} {len(data):3} {err:4}/{n:4} {100*err/n:5.2f}%  {statistics.median(latency):6.1f}  {latency[math.ceil(0.9*len(data))-1]:6.1f}')
print('id',*rows)
for k in refs:
    print(k,*[(items[k]['err'] if k in items else '-') for items in rows.values()])
