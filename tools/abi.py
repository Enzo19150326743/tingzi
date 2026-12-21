from pathlib import Path
import re
import sys
h=Path(sys.argv[1]).read_text(encoding='utf8')
h=re.sub(r'/\*.*?\*/','',h,flags=re.S)
h=re.sub(r'//[^\n]*','',h)
types=dict(re.findall(r'typedef struct SherpaOnnx(\w+)\s*\{([^{}]+)\}\s*\w+;',h))
done=set()
out=['// Generated from the sherpa-onnx 2.0.4 C API. Apache-2.0. x64 ABI.','using System;','using System.Runtime.InteropServices;','namespace Ting.Native {']
def add(t):
 if t in done:return
 done.add(t)
 body=[]
 for v in types[t].split(';'):
    v=v.strip()
    if not v:continue
    m=re.fullmatch(r'(.+?)(\w+)',v)
    ty=m[1].strip()
    if '*' in ty:ty='IntPtr'
    elif ty.startswith('SherpaOnnx'):
        ty=ty[len('SherpaOnnx'):]
        add(ty)
    else:ty={'float':'float','int32_t':'int'}[ty]
    body.append('    public '+ty+' @'+m[2]+';')
 out.extend(['[StructLayout(LayoutKind.Sequential)]','internal struct '+t+' {',*body,'}'])
add('OfflineRecognizerConfig')
out.append('}')
Path(sys.argv[2]).write_text('\n'.join(out),encoding='utf-8-sig')
