// Run after actual VERIFY captures. Only approved media patterns are copied.
// This task is read-only with respect to the pictures, tests and user's profile.
import fs from 'node:fs';
import {compileEdges} from './edges.mjs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {deflateSync,crc32} from 'node:zlib';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';

const here=fileURLToPath(new URL('./',import.meta.url));
const repo=path.resolve(here,'../..'),work=path.resolve(repo,process.env.OB_REVIEW_ROOT||'work/check32');
const test=process.argv.includes('--preview');
const writeTo=test?'work/check32/preview32':'outputs/Oblivious-3.2-验收';
const dest=path.join(repo,writeTo);
const read=f=>fs.readFileSync(f,'utf8').replace(/^\uFEFF/,'').replaceAll('\r','');
const json=f=>JSON.parse(read(path.join(repo,f)));
const sha=b=>createHash('sha256').update(b).digest('hex').toUpperCase();
function rows(f,sep=','){
  const [header,...lines]=read(f).trimEnd().split('\n');
  const names=header.split(sep);
  return lines.filter(Boolean).map(l=>Object.fromEntries(l.split(sep).map((value,i)=>[names[i],value])));
}
const csv=f=>rows(path.join(work,f));
const domain=link=>new URL(link.url).hostname.replace(/^(?:m|www)\./,'');
const places=rows(path.join(repo,'src/Assets/Places/places.tsv'),'\t');
const stages=json('src/Assets/Places/stages.json');
const dossier=json('Art/3.2/evidence.json');
const prod=json('Art/3.2/generation.json');
const withheld=json('Art/3.2/standby.json');
assert.equal(Object.keys(withheld).length,84);
const after=csv('atlas/frames.csv'),pixels=csv('atlas/pixels.csv');
const before=csv('baseline01/before.csv');
const spans=test&&!fs.existsSync(path.join(work,'sweep.csv'))?[]:csv('sweep.csv');
const spanSamples=72301;
if(!test){
 assert.equal(spans.length,stages.reduce((n,s)=>n+s.Contacts.length,0));
 assert.equal(new Set(spans.map(s=>s.code)).size,112);
 const hidden=csv('omissions.csv');
 assert.equal(spans.reduce((n,s)=>n+Number(s.positions),0),8089549);
 assert.equal(hidden.length,8163);
 for(const code of new Set(spans.map(p=>p.code)))assert.equal(spans.filter(p=>p.code===code).reduce((n,s)=>n+Number(s.positions),0)+hidden.filter(s=>s.code===code).length,spanSamples);
}
const transitions=csv('finalFades/transitions.csv');
const circuits=csv('finalLights/lamp.csv');
const sun=csv('finalSun/sun.csv');
const quality=test?[]:csv('variants/quality.csv');
const zoomCSV=test?[]:csv('films/films.csv');
const checked=test?[]:csv('filmCheck.csv');
if(!test){
 assert.equal(checked.length,196);
 assert.equal(zoomCSV.length,196);
 assert.equal(quality.length,17640);
 for(const [file,detail,expected] of [['atlas','edgeAll',5880],['finalSun','edgeSolar',1960],['variants','edgeVariants',17640]]){
  const px=csv(file+'/pixels.csv'),edge=csv(detail+'.csv');
  assert.equal(px.length,expected,file);
  const sample=p=>[p.code,p.weather,p.layout].join('/');
  const counts=new Map(px.map(p=>[sample(p),+p.fringe_px]));
  assert.equal(counts.size,px.length);
  for(const row of px)assert.equal(+row.outside_px+ +row.unexpected,0,sample(row));
  for(const e of edge){
   const k=sample(e);
   assert(counts.get(k)>0&& +e.nearest_legal_dip>=0 && +e.nearest_legal_dip<=1.415,k+' edge');
   counts.set(k,counts.get(k)-1);
  }
  assert([...counts.values()].every(v=>v===0),file+' unreviewed edge');
 }
}
const chosen=!test&&fs.existsSync(path.join(work,'films/selection.csv'))?csv('films/selection.csv'):[];
if(chosen.length){
 assert.equal(chosen.filter(r=>+r.selected).length,196);
 for(const row of checked){
  const pick=chosen.find(r=>r.code===row.code && +r.selected);
  assert(pick&& +pick.eligible && pick.sha256===row.sha256 && (+pick.run>0||!+pick.registration_changed));
 }
}
const realMasks=new Set(fs.readdirSync(path.join(work,'atlas/masks')));
const mapID=rows=>new Map(rows.map(row=>[row.code+'-'+row.weather+'-'+row.layout,row]));
const frames=mapID(after),measures=mapID(pixels),legacy=mapID(before);
const logs={atlas:'proof 5880',finalLights:'lights32 196 scenes',finalFades:'switch32 2940',finalSun:'dawn32 1960',
   ...(!test?{films:'reel32 196',expand:'motion32 1960',views:'camera32 3724',variants:'quality32 17640'}:{})};
