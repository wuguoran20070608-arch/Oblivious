// Add the deliberately retained failures, sample live views and portable-build checks.
// This script only copies named evidence. It never includes the whole test data directory.
import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {createHash} from 'node:crypto';
import assert from 'node:assert/strict';
const repo=fileURLToPath(new URL('../../',import.meta.url)),base=path.join(repo,'work/check32');
const run=path.resolve(repo,process.env.OB_REVIEW_ROOT||'work/check32/final48');
const doc=path.join(repo,'docs/3.2-场景重制');
const sha=f=>createHash('sha256').update(fs.readFileSync(f)).digest('hex');
const read=f=>fs.readFileSync(f,'utf8').replace(/^\uFEFF/,'').replaceAll('\r','');
let files=0;
function save(src,relative){
 const to=path.join(doc,relative);fs.mkdirSync(path.dirname(to),{recursive:true});
 assert(fs.statSync(src).size>0,src);
 if(fs.existsSync(to))assert.equal(sha(src),sha(to),to);
 else fs.copyFileSync(src,to,fs.constants.COPYFILE_EXCL);
 files++;
}
const keep=(source,relative)=>save(path.join(base,source),relative);
const whenReady=(source,relative)=>save(path.join(run,source),relative);
for(const name of ['pixels15','pixels16','pixelC2','pixelC2A','pixelXA2','pixelXA2A'])keep(name+'/pixels.csv','数据/'+name+'-pixels.csv');
for(const name of ['pixelC2','pixelC2A','rail22','patchViews47','patchViews48'])keep(name+'/frames.csv','数据/'+name+'-frames.csv');
for(const name of ['lamps42'])keep(name+'/lamp.csv','数据/'+name+'-lamp.csv');
keep('sweep46.csv','数据/sweep-before.csv');
const old=[
 ['pixelC2','510116-day-full.jpg'],['pixelC2A','510116-day-full.jpg'],
 ['pixels15','110105-night-banner.jpg'],['pixels16','110105-night-banner.jpg'],
 ['pixelGZ','440103-day-full.jpg'],['pixelSZ','440308-day-full.jpg'],
 ['rail22','440103-day-full.jpg'],['rail22','440308-day-full.jpg'],
 ['atlas','440113-day-banner.jpg'],['atlas','110118-day-full.jpg'],
 ['patchViews48','440113-day-banner.jpg'],['patchViews48','110118-day-full.jpg'],
 ['pixelXA2','610122-day-banner.jpg'],['pixelXA2A','610122-day-banner.jpg']
];
for(const [folder,name] of old)keep(folder+'/'+name,'复测/'+folder+'-'+name);
for(const [folder,name] of [['pixels15','110105-night-banner-light'],['pixels16','110105-night-banner-light'],
 ['pixelC2','510116-day-full-motion'],['pixelC2A','510116-day-full-motion']])
 keep(folder+'/masks/'+name+'.png','复测/'+folder+'-'+name+'.png');
for(const code of ['420111','420106','310115','120106','510108','420116'])
 keep('faults45/error-'+code+'.png','复测/faults-'+code+'.png');
keep('faults45x/error-420111.png','复测/faults-missing-stages.png');
keep('verified-locate/border-choices.png','实况/border-choices.png');
for(const n of ['420106-live','420116-live','choose-area','choose-city','compact-area'])
 keep('verified-places/'+n+'.png','实况/'+n+'.png');
for(const code of ['420111','110105','310115','440105','440304','330106','510104','500103','320102','610113','430104','120106'])
 keep('verified-cities/live-'+code+'.png','实况/live-'+code+'.png');
for(const name of ['offline','cached'])keep('verified-ui/'+name+'.png','复测/'+name+'.png');
for(const name of ['unpackedOnline48','unpackedOffline48']){
 const dir=path.join(base,name);
 const id=fs.readdirSync(dir).find(s=>/^ObliviousCheck-[0-9a-f]{32}$/i.test(s));
 const source=fs.readdirSync(path.join(dir,id)).find(s=>/^self-test.*\.json$/.test(s));
 const f=path.join(dir,id,source),body=read(f),data=JSON.parse(body);
 assert(data.passed && data.version==='3.2.0.0' && data.DrawErrors===0);
 assert(!/latitude|longitude|access_token|[a-z]:[\\/]/i.test(body));
 save(f,'数据/'+(data.offline?'self-test-offline':'self-test')+'.json');
}
if(!process.argv.includes('--first')){
 for(const name of ['440113-day-banner','110118-day-full','440103-day-full','440308-day-full','510116-day-full',
                    '110105-night-banner','610122-day-banner','420116-night-banner','420111-overcast-full','420106-night-full',
                    '120106-night-full','310115-night-full','510108-day-banner','510108-day-full','500103-night-full'])
  whenReady('atlas/'+name+'.jpg','复测/final-'+name+'.jpg');
 for(const name of ['420116-night-banner','420111-overcast-full','420106-night-full','510108-day-banner','510108-day-full'])
  whenReady('baseline01/'+name+'.jpg','复测/old31-'+name+'.jpg');
}
if(process.argv.includes('--complete')){
 for(const [input,to] of [['films/selection','selection'],['comparison','comparison']])
  whenReady(input+'.csv','数据/'+to+'.csv');
}
console.log(files,'named files checked');
