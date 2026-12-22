'use strict';
(()=>{
 const D=window.REVIEW32;
 const $=id=>document.getElementById(id);
 const esc=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
 const screens=['banner','full','slim'];
 const cast=D.scenes.filter(s=>s.plan.Contacts.length);
 const opts=o=>Object.entries(o).map(([k,v])=>'<option value="'+esc(k)+'">'+esc(v)+'</option>').join('');
 $('weather').innerHTML=opts(D.weather);
 $('city').innerHTML=opts({'':'全部城市',...Object.fromEntries([...new Set(cast.map(s=>s.city))].map(c=>[c,c]))});
 const anchor=/^#f\d{6}$/.test(location.hash)?location.hash:'';
 const keys=['city','weather','subject','order'],args=new URLSearchParams(location.search);
 for(const k of keys){const el=$(k);if([...el.options].some(o=>o.value===args.get(k)))el.value=args.get(k);el.onchange=()=>render()}
 const min=(s,i)=>Math.min(...screens.map(l=>{const d=s.data[$('weather').value+'-'+l];return i===9?D.sizes[l][1]-d[i]:d[i]}));
 const tests={all:s=>true,rail:s=>!!(s.plan.Barrier?.length||s.plan.Front?.length||/栏|围护|矮墙|护墙|围挡/.test(s.check+s.seen+s.view)),water:s=>s.plan.Water.length>0,edge:s=>min(s,9)<5,short:s=>min(s,10)<45};
 const layoutNames={banner:'收起',full:'展开',slim:'窄窗'};
 function detail(s,weather,key){
   const [w,h]=D.sizes[key];
   const info=s.data[weather+'-'+key],x=info[8],y=info[9],height=info[10];
   const center=Math.round(x),floor=Math.max(0,h-y);
   const boxH=key==='full'?200:108, boxW=key==='full'?300:162;
   const x0=Math.min(w-boxW,Math.max(0,center-Math.round(boxW/2)));
   const y0=Math.max(0,Math.ceil(y-boxH+Math.min(floor,boxH*.15)));
   const file='frames/'+s.code+'-'+weather+'-'+key+'.jpg';
   const text=layoutNames[key]+' · 高 '+height+' · 距底 '+floor.toFixed(1);
   return '<figure><a class="crop" href="'+file+'" target="_blank" rel="noopener"><img loading="lazy" decoding="async" alt="'+esc(s.landmark+' '+text)+'" style="width:'+(w*100/boxW)+'%;height:'+(h*100/boxH)+'%;left:'+(-100*x0/boxW)+'%;top:'+(-100*y0/boxH)+'%" src="'+file+'"></a><figcaption>'+text+'</figcaption></figure>';
 }
 function render(){
   const weather=$('weather').value,city=$('city').value,order=$('order').value;
   const rows=cast.filter(s=>(!city||s.city===city)&&tests[$('subject').value](s));
   if(order!=='base'){const which=order==='low'?9:10;rows.sort((a,b)=>min(a,which)-min(b,which))}
   $('result').textContent=rows.length+' / '+cast.length+' 幅';
   $('footList').innerHTML=rows.map(s=>{
     const link='index.html#'+s.code+'?mode=layers&amp;sky='+weather;
     return '<article class="footScene" id="f'+s.code+'"><div class="line"><h3>'+esc(s.city+' · '+s.district+'　'+s.landmark)+'</h3><small>'+s.code+'</small><div class="push"></div>'+
       '<a href="'+link+'&amp;layer=motion&amp;layout=slim">检查鞋底</a><a href="'+link+'&amp;layer=travel">站位轨迹</a>'+
       '</div><div class="footShots">'+screens.map(l=>detail(s,weather,l)).join('')+'</div></article>';
   }).join('')||'<p>没有符合条件的机位。可选择其他复核范围。</p>';
   const hash=anchor&&document.getElementById(anchor.slice(1))?anchor:'';
   try{history.replaceState(null,'','?'+new URLSearchParams(keys.map(k=>[k,$(k).value]))+hash)}catch{}
 }
 render();
 if(anchor)requestAnimationFrame(()=>document.getElementById(anchor.slice(1))?.scrollIntoView({block:'center'}));
})();
