"""Keep only GDACS TC event coordinates, timestamps and line segments for closed events.
Usage: python -I -B Tools/ArchiveCyclones.py <destination.json> <gdacs-geometry.json>...
From https://www.gdacs.org/gdacsapi/api/polygons/getgeometry?eventtype=TC&eventid=...&episodeid=...
© European Union, Global Disaster Awareness and Coordination System, GDACS. CC BY 4.0.
"""
import sys,json,hashlib,pathlib
archives=[]
for path in map(pathlib.Path,sys.argv[2:]):
    blob=path.read_bytes()
    geo=json.loads(blob)
    p=geo['features'][0]['properties']
    assert p['eventtype']=='TC' and str(p['iscurrent']).lower()=='false'
    def reduce(item):
        fields={k:item['properties'][k] for k in ['eventtype','eventid','episodeid','eventname','fromdate','todate','datemodified','iscurrent','source']}
        assert p['eventid']==fields['eventid'] and p['episodeid']==fields['episodeid']
        return dict(type='Feature',geometry=item['geometry'],properties=fields)
    shapes=[reduce(f) for f in geo['features'] if f['geometry']['type'] in ('Point','LineString')]
    assert any(f['geometry']['type']=='LineString' for f in shapes)
    print(p['eventid'],p['episodeid'],p['eventname'],len(shapes),hashlib.sha256(blob).hexdigest())
    archives.append(dict(type='FeatureCollection',features=shapes))
pathlib.Path(sys.argv[1]).write_text(json.dumps(archives,separators=(',',':')),encoding='utf-8')
