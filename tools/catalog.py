"""Rebuild offline search data from Data Dragon and CommunityDragon English strings."""
import json,re,sys
from pathlib import Path
champions=json.load(open(sys.argv[1]))['data']
strings=json.load(open(sys.argv[2]))['entries']
data={v['key']:[v['name'],v['id'],*v['tags']] for v in champions.values()}
aug={}
for key,value in strings.items():
    if not key.startswith('kiwi_') or not key.endswith('_tooltip'):continue
    slug=key[5:-8].removeprefix('aram_')
    name=next((strings[k] for k in (key[:-7]+'name','kiwi_aram_'+slug+'_name','kiwi_'+slug+'_name','cherry_'+slug+'_name') if k in strings),None)
    if not name or len(name)>55 or '<' in name or '@' in name:continue
    desc=re.split('<br><br>|<rules>|<attention>Tracker',value,flags=re.I)[0]
    desc=re.sub(r'@[^@]+@', '…',desc)
    desc=re.sub(r'<[^>]+>|%i:[^%]+%|@[^@]+@%?|\{\{.*?\}\}', ' ',desc)
    desc=' '.join(desc.split()).replace(' .','.').replace(' ,',',')
    if len(desc)>15:aug[name]=desc
for name,items in [('champions',data),('augments',aug)]:
    print(name,len(items))
    Path('src/'+name+'.json').write_text(json.dumps(items,sort_keys=True,indent=1))
