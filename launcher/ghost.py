import sys,struct,pathlib,hashlib,json,zipfile
P=pathlib.Path
root=P(sys.argv[1])
rt=root/'Runtime'
out=P('build/ghost')
out.mkdir(parents=True,exist_ok=True)
def index(file):
    with file.open('rb') as f:
        head=f.read(40)
        off={b'2KPR':13,b'GKPR':4}[head[:4]]
        if not struct.unpack_from('<I',head,off)[0]:return
        n,sz,info,count=struct.unpack_from('<IIII',head,off)
        assert sz==n*20
        off+=12
        if 'patch' in file.stem:off+=4+count*8
        f.seek(off)
        entries=sorted(struct.iter_unpack('<QQI',f.read(sz)),key=lambda v:v[1])
        if not entries:return
        assert entries[0][1]==off+sz+info,(file,entries[0][1],off+sz+info)
        for j,(key,start,_) in enumerate(entries):
            end=entries[j+1][1] if j+1<n else file.stat().st_size
            yield key,start,end-start
targets=[rt/'chunk0patch300.rpkg',rt/'chunk20patch300.rpkg']
lookup={(key,size):[] for file in targets for key,_,size in index(file)}
for file in sorted(rt.glob('chunk*.rpkg')):
    if file in targets:continue
    for k,pos,size in index(file):
        if (k,size) in lookup:lookup[k,size].append((file,pos))
def digest(b):return hashlib.sha256(b).hexdigest()
def record(file,parts):
    data=file.read_bytes()
    raw=bytearray()
    lines=[digest(data)]
    cursor=0
    for dest,src,start,n in sorted(parts):
        if dest>cursor:
            lines.append('delta %d %d'%(len(raw),dest-cursor))
            raw.extend(data[cursor:dest])
        lines.append('%s %d %d'%(src,start,n))
        cursor=dest+n
    if cursor<len(data):
        lines.append('delta %d %d'%(len(raw),len(data)-cursor))
        raw.extend(data[cursor:])
    print(file.name,len(data),'local ranges',len(parts),'new bytes',len(raw))
    (out/(file.name+'.map')).write_text('\n'.join(lines))
    (out/(file.name+'.delta')).write_bytes(raw)
for file in targets:
    data=file.read_bytes()
    parts=[]
    missing=[]
    for k,pos,size in index(file):
        for src,offset in lookup[k,size]:
            with src.open('rb') as f:
                f.seek(offset)
                if f.read(size)==data[pos:pos+size]:
                    parts.append((pos,src.name,offset,size))
                    break
        else:missing.append(size)
    print('mod entries',len(missing),sorted(missing,reverse=True)[:6])
    record(file,parts)
