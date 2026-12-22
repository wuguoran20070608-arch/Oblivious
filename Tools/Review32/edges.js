'use strict';
(()=>{
 const $=id=>document.getElementById(id),data=window.REVIEW32,all=window.EDGES32;
 if(!data||!all?.length){$('title').textContent='没有可显示的边缘点';$('body').hidden=true;return}
 const scenes=new Map(data.scenes.map(s=>[s.code,s]));
 const names={base:'基础合成',sun:'当地时刻',quality:'动效与光影'};
 const marks={wave:'水纹',reflection:'倒影',emitter:'灯芯',sole:'鞋底',star:'星点'};
 const channels={wave:'蓝色 · 水纹',reflection:'绿色 · 水中反射',emitter:'红色 · 灯芯',sole:'红色 · 脚底',star:'绿色 · 星点'};
 const motion={Standard:'标准动效',Light:'轻量动效',Still:'关闭动效'},light={Standard:'标准光影',Economy:'节能光影',Detail:'精细光影'};
 const name=id=>{const s=scenes.get(id);return s.city+' · '+s.district+' · '+s.landmark};
 let chosen=[],frame=0,point=0,mask=false;
 const v=(id)=>$(id).value;
 function set(id,choices,goal){
  const dropdown=$(id);dropdown.replaceChildren(...choices.map(([k,title])=>new Option(title,k)));
  if(choices.some(([k])=>k===goal))dropdown.value=goal;
 }
 function state(){
  const fields=new URLSearchParams();
  for(const id of ['series','channel','scope'])if(id==='series'||v(id))fields.set(id,v(id));
  if(frame)fields.set('frame',frame);if(point)fields.set('point',point);
  if(mask)fields.set('mask','1');
  try{history.replaceState(null,'',location.pathname+(fields.size?'?'+fields:''))}catch{}
 }
 const description=r=>{
  const [,m,l]=r.layout.split('-');
  let slot=r.tag==='sun'?m+':00':r.tag==='quality'?motion[m]+' · '+light[l]:data.layouts[r.layout];
  return name(r.code)+'　'+data.weather[r.weather]+' · '+slot+' · '+marks[r.layer]+' × '+r.points.length;
 };
 function filter(goal={}){
  const inGroup=all.filter(t=>!v('series')||t.tag===v('series'));
  set('channel',[['','全部通道'],...Object.entries(marks).filter(([key])=>inGroup.some(t=>t.layer===key))],goal.channel??v('channel'));
  const inChannel=inGroup.filter(t=>!v('channel')||t.layer===v('channel'));
  set('scope',[['','全部地点'],...[...new Set(inChannel.map(s=>s.code))].sort().map(id=>[id,name(id)])],goal.scope??v('scope'));
  chosen=inChannel.filter(s=>!v('scope')||s.code===v('scope'));
  set('scene',chosen.map((r,i)=>[String(i),(i+1)+' / '+chosen.length+'　'+description(r)]),'0');
  $('count').textContent=chosen.length+' 组　'+chosen.reduce((n,v)=>n+v.points.length,0).toLocaleString('zh-CN')+' 个点';
  $('prev').disabled=$('next').disabled=chosen.length===1;
  change(Number(goal.frame)||0,Number(goal.point)||0);
 }
 function change(i,sample=0){
  frame=((Math.floor(i)%chosen.length)+chosen.length)%chosen.length;
  const f=chosen[frame],p=scenes.get(f.code);
  $('title').textContent=p.landmark+' · '+marks[f.layer];
  $('scene').value=String(frame);
  const b=$('shot');b.src=f.photo;b.width=f.width;b.height=f.height;b.alt=description(f);
  $('caption').textContent=description(f)+'　/　'+f.width+' × '+f.height;
  $('marks').setAttribute('viewBox','0 0 '+f.width+' '+f.height);
  $('marks').innerHTML=f.points.map(([x,y])=>'<circle cx="'+(x+.5)+'" cy="'+(y+.5)+'" r="2" fill="#73f1ff" stroke="#164149" stroke-width=".65"/>').join('')+'<circle id="ring" fill="none" stroke="#ffe067" stroke-width="3" r="12"/>';
  const [,m,l]=f.layout.split('-');
  const url=f.tag==='base'?'mode=layers&layer='+(f.layer==='reflection'||f.layer==='emitter'?'light':'motion')+'&layout='+f.layout:
       f.tag==='sun'?'mode=light&hour='+m:'mode=test&motion='+m+'&light='+l;
  $('place').href='index.html#'+f.code+'?'+url+'&sky='+f.weather;
  $('point').max=String(f.points.length);$('point').disabled=f.points.length<=1;
  locate(sample);
 }
 function locate(i){
  const f=chosen[frame],n=f.points.length;
  point=Math.min(n-1,Math.max(0,Math.round(i)));
  $('point').value=String(point+1);
  const [x,y,a,d,border]=f.points[point];
  $('ring').setAttribute('cx',x+.5);$('ring').setAttribute('cy',y+.5);
  $('label').textContent=(point+1)+' / '+n;
  const elm=$('detail');
  const path=mask?f.mask:f.photo;
  if(elm.getAttribute('src')!==path)elm.src=path;
  $('original').href=path;
  $('photo').setAttribute('aria-pressed',String(!mask));$('mask').setAttribute('aria-pressed',String(mask));
  Object.assign(elm.style,{width:100*f.width/39+'%',height:100*f.height/23+'%',left:100*(19-x)/39+'%',top:100*(11-y)/23+'%'});
  $('last').disabled=point===0;$('more').disabled=point===n-1;
  $('numbers').textContent='('+x+', '+y+')　覆盖 '+a+'/255　距离 '+d.toFixed(4)+' DIP';
  $('meaning').textContent=channels[f.layer]+(border?'　·　位于横幅边缘':'')+'　/　'+names[f.tag];
  state();
 }
 $('overview').querySelector('.edgeFrame').onclick=e=>{
   const r=$('shot').getBoundingClientRect(),s=chosen[frame];
   let a=(e.clientX-r.x)*s.width/r.width-.5,b=(e.clientY-r.y)*s.height/r.height-.5,best=Infinity,k=0;
   s.points.forEach(([x,y],i)=>{const d=(a-x)**2+(b-y)**2;if(d<best){k=i;best=d}});
   locate(k);
 };
 $('prev').onclick=()=>change(frame-1);$('next').onclick=()=>change(frame+1);
 $('scene').onchange=()=>change(Number(v('scene')));
 $('last').onclick=()=>locate(point-1);$('more').onclick=()=>locate(point+1);
 $('point').oninput=()=>locate(Number(v('point'))-1);
 $('photo').onclick=()=>{mask=false;locate(point)};
 $('mask').onclick=()=>{mask=true;locate(point)};
 for(const id of ['series','channel','scope'])$(id).onchange=()=>filter();
 const q=Object.fromEntries(new URLSearchParams(location.search));
 mask=q.mask==='1';
 set('series',[['','全部测试'],...Object.entries(names).filter(([k])=>all.some(s=>s.tag===k))],q.series??'base');
 filter(q);
})();
