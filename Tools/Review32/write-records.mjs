// Generate the 196 local reports from the photographic records and actual captures.
// Run with --draft while the independent animation and variant checks are still running.
import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {createHash} from 'node:crypto';
import assert from 'node:assert/strict';

const root=fileURLToPath(new URL('../../',import.meta.url)),work=path.resolve(root,process.env.OB_REVIEW_ROOT||'work/check32');
const draft=process.argv.includes('--draft');
const out=path.join(draft?work:root,draft?'records-draft':'docs/3.2-场景重制');
const hash=b=>createHash('sha256').update(b).digest('hex').toUpperCase();
const text=f=>fs.readFileSync(f,'utf8').replace(/^\uFEFF/,'').replaceAll('\r','');
const loadJson=f=>JSON.parse(text(path.join(root,f)));
const put=(f,body)=>{const target=path.join(out,f);fs.mkdirSync(path.dirname(target),{recursive:true});fs.writeFileSync(target,body.trim()+'\n')};
const copy=(f,to)=>{
 const p=path.join(out,to);
 fs.mkdirSync(path.dirname(p),{recursive:true});
 if(fs.existsSync(p))assert.equal(hash(fs.readFileSync(p)),hash(fs.readFileSync(f)),to);
 else fs.copyFileSync(f,p,fs.constants.COPYFILE_EXCL);
};
const capture=(f,to)=>copy(path.join(work,f),to);
const n=x=>Number(x).toLocaleString('en-US'),pad=x=>String(x).padStart(2,'0');
const sum=(arr,field)=>arr.reduce((s,v)=>s+Number(v[field]),0);
const parse=(f,sep=',')=>{
 const [head,...rows]=text(f).trimEnd().split('\n');
 const names=head.split(sep);
 return rows.filter(Boolean).map(l=>Object.fromEntries(l.split(sep).map((v,i)=>[names[i],v])));
};
const csv=f=>parse(path.join(work,f+'.csv'));
const pass=(k,re)=>{const s=text(path.join(work,k,'check.log'));assert.match(s,re,k);assert(!/^FAIL |^System\..*Exception/m.test(s),k)};
const table=(head,rows)=>[head,head.map(()=> '---'),...rows].map(a=>'| '+a.join(' | ')+' |').join('\n');
const show=s=>String(s).replace(/[\r\n]+/g,' ').replaceAll('|','｜').replace(/([*_\[\]~])/g,'\\$1').replaceAll('<','&lt;').replaceAll('>','&gt;');
const md=(name,uri)=>'['+show(name)+']('+uri+')';
const link=r=>md(r.title||new URL(r.url).hostname,r.url.replaceAll(' ','%20').replaceAll('(','%28').replaceAll(')','%29'));
const tick=v=>String.fromCharCode(96)+v+String.fromCharCode(96);
const src=loadJson('Art/3.2/evidence.json'),gen=loadJson('Art/3.2/generation.json');
const why=loadJson('Art/3.2/standby.json'),eyes=loadJson('Art/3.2/observations.json');
const plans=loadJson('src/Assets/Places/stages.json');
const places=parse(path.join(root,'src/Assets/Places/places.tsv'),'\t');
const frames=csv('atlas/frames'),pixels=csv('atlas/pixels'),lamps=csv('finalLights/lamp');
const previous=csv('baseline01/before'),fades=csv('finalFades/transitions'),edges=csv('edgeAll');
const solar=csv('finalSun/sun'),bl=csv('lamps42/lamp');
const films=draft?[]:csv('filmCheck'),combos=draft?[]:csv('variants/quality');
const key=a=>[a.code,a.weather,a.layout].join('/');
const pxRows=new Map(pixels.map(p=>[key(p),p]));
const linked=new Map();
const names=['','武汉首发三个区','五幅跨城专项','武汉其余地区','北京、天津','上海、杭州、南京','广州、深圳、长沙','成都、西安','重庆'];
const counts=[0,3,5,11,32,42,32,34,37];
const kind={city:'市区',suburb:'城郊',rural:'郊野'};
const sky={day:'晴天',cloud:'多云',overcast:'阴天',fog:'雾天',rain:'雨天',storm:'雷雨',snow:'雪天',dusk:'晚霞',cloudnight:'多云夜晚',night:'晴夜'};
const layouts={banner:'常规收起',full:'常规展开',slim:'窄窗收起'};
const metrics=['sole_px','star_px','surface_px','light_px','reflection_px','halo_px','fringe_px'];
const mark={sole:'鞋底',star:'星点',wave:'水纹',emitter:'灯芯',reflection:'水中反射'};
const msrc='../../../src/Assets/Places/';
const reviewed=new Set(),seenFrame=new Set();
const ref=src.flatMap(s=>s.links);
const unique=new Set(ref.map(r=>r.url));
assert.equal(src.length,196);
assert.equal(gen.originals.length,211);
assert.equal(places.length,196);
assert.equal(frames.length,5880);
assert.equal(pixels.length,5880);
assert.equal(edges.length,sum(pixels,'fringe_px'));
assert.equal(new Set(Object.values(eyes)).size,196);
assert.equal(Object.keys(why).length,84);
assert.equal(previous.length,1368);
pass('atlas',/^PASS proof 5880 /m);pass('expand',/^PASS motion32 1960 /m);
pass('views',/^PASS camera32 3724 /m);pass('baseline01',/^PASS 3\.1 real composites 1368/m);
pass('finalLights',/^PASS lights32 196 scenes, 2137 paths, 0 fully masked, 0 residuals/m);
pass('finalFades',/^PASS switch32 2940 /m);pass('finalSun',/^PASS dawn32 1960 /m);
if(!draft){
 pass('films',/^PASS (reel32 196 |selected 196 native MP4, 56448 frames)/m);pass('variants',/^PASS quality32 17640 /m);
 assert.equal(films.length,196);assert.equal(combos.length,17640);
}
for(const f of ['atlas/frames','atlas/pixels','edgeAll','finalFades/transitions','finalLights/lamp','finalSun/sun','baseline01/before',
 ...draft?[]:['filmCheck','films/films','variants/quality','variants/pixels','edgeSolar','edgeVariants','finalSun/pixels','sweep','omissions']])capture(f+'.csv','数据/'+f.replace('/','-')+'.csv');

