// Losslessly join the three in-app Wuhan recordings from this verifier.
// Accept only its exact single-track, single-chunk AVC layout.
import fs from 'node:fs';
import path from 'node:path';
import assert from 'node:assert/strict';
const [src,to]=process.argv.slice(2);
if(!src||!to||!to.endsWith('.mp4'))throw Error('node Join-Wuhan.mjs <films> <new.mp4>');
const word=v=>{const b=Buffer.alloc(4);b.writeUInt32BE(v);return b};
const combine=(...b)=>Buffer.concat(b);
const box=(key,...b)=>combine(word(8+b.reduce((s,b)=>s+b.length,0)),Buffer.from(key),...b);
function parse(bytes){
 const found=new Map();
 function scan(start,end){
  for(let i=start;i<end;){
   const size=bytes.readUInt32BE(i),type=bytes.toString('ascii',i+4,i+8);
   assert(size>=8&&i+size<=end,type);
   assert(!found.has(type),'duplicate atom '+type);
   found.set(type,bytes.subarray(i,i+size));
   if(['moov','trak','mdia','minf','stbl'].includes(type))scan(i+8,i+size);
   i+=size;
  }
 }
 scan(0,bytes.length);
 function get(k){const t=found.get(k);assert(t,k);return t}
 return get;
}
function read(code){
 const b=fs.readFileSync(path.join(src,code+'.mp4'));
 const get=parse(b),at=(k,i)=>get(k).readUInt32BE(i);
 assert.equal(at('mvhd',20),24000);assert.equal(at('mdhd',20),24000);
 assert.equal(at('stsz',12),0);assert.equal(at('stsz',16),288);
 assert.equal(at('stts',12),1);assert.equal(at('stts',16),288);assert.equal(at('stts',20),1000);
 assert.equal(at('stco',12),1);assert.equal(at('stsc',12),1);
 assert.equal(at('stsc',16),1);assert.equal(at('stsc',20),288);assert.equal(at('stsc',24),1);
 assert.equal(at('stss',16),1);assert.equal(at('ctts',8),0);
 assert.equal(get('stsd').toString('ascii',20,24),'avc1');
 const sizes=get('stsz').subarray(20);assert.equal(sizes.length,4*288);
 let length=0;
 for(let i=0;i<288;i++)length+=sizes.readUInt32BE(4*i);
 const start=at('stco',16),payload=b.subarray(start,start+length);
 assert.equal(payload.length,length);
 const times=[];
 for(let i=0;i<at('ctts',12);i++){
  const count=at('ctts',16+8*i),offset=at('ctts',20+8*i);
  assert(count<=288);
  for(let j=0;j<count;j++)times.push(times.length*1000+offset);
 }
 assert.equal(times.length,288);times.sort((a,b)=>a-b);
 assert(times.every((t,i)=>t===1000*(i+1)));
 const sync=Array.from({length:at('stss',12)},(_,i)=>at('stss',16+4*i));
 return {get,payload,sizes,sync,offsets:get('ctts').subarray(16)};
}
const movies=['420111','420106','420116'].map(read);
const {get}=movies[0];
for(const f of movies)assert.deepEqual(f.get('stsd'),get('stsd'));
const count=movies.length*288,duration=count*1000;
function period(k,offset){
 const atom=Buffer.from(get(k));assert.equal(atom[8],0);
 atom.writeUInt32BE(duration,offset);return atom;
}
const stsz=box('stsz',word(0),word(0),word(count),...movies.map(f=>f.sizes));
const stts=box('stts',word(0),word(1),word(count),word(1000));
const blocks=movies.map(f=>f.offsets);
const ctts=box('ctts',word(0),word(blocks.reduce((s,b)=>s+b.length,0)/8),...blocks);
const sync=movies.flatMap((m,i)=>m.sync.map(x=>word(288*i+x)));
const stss=box('stss',word(0),word(sync.length),...sync);
function moov(byte){
 const offset=movies.map(f=>{const v=word(byte);byte+=f.payload.length;return v});
 const stco=box('stco',word(0),word(offset.length),...offset);
 const stbl=box('stbl',get('stsd'),stts,ctts,get('stsc'),stsz,stco,stss);
 const minf=box('minf',get('vmhd'),get('dinf'),stbl);
 const mdia=box('mdia',period('mdhd',24),get('hdlr'),minf);
 const track=box('trak',period('tkhd',28),mdia);
 return box('moov',period('mvhd',24),track);
}
const ftyp=get('ftyp'),data=box('mdat',...movies.map(m=>m.payload));
const final=combine(ftyp,moov(ftyp.length+moov(0).length+8),data);
const check=parse(final);
assert.equal(check('stsz').readUInt32BE(16),864);
for(const [i,m] of movies.entries()){
 const start=check('stco').readUInt32BE(16+4*i);
 assert.deepEqual(final.subarray(start,start+m.payload.length),m.payload);
}
fs.writeFileSync(to,final,{flag:'wx'});
assert.deepEqual(fs.readFileSync(to),final);
console.log('Joined 3 x 288 AVC samples losslessly, 36 seconds,',final.length,'bytes');
