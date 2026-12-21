from pathlib import Path
import json, re, unicodedata
W=Path(__file__).resolve().parent / "baseline"
def norm(t):
    return ''.join(c for c in unicodedata.normalize('NFKC',re.sub('<[^>]+>','',t)).lower().replace('8','八') if c.isalnum())
def ed(a,b):
    r=list(range(len(b)+1))
    for i,x in enumerate(a,1):
        p,r=r,[i]
        for j,y in enumerate(b,1):
            r.append(min(r[-1]+1,p[j]+1,p[j-1]+(x!=y)))
    return r[-1]
