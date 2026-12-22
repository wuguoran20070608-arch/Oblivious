'use strict';
(()=>{
 const $=id=>document.getElementById(id);
 const data=window.REVIEW32, numbers=window.VERIFIED32;
 const node=(tag,content)=>{const el=document.createElement(tag); if(content!==undefined)el.textContent=String(content);return el};
 function table(id,header,rows){
  const grid=node('table'),top=node('thead'),body=node('tbody'),heading=node('tr');
  for(const text of header){const cell=node('th',text);cell.scope='col';heading.append(cell)}
  top.append(heading);grid.append(top,body);
  for(const record of rows){
   const line=node('tr');
   for(const value of record){
    const cell=node('td');
    if(value instanceof Node)cell.append(value);else cell.textContent=value;
    line.append(cell);
   }
   body.append(line);
  }
  $(id).replaceChildren(grid);
 }
 for(const code of ['420111','110105','310115','440105','440304','330106','510104','500103','320102','610113','430104','120106']){
   const p=data.scenes.find(s=>s.code===code);
   const link=node('a'),item=node('figure'),pic=node('img');
   const title=p.city+' · '+p.district;
   link.href='实况/live-'+code+'.png';link.target='_blank';link.rel='noopener';
   pic.alt=title+' · '+p.landmark;pic.loading='lazy';pic.width=1180;pic.height=786;pic.src=link.href;
   item.append(pic,node('figcaption',title));link.append(item);$('live').append(link);
 }
 if(!numbers){
   $('edges').textContent='预览版。边缘数据以最终报告为准。';
   $('perf').textContent='预览版。性能采样完成后在此显示。';
   return;
 }
 const edgeRows=numbers.edges.map(e=>{
  const link=node('a',e.label);link.href='numbers/'+e.csv+'.csv';
  return [link,e.checked.toLocaleString('zh-CN'),e.frames,e.samples.toLocaleString('zh-CN'),e.distance.toFixed(4),e.outside];
 });
 table('edges',['数据表','检查帧','有边缘点的帧','边缘点','最远 DIP','超限'],edgeRows);
 table('perf',['项目','3.1','3.2'],numbers.performance);
 $('judgment').className='notice';$('judgment').textContent=numbers.budget;
 $('stability').textContent=numbers.stability;
})();
