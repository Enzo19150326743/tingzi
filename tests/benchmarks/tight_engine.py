from runasr import *

batch=list(samples())
for key in (sys.argv[1:] or ['xo']):
    r=recognizer(key,4)
    stream=key=='xs'
    decode(r,batch[0][2],stream)
    for i in (1,2,9):
        name,ref,x=batch[i]
        x=x[:np.flatnonzero(abs(x)>.002)[-1]+801]
        for rep in range(3):
            a=time.perf_counter()
            s=r.create_stream()
            if stream:
                for j in range(0,len(x),160):
                    s.accept_waveform(16000,x[j:j+160])
                    while r.is_ready(s):r.decode_stream(s)
                a=time.perf_counter()
                s.accept_waveform(16000,np.zeros(16000,np.float32))
                s.input_finished()
                while r.is_ready(s):r.decode_stream(s)
                h=r.get_result(s)
            else:
                s.accept_waveform(16000,x)
                r.decode_stream(s)
                h=s.result.text

            delay=round(1000*(time.perf_counter()-a),2)

            print(key,name,rep,delay,ed(norm(ref),norm(h)),flush=True)
