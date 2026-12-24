from pathlib import Path
import json,copy,sys
s=Path(sys.argv[1])
file=s/'menudata/h3/menudata/multiplayerpresets.json'
presets=json.loads(file.read_bytes())
create,join=presets[-2:]
assert create['Metadata']['Title']=='Create Lobby' and join['Metadata']['Title']=='Enter Code'
join['Metadata']['Title']='Join Lobby'
maps=[p for p in presets if p['Data']['Properties']['mode']=='invite' and len(p['Data']['Contracts'])==1]
assert len(maps)==21
for k,p in enumerate(maps):
 for group,pre in [('create','ca110001'),('find','fa110001')]:
  dup=copy.deepcopy(p);dup['Id']=pre+p['Id'][8:]
  dup['Data']['Properties']['mode']=group
  presets.append(dup)
assert len({p['Id'] for p in presets})==len(presets)
file.write_text(json.dumps(presets,ensure_ascii=False,indent=2),encoding='utf8')
f=s/'components/h3/menuData.js'
txt=f.read_text(encoding='utf8')
txt=txt[:txt.index('// Keep the complete destination list')]+"""// The native versus screen uses a flat Join tile and two map lists.
function glacierMenu(presets) {
    return presets.filter(p=>p.Id==='6c207ed1-45f9-4279-a3dd-a1f058691e29' ||
        ['create','find'].includes(p.Data.Properties.mode));
}

"""+txt[txt.index("app.get('/multiplayerpresets',"):]
f.write_text(txt,encoding='utf8')
f=s/'components/h3/multiplayerHandler.js'
txt=f.read_text()
txt=txt.replace("if ((role==='H') !== (t.presetId==='834aee81-d25b-4732-98bb-68017dca78b3')) return false;", """if (role==='H' && !/^(ca110001|fa110001)-/.test(t.presetId)) return false;
    if (role==='J' && !t.presetId.startsWith('fa110001-') && t.presetId!=='6c207ed1-45f9-4279-a3dd-a1f058691e29') return false;""")
txt=txt.replace("preset==='834aee81-d25b-4732-98bb-68017dca78b3'","/^(ca110001|fa110001)-/.test(preset) && (!t.presetId.startsWith('fa110001-') || preset===t.presetId)")
txt=txt.replace("presetId==='834aee81-d25b-4732-98bb-68017dca78b3'","/^(ca110001|fa110001)-/.test(presetId)")
f.write_text(txt,encoding='utf8')
j=json.loads(Path('server-changes/menudata/h3/menusystem/pages/gamemodes/gamemodeversus_page.json').read_bytes())
page=s/'menudata/h3/menusystem/pages/gamemodes/gamemodeversus_page.json'
page.parent.mkdir(exist_ok=True)
assert not page.exists()
page.write_text(json.dumps(j,indent=2),encoding='utf8')
slim=s/'menudata/h3/menusystem/pages/multiplayer/content/lobbyslim.json'
import re
raw=re.sub(r',(\s*[\]}])',r'\1',slim.read_text(encoding='utf-8-sig'))
raw=raw.replace('$loc UI_MENU_LOBBY_STATE_AWAITING_MATCHMAKING','Waiting for player').replace('$loc UI_MENU_LOBBY_STATE_AWAITING_PLAYERS','Waiting for player')
json.loads(raw)
slim.write_text(raw,encoding='utf8')
