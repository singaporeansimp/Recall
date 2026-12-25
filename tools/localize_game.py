"""Rebuild an offline locale from patch-matched Data Dragon and CommunityDragon files.
Usage: python tools/localize_game.py pt-BR path/to/inputs path/to/kiwi.bin.json
The input directory contains champion, summoner, item, skins and table JSON files without extensions.
"""
from pathlib import Path
import json,sys,re
locale,root,kiwi=sys.argv[1:]
def read(name):
    return json.loads((Path(root)/name).read_text(encoding="utf8"))
def clean(text):
    return " ".join(re.sub(r"<.*?>|%i:[^%]+%|\{\{.*?\}\}", " ",re.sub(r"@[^@]+@", "…",text)).split()).replace(" .",".").replace(" ,",",")
data={}
for kind in ("champion","summoner","item"):
    source=read(kind)
    for key,v in source["data"].items():
        data[kind+":"+str(v.get("key",key))]=v["name"]
for key,v in read("skins").items():
    data["skin:"+key]=v["name"]
strings=read("table")["entries"]
for row in json.load(open(kiwi,encoding="utf8")).values():
    if not isinstance(row,dict) or row.get('__type')!='AugmentData':continue
    def tr(k):return strings.get(row.get(k,"").lower(),"")
    id=str(row.get("AugmentPlatformId",0))
    if id=='0':continue
    name=clean(tr("NameTra"))
    desc=clean(re.split('<br><br>|<rules>',tr("AugmentTooltipTra") or tr("DescriptionTra"),flags=re.I)[0])
    if name:data["augment:"+id]=name
    if desc:data["effect:"+id]=desc
print(locale,len(data),data.get("champion:222"),data.get("augment:1081"))
Path("src/Locales/"+locale+".game.json").write_text(json.dumps(data,sort_keys=True,ensure_ascii=False,indent=1)+"\n",encoding="utf8")