for(const [dir,v] of Object.entries(logs)){
 const summary=read(path.join(work,dir,'check.log'));
 assert((summary.includes('PASS '+v)||dir==='films'&&summary.includes('PASS selected 196 native MP4, 56448 frames'))&&!/^FAIL /m.test(summary),dir+' failed or not finished');
}
assert.equal(legacy.size,1368);assert.equal(measures.size,5880);
assert.equal(frames.size,5880);assert.equal(dossier.length,196);
assert.equal(stages.length,196);assert.equal(places.length,196);
assert.equal(transitions.length,2940);assert.equal(sun.length,1960);
assert(circuits.every(c=>+c.path<0|| +c.source_px>0));
assert(circuits.every(c=>+c.path!==-1|| (+c.source_px===0 && +c.reflection_px===0)));
assert(transitions.every(t=>+t.violations===0 && +t.draw_errors===0));
assert(sun.every(t=>+t.errors===0));
const weather={day:'晴天',cloud:'多云',overcast:'阴天',fog:'雾天',rain:'雨天',storm:'雷雨',snow:'雪天',dusk:'晚霞',cloudnight:'多云夜晚',night:'晴夜'};
const layouts={full:'展开',banner:'收起',slim:'窄窗'};
const sizes={full:[1132,480],banner:[1132,235],slim:[472,222]};
const phase=[0,1,2,3,4];
const programs=['Standard','Light','Still'],levels=['Standard','Economy','Detail'];
const hours=[5,6,7,8,12,16,17,18,19,20];
const clipNames=read(path.join(work,'finalLights/check.log')).split('\n');
const fieldNames=['sole_px','star_px','surface_px','light_px','reflection_px','halo_px','fringe_px','outside_px','unexpected'];
const totals=Object.fromEntries(fieldNames.map(key=>[key,pixels.reduce((s,p)=>s+Number(p[key]),0)]));
assert.equal(totals.outside_px+totals.unexpected,0);
const urls=new Set(),publicRefs=new Set();
const copyList=[];
function include(source,target){
  assert(!source.includes('..')&&!target.includes('..')&&!target.includes('\\'));
  const f=path.join(work,source);
  assert(fs.existsSync(f)&&fs.statSync(f).size>0,source);
  copyList.push([f,target]);
}
const eyeNotes=fs.existsSync(path.join(repo,'Art/3.2/observations.json'))?json('Art/3.2/observations.json'):{};
if(!test)assert.equal(Object.keys(eyeNotes).length,196);
const scenes=dossier.map((e,index)=>{
 const code=e.code;
 assert.match(code,/^\d{6}$/);
 const p=places.find(x=>x.code===code),plan=stages.find(x=>x.Code===code);
 assert.equal(plan.Stamp,e.imageStamp);
 assert.equal(!!withheld[code],!plan.Contacts.length);
 const jpeg=fs.readFileSync(path.join(repo,'src/Assets/Places',code+'.jpg'));
 assert.equal(sha(jpeg),prod.scenes.find(x=>x.code===code).jpegSHA256);
 const alias=[p.aliases,p.pinyin,places.find(c=>c.city===p.city&&!c.district).pinyin].join('|');
 const scene={...e,order:index+1,city:p.city,district:p.district||'全市',landmark:p.landmark,alias,
      oldLandmark:legacy.get(code+'-day-full').landmark,plan,seen:eyeNotes[code],why:withheld[code],data:{},old:[]};
 assert(new Set(e.links.filter(l=>l.reopened).map(domain)).size>=2,'sources '+code);
 for(const l of e.links){assert(/^https?:\/\//i.test(l.url)); urls.add(l.url); if(l.reopened)publicRefs.add(l.url)}
 scene.sweep=spans.filter(s=>s.code===code).map((p,i)=>{
  const c=plan.Contacts[i];
  assert(c && +p.strip===i && +p.x0===c[0] && +p.x1===c[1] && +p.y===c[2]);
  if(Number(p.positions))assert(+p.xmin>=+p.x0-.002&& +p.xmax<=+p.x1+.002 && +p.xmin<+p.xmax);
  return [+p.xmin,+p.xmax,+p.positions];
 });
 if(!test)assert.equal(scene.sweep.length,plan.Contacts.length);
 const record=clipNames.find(l=>l.startsWith('lamps '+code+' '));
 assert(record,code+' missing circuit log');
 scene.solo=Number(record.match(/solo=(-?\d+)/)[1]);
 scene.prev=transitions.find(t=>t.to_code===code && t.from_code!==code).from_code;
 const localLights=circuits.filter(l=>l.code===code&& +l.path>=0);
 assert.equal(localLights.length,plan.Lamps.length);
 if(localLights.length){
   assert(scene.solo>=0&&scene.solo<localLights.length);
   for(const mode of ['off','single','all'])include('finalLights/'+code+'-circuit-'+mode+'.jpg','lights/'+code+'-'+mode+'.jpg');
 }
 const plate=code+'-plate.png';
 include('atlas/masks/'+plate,'plates/'+code+'.png');
 assert(realMasks.has(code+'-zones.bin'));
 for(const layout of Object.keys(layouts)){
   for(const sky of Object.keys(weather)){
     const key=code+'-'+sky+'-'+layout;
     const a=frames.get(key),b=measures.get(key);
     assert(a&&b,key);
     assert.equal(+a.outside,0);
     assert.deepEqual([+a.width,+a.height],sizes[layout]);
     assert.equal(a.width,b.width);assert.equal(a.height,b.height);
     assert.equal(+a.person,Number(plan.Contacts.length!==0));
     let masks=0;
     if(legacy.has(key)){
       include('baseline01/'+key+'.jpg','before/'+key+'.jpg');
       scene.old.push(sky+'-'+layout);
     }
     include('atlas/'+key+'.jpg','frames/'+key+'.jpg');
     for(const [type,flag] of [['motion',1],['light',2]]){
       const file=key+'-'+type+'.png';
       if(realMasks.has(file)){
         include('atlas/masks/'+file,'masks/'+file);
         masks|=flag;
       }
     }
     assert(+b.sole_px + +b.star_px + +b.surface_px===0 || (masks&1)!==0);
     assert(+b.light_px + +b.reflection_px + +b.halo_px===0 || (masks&2)!==0);
     scene.data[sky+'-'+layout]=[+b.sole_px,+b.star_px,+b.surface_px,+b.light_px,+b.reflection_px,+b.halo_px,+b.fringe_px,masks,+a.x,+a.y,+a.height_px];
   }
 }
 for(const hour of hours){
   const suffix='-'+String(hour).padStart(2,'0')+'.jpg';
   include('finalSun/'+code+'-solar'+suffix,'sun/'+code+suffix);
 }
 for(const kind of ['sky-day','sky-night','place-night'])for(const step of phase){
   const name=code+'-'+kind+'-'+step+'.jpg';
   include('finalFades/'+name,'fades/'+name);
 }
 if(!test){
   const film=zoomCSV.find(t=>t.code===code);assert(film&&+film.frames===288&&+film.errors===0);
   assert.equal(checked.find(r=>r.code===code)?.sha256,sha(fs.readFileSync(path.join(work,'films/'+code+'.mp4'))));
   include('films/'+code+'.mp4','films/'+code+'.mp4');
   for(const kind of ['in','out'])for(const step of phase){
     const n=code+'-zoom-'+kind+'-'+step+'.png';include('expand/'+n,'expand/'+n);
   }
   for(const v of ['500','720','1180','1760'])for(const sky of ['day','night']){
     let n=code+'-'+v+'-'+sky+'.png';include('views/'+n,'views/'+n);
   }
   for(const opt of ['dpi-100','dpi-125','dpi-150','dpi-200','extra-dusk','extra-cloudnight','extra-rain','extra-snow',
             'lights-Economy','lights-Standard','lights-Detail']){
     const n=code+'-'+opt+'.png';include('views/'+n,'views/'+n);
   }
   const samples=quality.filter(q=>q.code===code);
   assert.equal(samples.length,90);assert(samples.every(q=>+q.outside===0));
   for(const light of levels)for(const motion of programs)for(const sky of Object.keys(weather)){
      const n=code+'-'+sky+'-quality-'+motion+'-'+light+'.jpg';
      assert(samples.some(s=>s.lighting===light&&s.motion===motion&&s.weather===sky),n);
      include('variants/'+n,'variants/'+n);
   }
 }
 return scene;
});

const edgeData=compileEdges(csv,include,test);
assert.equal(new Set(scenes.map(x=>x.code)).size,196);
assert.equal(new Set(copyList.map(x=>x[1])).size,copyList.length);
const meta={version:'3.2.0',spanSamples,preview:test,scenes,weather,layouts,sizes,totals,hours,levels,programs,
  refs:urls.size,reopened:publicRefs.size,fullCount:after.length,
  knownBearings:scenes.filter(s=>s.bearing!==null).length};
console.log('Preflight OK',copyList.length,'media files',totals);
if(process.argv.includes('--check'))process.exit(0);
// A palette rendering of the saved 720 x 240 byte labels. The paintings and UI
// screenshots themselves are copied as-is. Only the sampled class map is encoded.
function zoneMap(bytes){
  assert.equal(bytes.length,720*240);
  const buf=Buffer.alloc(240*(720*4+1));
  for(let i=0;i<bytes.length;i++){
    const z=bytes[i],address=i*4+Math.floor(i/720)+1;
    let rgba=z&8?[255,93,99,185]:z&4?[32,161,255,135]:z&2?[7,203,146,145]:
         z&16?[128,169,255,132]:z&64?[212,213,224,117]:z&32?[233,163,17,100]:z&1?[154,186,243,42]:null;
    if(rgba)buf.set(rgba,address);
  }
  function piece(tag,data){
    const o=Buffer.alloc(data.length+12);
    o.writeUInt32BE(data.length,0);o.write(tag,4,4,'ascii');data.copy(o,8);
    o.writeUInt32BE(crc32(o.subarray(4,-4)),data.length+8);return o;
  }
  const head=Buffer.alloc(13);head.writeUInt32BE(720);head.writeUInt32BE(240,4);head[8]=8;head[9]=6;
  return Buffer.concat([Buffer.from([137,80,78,71,13,10,26,10]),piece('IHDR',head),piece('IDAT',deflateSync(buf)),piece('IEND',Buffer.alloc(0))]);
}
if(!test && fs.existsSync(dest))throw Error('Use an unused staging folder for a new acceptance set');
fs.mkdirSync(dest,{recursive:true});
for(const sub of new Set(['zones','numbers',...copyList.map(x=>path.dirname(x[1]))]))
  fs.mkdirSync(path.join(dest,sub),{recursive:true});
for(const s of scenes){
 const bytes=fs.readFileSync(path.join(work,'atlas/masks',s.code+'-zones.bin'));
 fs.writeFileSync(path.join(dest,'zones',s.code+'.png'),zoneMap(bytes));
}
fs.writeFileSync(path.join(dest,'edge-data.js'),'window.EDGES32='+JSON.stringify(edgeData).replaceAll('<','\\u003c')+';\n');
fs.writeFileSync(path.join(dest,'data.js'),'window.REVIEW32='+JSON.stringify(meta).replaceAll('<','\\u003c')+';\n');
fs.copyFileSync(path.join(repo,'src/Assets/Logo.png'),path.join(dest,'logo.png'));
for(const name of ['index.html','style.css','viewer.js','overview.html','overview.css','overview.js','contacts.html','contacts.js','edges.html','edges.js','edges.css',...(!test?['report.html','report.css','report.js']:[])])fs.copyFileSync(path.join(here,name),path.join(dest,name));
for(const d of ['atlas/frames','atlas/pixels','baseline01/before','finalLights/lamp','finalFades/transitions','finalSun/sun','edgeAll',
 ...(!test?['variants/quality','variants/pixels','films/films','filmCheck','edgeSolar','edgeVariants','finalSun/pixels','sweep','omissions']:[])]){
  const inFile=path.join(work,d+'.csv');
  const outName=d.replace('/','-')+'.csv';
  fs.copyFileSync(inFile,path.join(dest,'numbers',outName));
}
if(!test){
 const notes=path.join(repo,'docs/3.2-场景重制');
 for(const dir of ['复测','实况']){
  const src=path.join(notes,dir);
  fs.mkdirSync(path.join(dest,dir));
  for(const f of fs.readdirSync(src)){
   assert(/^[a-zA-Z0-9\-]+\.(jpg|png)$/.test(f));
   fs.copyFileSync(path.join(src,f),path.join(dest,dir,f));
  }
 }
 for(const src of fs.readdirSync(path.join(notes,'数据'))){
  if(!/^[a-zA-Z0-9\-]+\.(csv|json|txt|md)$/.test(src))throw Error('Check data file '+src);
  const f=path.join(notes,'数据',src),to=path.join(dest,'numbers',src);
  if(fs.existsSync(to))assert.equal(sha(fs.readFileSync(f)),sha(fs.readFileSync(to)));
  else fs.copyFileSync(f,to,fs.constants.COPYFILE_EXCL);
 }
 for(const f of ['异常复测.md','验收说明.md']){
  const note=read(path.join(notes,f)).replaceAll('](数据/','](numbers/').replaceAll('](验收报告.md)','](report.html)').replaceAll('](逐图清单.md)','](index.html)').replaceAll('](画面/','](frames/');
  fs.writeFileSync(path.join(dest,f),note);
 }
 const report=read(path.join(notes,'数据','results.json'));
 fs.writeFileSync(path.join(dest,'results.js'),'window.VERIFIED32='+JSON.stringify(JSON.parse(report)).replaceAll('<','\\u003c')+';\n');
}
let size=0,n=0;
for(const [src,relative] of copyList){
 const target=path.join(dest,relative);
 fs.copyFileSync(src,target);
 const bytes=fs.statSync(target).size;
 if(bytes!==fs.statSync(src).size)throw Error('Invalid '+relative);
 n++;size+=bytes;
 if(n%8000===0)console.log('Copied',n);
}
console.log(n,'files',Math.round(size/1048576)+' MiB',writeTo);
