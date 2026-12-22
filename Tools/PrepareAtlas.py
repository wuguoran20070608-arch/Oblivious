"""Offline build tool. Python 3.10+ stdlib. Read Natural Earth 1:10m public-domain vector ZIPs.
Usage: python -I -B Tools/PrepareAtlas.py <source zip dir> src/Assets/Atlas
The app consumes the indexed data directly. No scripts or online base tiles are needed to display it.
"""
import sys, struct, json, zipfile, pathlib, hashlib
from struct import unpack_from as load, pack

def features(file):
    with zipfile.ZipFile(file) as z:
        def read(ext):
            filename=next(p for p in z.namelist() if p.endswith(ext))
            if z.getinfo(filename).file_size > 150_000_000:
                raise ValueError(filename)
            return z.read(filename)
        shp=read('.shp')
        db=read('.dbf')
    count, header, row=load('<IHH',db,4)
    fields={}
    at=1
    for i in range(32,header-1,32):
        key=db[i:i+11].strip(b'\x00').decode('ascii')
        size=db[i+16]
        fields[key.lower()]=(at,at+size)
        at+=size
    assert at==row
    pos=100
    for i in range(count):
        start=header+row*i
        attrs={name:db[start+a:start+b].decode('utf-8','replace').strip() for name,(a,b) in fields.items() if name in ('type','name','pop_max')}
        index,length=load('>ii',shp,pos)
        pos+=8
        kind=load('<i',shp,pos)[0]
        if kind==1:
            yield attrs,[load('<dd',shp,pos+4)]
        elif kind in (3,5):
            parts,n=load('<ii',shp,pos+36)
            offsets=load('<%di'%parts,shp,pos+44)+(n,)
            for a,b in zip(offsets,offsets[1:]):
                yield attrs,[load('<dd',shp,pos+44+parts*4+j*16) for j in range(a,b)]
        elif kind:raise ValueError((kind,file))
        pos+=length*2
    assert pos==len(shp)

def overview(source,target):
    """Thin coastline paths for the tropical cyclone overview. Coordinates in centidegrees."""
    paths=[]
    for _,ring in features(source/'ne_10m_coastline.zip'):
        xs,ys=zip(*ring)
        if max(max(xs)-min(xs),max(ys)-min(ys))<.28:continue
        line=[]
        for x,y in ring:
            x,y=round(x*100),round(y*100)
            if not line or max(abs(line[-2]-x),abs(line[-1]-y))>=22:
                line.extend([x,y])
        line.extend([round(ring[-1][0]*100),round(ring[-1][1]*100)])
        if len(line)>=4: paths.append(line)
    (target/'world.json').write_text(json.dumps(paths,separators=(',',':')),encoding='utf-8')

def build(source,target):
    target.mkdir(exist_ok=True,parents=True)
    def read(name):
        path=source/('ne_10m_'+name+'.zip')
        print(name,hashlib.sha256(path.read_bytes()).hexdigest())
        return features(path)
    overview(source,target)
    towns=[]
    for attr,points in read('populated_places_simple'):
        x,y=points[0]
        towns.append((x,y,attr['name'],int(float(attr['pop_max'] or '0'))))
    towns.sort(key=lambda city:-city[-1])
    (target/'towns.json').write_text(json.dumps(towns,ensure_ascii=False,separators=(',',':')),encoding='utf-8')
    header=bytearray()
    paths=bytearray()
    for layer,name in enumerate(['coastline','lakes','rivers_lake_centerlines','urban_areas','roads']):
        for attr,points in read(name):
            if len(points)<2:continue
            if name=='roads' and 'Ferry' in attr['type']:continue
            kind=5 if layer==4 and 'Highway' in attr['type'] and 'Secondary' not in attr['type'] else layer
            points=[(round(x*100000),round(y*100000)) for (x,y) in points]
            xs,ys=zip(*points)
            header+=pack('<iiiiiii',kind,min(xs),min(ys),max(xs),max(ys),len(paths),len(points))
            for point in points:paths+=pack('<ii',*point)
    with (target/'atlas.ne').open('wb') as out:
        out.write(pack('<ii',0x3433454e,len(header)//28))
        out.write(header)
        out.write(paths)
    print('records',len(header)//28,'places',len(towns),'bytes',len(header)+len(paths)+8)
if __name__=='__main__':
    build(pathlib.Path(sys.argv[1]),pathlib.Path(sys.argv[2]))
