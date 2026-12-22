// Select complete native recordings only. No frame or timing edits.
// Usage: node collect-films.mjs <new-output-dir> <prior-asset-dir> <old-recording-dir> <new-recording-dir> [...]
import fs from 'node:fs';
import path from 'node:path';
import {createHash} from 'node:crypto';
import {fileURLToPath} from 'node:url';
import assert from 'node:assert/strict';
const [out,prior,original,...reruns]=process.argv.slice(2);
if(!out||!prior||!original||!reruns.length)throw Error('Provide a new folder, the old Assets/Places, the original reel32 run and each retake.');
const target=path.resolve(out);
if(fs.existsSync(target))throw Error('Output must be fresh');
const live=fileURLToPath(new URL('../../src/Assets/Places/',import.meta.url));
const read=f=>fs.readFileSync(f,'utf8').replaceAll('\r','').trim();
const sha=f=>createHash('sha256').update(fs.readFileSync(f)).digest('hex').toUpperCase();
const scenes=f=>new Map(JSON.parse(read(path.join(f,'stages.json'))).map(s=>[s.Code,s]));
const old=scenes(prior),current=scenes(live);
assert.equal(old.size,196);assert.equal(current.size,196);
assert.equal(sha(path.join(live,'places.tsv')),sha(path.join(prior,'places.tsv')));
const changed=new Set();
for(const [id,p] of current){
 assert(old.has(id));
 if(JSON.stringify(old.get(id))!==JSON.stringify(p) || sha(path.join(prior,id+'.jpg'))!==sha(path.join(live,id+'.jpg')))changed.add(id);
}
const entries=new Map([...current.keys()].sort().map(code=>[code,[]]));
const header='code,width,height,fps,frames,elapsed_s,max_late_ms,draws,distinct_samples,errors';
const inputs=[];
for(const [i,dir] of [original,...reruns].entries()){
 const lines=read(path.join(dir,'films.csv')).split('\n');
 assert.equal(lines.shift(),header);
 assert.equal(new Set(lines.map(l=>l.split(',')[0])).size,lines.length);
 if(i===0)assert.equal(lines.length,196);
 const log=read(path.join(dir,'check.log'));
 const assertion='PASS reel32 '+lines.length+' MP4, '+lines.length*288+' native frames, 0 errors';
 assert(log.endsWith(assertion),dir+' capture not complete');
 inputs.push('Input '+i+'  '+assertion);
 for(const row of lines){
   const [id,w,h,fps,frames,seconds,max,draws,samples,errors]=row.split(',');
   assert(log.includes('reel '+row),id+' missing verifier output');
   assert(+w===1180&&+h===786&&+fps===24&&+frames===288&&+errors===0&&+draws>0&&+samples>=7&&+seconds>11);
   assert(+max>=0&&Number.isFinite(+max));
   const file=path.join(dir,id+'.mp4');
   assert(fs.statSync(file).size>16384);
   entries.get(id).push({i,row,file,late:+max,sha:sha(file),valid:i>0||!changed.has(id)});
 }
}
const summary=[header],chosen=['code,registration_changed,run,selected,eligible,max_late_ms,sha256'],copies=[];
let newer=0;
for(const [id,takes] of entries){
 const select=takes.filter(t=>t.valid).sort((a,b)=>a.late-b.late||b.i-a.i)[0];
 if(!select)throw Error('Missing current sample '+id);
 if(select.i>0)newer++;
 for(const t of takes)chosen.push([id,+changed.has(id),t.i,+(t===select),+t.valid,t.late,t.sha].join(','));
 summary.push(select.row);
 copies.push([select.file,id+'.mp4',select.sha]);
}
assert.equal(new Set(copies.map(t=>t[2])).size,196);
fs.mkdirSync(target,{recursive:true});
for(const [a,b,digest] of copies){
 fs.copyFileSync(a,path.join(target,b),fs.constants.COPYFILE_EXCL);
 assert.equal(sha(path.join(target,b)),digest);
}
const final='PASS selected 196 native MP4, 56448 frames, '+newer+' from retakes, updated registrations '+[...changed].sort().join('/');
for(const [name,list] of [['films.csv',summary],['selection.csv',chosen],['check.log',[...inputs,final]]])fs.writeFileSync(path.join(target,name),list.join('\n')+'\n',{flag:'wx'});
console.log(final);
