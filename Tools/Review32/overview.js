'use strict';
(()=>{
const $=id=>document.getElementById(id);
const D=window.REVIEW32;
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const pad=n=>String(n).padStart(2,'0');
const names=['武汉样板','跨城专项','武汉其余','北京 · 天津','沪杭宁','广深长沙','成都 · 西安','重庆其余'];
const leads=[
 '先检查洪山校门口的树影和两只鞋，再看黄鹤楼的檐下亮灯、木兰天池的岸线与树梢。',
 '比较熊猫基地的护栏、天津之眼的座舱、陆家嘴的灯窗、洪崖洞的层级和卢沟桥的拱洞。',
 '从江边往城区检查建筑比例和前景道路。对高空俯瞰的机位，核对画面有无合适的站位。',
 '沿城门、牌楼、燃灯塔与海河旧建筑检查文字、檐线和灯位。切到晴夜可看古北水镇的水边。',
 '看城镇桥孔、曲岸、摩天楼与寺塔。萧山的代表画面改为杭州之门。',
 '检查广州永庆坊和深圳大梅沙的腿部遮挡，再看深圳湾的轮缘、浏阳河畔的灯柱。',
 '检验黄龙溪廊柱前的站位和巷道透视、西安城墙与大雁塔的层次。未央区取景改到汉长安城未央宫遗址。',
 '检查沿江桥梁与山崖的轮廓、索道支架和古镇题字。俯瞰江面的场景默认保留完整的水景。'
];
const topics={all:()=>true,people:s=>s.plan.Contacts.length>0,still:s=>s.plan.Contacts.length===0,lamp:s=>s.plan.Lamps.length>0,water:s=>s.plan.Water.length>0,edge:s=>Object.values(s.data).some(a=>a[6]>0)};
const options=new URLSearchParams(location.search);
let batch=Math.max(1,Math.min(8,parseInt(options.get('batch'),10)||1));
for(const key of ['whichSky','whichSize','topic']){
 const el=$(key);
 if([...el.options].some(o=>o.value===options.get(key)))el.value=options.get(key);
 el.onchange=()=>render();
}
const href=(s,mode,sky,layout)=>'index.html#'+s.code+'?mode='+mode+'&amp;sky='+sky+'&amp;layout='+layout;
function frame(s,sky,layout,old){
 const p=(old?'before/':'frames/')+s.code+'-'+sky+'-'+layout+'.jpg';
 const [w,h]=D.sizes[layout],caption=(old?'3.1':'3.2')+'　'+D.weather[sky]+'　·　'+esc(old?s.oldLandmark:s.landmark);
 return '<figure><a href="'+p+'" target="_blank" rel="noopener"><img width="'+w+'" height="'+h+'" loading="lazy" decoding="async" src="'+p+'" alt="'+caption+'"></a><figcaption>'+caption+'</figcaption></figure>';
}
function render(){
 const skies=$('whichSky').value==='both'?['day','night']:[$('whichSky').value];
 const layout=$('whichSize').value;
 const filter=topics[$('topic').value];
 const items=D.scenes.filter(s=>s.batch===batch);
 const results=items.filter(filter);
 $('batchList').innerHTML=names.map((name,i)=>'<button data-index="'+(i+1)+'" aria-pressed="'+(batch===i+1)+'"><small>'+pad(i+1)+'</small>'+esc(name)+'</button>').join('');
 $('batchTitle').textContent=pad(batch)+'　'+names[batch-1]+'　·　'+results.length+' / '+items.length+' 幅';
 $('lead').textContent=leads[batch-1];
 $('gallery').innerHTML=results.map(s=>{
   const sky=skies[0],last=href(s,'compare',sky,layout);
   return '<article id="s-'+s.code+'"><div class="line"><h3><a href="'+last+'">'+esc(s.city+' · '+s.district+'　'+s.landmark)+'</a></h3><small>'+s.code+'</small><div class="push"></div>'+
    '<a href="'+last+'">滑动对照</a><a href="'+href(s,'layers',sky,layout)+'">分区</a><a href="'+href(s,'motion',sky,layout)+'">回放</a><a href="'+href(s,'sources',sky,layout)+'">依据</a></div>'+
    skies.map(k=>'<div class="pair32 '+(layout==='slim'?'narrow':'')+'">'+frame(s,k,layout,true)+frame(s,k,layout,false)+'</div>').join('')+
    '<p class="memo">'+esc(s.seen)+(s.why?' '+esc(s.why):'')+'</p></article>';
 }).join('') || '<p style="margin:32px 0">这批中没有匹配的画面。可选择“全部”或换一批查看。</p>';
 $('following').textContent=batch===8?'回到第一批':'下一批　'+names[batch]+' →';
 try{history.replaceState(null,'','?batch='+batch+'&whichSky='+$('whichSky').value+'&whichSize='+layout+'&topic='+$('topic').value)}catch{}
}
$('batchList').onclick=e=>{
 const button=e.target.closest('[data-index]');
 if(!button)return;
 batch=Number(button.dataset.index);render();
 $('batchList').querySelector('[aria-pressed="true"]').focus({preventScroll:true});
};
$('following').onclick=()=>{batch=batch%8+1;render();$('batchList').scrollIntoView({block:'start'})};
render();
})();
