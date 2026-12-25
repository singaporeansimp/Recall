"""Generate the bundled English reference. Inputs are Data Dragon item, summoner and
CommunityDragon skins, maps/modespecificdata/kiwi.bin and lol.stringtable JSON."""
import sys,json,re
from pathlib import Path
items,spells,skins,kiwi,table=[json.load(open(p,encoding="utf8")) for p in sys.argv[1:]]
strings=table["entries"]
def clean(s):
    return ' '.join(re.sub(r'<.*?>|%i:[^%]+%|\{\{.*?\}\}', ' ',re.sub(r'@[^@]+@','…',s)).split()).replace(" .",".").replace(" ,",",")
a={}
for x in kiwi.values():
    if not isinstance(x,dict) or x.get('__type')!='AugmentData':continue
    read=lambda k: strings.get(x.get(k,"").lower(),"")
    name=clean(read("NameTra"))
    desc=clean(re.split('<br><br>|<rules>',read("AugmentTooltipTra") or read("DescriptionTra"),flags=re.I)[0])
    if not name or not desc: continue
    a[name]=[x.get('AugmentPlatformId',0),x.get('rarity',0),x.get('AugmentSmallIconPath','').lower().replace('.tex','.png'),desc]
data=dict(Version=items['version'],Items={k:v["name"] for k,v in items['data'].items() if v.get('gold',{}).get('purchasable')},Spells={s['key']:[s['name'],s['id']] for s in spells['data'].values()},Skins={k:v["name"] for k,v in skins.items()},Effects={k:dict(Id=v[0],Rarity=v[1],Icon=v[2],Text=v[3]) for k,v in a.items()})
Path('src/reference.json').write_text(json.dumps(data,sort_keys=True,separators=(',',':'),ensure_ascii=False),encoding='utf8')
print(len(a),len(data['Items']))
