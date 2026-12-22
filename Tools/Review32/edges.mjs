// Link each reported boundary sample to the actual compositor shot and tag buffer.
// Auxiliary motion and light buffers are retained only for frames with a sampled edge.
import assert from 'node:assert/strict';
export function compileEdges(csv,include,preview=false){
 const groups=new Map(),saved=new Set();
 for(const [suite,table] of (preview?[['atlas','edgeAll']]:[['atlas','edgeAll'],['finalSun','edgeSolar'],['variants','edgeVariants']])){
   const index=csv(suite+'/pixels.csv');
   const key=r=>r.code+'-'+r.weather+'-'+r.layout;
   const byID=new Map(index.map(f=>[key(f),f]));
   for(const r of csv(table+'.csv')){
     const id=key(r),frame=byID.get(id),t=r.layer;
     assert(frame&& +frame.fringe_px>0,id);
     assert(['wave','emitter','reflection','star','sole'].includes(t));
     assert(+r.x>=0&&+r.x<+frame.width&&+r.y>=0&&+r.y<+frame.height,'pixel outside image');
     const stamp=suite+'/'+id+'/'+t;
     if(!groups.has(stamp)){
       const kind=['emitter','reflection'].includes(t)?'light':'motion';
       const maskName=id+'-'+kind+'.png',mask=(suite==='atlas'?'masks/':'extra/')+maskName;
       if(suite!=='atlas'&&!saved.has(mask)){
         include(suite+'/masks/'+maskName,mask);
         saved.add(mask);
       }
       const photo=suite==='atlas'?'frames/'+id+'.jpg':suite==='finalSun'?'sun/'+r.code+'-'+r.layout.slice(-2)+'.jpg':'variants/'+id+'.jpg';
       const tag=suite==='atlas'?'base':suite==='finalSun'?'sun':'quality';
       groups.set(stamp,{key:stamp,code:r.code,layout:r.layout,weather:r.weather,tag,layer:t,mask,photo,width:+frame.width,height:+frame.height,points:[]});
     }
     groups.get(stamp).points.push([+r.x,+r.y,+r.coverage_255,+r.nearest_legal_dip,+r.image_border]);
   }
 }
 const list=[...groups.values()];
 for(const s of list)s.points.sort((a,b)=>b[3]-a[3]||a[0]-b[0]||a[1]-b[1]);
 list.sort((a,b)=>b.points[0][3]-a.points[0][3]||a.code.localeCompare(b.code));
 return list;
}
