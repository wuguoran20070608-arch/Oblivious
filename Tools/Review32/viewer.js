'use strict';
(() => {
const $=id=>document.getElementById(id);
const D=window.REVIEW32;
if(!D || !D.scenes || !D.scenes.length){
 $('title').textContent='未找到本地数据，请完整保留验收目录';
 return;
}
const {scenes,weather,layouts,sizes}=D;
const byCode=new Map(scenes.map(s=>[s.code,s]));
const modes={view:'天气预览',compare:'新旧对照',layers:'分区与像素',light:'光源与日照',motion:'动态回放',test:'画质与窗口',sources:'实景依据'};
const batches=['武汉样板','跨城专项','武汉其余','北京 · 天津','沪杭宁','广深长沙','成都 · 西安','重庆其余'];
const key='oblivious-review-3.2.0'+(D.preview?'-preview':'');
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const label=x=>esc(x.city+' · '+x.district+' · '+x.landmark);
const icon=name=>'<svg aria-hidden="true"><use href="#s-'+name+'"/></svg>';
const options=(o,k)=>Object.entries(o).map(([v,t])=>'<option value="'+esc(v)+'" '+(k===v?'selected':'')+'>'+esc(t)+'</option>').join('');
const choice=(name,o,k,a='actions',label='选择')=>'<div class="'+a+'" role="group" aria-label="'+esc(label)+'">'+Object.entries(o).map(([v,t])=>'<button data-action="'+name+'" data-value="'+esc(v)+'" aria-pressed="'+(k===v)+'">'+esc(t)+'</button>').join('')+'</div>';
const seg=(name,o,k,title)=>choice(name,o,k,'segment',title);
const cmd=(s,t,cl='')=>'<button class="'+cl+'" data-action="'+s+'">'+esc(t)+'</button>';
const bar=(...items)=>'<div class="toolbar">'+items.join('')+'</div>';
const caption=(s,href,hint='查看原图')=>'<div class="meta"><span>'+s+'</span>'+(href?'<div class="push"></div><a class="maximize" href="'+href+'" target="_blank" rel="noopener">'+icon('zoom')+esc(hint)+'</a>':'')+'</div>';
const fig=(src,alt,more='',style='',cap=esc(alt))=>'<figure><div class="imageBox '+style+'"><img src="'+src+'" alt="'+esc(alt)+'">'+more+'</div>'+caption(cap,src)+'</figure>';
const still=(src,alt,style='')=>fig(src,alt,'',style);
const pad=n=>String(n).padStart(2,'0');
const norm=q=>String(q).normalize('NFKC').toLowerCase().replace(/[市·\s_\-，,、|。]/g,'');
for(const s of scenes)s.find=norm(s.city+s.district+s.landmark+s.code+s.alias+' '+s.alias.split('|').at(-1)+' '+s.alias.split('|').at(-2));
const motionNames={Standard:'标准动效',Light:'轻量动效',Still:'关闭动效'};
const lightNames={Economy:'节能光影',Standard:'标准光影',Detail:'精细光影'};
const side={full:'展开',banner:'收起',slim:'窄窗'};
const lightModes={solar:'同日时刻',circuit:'灯光开关'};
const replayModes={video:'实机短片',in:'展开',out:'收起',place:'跨区',skyday:'夜转昼',skynight:'昼转夜'};
const initial={mode:'view',sky:'day',layout:'full',comparison:'slide',layer:'zones',lightMode:'solar',hour:'08',circuit:'all',
   replay:'video',step:'2',series:'version',size:'1180',exposure:'day',scale:'125',special:'dusk',motion:'Standard',light:'Standard'};
let state={...initial},current=scenes[0],pick=scenes,only='all',records={},memoryOnly=false;
let toastTimer=0,divider=50,changing=false;
const zoneSet=new Set(['regions','contacts','lamps']);
let showPixels=true;
try{
 const parsed=JSON.parse(localStorage.getItem(key)||'{}');
 for(const [code,r] of Object.entries(parsed))if(byCode.has(code)&&r&&['ok','issue'].includes(r.status))
  records[code]={status:r.status,note:String(r.note||'').slice(0,2800),view:String(r.view||'').slice(0,140),fragment:String(r.fragment||''),stamp:String(r.stamp||'')};
}catch{memoryOnly=true}
function notice(t){clearTimeout(toastTimer);$('notice').textContent=t;toastTimer=setTimeout(()=>$('notice').textContent='',3400)}
function persist(){
 try{localStorage.setItem(key,JSON.stringify(records));memoryOnly=false}catch{memoryOnly=true}
 if(memoryOnly)notice('当前浏览器仅在本页保留记录。请在关闭前导出。');
}
function openPanel(title,body){
 $('panelTitle').textContent=title;$('panelBody').innerHTML=body;
 if(!$('panel').open)$('panel').showModal();
 $('panel').scrollTop=0;
}
const closePanel=()=>{if($('panel').open)$('panel').close()};
function drawer(open){
 $('rail').classList.toggle('open',open);$('dimmer').hidden=!open;
 $('catalog').setAttribute('aria-expanded',String(open));
}
const sceneName=s=>s.city+' · '+s.district+' · '+s.landmark;
const filterIndex=()=>{
 const q=norm($('find').value);
 pick=scenes.filter(s=>(!$('city').value||s.city===$('city').value)&&(!$('batch').value||s.batch===+$('batch').value)&&
   (!q||s.find.includes(q)||norm(s.city+s.landmark).includes(q)||norm(s.city+s.district+s.alias).includes(q))&&
   (only==='all'||only==='open'&&!records[s.code]||records[s.code]?.status===only));
};
function sidebar(follow=false){
 filterIndex();
 $('matches').textContent=({all:'',issue:'待修 · ',ok:'通过 · ',open:'未标记 · '})[only]+pick.length+' / '+scenes.length+' 幅';
 $('total').textContent=Object.keys(records).length;
 $('review').setAttribute('aria-label','我的记录 '+$('total').textContent);
 $('places').innerHTML=pick.map(s=>{
  let flag=records[s.code]?.status;
  return '<button data-code="'+s.code+'" class="entry" aria-current="'+(s===current)+'" title="'+label(s)+'">'+
    '<img src="frames/'+s.code+'-day-banner.jpg" alt="" loading="lazy" decoding="async">'+
    '<span><small>'+esc(s.city+' · '+s.district)+'</small><b>'+esc(s.landmark)+'</b></span>'+
    (flag?'<em class="'+(flag==='ok'?'okState':'issueState')+'" aria-label="'+(flag==='ok'?'已通过':'待修')+'">'+(flag==='ok'?'✓':'⚑')+'</em>':'')+'</button>';
 }).join('')||'<p class="empty">没有匹配的风景。可清除筛选后重新检索。</p>';
 const i=pick.indexOf(current);
 $('where').textContent=i<0?'当前未在列表中':(i+1)+' / '+pick.length;
 $('previous').disabled=$('next').disabled=pick.length===0||pick.length===1&&i===0;
 if(follow){
   const active=$('places').querySelector('[aria-current="true"]');
   if(active)active.scrollIntoView({block:'nearest',inline:'nearest'});
 }
}
const go=(s,reveal=true)=>{
 if(!s)return;
 drawer(false);current=s;
 sidebar(reveal);render(true);
};
const next=n=>{
 const i=pick.indexOf(current);
 go(pick[i===-1?(n>0?0:pick.length-1):(i+n+pick.length)%pick.length]);
};
function reset(keep=false){
 only='all';$('find').value=$('city').value=$('batch').value='';
 sidebar(true);if(!keep)$('find').focus();
}
function fragment(){
 const fields=Object.entries(state).filter(([key,v])=>v!==initial[key]);
 return '#'+current.code+(fields.length?'?'+new URLSearchParams(fields).toString():'');
}
const allowed={mode:Object.keys(modes),sky:Object.keys(weather),layout:Object.keys(layouts),
 comparison:['slide','stack'],layer:['zones','original','travel','motion','light'],lightMode:Object.keys(lightModes),
 hour:D.hours.map(pad),circuit:['all','off','single'],replay:Object.keys(replayModes),step:['0','1','2','3','4'],
 series:['version','window','dpi','weather'],size:['500','720','1180','1760'],exposure:['day','night'],
 scale:['100','125','150','200'],special:['dusk','cloudnight','rain','snow'],motion:D.programs,light:D.levels};
function fromURL(){
 let [code,q]=location.hash.slice(1).split('?');
 if(byCode.has(code))current=byCode.get(code);
 state={...initial};
 for(const [k,v] of new URLSearchParams(q||''))if(Object.hasOwn(allowed,k)&&allowed[k].includes(v))state[k]=v;
 sidebar(true);render(true);
}
function deepLink(){
 const hash=fragment();
 if(location.hash!==hash){
  try{history.replaceState(null,'',hash)}catch{changing=true;location.hash=hash}
 }
}
const screen=(s,sky=state.sky,layout=state.layout)=>'frames/'+s.code+'-'+sky+'-'+layout+'.jpg';
const portrait=()=>state.layout==='slim'?'portrait':'';
const chooseSky=()=>choice('sky',weather,state.sky,'actions','天气');
const chooseLayout=()=>seg('layout',side,state.layout,'横幅布局');
function showFrame(s){
 let src=screen(s),k=state.sky+'-'+state.layout,m=s.data[k],sz=sizes[state.layout];
 let name=sceneName(s)+' · '+weather[state.sky]+' · '+side[state.layout];
 let title=esc(weather[state.sky]+'　'+sz.join(' × ')+'　'+(m[0]?'人物 '+m[10]+' DIP，鞋底落点 ('+m[8]+', '+m[9]+')':'无可靠站位，保留风景'));
 let html=bar(chooseSky(),chooseLayout())+fig(src,name,'',portrait(),title);
 return html+'<div class="compareBar">'+cmd('nightSwap',state.sky==='night'?'查看晴天':'查看晴夜')+cmd('together','并排看四种光照')+cmd('tryLayers','查看图层')+((!D.preview)?cmd('tryVideo','播放 12 秒短片'):'')+'</div>';
}
function compare(s){
 const sky=state.sky,k=sky+'-'+state.layout,has=s.old.includes(k);
 const old='before/'+s.code+'-'+k+'.jpg',fresh=screen(s);
 let html=bar(chooseSky(),chooseLayout());
 if(!has)return html+'<div class="toolbar"><span class="note">此处 3.1 仅留存晴天和晴夜。</span>'+cmd('resetDay','查看晴天对照')+'</div>'+still(fresh,'3.2 · '+weather[sky],portrait());
 const oldName='3.1 · '+s.oldLandmark,newName='3.2 · '+s.landmark;
 html+=bar(seg('comparison',{slide:'滑动对照',stack:'上下对照'},state.comparison,'对照方式'),
  '<span class="note">'+(s.oldLandmark===s.landmark?'同一地点、天气与布局，构图按新版校准。':'此区代表地标已经更换。')+'</span>');
 if(state.comparison==='stack')return html+'<div class="stack">'+still(old,oldName,portrait())+still(fresh,newName,portrait())+'</div>';
 return html+'<div class="imageBox '+portrait()+'" style="--cut:'+divider+'%"><img src="'+fresh+'" alt="'+esc(newName)+'"><img class="old" src="'+old+'" alt="'+esc(oldName)+'">'+
 '<span class="label left">3.1</span><span class="label right">3.2</span><span class="separator"></span>'+
 '<input type="range" class="scrub" min="0" max="100" value="'+divider+'" aria-label="3.1 画面占比，向左显示新版"></div>'+
 caption('向左拖动查看新版　·　'+esc(oldName)+'　/　'+esc(newName),fresh,'3.2 原图');
}


function legend(rows){
 return '<div class="legend">'+rows.map(([key,text])=>'<span><i style="--swatch:'+key+'"></i>'+esc(text)+'</span>').join('')+'</div>';
}
function diagram(s){
 const p=s.plan;
 const url='plates/'+s.code+'.png',regions='zones/'+s.code+'.png';
 let svg='';
 if(zoneSet.has('contacts')){
  for(const [id,row] of p.Contacts.entries()){
   const [lo,hi,y]=row,col=id===0?'#46ffb4':'#f8ffeb';
   svg+='<path stroke="#122c32" stroke-width="1.1" d="M'+lo*3+' '+y+' H'+hi*3+'"/><path stroke="'+col+'" stroke-width=".68" d="M'+lo*3+' '+y+' H'+hi*3+'"/>';
   for(const x of [lo,hi])svg+='<circle stroke="#162938" stroke-width=".28" r=".82" cx="'+x*3+'" cy="'+y+'" fill="'+col+'"/>';
  }
 }
 // These are input control points. A stroke is not a picture of the final pixel mask.
 if(zoneSet.has('lamps'))for(const pts of p.Lamps){
   let v=[];for(let i=3;i<pts.length;i+=2)v.push([pts[i]*3,pts[i+1]].join(','));
   svg+='<polyline points="'+v.join(' ')+'" stroke="#ffdf53" stroke-linecap="round" stroke-linejoin="round" stroke-width=".39" fill="none"/>';
   for(const pair of v){
    const [a,b]=pair.split(',');
    svg+='<circle cx="'+a+'" cy="'+b+'" r=".34" fill="#ff9954"/>';
   }
 }
 const marks='<svg xmlns="http://www.w3.org/2000/svg" class="overlaySVG" viewBox="0 0 300 100" preserveAspectRatio="none" role="img" aria-label="主备站位与灯具控制点">'+svg+'</svg>';
 const overlay=zoneSet.has('regions')?'<img class="over" src="'+regions+'" alt="可站地面、水面、晴空与遮挡分区" style="mix-blend-mode:normal">':'';
 let opt=[['regions','分区'],['contacts','可用站位 '+p.Contacts.length],['lamps','灯光路径 '+p.Lamps.length]].map(([id,t])=>'<label><input type="checkbox" data-zone="'+id+'" '+(zoneSet.has(id)?'checked':'')+'>'+esc(t)+'</label>').join('');
 return fig(url,sceneName(s)+'分区',overlay+marks,'plate','中性光原画　·　720 × 240 采样分区')+
 '<div class="legend">'+opt+'<div class="push"></div><a href="'+regions+'" target="_blank" rel="noopener">分区原图</a></div>'+
 legend([['#07cb92','地面'],['#20a1ff','水面'],['#80a9ff','可见晴空'],['#d4d5e0','云层'],['#ff5d63','遮挡或护栏'],['#e9a311','树冠'],['#46ffb4','主站位'],['#f8ffeb','备用站位'],['#ffdf53','灯光标注']])+
 caption('亮线与点是定位参数。轮廓、窗格、光晕和反射的最终覆盖范围请看“灯芯与倒影”。');
}
function travel(s){
 const strips=s.plan.Contacts,plate='plates/'+s.code+'.png';
 if(!strips.length)return still(plate,s.why||'没有安全落点，保留原景','plate');
 if(s.sweep?.length!==strips.length)return diagram(s);
 const at=x=>+x.toFixed(4);
 const x0=Math.max(0,3*Math.min(...strips.map(c=>c[0]))-(s.code==='440113'?58:23));
 const x1=Math.min(300,3*Math.max(...strips.map(c=>c[1]))+20);
 const w=x1-x0, h=Math.max(w*.205,Math.max(...strips.map(c=>c[2]))-Math.min(...strips.map(c=>c[2]))+11);
 const y0=Math.max(0,Math.min(100-h,Math.min(...strips.map(c=>c[2]))-h*.67));
 const chart='width:'+at(100*300/w)+'%;height:'+at(100*100/h)+'%;position:absolute;left:'+at(-100*x0/w)+'%;top:'+at(-100*y0/h)+'%;max-height:none;max-width:none';
 const lit=['#45ffc4','#ffcc71'],paint='#badaff';
 let lines='',count=0;
 const line=(a,b,y,color,width,more='')=>'<path d="M'+at(a*3)+' '+y+' H'+at(b*3)+'" vector-effect="non-scaling-stroke" stroke="'+color+'" stroke-width="'+width+'" '+more+'/>';
 const rows=strips.map(([a,b,y],i)=>{
  const [lo,hi,hits]=s.sweep[i];
  count+=hits;
  lines+=line(a,b,y,'#131a24',3.4,'stroke-dasharray="4 2"')+line(a,b,y,paint,1.8,'stroke-dasharray="4 2"');
  if(hits)lines+=line(lo,hi,y,'#141c26',4.6)+line(lo,hi,y,lit[+!!i],2.6);
  return [i?'备用 '+i:'主站位',a+'% – '+b+'%',y+'%',hits?lo.toFixed(2)+'% – '+hi.toFixed(2)+'%':'未触发',hits.toLocaleString('zh-CN')];
 });
 const gap=D.spanSamples-count;
 const title=sceneName(s)+' · 鞋底轨迹';
 const overlay='<svg class="overlaySVG" viewBox="'+[x0,y0,w,h].join(' ')+'" preserveAspectRatio="none" role="img" aria-label="'+esc(title)+'">'+lines+'</svg>';
 const stat=gap?'另有 '+gap.toLocaleString('zh-CN')+' 组因空间不足隐藏人物。':'本轮全部找到站位。';
 return '<figure><div class="imageBox plate" style="aspect-ratio:'+at(w)+'/'+at(h)+'"><img alt="'+esc(title)+'" src="'+plate+'" style="'+chart+'">'+overlay+'</div>'+
   caption('近景按原画比例截取　·　实线连接两只鞋最靠左和最靠右的落点',plate,'查看完整原画')+'</figure>'+
   legend([[lit[0],'主站位'],[lit[1],'备用站位'],[paint,'可站但未采到的区段']])+
   '<div style="margin-block:18px">'+table(['位置','允许范围','距画顶','实测横向范围','落脚次数'],rows)+'</div>'+
   '<p class="note">共 '+D.spanSamples.toLocaleString('zh-CN')+' 组窗口和文字宽度。'+stat+'用应用中的裁切算法计算鞋底两端，取横向最小值和最大值。实线内的每一点未必都被采到。'+
   '位置以原画百分比表示，实际画面可在<a href="contacts.html?city='+encodeURIComponent(s.city)+'&amp;weather='+state.sky+'#f'+s.code+'">三种布局近景</a>中查看。</p>';
}
function layers(s){
 const use=state.layer;
 let html=bar(seg('layer',{zones:'原画分区',original:'中性底图',travel:'站位轨迹',motion:'鞋底与星点',light:'灯芯与倒影'},use,'诊断图层'),
   '<span class="note">图像校验码　'+s.imageStamp+'</span>');
 if(use==='zones')return html+diagram(s);
 if(use==='travel')return html+travel(s);
 if(use==='original')return html+still('plates/'+s.code+'.png','几何与题字校准后，未叠加天气、灯光或人物','plate');
 const k=state.sky+'-'+state.layout,m=s.data[k];
 const light=use==='light',mask='masks/'+s.code+'-'+k+'-'+use+'.png';
 const bits=light?2:1;
 const present=(m[7]&bits)!==0;
 const count=light?m[3]+m[4]+m[5]:m[0]+m[1]+m[2];
 const src=screen(s);
 const overlay=present&&count?'<img class="over" alt="检测图层" src="'+mask+'">':'';
 const msg=light?(s.plan.Lamps.length?'所选天气或构图内没有可见灯光。':'没有可靠的常态灯具记录，本景保留自然暗部。'):
    '本帧没有需要标注的鞋底、星点或水面动态。';
 html+=bar(chooseSky(),chooseLayout());
 if(overlay)html+='<div class="maskSwitch"><button data-action="showMask" aria-pressed="'+showPixels+'">'+(showPixels?'隐藏检测色':'显示检测色')+'</button><span class="note">'+(light?'检测色标出底图光照，会覆盖上方人物和界面。隐藏后可核对最终画面。':'检测色标出鞋底、可见星点和动态水纹。')+'</span></div>';
 html+=fig(src,sceneName(s),showPixels?overlay:'',(overlay&&showPixels?'overlay ':'')+portrait(),count?'逐像素检查　·　'+weather[state.sky]+'　'+layouts[state.layout]:msg);
 html+=light?legend([['#ff4040','灯芯 '+m[3]],['#22c970','水中倒影 '+m[4]],['#426eff','柔光 '+m[5]]]):
  legend([['#ff4040','两脚接触 '+m[0]],['#22c970','可见星点 '+m[1]],['#426eff','水纹 '+m[2]]]);
 html+=caption('按通道统计，光晕与灯芯分开计算。全层边缘点 '+m[6]+'，超出 1 个逻辑像素容差 0。',overlay?mask:null,'查看检测图');
 if(state.sky!=='night')html+='<div class="compareBar">'+cmd('dark','切换到晴夜')+'</div>';
 return html;
}
function lightStudy(s){
 let h=bar(seg('lightMode',lightModes,state.lightMode,'光照测试'));
 if(state.lightMode==='circuit'){
   if(!s.plan.Lamps.length)return h+still(screen(s,'night','full'),'本景未注册建筑照明，保留夜色');
   return h+bar(seg('circuit',{off:'全关',single:'单条点亮',all:'全部点亮'},state.circuit,'选择灯具'),
     '<span class="note">共 '+s.plan.Lamps.length+' 条路径　·　示例第 '+(s.solo+1)+' 条</span>')+
     still('lights/'+s.code+'-'+state.circuit+'.jpg','同一幅夜景的灯光开关对照。单条示例按灯芯与反射覆盖量选取。')+
     caption(esc(s.lamps),'numbers/finalLights-lamp.csv','逐条测试表');
 }
 const buttons=Object.fromEntries(D.hours.map(n=>[pad(n),pad(n)+':00']));
 // Numeric-looking object keys are sorted by JS. Render in time order explicitly.
 let times='<div class="actions" role="group" aria-label="模拟时刻">'+D.hours.map(n=>'<button data-action="hour" data-value="'+pad(n)+'" aria-pressed="'+(state.hour===pad(n))+'">'+buttons[pad(n)]+'</button>').join('')+'</div>';
 const direction=s.bearing===null?'取景方向未核实，使用柔和环境光。':'估计朝向 '+s.bearing+'°，按区县代表点计算近似太阳方位。';
 return h+bar(times)+still('sun/'+s.code+'-'+state.hour+'.jpg','2026-04-15　'+state.hour+':00　·　UTC+8 模拟输入　·　'+direction)+
  caption('各时刻采用预设日夜天气，便于核对太阳高度、树影和亮灯顺序。','numbers/finalSun-sun.csv','时刻测试表');
}
function motion(s){
 const k=state.replay;
 const h=bar(seg('replay',replayModes,k,'回放类型'));
 if(D.preview && ['video','in','out'].includes(k))return h+'<p>预览模式，仅提供转场关键帧。</p>';
 if(k==='video'){
   const url='films/'+s.code+'.mp4';
   return h+'<div class="imageBox"><video controls playsinline preload="metadata" aria-label="'+label(s)+' 12 秒无声实机回放" poster="'+screen(s,'day','full')+'" src="'+url+'"></video></div>'+
    caption('晴天 → 展开 → 风速变化 → 雨天 → 晚霞 → 晴夜 → 收起　·　12 秒 / 24 fps / 无声',url,'单独播放')+
    caption('视频中的地点通过演示切换。下方的武汉预报仍来自验证环境的公开实况。');
 }
 let zoom=['in','out'].includes(k);
 let a=zoom?'expand/'+s.code+'-zoom-'+k:'fades/'+s.code+'-'+({place:'place-night',skyday:'sky-day',skynight:'sky-night'})[k];
 let desc=k==='place'?esc(sceneName(byCode.get(s.prev)))+' → '+esc(sceneName(s)):esc(replayModes[k]);
 let key=a+'-'+state.step+(zoom?'.png':'.jpg');
 const scale=k==='out'?'收起进度':'过渡进度';
 return h+bar(seg('step',{0:'0%',1:'25%',2:'50%',3:'75%',4:'100%'},state.step,scale),'<span class="note">'+desc+'</span>')+
  fig(key,desc,'','',esc(scale+' '+(+state.step*25)+'%　·　'+(zoom?'按实际可见高度截取':'旧景、新景按实测权重叠加')))+
  (zoom?'':caption('跨区时人物先淡出，再在新地面淡入。同区切换天气时保留落点。','numbers/finalFades-transitions.csv','过渡测试表'));
}
function variations(s){
 let h=bar(seg('series',{version:'画质组合',window:'窗口宽度',dpi:'绘图缩放',weather:'特殊天气'},state.series,'测试项目'));
 if(D.preview)return h+'<p>预览模式，完整组合待入库。</p>';
 if(state.series==='version'){
   return h+bar(chooseSky())+bar(seg('motion',motionNames,state.motion,'天气动效'),seg('light',lightNames,state.light,'场景光影'))+
    still('variants/'+s.code+'-'+state.sky+'-quality-'+state.motion+'-'+state.light+'.jpg',
     weather[state.sky]+' · '+motionNames[state.motion]+' · '+lightNames[state.light]+'。此处为静态抽帧，连续动作请看动态回放。');
 }
 let src='views/'+s.code+'-';
 if(state.series==='window')return h+bar(seg('size',{500:'500 展开',720:'720 收起',1180:'1180 展开',1760:'1760 收起'},state.size,'窗口宽度'),
    seg('exposure',{day:'晴天',night:'晴夜'},state.exposure,'天气'))+
    still(src+state.size+'-'+state.exposure+'.png','窗口目标宽度 '+state.size+' DIP　·　仅截取实际风景区域',state.size==='500'?'portrait':'');
 if(state.series==='dpi')return h+bar(seg('scale',{100:'100%',125:'125%',150:'150%',200:'200%'},state.scale,'Win2D 缩放'))+
    still(src+'dpi-'+state.scale+'.png','Win2D 绘图表面 '+state.scale+'%。系统桌面保持 200%，此项检查的是绘图表面缩放。');
 const names={dusk:'朝霞',cloudnight:'全阴夜',rain:'夜雨',snow:'夜雪'};
 return h+bar(seg('special',names,state.special,'特殊时段'))+
    still(src+'extra-'+state.special+'.png',names[state.special]+'　·　固定测试输入，独立于菜单中的十种天气');
}


function rationale(s){
 const links=s.links.map(l=>{
   const name=esc(l.title),date=l.photoDate?'拍摄 '+l.photoDate:l.pageDateHint?'页内日期 '+l.pageDateHint:'拍摄日期未确认';
   const label=[new URL(l.url).hostname,l.addedAtReview?'交付补查':'制图参考',date,!l.reopened?'复开受限':''].filter(Boolean).join(' · ');
   return '<li><a target="_blank" rel="noopener noreferrer" href="'+esc(l.url)+'">'+name+' ↗</a><small>'+esc(label)+'</small></li>';
 }).join('');
 const p=s.plan,contact=p.Contacts.map((row,i)=>[i===0?'主站位':'备用 '+i,row[0]+'% – '+row[1]+'%',row[2]+'%',row[3]+'%']);
 const space=!contact.length?(s.why||'该视角里没有可靠的近景支撑面。')+'本景隐藏旅行者，穿搭入口保留。':
   '图中水平站位带按原画百分比标记，脚底坐标和身高随窗口换算。'+
    (p.Barrier?.length?'身后的护栏不能落脚，也不会裁掉前方人物。':'')+
    (p.Front?.length?'近景可遮挡人物，已排除其对应区域。':'');
 let keys=Object.keys(weather),v=state.layout;
 let rows=keys.map(sky=>[weather[sky],...s.data[sky+'-'+v].slice(0,7)]);
 const light=s.bearing===null?'未核实朝向。采用柔和环境光，省略没有依据的定向长影。':'估计朝向 '+s.bearing+'°，结合地点和时刻调整光线。';
 const meta=(title,t)=>'<div><h3>'+title+'</h3><p>'+esc(t)+'</p></div>';
 const open=state.mode==='sources'?' open':'';
 const intro='<div class="spec">'+meta('取景和结构',s.view+s.check)+meta('灯光和反射',s.lamps)+
  (open?meta('站位',space)+meta('日照依据',light):'')+(open&&s.seen?meta('复看记录',s.seen):'')+(open?meta('保留的简化',s.limits):'')+'</div>';
 return intro+'<details'+open+'><summary>实景参考 <small>'+s.links.filter(l=>l.reopened).length+' 个页面已复开 · 共 '+s.links.length+' 条引用</small></summary>'+
   '<p>'+esc(s.limits)+'</p><ul class="sources">'+links+'</ul>'+
   '<p class="note">复核日期 '+s.crossChecked+'。页内日期是检索线索，拍摄日仅在原文明确说明时列出。复开受限表示本轮网页工具未能取回，外链状态可能改变。实拍照片留在原站。</p></details>'+
   '<details><summary>分区标注与落脚位置 <small>'+contact.length+' 条站位带 · '+p.Lamps.length+' 条灯光路径</small></summary>'+
   '<p>'+esc(space)+(contact.length?'　<a href="contacts.html?city='+encodeURIComponent(s.city)+'&amp;weather='+state.sky+'#f'+s.code+'" target="_blank" rel="noopener">放大检查三种布局</a>':'')+'</p>'+(contact.length?table(['位置','水平范围','脚底纵坐标','身高基准'],contact):'')+
   '<p>'+esc(light)+'夜空按'+esc(({city:'市区',suburb:'城郊',rural:'郊野'})[p.NightSky])+'的环境亮度处理。'+
   (p.Crowns?.length?'已单独标定树冠投影。':'')+(p.ReflectionAxes?.length?'已按照结构底边单独标定反射位置。':'')+'</p></details>'+
   '<details><summary>逐帧检查 <small>十种天气 × 三种布局</small></summary>'+
   '<div class="toolbar">'+chooseLayout()+'<a href="numbers/atlas-pixels.csv" target="_blank">查看原始数据</a></div>'+
   table(['天气','鞋底','星点','水纹','灯芯','反射','光晕','边缘'],rows)+
   '<p class="note">按横幅坐标统计通道覆盖。灯芯和倒影在实际底图层投影，包含人物和界面后方被遮住的部分。边缘单独计数，邻域内 1 个逻辑像素的容差用于区分边缘混合和越界。光晕仅计数。<a href="numbers/edgeAll.csv" target="_blank">边缘点坐标</a>'+(Object.values(s.data).some(a=>a[6])?'　<a href="edges.html?scope='+s.code+'" target="_blank" rel="noopener">放大本景边缘点</a>':'')+'</p></details>'+
   '<details><summary>检查范围和限制</summary>'+
   '<p>实际 WinUI 合成横幅，模拟读数。3.1 的 '+D.scenes.length+' 幅都保留昼夜对照，武汉首批和五幅专项还保留其他八种天气。新图按各自机位校准，同区两版取景可能不同。</p>'+
   '<p>场景为固定季节的手绘风格插画。灯光与星点采用近似模拟，无法反映实时开灯、天体位置和景区临时变化。真实 GPS、现场观测和不同硬件上的表现需要另行验证。</p>'+
   '<p>每幅记录取景、已知简化与参考来源。自动检查按照标注判断画面内的空间关系，仍需要人工查看透视、形体和观感。</p></details>';
}
function table(head,rows){
 return '<div class="tablewrap"><table><thead><tr>'+head.map(s=>'<th>'+esc(s)+'</th>').join('')+'</tr></thead><tbody>'+
  rows.map(r=>'<tr>'+r.map(s=>'<td>'+esc(s)+'</td>').join('')+'</tr>').join('')+'</tbody></table></div>';
}
function docsFrame(s){
 return bar('<span class="note">同一机位的晴天与晴夜　·　点下方来源打开原站</span>')+
  '<div class="grid2">'+still(screen(s,'day','full'),'晴天 · '+s.landmark)+still(screen(s,'night','full'),'晴夜 · '+s.landmark)+'</div>';
}
function statusButtons(){
 const mark=records[current.code]?.status;
 $('verdict').innerHTML='<button data-action="accept" aria-pressed="'+(mark==='ok')+'" class="ok">通过</button><button data-action="flag" aria-pressed="'+(mark==='issue')+'" class="issue">待修</button>'+
 (mark?cmd('edit','编辑记录','subtle'):'');
}
function render(resetY=false,name='',value=''){
 document.title=current.landmark+' · '+current.district+' | Oblivious 3.2';
 $('title').textContent=current.landmark;
 $('place').textContent=current.city+'　/　'+current.district+'　·　'+current.code+'　·　第 '+pad(current.batch)+' 批';
 statusButtons();
 $('modes').innerHTML=Object.entries(modes).map(([k,t])=>'<button data-action="mode" data-value="'+k+'" aria-pressed="'+(k===state.mode)+'">'+t+'</button>').join('');
 $('media').innerHTML=({view:showFrame,compare,layers,light:lightStudy,motion,test:variations,sources:docsFrame})[state.mode](current);
 const expanded=[...$('details').querySelectorAll('details')].map(x=>x.open);
 $('details').innerHTML=rationale(current);
 if(!resetY&&name!=='mode'){
   [...$('details').querySelectorAll('details')].forEach((d,i)=>d.open=Boolean(expanded[i]));
 }
 if(name){
   const btn=[...$('main').querySelectorAll('button')].find(b=>b.dataset.action===name&&b.dataset.value===value);
   if(btn){btn.focus({preventScroll:true});if(name==='mode')btn.scrollIntoView({block:'nearest',inline:'nearest'})}
 }
 if(resetY)$('main').scrollTop=0;
 deepLink();
}
function describe(){
 const {mode,sky,layout}=state;
 return [modes[mode],({view:weather[sky]+' · '+layouts[layout],compare:weather[sky]+' · '+layouts[layout],
  layers:({zones:'原画分区',original:'中性底图',travel:'站位轨迹',motion:'鞋底与星点',light:'灯芯与倒影'})[state.layer]+(['light','motion'].includes(state.layer)?' · '+weather[sky]+' · '+layouts[layout]:''),
  light:state.lightMode==='solar'?state.hour+':00':({off:'全关',all:'全开',single:'单条'})[state.circuit],
  motion:replayModes[state.replay]+(state.replay==='video'?'':' · '+(+state.step*25)+'%'),
  test:({version:weather[sky]+' · '+motionNames[state.motion]+' · '+lightNames[state.light],window:state.size+' · '+weather[state.exposure],dpi:state.scale+'%',weather:'额外时段 · '+state.special})[state.series],
  sources:current.landmark})[mode]].join(' · ');
}
function mark(status,note,stamp=''){
 records[current.code]={status,note,stamp,view:describe(),fragment:fragment()};
 persist();sidebar();statusButtons();closePanel();
 if(!memoryOnly)notice(status==='ok'?'已记为通过':'已记为待修');
}
function editor(status){
 const record=records[current.code];
 const t=document.querySelector('video')?.currentTime;
 openPanel(status==='ok'?'通过记录':'标记待修',
   '<strong>'+label(current)+'</strong><p>'+esc(describe())+(t!=null?'　'+t.toFixed(2)+' 秒':'')+'</p>'+
   '<label for="remarks">备注</label><textarea id="remarks" maxlength="2800" rows="4" placeholder="例如，右侧桥灯在收起时偏离桥面">'+esc(record?.note||'')+'</textarea>'+
   '<div class="actions"><button data-action="'+(status==='ok'?'saveOK':'saveIssue')+'" class="primary">保存记录</button>'+
   (record?cmd('remove','撤销标记'):'')+cmd('back','取消','subtle')+'</div>'+
   '<p class="note">只保存在当前浏览器。请导出 JSON 留存，发给开发者前可先自行查看。</p>');
 $('remarks').focus();
}
function review(){
 const list=scenes.filter(s=>records[s.code]);
 const issues=list.filter(s=>records[s.code].status==='issue').length;
 openPanel('我的验收记录','<p>通过 '+(list.length-issues)+'　·　待修 '+issues+'　·　未标记 '+(scenes.length-list.length)+'</p>'+
   bar(seg('filter',{all:'全部',issue:'只看待修',ok:'已通过',open:'未标记'},only,'筛选记录'),cmd('export','导出 JSON'))+
   '<p class="note">'+(memoryOnly?'本页仅在内存中保存，关闭前请先导出。':'存储在当前浏览器与本地路径下。更换浏览器或移动目录前请先导出。')+'</p>'+
   list.sort((a,b)=>Number(records[b.code].status==='issue')-Number(records[a.code].status==='issue')).map(s=>{
    const rec=records[s.code];return '<div class="reviewItem"><button class="'+(rec.status==='ok'?'okState':'issueState')+'" data-review="'+s.code+'">'+(rec.status==='ok'?'通过':'待修')+' · 定位</button><div><b>'+label(s)+'</b><div class="dim">'+esc(rec.view+(rec.stamp?' · '+rec.stamp:''))+'</div><p>'+esc(rec.note)+'</p></div></div>';
   }).join(''));
}
function output(){
 const set=scenes.filter(s=>records[s.code]).map(s=>({code:s.code,city:s.city,district:s.district,landmark:s.landmark,
  imageStamp:s.imageStamp,...records[s.code]}));
 if(!set.length){notice('请先标记一幅“通过”或“待修”');return}
 const blob=new Blob([JSON.stringify({version:D.version,generated:new Date().toISOString(),records:set},null,2)],{type:'application/json'});
 const a=document.createElement('a');a.href=URL.createObjectURL(blob);
 a.download='Oblivious-3.2-验收记录-'+new Date().toISOString().slice(0,19).replace(/[T:]/g,'-')+'.json';
 document.body.append(a);a.click();a.remove();setTimeout(()=>URL.revokeObjectURL(a.href),30000);
}


function help(){
 openPanel('怎样验收 3.2','<p><a href="overview.html" target="_blank" rel="noopener">八批画面对照</a>　·　<a href="contacts.html" target="_blank" rel="noopener">人物落脚近景</a>　·　<a href="report.html" target="_blank" rel="noopener">查看交付报告</a></p><ol><li>先选武汉洪山，查看晴天、阴天和雨天的树影，再试武昌黄鹤楼和黄陂木兰天池。</li>'+
  '<li>“新旧对照”可拖动分界线。左边 3.1，右边 3.2。切换到“分区与像素”可核对人物站位、星点、灯具和水面。</li>'+
  '<li>“光源与日照”可对比全关、单条灯光和全开。选择“动态回放”查看实机短片。“画质与窗口”可独立切换动效和光影。</li>'+
  '<li>按 ← / → 在筛选结果中切换地点，按 / 搜索。点击原图链接可另开完整分辨率图像。按 Esc 关闭弹窗或收起目录。</li>'+
  '<li>每幅可标记一次。点击“待修”写下具体问题，页面会记录当时的检视方式。用“我的记录”回看或修改，导出 JSON 自行留存。</li></ol>'+
  '<p class="note">所有截图和视频来自本机测试，页面无需联网。只有点击实景来源时会打开外部网站。测试数据本身不会改变程序偏好。</p>');
}
function action(k,v){
 if(Object.hasOwn(allowed,k)&&allowed[k].includes(v)){
   if(k==='mode'&&state.mode===v)return;
   state[k]=v;
   if(k==='replay')state.step='2';
   if(k==='mode'&&v==='compare'&&!current.old.includes(state.sky+'-'+state.layout))state.sky='day';
   if(k==='layer'&&v==='light'&&!['dusk','night','cloudnight'].includes(state.sky))state.sky='night';
   render(k==='mode',k,v);return;
 }
 switch(k){
 case 'showMask':showPixels=!showPixels;render();$('media').querySelector('[data-action="showMask"]')?.focus({preventScroll:true});break;
 case 'tryVideo':state.mode='motion';state.replay='video';render(true);break;
 case 'tryLayers':state.mode='layers';state.layer='zones';render(true);break;
 case 'dark':state.sky='night';render();break;
 case 'resetDay':state.sky='day';render();break;
 case 'nightSwap':state.sky=state.sky==='night'?'day':'night';render();break;
 case 'together':
   openPanel('同一机位 · '+current.landmark,'<div class="stack">'+['day','overcast','dusk','night'].map(k=>still(screen(current,k,state.layout),weather[k]+' · '+layouts[state.layout])).join('')+'</div>');break;
 case 'accept':if(records[current.code])editor('ok');else mark('ok','');break;
 case 'edit':editor(records[current.code]?.status||'issue');break;
 case 'flag':document.querySelector('video')?.pause();editor('issue');break;
 case 'saveIssue':case 'saveOK':{
   const v=document.querySelector('video')?.currentTime;
   mark(k==='saveOK'?'ok':'issue',$('remarks').value.trim(),v!=null?v.toFixed(2)+' s':'');break;
 }
 case 'remove':delete records[current.code];persist();closePanel();sidebar();statusButtons();break;
 case 'back':closePanel();break;
 case 'filter':closePanel();reset(true);only=v;sidebar(true);if(!pick.includes(current)&&pick.length)go(pick[0]);if(!pick.length)drawer(true);break;
 case 'export':output();break;
 }
}
document.addEventListener('click',e=>{
 let b=e.target.closest('button');if(!b)return;
 if(b.dataset.code){go(byCode.get(b.dataset.code));return}
 if(b.dataset.review){
   const code=b.dataset.review,record=records[code];closePanel();reset(true);
   const hash=record.fragment;
   if(hash&&hash.startsWith('#'+code)&&hash.length<450){
     if(location.hash===hash)fromURL();else location.hash=hash;
   }else go(byCode.get(code));
   return;
 }
 if(b.dataset.action)action(b.dataset.action,b.dataset.value);
});
$('media').addEventListener('input',e=>{
 if(e.target.classList.contains('scrub')){
   divider=Number(e.target.value);e.target.parentNode.style.setProperty('--cut',divider+'%');
 }
});
$('media').addEventListener('change',e=>{
 const id=e.target.dataset.zone;if(!id)return;
 if(e.target.checked)zoneSet.add(id);else zoneSet.delete(id);render();
 $('media').querySelector('[data-zone="'+id+'"]')?.focus({preventScroll:true});
});
$('media').addEventListener('error',e=>{
 if(['IMG','VIDEO'].includes(e.target.tagName))notice('媒体未能打开，请核对本地文件或查看原图链接。');
},true);
$('previous').onclick=()=>next(-1);$('next').onclick=()=>next(1);
$('review').onclick=review;$('save').onclick=output;$('help').onclick=help;
$('close').onclick=closePanel;
$('panel').onclick=e=>{if(e.target===$('panel')){
  const b=$('panel').getBoundingClientRect();if(e.clientX<b.x||e.clientY<b.y||e.clientX>b.right||e.clientY>b.bottom)closePanel();
}};
$('catalog').onclick=()=>drawer(!$('rail').classList.contains('open'));
$('dimmer').onclick=()=>drawer(false);
$('city').innerHTML=options({'':'所有城市',...Object.fromEntries([...new Set(scenes.map(s=>s.city))].map(c=>[c,c]))},'');
$('batch').innerHTML=options({'':'全部批次'},'')+batches.map((v,i)=>'<option value="'+(i+1)+'">'+pad(i+1)+' '+v+'</option>').join('');
$('find').addEventListener('input',()=>{sidebar();$('places').scrollTop=0});
$('find').addEventListener('keydown',e=>{if(e.key==='Enter'&&!e.isComposing&&pick.length){go(pick[0]);$('main').focus()}});
for(const id of ['batch','city'])$(id).addEventListener('change',()=>{
  only='all';$('find').value='';$(id==='city'?'batch':'city').value='';sidebar();
  if(pick.length){current=pick[0];sidebar(true);render(true)}
});
$('showAll').onclick=()=>reset();
document.addEventListener('keydown',e=>{
 if(e.defaultPrevented||e.isComposing||e.ctrlKey||e.metaKey||e.altKey||$('panel').open)return;
 if(e.key==='Escape'){drawer(false);return}
 if(['INPUT','SELECT','VIDEO','TEXTAREA'].includes(e.target.tagName))return;
 if(e.key==='/'){e.preventDefault();if(window.matchMedia('(max-width:875px)').matches)drawer(true);$('find').focus();$('find').select()}
 if(e.key==='ArrowRight'||e.key==='ArrowLeft'){e.preventDefault();next(e.key==='ArrowRight'?1:-1)}
});
addEventListener('hashchange',()=>{if(changing){changing=false;return}fromURL()});
window.matchMedia('(max-width:875px)').addEventListener('change',()=>drawer(false));
fromURL();
})();

