import sys,hashlib,zipfile,json,re
from pathlib import Path as P
root=P(sys.argv[1]);server=root/'Retail/mods/GlacierLink/server'
out=P('build/ghost')
for name,old in [('Runtime/packagedefinition.txt','cleanPackageDefinition.txt'),('Retail/thumbs.dat','cleanThumbs.dat')]:
    file=root/name
    a=(root/'Simple Mod Framework'/old).read_bytes()
    b=file.read_bytes()
    assert len(b)>0 and len(a)>0 and a!=b
    (out/(file.name+'.source')).write_text(hashlib.sha256(a).hexdigest())
    (out/(file.name+'.data')).write_bytes(b)
    (out/(file.name+'.hash')).write_text(hashlib.sha256(b).hexdigest())
assert hashlib.sha256(P('build/sdk-official.zip').read_bytes()).hexdigest()=='188bcfb7fd0b769156b82a589eff2c243f159d8800dad2c6eb8da017090af8f8'
seen=set()
for notice in ('THIRD-PARTY.txt','LocalGhost/LICENSE.txt','Peacock/LICENSE.txt','Node.js/LICENSE.txt'):
    notice_file = P('licenses') / notice
    if not notice_file.is_file() or not notice_file.read_bytes().strip():
        raise ValueError('Missing or empty license: ' + notice)
with zipfile.ZipFile('build/Bundle.zip','w',zipfile.ZIP_DEFLATED,compresslevel=3) as z:
    def put(path,rel):
        rel=str(rel).replace('\\','/')
        assert rel.lower() not in seen and '..' not in rel and not path.is_symlink(),rel
        assert not re.search(r'(^|/)(eos\.dat|eos\.ini|eos-private|\.env|\.npmrc|gl-eos-|users/|localids/|epicids/|steamids/)|\.(bak|log|orig)$',rel,re.I),rel
        seen.add(rel.lower());z.write(path,rel)
    for notice_path in sorted(P('licenses').rglob('*')):
        if notice_path.is_file() and notice_path.suffix.lower() == '.txt':
            put(notice_path,'license/'+notice_path.relative_to('licenses').as_posix())
    for f in out.iterdir():
        if f.suffix in ['.delta','.map','.source','.data','.hash']:put(f,'ghost/'+f.name)
    for f in P('build/loader').rglob('*'):
        if f.is_file() and ('mods' not in f.parts or f.name in ('Noclip.dll','NoPause.dll')):put(f,'loader/'+f.relative_to('build/loader').as_posix())
    for name in ['COPYING','COPYING.LESSER']:
        put(root/'Simple Mod Framework/Mods/GlacierLink.GhostShared'/name,'license/GhostShared/'+name)
    for name in ['GlacierLink.dll','GlacierLink/EOSSDK-Win64-Shipping.dll']:
        put(P('build/mods')/name,'mod/'+name)
    for f in server.rglob('*'):
        if not f.is_file():continue
        rel=f.relative_to(server)
        if rel.parts[0]=='userdata':
            if len(rel.parts)!=3 or f.name not in ['default.json','allunlockables.json','ServerOnlyUnlockables.json','emotes.json']:continue
            if f.name=='default.json':
                obj=json.loads(f.read_bytes())
                assert not obj.get('Gamertag') and not obj.get('LinkedAccounts')
        elif rel.parts[0]=='node_modules':
            if f.name in ['.npmrc','.env'] or f.suffix in ['.log','.bak']:continue
        elif rel.parts[0]=='components':
            if f.suffix!='.js':continue
        elif rel.parts[0] in ['static','contractdata','challenges','menudata']:
            if f.suffix not in ['.json','.jpg','.png','.rpkg']:continue
        elif str(rel) not in ('node.exe','serb.js','package.json','package-lock.json'):continue
        put(f,'server/'+rel.as_posix())
print('Bundled files',len(seen),'bytes',P('build/Bundle.zip').stat().st_size)