const priorIssues={};
const history=(id,info)=>{(priorIssues[id]??=[]).push(info)};
for(const [bad,fixed,problem,count] of [
 ['pixels15','pixels16','灯芯边缘曾越过树冠或相邻分区。调整灯具可用区边界，在 3 × 3 邻域排查遮挡。',8],
 ['pixelC2','pixelC2A','展开时左鞋有 3 个像素越过铺地边缘。将主落脚带右移，复测十种天气和三种布局。',10],
 ['pixelXA2','pixelXA2A','压力测试滚出视口后曾取到上一景的标记。采样前恢复视口、检查可见性并确认新帧已绘制。',150]
]){
 const failures=csv(bad+'/pixels').filter(r=>+r.outside_px||+r.unexpected);
 const ok=csv(fixed+'/pixels');assert.equal(failures.length,count);
 assert(ok.every(r=>+r.outside_px===0 && +r.unexpected===0));
 for(const id of new Set(failures.map(f=>f.code))){
  const prev=failures.filter(f=>f.code===id);
  assert(ok.some(r=>r.code===id));
  history(id,problem+'旧检测中本景涉及 '+prev.length+' 帧。复测见[异常复测](../异常复测.md)。');
 }
}

for(const [id,issue] of Object.entries({
 '420111':'分离题名石、门卫室和旗杆。阴天压低直射光，调整人物脚底与阴影受光。路面没有江水反射通道。',
 '420106':'改用西侧广场。取消旧版楼前的江面与漂浮反射，单独校正瓦檐、门灯和题字。',
 '420116':'山体、林冠及题字石从星空和水面中剔除，水纹止于岸线。旧版出现星点压树的区域已专门复看。',
 '510108':'把主备站位放在矮墙前的游客步道，收起和展开都检查两只鞋。取消旧稿不合机位的远山。',
 '120106':'重建两侧轮缘、辐条和 48 个座舱的几何关系。按实际轮缘布置路径，座舱数不充当灯数。',
 '310115':'校正东方明珠球体和各塔位置，按立面与岸线拆开亮灯和倒影。',
 '500103':'按山势重新组织错层建筑。复看桥梁、临江柱列和水中暖光，单独检查画面末行。',
 '110106':'按取景范围检查六个可见拱口与石狮栏杆，避免将整桥十一孔硬塞进局部视角。',
 '110112':'前两稿各少一重檐，选用第三稿。底图宽 2172、高 724，左上角为原点。由上至下 13 个左檐外缘样点见[异常复测](../异常复测.md)。',
 '330109':'更换为杭州之门，避免用滨江区的场馆作萧山区主景。核对双塔开口和水道。',
 '440113':'原站位覆盖荔枝树池边缘。将树池从铺地中剔除，主站位左端从画宽 29% 移至 37%。重查三种布局和两只鞋的全程落点。',
 '110118':'缩短站位时发现窄窗中途隐藏人物，放弃该改法。保留横向范围，主站位下移至画高 97.7%，在临水石沿内侧留出余量。',
 '440103':'原有围栏遮挡范围过宽。区分人物后方的禁站区和前方遮挡，复看桥边双腿与鞋底。',
 '440308':'复查人物双腿被后方栏杆裁切的问题，区分脚底禁区与遮挡前景。前方平台保留完整站位。',
 '610112':'改用未央宫遗址的现状视角。原检索名称保留为别名，画面以新标题为准。',
 '500114':'经过多次修订，重新核对七座水中桥墩、右侧支点与左侧引桥。'
}))history(id,issue);
const obstruction=bl.filter(r=>+r.path>=0&&+r.source_px===0);
assert.equal(obstruction.length,84);
for(const id of new Set(obstruction.map(r=>r.code)))history(id,'早期逐灯检查中有 '+obstruction.filter(r=>r.code===id).length+' 条路径完全被遮住。逐图移除或校准后，最终登记路径均有有效输出。');
const totals=[];
const list=[
 '# 3.2 逐图核验清单',
 '按原计划的八个批次排列。点地标名打开核验记录，内含原站链接、昼夜画面、实测落脚位置、灯光说明、局限与复测结果。独立验收目录的 '+tick('index.html')+' 可搜索相同的六位代码，查看所有布局和视频。',
 '[验收报告](验收报告.md) · [异常复测](异常复测.md) · [制图档案](../../Art/3.2/README.md) · [数据说明](数据/README.md)',
 '196 幅包括 184 个区县和 12 幅全市图。参考记录 '+ref.length+' 条，对应 '+unique.size+' 个不同网址。复开状态只说明交付复核当时的可访问性。未注明确切拍摄日的页面不按发布日期推断现场时间。',
 '## 覆盖统计','TOTALS'
];
let ordinal=0;
for(let batch=1;batch<=8;batch++){
 const group=src.filter(s=>s.batch===batch);
 assert.equal(group.length,counts[batch]);
 const rows=[];let floor=0,lights=0,water=0,paths=0;
 for(const e of group){
  const id=e.code,head='第 '+pad(batch)+' 批 · '+names[batch];
  const p=plans.find(r=>r.Code===id),location=places.find(r=>r.code===id),title=location.city+' · '+(location.district||'全市')+' · '+location.landmark;
  const {landmark}=location;
  const a=gen.scenes.find(r=>r.code===id),o=gen.originals.find(r=>r.filename===e.original);
  const art=path.join(root,'src/Assets/Places',id+'.jpg');
  assert.equal(o.id,a.selected);assert.equal(a.jpegSHA256,hash(fs.readFileSync(art)));
  assert.equal(e.imageStamp,p.Stamp);assert.equal(p.Stamp,a.jpegSHA256.slice(0,16));
  assert.equal(p.Bearing,e.bearing??-1);assert(eyes[id]&&e.view&&e.check&&e.lamps&&e.limits);
  assert(!reviewed.has(id));reviewed.add(id);
  assert.equal(p.Contacts.length===0,!!why[id]);
  const matched=e.links.filter(l=>l.reopened);
  const hosts=new Set(matched.map(l=>new URL(l.url).hostname.replace(/^(www|m)\./,'')));
  assert(hosts.size>=2,id);
  const photos=e.links.map((l,i)=>[i+1,link(l),l.addedAtReview?'交付补查':'制图参考',l.photoDate||'未确认',l.pageDateHint||'未提取',l.reopened?'已复开':'复开受限']);
  const f=frames.filter(r=>r.code===id),px=pixels.filter(r=>r.code===id);
  const lamp=lamps.filter(r=>r.code===id),on=lamp.filter(a=>+a.path>=0),all=lamp.find(r=>r.path==='-2'),off=lamp.find(r=>r.path==='-1');
  const fringe=edges.filter(r=>r.code===id);
  const sums=metrics.map(k=>sum(px,k));const draws=combos.filter(r=>r.code===id);
  const c=previous.filter(r=>r.code===id),v=films.find(r=>r.code===id);
  const sun=solar.filter(r=>r.code===id),fade=fades.filter(r=>r.to_code===id);
  const prior=c.find(h=>h.weather==='day'&&h.layout==='full');
  assert.equal(c.length,batch<=2?30:6);
  assert.equal(f.length,30);assert.equal(px.length,30);assert.equal(fringe.length,sums[6]);
  assert.equal(on.length,p.Lamps.length);assert(all);
  for(const r of on)assert(+r.source_px>0 && +r.style===p.Lamps[+r.path][0]);
  if(on.length)assert(off && +off.source_px===0 && +off.reflection_px===0);
  else assert(+all.source_px===0 && +all.reflection_px===0);
  assert.equal(fade.length,15);assert.equal(sun.length,10);
  assert(fade.every(r=>+r.draw_errors===0 && +r.violations===0));
  assert(sun.every(r=>+r.errors===0));
  if(!draft){
   assert.equal(draws.length,90);assert(draws.every(d=>+d.outside===0));
   assert(v && +v.distinct===6 && +v.seconds===12 && +v.frame_rate===24 && +v.audio===0);
  }
  for(const r of f){
   const q=pxRows.get(key(r));assert(q&&!seenFrame.has(key(r)));seenFrame.add(key(r));
   assert.equal(+r.person,+!!p.Contacts.length);
   assert.equal(+r.person,+(+q.sole_px>0));
   assert.equal(+q.outside_px+ +q.unexpected+ +r.outside,0);
   assert(sky[r.weather]&&layouts[r.layout]);
   assert.equal(q.width,r.width);assert.equal(q.height,r.height);
  }
  const geo=[];
  for(const [layout,label] of Object.entries(layouts)){
   const a=f.filter(b=>b.layout===layout);
   assert.equal(new Set(a.map(b=>b.weather)).size,10);
   const d=a.find(b=>b.weather==='day');
   const b=px.filter(r=>r.layout===layout);
   geo.push([label,d.width+' × '+d.height,+d.person?d.x+'，'+d.y:'隐藏',+d.person?d.height_px:'—',n(sum(b,'sole_px')),sum(b,'fringe_px'),sum(b,'outside_px')]);
  }
  for(const day of ['day','night'])capture('atlas/'+id+'-'+day+'-full.jpg','画面/'+id+'-'+day+'-full.jpg');
  const pair=['day','night'].map(k=>'!['+landmark+' · '+sky[k]+'](../画面/'+id+'-'+k+'-full.jpg)');
  const deck=p.Contacts.map((c,i)=>[i===0?'主站位':'备用 '+i,c[0]+'% 至 '+c[1]+'%',c[2]+'%',c[3]+'%']);
  const note=why[id]?why[id]+' 该机位隐藏人像，衣服按钮仍可查看穿搭。':
    '站位按原画宽、高归一。先尝试主站位，再按可用空间尝试备用位置。人物尺度受可见高度、工具栏和窗口宽度限制。以下坐标只用于绘制，与设备定位无关。';
  const occlusion='可站地面 '+p.Floor.length+' 块，水域 '+p.Water.length+' 块，天空 '+p.Sky.length+' 块，近景遮挡 '+(p.Front?.length||0)+' 处，后方禁站区 '+(p.Barrier?.length||0)+' 处。除明确标出的地面外均不可落脚。'+(p.Barrier?.length?'后方障碍不遮挡站在其前方的旅行者。':'');
  const special=(p.Crowns?.length?'专门定位树冠投影 '+p.Crowns.length+' 组。':'')+
   (p.Posts?.length?'可见灯柱 '+p.Posts.length+' 根。':'')+(p.Fixtures?.length?'另校准灯具边界 '+p.Fixtures.length+' 处。':'')+
   (p.ReflectionAxes?.length?'按结构底边另标反射起始线 '+p.ReflectionAxes.length+' 组。':'');
  const direct=e.bearing===null?'朝向未核实，使用柔和的环境光，方向分量归零。':'估计镜头方位角 '+e.bearing+'°，正北为 0°，顺时针计。使用地区代表点和当地时间计算近似太阳方向。';
  const lighting=on.length?'核对 '+on.length+' 条灯光路径。逐条点亮均有有效像素，全部关闭后灯芯、辐照及反射为零。全开时原图灯芯 '+n(all.source_px)+' 个像素，反射 '+n(all.reflection_px)+' 个像素。':'本景没有登记建筑照明，灯芯和对应的水中反射均为零。';
  const error=fringe.length?'共 '+fringe.length+' 个边缘样本，涉及'+[...new Set(fringe.map(a=>mark[a.layer]))].join('、')+'。在 1/16 DIP 网格内重查，最远样本距有效分区约 '+Math.max(...fringe.map(i=>+i.nearest_legal_dip))+' DIP。见[坐标明细](../数据/edgeAll.csv)。':'三种布局没有需要单列的边缘样本。';
  const totalsTable=table(['范围','鞋底','星点','水纹','灯芯','反射','柔光','边缘'],[['30 帧合计',...sums.map(n)]]);
  const historyText=priorIssues[id]?.map(t=>'- '+t).join('\n')||'完成新旧构图、分区和合成复测。未另列独立缺陷。';
  const cases=md('运行用 JPEG',msrc+id+'.jpg')+' · '+md('标注参数',msrc+'stages.json')+' · [绘图档案](../../../Art/3.2/README.md)';
  const pointer='在独立验收目录打开 '+tick('index.html')+'，搜索 '+tick(id)+'。新旧对照可查看 3.1 的 '+c.length+' 张原始合成，旧标题为「'+prior.landmark+'」。'+(prior.landmark!==landmark?'该区的代表画面或名称已调整。':'')+' 录屏位于 '+tick('films/'+id+'.mp4')+'。';
  const more=draft?'草稿。额外组合与短片以正式复测为准。':'90 个画质组合、19 张窗口和附加天气截图、10 张收展关键帧、15 张过渡关键帧、10 个当地时刻均已留存。短片 12 秒、24 fps、无声，6 处定时解码通过。';
  put('逐图记录/'+id+'.md',[
   '# '+title,
   '[返回逐图清单](../逐图清单.md) · '+head+' · '+tick(id)+' · 3.2.0',
   table(['晴天','晴夜'],[pair]),
   '**昼夜复看**　'+eyes[id],
   '## 取景与资料',e.view+e.check,
   '**限制**　'+e.limits,
   table(['序号','来源','用途','确认拍摄日','页内日期线索','复查状态'],photos),
   '复查日 '+e.crossChecked+'，可重新访问 '+matched.length+' 个页面，涉及 '+hosts.size+' 个主机名。'+e.photoNote+' 原始网页可能变动。复开受限的资料不单独充当依据。',
   '## 人物站位与遮挡',note,
   deck.length?table(['次序','横向范围','脚底距画顶','身高基准'],deck):'',
   occlusion,
   '## 光线、天气与水面',direct+'夜空按'+kind[p.NightSky]+'环境处理。'+special,
   e.lamps+lighting,
   '全阴夜和强降水关闭星点。阴天压低硬日影，雨天只在可用表面表现湿润与波纹。十个当地时刻采用 2026-04-15 的固定测试输入，灯色和季节以插画为准。',
   '## 合成与复测',
   table(['布局','逻辑尺寸','晴天鞋底中心 x，y','身高 DIP','十帧鞋底像素','边缘点','超出容差'],geo),
   totalsTable,
   '每种布局使用十种天气。鞋底列统计两只鞋的着地轮廓。灯芯与反射在底图层测量，柔光只计数。边缘列为分区交界的抗锯齿样本。'+error,
   '[逐帧位置](../数据/atlas-frames.csv) · [像素明细](../数据/atlas-pixels.csv) · [灯光路径](../数据/finalLights-lamp.csv) · [同日时刻](../数据/finalSun-sun.csv) · [过渡帧](../数据/finalFades-transitions.csv)',
   historyText,more,pointer,
   '## 素材版本',cases,
   '选用 '+tick(e.original)+'，原稿 '+o.width+' × '+o.height+'，运行底图 SHA-256 为 '+tick(a.jpegSHA256)+'。按六位代码查 '+tick('generation.json')+' 可找到提示词、前稿和输入来源。',
   draft?'内部草稿':'**交付状态**　资料已复查，昼夜已目检，自动检查通过。用户验收单独记录。'
  ].filter(Boolean).join('\n\n'));
  rows.push([++ordinal,id,location.city+' · '+(location.district||'全市'),md(landmark,'逐图记录/'+id+'.md'),matched.length+' / '+e.links.length,p.Contacts.length?'可站':'纯景',on.length,fringe.length]);
  totals.push([ordinal,batch,id,location.city,location.district||'全市',landmark,e.links.length,matched.length,hosts.size,e.bearing??'unknown',p.Contacts.length,p.Water.length,on.length,...sums,f.length,draws.length,fade.length,sun.length,v?.distinct??'']);
  if(p.Contacts.length)floor++;if(on.length)lights++;if(p.Water.length)water++;paths+=on.length;
 }
 linked.set(batch,[pad(batch),names[batch],group.length,floor,group.length-floor,water,lights,paths,group.length*30]);
 list.push('## '+pad(batch)+'　'+names[batch],table(['序号','代码','地区','地标与记录','资料复开 / 引用','人物','灯光路径','边缘点'],rows));
}
assert.equal(ordinal,196);assert.equal(seenFrame.size,5880);
assert.equal(reviewed.size,196);
list[list.indexOf('TOTALS')]=table(['批次','地区','画面','人物','纯景','有水域','有灯光','灯光路径','基础合成'],[...linked.values(),['合计','12 城',...[2,3,4,5,6,7,8].map(i=>sum([...linked.values()],i))]]);
put('逐图清单.md',list.join('\n\n'));
assert(!totals.flat().some(v=>/[,\n]/.test(v)));
put('数据/scenes.csv','order,batch,code,city,district,landmark,links,reopened,hosts,bearing,contacts,water_regions,paths,'+metrics.join(',')+',base,quality,transitions,solar,decodes\n'+totals.map(r=>r.join(',')).join('\n'));
console.log(draft?'Draft':'Final',ordinal,'reports,',seenFrame.size,'frames,',ref.length,'references,',totals.filter(r=>+r[10]>0).length,'travellers');
