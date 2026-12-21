from pathlib import Path
import json,statistics,math
def info():
    for key in ('old','xs','para','xo','sv','qw','fun','split'):
        for p in (Path(__file__).resolve().parent/'baseline').glob('main-'+key+'-*.jsonl'):
            rows=[json.loads(s) for s in p.read_text(encoding='utf-8').splitlines()]
            if not rows:continue
            def rate(rr):
                n=sum(i["n"] for i in rr)
                e=sum(i["err"] for i in rr)
                return f'{e}/{n}={e*100/n:.2f}%' if n else '-'
            t=sorted(r['tail'] for r in rows)
            print(key,len(rows),rate(rows[:10]),rate(rows[10:]),rate(rows[10:14]),rate(rows[14:]),rate(rows),round(statistics.median(t),1),t[math.ceil(.95*len(t))-1],rows[9]['tail'] if len(rows)>9 else '',round(sum(r["total"] for r in rows)/sum(r['dur']*1000 for r in rows),3))
if __name__=="__main__":info()
