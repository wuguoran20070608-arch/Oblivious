// Package our own generation records. Do not copy downloaded photographs into an archive.
import fs from 'node:fs';
import path from 'node:path';
import {createHash} from 'node:crypto';
import {fileURLToPath} from 'node:url';
import assert from 'node:assert/strict';

const repo=fileURLToPath(new URL('../../',import.meta.url));
const source=path.join(repo,'Art','3.2');
const work=path.join(repo,'work','check32');
const data=name=>JSON.parse(fs.readFileSync(name,'utf8'));
const checksum=b=>createHash('sha256').update(b).digest('hex').toUpperCase();
const scenes=data(path.join(source,'evidence.json'));
const stages=data(path.join(repo,'src','Assets','Places','stages.json'));
const selection=data(path.join(work,'selection.json'));
const lookUp=data(path.join(work,'referral.json'));
const images=new Map(),references=new Set();
function readArt(id,scene){
  assert.match(id,/^\d{6}[a-z]\d*$/);
  if(images.has(id))return;
  const base=path.join(work,'art',id);
  let lines=fs.readFileSync(base+'.txt','utf8').replaceAll('\r','').trim().split('\n');
  const entries=lines.filter(l=>/^work[\\/]/.test(l)).map(l=>l.replaceAll('\\','/'));
  const prompt=lines.filter(l=>!/^work[\\/]/.test(l)).join('\n').trim();
  assert(prompt.length>20 && !/work[\\/]|[A-Za-z]:[\\/]|https?:|Users[\\/]/i.test(prompt),id);
  assert(entries.length>0);
  const png=fs.readFileSync(base+'.png');
  assert.equal(png.readUInt32BE(0),0x89504e47);
  const referencesForImage=entries.map((f,i)=>{
    assert.match(f,/^work\/check32\/(art|refs)\/[^/]+$/);
    const filename=path.basename(f);
    if(f.includes('/art/')){
      assert(filename.startsWith(scene.code) && filename.endsWith('.png'));
      readArt(filename.slice(0,-4),scene);
      return {order:i+1,earlierOriginal:filename};
    }
    references.add(filename);
    if(lookUp[filename]){
      let url=new URL(lookUp[filename]).href;
      assert(url.startsWith('https://')||url.startsWith('http://'));
      const entry=scene.links.find(link=>new URL(link.url).href===url);
      assert(entry,id+' '+url);
      return {order:i+1,reference:entry.url};
    }
    // No page-level mapping was saved for a few early reference images.
    // Preserve the ordering but never guess the original URL.
    return {order:i+1,sourceGroup:scene.code,description:'对应本景的实景参考组，早期记录未单列此输入的网址。'};
  });
  images.set(id,{id,filename:id+'.png',width:png.readUInt32BE(16),height:png.readUInt32BE(20),
    sha256:checksum(png),inputs:referencesForImage,prompt});
}
const list=[];
for(const scene of scenes){
  const code=scene.code;
  const id=code+selection[code];
  readArt(id,scene);
  const stage=stages.find(s=>s.Code===code);
  const stamp=checksum(fs.readFileSync(path.join(repo,'src','Assets','Places',code+'.jpg')));
  assert.equal(stage.Stamp,stamp.slice(0,16));
  list.push({code,selected:id,jpegSHA256:stamp,version:'3.2.0'});
}
assert.equal(new Set(list.map(x=>x.code)).size,196);
const manifest={tool:'OpenAI 图片生成工具',model:'未返回可核验的具体模型版本',scenes:list,
  originals:[...images.values()].sort((a,b)=>a.id.localeCompare(b.id))};
fs.writeFileSync(path.join(source,'generation.json'),JSON.stringify(manifest,null,2)+'\n');
console.log(list.length,'scenes',images.size,'originals',references.size,'input photographs');
if(process.argv.includes('--package')){
  const dest=path.join(work,'originals32');
  fs.mkdirSync(dest);
  for(const f of images.values()){
    fs.copyFileSync(path.join(work,'art',f.filename),path.join(dest,f.filename),fs.constants.COPYFILE_EXCL);
    assert.equal(checksum(fs.readFileSync(path.join(dest,f.filename))),f.sha256);
  }
  for(const f of ['generation.json','evidence.json','observations.json','standby.json','README.md'])
    fs.copyFileSync(path.join(source,f),path.join(dest,f),fs.constants.COPYFILE_EXCL);
}
