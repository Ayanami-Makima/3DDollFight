'use strict';

const $ = selector => document.querySelector(selector);
const $$ = selector => Array.from(document.querySelectorAll(selector));
const icon = name => '<svg aria-hidden="true" class="icon"><use href="#i-' + name + '"/></svg>';
let english = false;
const local = pair => pair ? pair[english ? 1 : 0] : '';
const number = n => String(n).padStart(2, '0');

// All media URLs are relative, so the same directory works over file:// or on a subpath.
const groups = {
  trailer: [
    { id: 'trailer', image: 'key-art', video: true, title: ['Doll Fight', 'Doll Fight'] }
  ],
  tracking: [
    { id: 'setup', title: ['双摄像头布置', 'Dual-camera setup'],
      note: ['屏幕下方各有一台 Astra 对准一位玩家。两人能在镜头内前后走动，踢腿时相机仍能看到支撑脚。', 'Each Astra sits below the display and faces one player. The framing leaves room to step forward and back and keeps the supporting foot in view during a kick.'] },
    { id: 'body-1', title: ['人体骨架追踪', 'Body tracking'],
      note: ['深度图提供 19 个关节的三维位置。Unity 根据肩、肘和腕的位置，计算角色上臂与前臂的朝向。', 'Depth tracking locates 19 joints in 3D. Unity uses the shoulder, elbow and wrist to orient each upper arm and forearm.'] },
    { id: 'body-2', title: ['人体骨架追踪 · 双臂放下', 'Body tracking · Arms lowered'],
      note: ['手臂放下时，肩、肘、腕仍与身体骨架相连。', 'The shoulders, elbows and wrists remain linked as the player lowers both arms.'] },
    { id: 'hand-1', title: ['手部关键点识别', 'Hand landmarks'],
      note: ['MediaPipe 从彩色画面中定位每只手的 21 个关键点。系统以手腕为锚点，将指节运动映射到角色手指。', 'MediaPipe detects 21 landmarks per hand in the color image. The wrist anchors each hand so the avatar’s fingers follow individual joints.'] },
    { id: 'hand-2', title: ['手部关键点识别 · 右手', 'Hand landmarks · Right hand'],
      note: ['画面上的绿点标出了手腕、各个指节和指尖的位置。', 'Green markers indicate the wrist, finger joints and fingertips.'] }
  ],
  ultimate: [
    { id: 'ult-1', video: true, title: ['岚掌', 'Gale Palm'], fighter: ['暗黑·志武', 'Darkness Shibu'] },
    { id: 'ult-2', video: true, title: ['霜连', 'Frost Chain'], fighter: ['千驮谷志乃', 'Sendagaya Shino'] },
    { id: 'ult-3', video: true, title: ['震地投', 'Quake Throw'], fighter: ['嘉然', 'Jia Ran'] },
    { id: 'ult-4', video: true, title: ['落岳', 'Mountain Drop'], fighter: ['小乔', 'Xiao Qiao'] }
  ],
  move: [
    { id: 'guard', video: true, title: ['掌盾格挡', 'Palm Guard'],
      note: ['张开手掌迎向冰晶，转动手腕改变冰晶弹回的方向。', 'Open your palm toward the ice projectile. Turn your wrist to steer the rebound.'] },
    { id: 'prism', video: true, title: ['冰晶飞梭', 'Ice Prism'],
      note: ['一手过头，另一手放在身侧，保持 0.30 秒。持续保持时每秒最多发射一次。', 'Hold one hand overhead and the other at your side for 0.30 s. Keep the pose to fire up to once per second.'] },
    { id: 'blink', video: true, title: ['瞬移接近', 'Blink'],
      note: ['双腕过头、双肘高于肩膀，保持 0.40 秒。落点空出时可瞬移接近对手。', 'Hold both wrists overhead and elbows above your shoulders for 0.40 s. Move in if the destination is clear.'] },
    { id: 'combo', video: true, title: ['裂影连击', 'Shadow Combo'],
      note: ['双手置于腰侧，双肘朝外保持 0.22 秒。连击的第一击可以破防。', 'Hold both hands at your waist with elbows out for 0.22 s. The first hit can break a guard.'] }
  ],
  match: [
    { id: 'match-1', preview: 'videos/preview-match-1.mp4', video: true, title: ['暗黑·志武 vs 千驮谷志乃', 'Darkness Shibu vs Sendagaya Shino'] },
    { id: 'match-2', preview: 'videos/preview-match-2.mp4', video: true, title: ['嘉然 vs 小乔', 'Jia Ran vs Xiao Qiao'] }
  ],
  stage: [
    { id: 'underground', title: ['雾港夜擂', 'Night Quay'] },
    { id: 'saint-maurice', title: ['余烬钟楼', 'The Belfry'] },
    { id: 'cloud', title: ['风暴星台', 'Storm Dial'] },
    { id: 'dohyo', title: ['临水土俵', 'Harbor Dohyo'] },
    { id: 'orrery', title: ['星盘石厅', 'Stone Orrery'] }
  ],
  live: [
    { id: 'live-1', video: true, title: ['单手举起与远程攻击', 'Ranged attacks with one hand raised'] },
    { id: 'live-2', video: true, title: ['双人对战全景', 'Two players in the arena'] },
    { id: 'live-3', video: true, title: ['从游戏画面到真人动作', 'From the screen to the players'] },
    { id: 'live-4', video: true, title: ['连续出招与角色大招', 'Combos and ultimate moves'] }
  ],
  photo: [
    { id: 'ready', title: ['对战准备', 'Getting ready'] },
    { id: 'sensing', title: ['站姿校准', 'Pose calibration'] },
    { id: 'pose-1', title: ['抬腿与平衡', 'Balancing on one leg'] },
    { id: 'shield', title: ['张掌格挡', 'Blocking with an open hand'] },
    { id: 'pose-2', title: ['双人动作捕捉', 'Two-player motion capture'] }
  ]
};

groups.build=groups.stage.map(({id,title})=>({id:'build-'+id, image:id, title, video:true}));
groups.rebound=$$('.rebound a').map(link=>{
  const caption=link.querySelector('figcaption span');
  const time=link.querySelector('b').textContent;
  return {figure:link.getAttribute('href'), title:[caption.textContent,caption.dataset.en].map(name=>name+' · '+time)};
});
function poster(item) {
  if (item.figure) return item.figure;
  const id=item.image || item.id;
  if (groups.stage.includes(item) || groups.build.includes(item)) return 'images/arena-'+id+'.jpg';
  return 'images/'+id+'.webp'+(item.preview ? '?v=exchange' : '');
}
// Keep the team's versioned URLs so returning visitors reuse the same cache.
const localSite=location.protocol==='file:';
const preloadOrder=[...groups.trailer,...groups.ultimate,...groups.move,...groups.live,...groups.match];
const quality=$('#quality'),preloadToggle=$('#preload-toggle');
let downloads;
function defaultTier(item) {
  if (!preloadOrder.includes(item)) return 'original';
  if (item.id==='trailer') return localSite?'1080':'540-60';
  return localSite?'720':'540';
}
function url(item,tier=defaultTier(item)) {
  if (!item.video) return poster(item);
  const original=item.id==='trailer'?$('#trailer').getAttribute('href'):'videos/'+item.id+'.mp4';
  if (tier==='original') return original;
  return original.replace('videos/','videos/play/'+tier+'/')+(item.id==='trailer'?'':'?v=094f026');
}
function playbackURL(item,tier) {
  const src=url(item,tier);
  const file=downloads?.queue.find(f=>f.src===src);
  if (!file?.blob) return src;
  // One URL per cached file for this document, shared with hover previews.
  return file.objectURL ||= URL.createObjectURL(file.blob);
}
function downloadStatus() {
  if (!downloads) return;
  const {queue,paused}=downloads;
  const count=queue.filter(f=>f.blob).length;
  preloadToggle.hidden=count===queue.length;
  const retry=!paused && queue.every(f=>f.blob||f.failed);
  const action=local(retry?['重试预载','Retry preload']:paused?['继续预载','Resume preload']:['暂停预载','Pause preload']);
  const progress=count+' / '+queue.length;
  preloadToggle.textContent=(retry?'↻ ':paused?'▷ ':'Ⅱ ')+progress;
  preloadToggle.title=action+' · '+progress;
  preloadToggle.setAttribute('aria-label',preloadToggle.title);
  // A cache hit can replace an idle URL, never interrupt a playing trailer.
  if (!started && !raised && queue[0].blob && feature.dataset.tier===defaultTier(groups.trailer[0]) && !feature.src.startsWith('blob:')) {
    feature.src=playbackURL(groups.trailer[0],feature.dataset.tier);
  }
}
preloadToggle.addEventListener('click',()=>downloads?.toggle());
document.addEventListener('languagechange',downloadStatus);
function selectQuality(player,item,options) {
  quality.hidden=!preloadOrder.includes(item);
  if (quality.hidden) return;
  const levels=item.id==='trailer'?['360','540','540-60','720','1080','original']:['360','540','720','original'];
  quality.replaceChildren(...levels.map(t=>new Option(t==='original'?local(['原画','Original']):t==='540-60'?'540p60':t==='1080'?'1080p60':t+'p',t)));
  quality.value=player.dataset.tier;
  quality.addEventListener('change',()=>player.changeTier(quality.value),options);
}
const withFighter = item => local(item.title)+' - '+local(item.fighter);

// Thumbnails retain the source aspect ratio. Each film has its own
// fixed place on the page, so selecting one never displaces another.
function mediaCard(group,item,index) {
  const link = document.createElement('a');
  const title = local(item.title);
  const names = group === 'match' ? title.split(' vs ').join(' <em>vs</em> ') : title;
  link.className = 'card ' + group;
  link.href = url(item);
  link.dataset.group = group;
  if (group==='move') link.dataset.pose=item.id;
  link.dataset.index = index;
  link.draggable = false;
  link.setAttribute('aria-haspopup','dialog');
  const more=group==='tracking' && item.id.endsWith('-1');
  const label=item.fighter ? withFighter(item) : title;
  link.setAttribute('aria-label',more ? label+local(['，共 2 张',' · 2 images']) : label);
  link.innerHTML = '<span class="frame"><img loading="lazy" decoding="async" draggable="false" alt="" src="' + poster(item) + '"></span>' +
    '<span class="card-title">' +
    '<strong>'+names+'</strong>'+(item.fighter ? '<span class="fighter"> - '+local(item.fighter)+'</span>' : '') +
    (group==='tracking' ? icon(more ? 'pair' : 'zoom') : item.video && !item.fighter ? icon('out') : '')+'</span>' +
    (item.note ? '<span class="description">'+local(item.note)+'</span>' : '');
  return link;
}
function renderCards() {
  for (const [group,items] of Object.entries(groups)) {
    const grid=$('#'+group+'-grid');
    if (!grid || group==='stage') continue;
    const cards=items.flatMap((item,i)=>group==='tracking' && item.id.endsWith('-2') ? [] : [mediaCard(group,item,i)]);
    grid.replaceChildren(...cards);
  }
}

const viewer = $('#viewer');
const media = $('#media');
const sound = $('#sound');
const seek = $('#seek');
const expand = $('#expand-video');
let chromeTimeout;
let activeGroup, activeIndex;
function revealTools() {
  if (!viewer.open || closing) return;
  clearTimeout(chromeTimeout);
  viewer.classList.remove('immersed');
  if (!viewer.classList.contains('cinema')) return;
  chromeTimeout = setTimeout(() => {
    const film=current?.tagName==='VIDEO' ? current : null;
    if (film && !film.paused && !viewer.querySelector('button:focus-visible,input:focus-visible,select:focus-visible')) viewer.classList.add('immersed');
  }, 2200);
}
let movieEvents;
function bindCinema(player,options) {
  function updateSound() {
    sound.setAttribute('aria-pressed',String(!player.muted));
  }
  function pauseOrResume() {
    if (player.paused) player.play().catch(revealTools);
    else player.pause();
  }
  player.playsInline = true;
  player.muted = player===feature ? silenced : true;
  player.loop = player===feature || activeGroup === 'move' || activeGroup === 'ultimate';
  player.tabIndex = 0;
  player.addEventListener('click',pauseOrResume,options);
  function playbackChanged() {
    if (current!==player || closing) return;
    viewer.classList.toggle('paused',player.paused);
    revealTools();
  }
  viewer.classList.remove('paused');
  player.addEventListener('play',playbackChanged,options);
  player.addEventListener('pause',playbackChanged,options);
  player.addEventListener('timeupdate',()=>{
    if (current!==player || !player.duration) return;
    seek.value = 1000 * player.currentTime / player.duration;
    seek.style.setProperty('--played',seek.value/10+'%');
  },options);
  seek.value = 0;
  seek.style.setProperty('--played','0%');
  updateSound();
}
sound.addEventListener('click',()=>{
  const film=current?.tagName==='VIDEO' ? current : null;
  if (!film) return;
  film.muted = !film.muted;
  if (film===feature) {silenced=film.muted;voiceLabel();}
  sound.setAttribute('aria-pressed',String(!film.muted));
});
seek.addEventListener('input',()=>{
  const film=current?.tagName==='VIDEO' ? current : null;
  if (film?.duration) film.currentTime = film.duration * seek.value/1000;
});
expand.addEventListener('click',()=>{
  const film=current?.tagName==='VIDEO' ? current : null;
  if (document.fullscreenElement) document.exitFullscreen();
  else if (film?.requestFullscreen) film.requestFullscreen().catch(()=>{});
  else film?.webkitEnterFullscreen?.();
});
viewer.addEventListener('pointermove',revealTools);
viewer.addEventListener('pointerdown',revealTools);
viewer.addEventListener('keydown',event=>{
  revealTools();
  const film=current?.tagName==='VIDEO' ? current : null;
  if (!film || event.target.closest('input,button')) return;
  if (event.key === 'Home') {event.preventDefault(); film.currentTime=0;}
  if (event.code === 'Space' || event.key === 'Enter') {
    event.preventDefault();
    film.click();
  }
  if (event.key.toLowerCase() === 'm') sound.click();
});
// Expansion and return share the same bounds. Measure the transform
// and any panorama crop once per gesture.
const veil=viewer.querySelector('.veil');
const zoom=$('#diagram-zoom');
let current=null, origin=null, closing=false, revision=0, pendingImage=null;
function animate(el,frames,duration) {
  if (quiet.matches) return null;
  return el.animate(frames,{duration,easing:'cubic-bezier(.2,.72,.23,1)'});
}
function poseAt(box,target) {
  const x=box.left+box.width/2-target.left-target.width/2;
  const y=box.top+box.height/2-target.top-target.height/2;
  const scale=Math.min(box.width/target.width,box.height/target.height);
  return 'translate('+x+'px,'+y+'px) rotate('+(box.tilt||0)+'rad) scale('+scale+')';
}
function sourceBox() {
  const rect=origin?.getBoundingClientRect();
  if (!rect?.width || !rect.height || rect.bottom<=0 || rect.top>=innerHeight) return null;
  const print=origin.closest('.photo');
  if (print) {
    const tilt=el=>{
      const value=new DOMMatrixReadOnly(getComputedStyle(el).transform);
      return Math.atan2(value.b,value.a);
    };
    const w=origin.offsetWidth,h=origin.offsetHeight;
    return {left:rect.left+(rect.width-w)/2,top:rect.top+(rect.height-h)/2,
      width:w,height:h,tilt:tilt(print)+tilt(origin.parentElement)};
  }
  if (origin.closest('.stage,.tracking')) {
    // Reveal the cropped edges gradually as a scene or field photo expands.
    const view=origin.parentElement.getBoundingClientRect();
    const inset=[
      (view.top-rect.top)/rect.height, (rect.right-view.right)/rect.width,
      (rect.bottom-view.bottom)/rect.height, (view.left-rect.left)/rect.width
    ];
    rect.crop='inset('+inset.map(x=>Math.max(0,x*100)+'%').join(' ')+')';
  }
  return rect;
}
function stopStaleSlides() {
  for (const el of Array.from(media.children)) {
    el.getAnimations().forEach(a=>a.cancel());
    if (el!==current) release(el);
  }
}
function setZoom(on) {
  viewer.classList.toggle('zoomed',on);
  zoom.setAttribute('aria-pressed',String(on));
  zoom.setAttribute('aria-label',on ? local(['适应宽度','Fit to width']) : local(['放大图表','Zoom in']));
  if (!on) media.scrollTo(0,0);
}
zoom.addEventListener('click',()=>setZoom(!viewer.classList.contains('zoomed')));
function hideMedia() {
  if (closing || !viewer.open) return;
  closing=true;
  ++revision;
  clearTimeout(chromeTimeout);
  pendingImage=null;
  if (current!==feature) current?.pause?.();
  const start=current?.getBoundingClientRect();
  const end=sourceBox();
  const fit=viewer.classList.contains('zoomed');
  stopStaleSlides();
  viewer.classList.add('leaving');
  const opacity=getComputedStyle(veil).opacity;
  veil.getAnimations().forEach(a=>a.cancel());
  const fade=animate(veil,[{opacity},{opacity:0}],190);
  if (fade) fade.effect.updateTiming({fill:'forwards'});
  if (current && end && !fit && start.width && start.height) {
    const frame=current.getBoundingClientRect();
    const from={transform:poseAt(start,frame)},to={transform:poseAt(end,frame)};
    if (end.crop) {
      from.clipPath='inset(0%)';
      to.clipPath=end.crop;
    }
    animate(current,[from,to],190);
  } else if (current) animate(current,[{opacity:1},{opacity:0}],170);
  function finish() {
    if (!closing) return;
    viewer.close();
    if (activeGroup==='photo') deck.children[photoIndex].focus({preventScroll:true});
    // The user can advance to a different panorama inside the dialog.
    if (activeGroup==='stage' || activeGroup==='build') {
      const selector=activeGroup==='stage' ? '.stage' : '.construct';
      track.children[activeIndex].querySelector(selector).focus({preventScroll:true});
    }
    cleanViewer();
  }
  if (fade) fade.onfinish=finish;
  else finish();
}
function cleanViewer() {
  if (viewer.open) return;
  clearTimeout(chromeTimeout);
  movieEvents?.abort();
  if (raised) returnFeature();
  current=null;
  pendingImage=null;
  origin=null;
  closing=false;
  stopStaleSlides();
  veil.getAnimations().forEach(a=>a.cancel());
  viewer.className='';
}
function showMedia(group,index,link=null,dir=0) {
  if (closing) return;
  const token=++revision;
  const list=groups[group];
  activeGroup=group;
  activeIndex=(index+list.length)%list.length;
  const item=list[activeIndex];
  const title=local(item.title);
  const opening=!viewer.open;
  const scene=group==='stage' || group==='build';
  if (scene) chooseArena(activeIndex);
  if (group==='photo' && activeIndex!==photoIndex) positionPrints(activeIndex);
  const source=scene ? $('.stage.current') : link || $('main [data-group="'+group+'"][data-index="'+activeIndex+'"]');
  const thumb=source?.querySelector('img');
  const playingBox=group==='live' && previewTarget===link && preview?.closest('.rushes') && preview.classList.contains('ready')
    ? preview.getBoundingClientRect() : null;
  const trailer=group==='trailer';
  if (trailer) liftFeature();
  const carry=trailer || (previewTarget===link && !!preview);
  const player=trailer ? feature : carry ? takePreview() : item.video ? newFilm(item) : new Image();
  stopPreview();
  pendingImage=null;
  function present() {
    if (token!==revision || closing) return;
    pendingImage=null;
    const previous=current;
    const previousRect=previous?.getBoundingClientRect();
    const focusMovie=opening || document.activeElement===previous;
    stopStaleSlides();
    previous?.pause?.();
    current=player;
    const sourceRect=thumb?.getBoundingClientRect();
    if (opening || (sourceRect?.bottom>0 && sourceRect.top<innerHeight)) origin=thumb;
    const box=opening && (playingBox || sourceBox());
    setZoom(false);
    viewer.classList.toggle('cinema',!!item.video);
    viewer.classList.toggle('plate',group==='plates');
    viewer.classList.remove('immersed');
    zoom.hidden=group!=='plates';
    $('#soundbar').hidden=!item.video;
    $('.pager').hidden=list.length<=1;
    $('#viewer-title').textContent=item.fighter ? withFighter(item) : title;
    $('#viewer-caption').textContent=local(item.note);
    // Maintain the aspect of the loaded poster through the first video frame.
    const w=player.videoWidth || player.naturalWidth || thumb?.naturalWidth;
    const h=player.videoHeight || player.naturalHeight || thumb?.naturalHeight;
    const aspect=w && h ? w/h : (group==='live' && activeIndex===2 ? 9/16 : 1.6);
    media.style.setProperty('--frame-ratio',aspect);
    player.style.setProperty('--aspect',aspect);
    player.className='';
    player.removeAttribute('aria-hidden');
    movieEvents?.abort();
    if (item.video) {
      movieEvents=new AbortController();
      const options={signal:movieEvents.signal};
      // A match preview is a bounded sparring loop. Opening the card always
      // starts the full recording. Other films continue from the hovered frame.
      if (!carry || item.preview || player.readyState<2) player.poster=poster(item);
      if (carry && item.preview) player.src=playbackURL(item,defaultTier(item));
      else if (carry && (player.ended || group==='build')) player.currentTime=0;
      player.setAttribute('aria-label',title);
      player.addEventListener('loadedmetadata',()=>{
        if (player.videoHeight) player.style.setProperty('--aspect',player.videoWidth/player.videoHeight);
      },options);
      player.addEventListener('error',()=>{
        if (current!==player || !player.hasAttribute('src') || !player.error) return;
        viewer.classList.add('paused');
        const fallback=document.createElement('a');
        fallback.href=url(item,'original');
        fallback.textContent=local(['在浏览器中打开原视频','Open the video directly']);
        $('#viewer-caption').replaceChildren(fallback);
      },options);
      selectQuality(player,item,options);
      bindCinema(player,options);
    } else if (group==='plates') {
      player.addEventListener('click',()=>zoom.click());
    } else player.addEventListener('click',hideMedia);
    if (carry && media.moveBefore) media.moveBefore(player,null);
    else media.append(player);
    if (opening) {
      viewer.showModal();
      const frame=player.getBoundingClientRect();
      if (box && frame.width && frame.height) {
        const from={transform:poseAt(box,frame)},to={transform:'none'};
        if (box.crop) {
          from.clipPath=box.crop;
          to.clipPath='inset(0%)';
        }
        animate(player,[from,to],box.crop ? 410 : 270);
      }
      animate(veil,[{opacity:0},{opacity:1}],210);
    } else {
      const shift=dir*24;
      animate(player,[{opacity:0,transform:'translateX('+shift+'px)'},{opacity:1,transform:'none'}],175);
      if (previous) {
        // Caption wrapping and portrait/landscape changes can resize the stage.
        // Keep the outgoing frame at its previous size and position as it fades.
        previous.inert=true;
        const frame=previous.getBoundingClientRect();
        const from=frame.width && frame.height ? poseAt(previousRect,frame) : '';
        const old=animate(previous,[
          {opacity:1,transform:from || 'none'},
          {opacity:0,transform:'translateX('+(-shift)+'px) '+from}
        ],160);
        if (old) old.onfinish=()=>{if (previous.isConnected) release(previous);};
        else release(previous);
      }
    }
    if (item.video) {
      if (focusMovie) player.focus({preventScroll:true});
      const requested=player.src;
      player.play().catch(()=>{
        if (current===player && player.src===requested) {
          viewer.classList.add('paused');
          revealTools();
        }
      });
    }
    revealTools();
  }
  if (item.video) present();
  else {
    player.alt=title;
    player.src=url(item);
    // During navigation, leave the old image up until the new image is decoded.
    if (player.complete && player.naturalWidth) present();
    else {
      pendingImage=player;
      player.decode().then(present,()=>{
        if (token!==revision) return;
        pendingImage=null;
        if (opening) window.location.assign(url(item));
        else $('#viewer-caption').textContent=local(['图片加载失败','Could not load image']);
      });
    }
  }
}

$('main').addEventListener('click',event=>{
  const link=event.target.closest('a[data-group],button[data-group]');
  if (!link || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
  event.preventDefault();
  showMedia(link.dataset.group,Number(link.dataset.index || 0),link);
});
function turn(dir) {
  if (!closing && groups[activeGroup]?.length>1) showMedia(activeGroup,activeIndex+dir,null,dir);
}
$('#prev').addEventListener('click',()=>turn(-1));
$('#next').addEventListener('click',()=>turn(1));
viewer.addEventListener('keydown',event=>{
  if (event.target.matches('input,select') || event.altKey || event.ctrlKey || event.metaKey) return;
  if (event.key==='ArrowRight' || event.key==='ArrowLeft') {
    event.preventDefault();
    turn(event.key==='ArrowRight'?1:-1);
  }
});
viewer.addEventListener('cancel',event=>{event.preventDefault();hideMedia();});
viewer.addEventListener('close',cleanViewer);
viewer.querySelector('.close').addEventListener('click',hideMedia);
viewer.addEventListener('click',e=>{
  if (e.target===viewer || e.target===media || e.target===veil) hideMedia();
});
document.addEventListener('keydown',e=>{
  if (e.key==='Escape' && !viewer.open && pendingImage) {++revision;pendingImage=null;}
});

$('#credits-button').addEventListener('click', () => $('#credits').showModal());
$$('#credits a').forEach(a => { a.target = '_blank'; a.rel = 'noopener noreferrer'; });
$$('dialog:not(#viewer)').forEach(dialog => {
  dialog.querySelector('.close').addEventListener('click', () => dialog.close());
  dialog.addEventListener('click', event => {
    if (event.target !== dialog) return;
    const rect = dialog.getBoundingClientRect();
    if (event.clientX < rect.left || event.clientX > rect.right ||
        event.clientY < rect.top || event.clientY > rect.bottom) dialog.close();
  });
});

const quiet = matchMedia('(prefers-reduced-motion: reduce)');
const techTabs = $$('.tech-tabs a');
groups.plates=$$('.technical-figure').map((link,i)=>{
  link.dataset.group='plates';
  link.dataset.index=i;
  link.setAttribute('aria-haspopup','dialog');
  const label=techTabs[i].querySelector('span');
  return {figure:link.getAttribute('href'),title:[label.textContent,label.dataset.en]};
});

const times = $$('.times button');
const sequence=$('#sequence');
const samples=$$('.sample');
let stepClock,interacted=false;
function showSample(index) {
  // Keep both real samples in place; the sensor image, rendered pose and all
  // readings share a single transition, even when the user reverses it.
  for (const [i,frame] of samples.entries()) {
    frame.setAttribute('aria-hidden',String(i!==index));
    times[i].setAttribute('aria-pressed',String(i===index));
  }
  sequence.classList.toggle('advanced',index===1);
}
times.forEach((button,index)=>{
  const choose=()=>{interacted=true;clearTimeout(stepClock);showSample(index);};
  button.addEventListener('click',choose);
  button.addEventListener('keydown',e=>{
    if (e.key!=='ArrowLeft' && e.key!=='ArrowRight') return;
    e.preventDefault();
    times[1-index].focus();
    times[1-index].click();
  });
});
// Show the change once when both the control and the three samples are visible.
// A deliberate choice always wins, including an explicit return to the first frame.
new IntersectionObserver(([entry])=>{
  clearTimeout(stepClock);
  if (!entry.isIntersecting || entry.intersectionRatio < .82 || interacted || quiet.matches) return;
  stepClock=setTimeout(()=>{
    if (!interacted && !document.hidden && !quiet.matches) showSample(1);
  },2300);
},{threshold:.82}).observe(sequence);

const approach=$$('.tech-panel');
const tracePaths=[
  ['M161 164H174V86H204 M174 164V215H204 M244 86H270 M244 215H264',
   'M342 86H391 M345 215H391 M434 86H498V144 M434 215H498V184',
   'M542 163H554V98H578 M554 163V228H578'],
  ['M166 148V103H217 M166 148V215H265',
   'M256 103H419V183H379 M303 230H541V103H495',
   'M545 103H593 M661 119V150'],
  ['M160 104L194 115L228 119','M301 144H398V221H301','M623 121H684'],
  ['M271 94L286 146 M315 201L298 216','M503 94L519 146 M464 205L491 205','M621 94L637 146 M628 210L652 198 M644 172L685 148']
];
approach.forEach((panel,i)=>{
  const figure=panel.querySelector('.technical-figure');
  const img=figure.querySelector('img');
  const height=760*img.getAttribute('height')/img.getAttribute('width');
  figure.insertAdjacentHTML('beforeend',
    '<svg class="paths" aria-hidden="true" viewBox="0 0 760 '+height+'">'+
    tracePaths[i].map((d,k)=>{
      const path='d="'+d+'" pathLength="100" style="--delay:'+(k*.63)+'s"';
      return '<path '+path+'/><path class="head" '+path+'/>';
    }).join('')+'</svg>');
});
const viewWatch=new IntersectionObserver(entries=>{
  for (const entry of entries) {
    const min=entry.target.matches('.technical-figure') ? .36 : .14;
    entry.target.classList.toggle('in-view',entry.intersectionRatio>=min);
  }
},{threshold:[.14,.36]});
$$('.technical-figure,.recovery,.skill,.rebound,#match-grid,#tracking-grid,#live-grid,.publication').forEach(item=>viewWatch.observe(item));

const paper = $('#paper');
const paperImage = $('#page-image');
const pageSelect = $('#page-number');
const pageScroll = $('.page-scroll');
const zoomPage = $('#zoom-page');
const pageCount = 22;
let paperPage = 1;
for (let n = 1; n <= pageCount; n++) pageSelect.add(new Option(n, n));
function showPage(n) {
  if (n < 1 || n > pageCount) return;
  paperPage = n;
  pageSelect.value = String(n);
  $('#page-back').disabled = n === 1;
  $('#page-next').disabled = n === pageCount;
  $('#pdf-page').href = 'report/3DDollFight.pdf#page=' + n;
  $('#paper-status').textContent = local(['正在载入第 ' + n + ' 页…', 'Loading page ' + n + '…']);
  paperImage.hidden = true;
  paperImage.alt = local(['项目报告第 ' + n + ' 页', 'Project report, page ' + n]);
  paperImage.src = 'report/pages/p-' + number(n) + '.jpg';
  pageScroll.scrollTo(0, 0);
}
paperImage.addEventListener('load', () => {
  paperImage.hidden = false;
  $('#paper-status').textContent = '';
});
paperImage.addEventListener('error', () => {
  $('#paper-status').textContent = local(['预览加载失败，请点击上方 PDF 查看原文。', 'Preview unavailable. Open the PDF above.']);
});
function zoomPaper(active) {
  pageScroll.classList.toggle('zoomed', active);
  zoomPage.setAttribute('aria-pressed', String(active));
  zoomPage.setAttribute('aria-label', active ? local(['适应宽度', 'Fit to width']) : local(['放大页面', 'Zoom in']));
}
zoomPage.addEventListener('click', () => zoomPaper(!pageScroll.classList.contains('zoomed')));
pageSelect.addEventListener('change', () => showPage(Number(pageSelect.value)));
$('#page-back').addEventListener('click', () => showPage(paperPage - 1));
$('#page-next').addEventListener('click', () => showPage(paperPage + 1));
paper.addEventListener('keydown', event => {
  if (event.target === pageSelect || event.ctrlKey || event.metaKey || event.altKey || pageScroll.classList.contains('zoomed')) return;
  if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
    event.preventDefault();
    showPage(paperPage + (event.key === 'ArrowRight' ? 1 : -1));
  }
});
if (typeof paper.showModal === 'function') {
  $$('a[data-page]').forEach(link => {
    link.setAttribute('aria-haspopup', 'dialog');
    link.addEventListener('click', event => {
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
      event.preventDefault();
      paper.showModal();
      zoomPaper(false);
      showPage(Number(link.dataset.page));
    });
  });
}

const menu = $('.menu');
const nav = $('#nav');
const navLinks = $$('#nav a');
const sections = navLinks.map(a => $(a.hash));
const masthead = $('.masthead');
// The marker travels independently of the current chapter's page number.
const bookmark=$('.bookmark');
let aim=-1;
function pointIndex(i,opening=false) {
  if (i===aim && !opening) return;
  const from=aim;
  aim=i;
  navLinks.forEach((a,j)=>{
    a.classList.toggle('aimed',j===i);
    if (opening) a.style.setProperty('--start',Math.abs(i-j)*24+'ms');
  });
  bookmark.style.setProperty('--slot',i);
  if (quiet.matches || opening) return;
  const bird=bookmark.firstElementChild;
  bird.getAnimations().forEach(a=>a.cancel());
  const bend=i<from ? -17 : 19;
  bird.animate([
    {transform:'rotate(6deg)'},
    {transform:'translateX(-6px) rotate('+bend+'deg)',offset:.31},
    {transform:'rotate(6deg)'}
  ],{duration:410,easing:'ease-out'});
}
const pageIndex=()=>Math.max(0,navLinks.findIndex(a=>a.hasAttribute('aria-current')));
nav.hidden=false;
nav.inert=true;
navLinks.forEach((a,i)=>{
  a.addEventListener('pointerenter',e=>{if(e.pointerType==='mouse')pointIndex(i);});
  a.addEventListener('focus',()=>pointIndex(i));
});
$('.index-links').addEventListener('pointerleave',()=>{
  if (!nav.querySelector(':focus-visible')) pointIndex(pageIndex());
});
function setMenu(open) {
  menu.setAttribute('aria-expanded',String(open));
  if (open) {
    pointIndex(pageIndex(),true);
    stopPreview();
  }
  masthead.classList.toggle('open',open);
  nav.inert=!open;
  nav.classList.toggle('is-open',open);
  document.dispatchEvent(new Event('menuvisibility'));
}
menu.addEventListener('click',()=>setMenu(nav.inert));
document.addEventListener('click',e=>{
  if (!nav.inert && !e.target.closest('.menu,#language')) setMenu(false);
});
masthead.addEventListener('keydown',e=>{
  if (nav.inert || e.ctrlKey || e.metaKey || e.altKey) return;
  if (e.key==='Escape') {
    e.preventDefault();
    setMenu(false);
    menu.focus({preventScroll:true});
  } else if (['ArrowUp','ArrowDown','Home','End'].includes(e.key)) {
    e.preventDefault();
    const n=navLinks.length;
    const i=e.key==='Home'?0:e.key==='End'?n-1:aim+(e.key==='ArrowUp'?-1:1);
    navLinks[(i+n)%n].focus();
  }
});
document.addEventListener('focusin',e=>{
  if (!nav.inert && !masthead.contains(e.target)) setMenu(false);
});
let pending = false;

const spine = $('#spine');
const ticks = [];
const marks = [];
navLinks.forEach((item,i)=>{
  const a=document.createElement('a');
  a.href=item.hash;
  a.append(item.querySelector('span').cloneNode(true));
  a.draggable=false;
  spine.append(a);
  marks.push(ticks.length);
  ticks.push(a);
  if (i===navLinks.length-1) return;
  const steps=['#system','#skills'].includes(item.hash) ? 6 : 3;
  for (let k=0;k<steps;k++) {
    const dot=document.createElement('i');
    spine.append(dot);
    ticks.push(dot);
  }
});
let scrollPoint=0, lens=-1, railDrag;
function lightTicks() {
  ticks.forEach((tick,i)=>{
    const weight = Math.max(0,1-Math.abs(i-scrollPoint)/2.5);
    const hover = lens<0 ? 0 : Math.max(0,1-Math.abs(i-lens)/3.5);
    tick.style.setProperty('--mag',Math.max(weight,hover).toFixed(3));
  });
}

const clamp=x=>Math.max(0,Math.min(1,x));
let lastIndex=-1, lastPart=-1;
function progress() {
  const offsets=sections.map(s=>s.getBoundingClientRect().top);
  const i=Math.max(0,offsets.findLastIndex(y=>y<=2));
  const f=i+1<offsets.length ? clamp(-offsets[i]/(offsets[i+1]-offsets[i])) : 0;
  scrollPoint=marks[i]+f*((marks[i+1]||marks[i])-marks[i]);
  const index=Math.max(0,offsets.findLastIndex(y=>y<innerHeight*.36));
  if (index!==lastIndex) {
    navLinks.forEach((a,j)=>{
      for (const link of [a,ticks[marks[j]]]) {
        if (index===j) link.setAttribute('aria-current','location');
        else link.removeAttribute('aria-current');
      }
    });
    lastIndex=index;
  }
  const dark=n=>n===1 || n===5 || n===6;
  spine.classList.toggle('on-ink',dark(offsets.findLastIndex(y=>y<innerHeight*.5)));
  const top=offsets.findLastIndex(y=>y<masthead.offsetHeight*.8);
  const theme=top===0 ? 'cover' : dark(top)?'dark':'light';
  if (masthead.dataset.theme!==theme) masthead.dataset.theme=theme;
  const part=Math.max(0,approach.findLastIndex(section=>section.getBoundingClientRect().top<innerHeight*.43));
  if (part!==lastPart) {
    techTabs.forEach((el,j)=>j===part ? el.setAttribute('aria-current','step') : el.removeAttribute('aria-current'));
    approach.forEach((panel,j)=>panel.classList.toggle('current',j===part));
    lastPart=part;
  }
  if (scrollY<hero.offsetHeight+4) {
    hero.style.setProperty('--pass',quiet.matches?0:clamp(scrollY/hero.offsetHeight));
  }
  if (previewTarget) {
    const box=previewTarget.getBoundingClientRect();
    if (box.bottom<0 || box.top>innerHeight) stopPreview();
  }
  followTrailer();
  lightTicks();
}

function scrubChapter(e) {
  const rect=spine.getBoundingClientRect();
  lens=clamp((e.clientY-rect.top)/rect.height)*(ticks.length-1);
  lightTicks();
  if (!railDrag || (Math.abs(railDrag.y-e.clientY)<4 && !railDrag.moved)) return;
  railDrag.moved=true;
  spine.setPointerCapture(e.pointerId);
  const i=Math.min(sections.length-2,marks.findLastIndex(p=>p<=lens));
  const a=sections[i].getBoundingClientRect().top;
  const b=sections[i+1].getBoundingClientRect().top;
  window.scrollBy({top:a+(b-a)*(lens-marks[i])/(marks[i+1]-marks[i]),behavior:'instant'});
}
spine.addEventListener('pointerdown',e=>{railDrag={y:e.clientY};});
spine.addEventListener('pointermove',scrubChapter);
spine.addEventListener('pointerup',()=>{if (railDrag) setTimeout(()=>railDrag=null,0);});
spine.addEventListener('pointercancel',()=>railDrag=null);
spine.addEventListener('pointerleave',()=>{lens=-1;lightTicks();});
spine.addEventListener('click',e=>{
  if (railDrag?.moved) {e.preventDefault();return;}
  if (e.target.closest('a')) return;
  scrubChapter(e);
  const nearest=marks.reduce((a,b)=>Math.abs(lens-a)<Math.abs(lens-b)?a:b);
  ticks[nearest].click();
});

function updateSection() {
  pending = false;
  $('.to-top').hidden = scrollY < 620;
  progress();
}
function requestUpdate() {
  if (!pending) {
    pending = true;
    requestAnimationFrame(updateSection);
  }
}
window.addEventListener('scroll', requestUpdate, { passive: true });
// Mobile browser toolbars change height while scrolling. Only the width
// indicates that the open index needs to be dismissed.
let layoutWidth = innerWidth;
window.addEventListener('resize', () => {
  if (innerWidth !== layoutWidth) setMenu(false);
  layoutWidth = innerWidth;
  requestUpdate();
});
window.addEventListener('load', requestUpdate);
const initialTitle = document.title;
const language = $('#language');
// Emphasize only the quantity or test at the heart of each plate.
function emphasizeEvidence() {
  const terms=english ? ['19 body joints','3,360','forearm','33.3','1.19 m','1.58 m','24.7%'] :
    ['19 个身体关节','21 个关键点','3,360 个参数','三维向量','33.3 毫秒','1.19 米','1.58 米','24.7%'];
  for (const copy of document.querySelectorAll('.tech-text p,.sequence-head .lead,.recovery p:not(.qualifier)')) {
    const value=copy.textContent;
    const marks=terms.map(word=>[value.indexOf(word),word]).filter(([pos])=>pos>=0).sort((a,b)=>a[0]-b[0]);
    if (!marks.length) continue;
    let end=0;
    copy.replaceChildren();
    for (const [pos,word] of marks) {
      const bold=document.createElement('strong');
      bold.textContent=word;
      copy.append(value.slice(end,pos),bold);
      end=pos+word.length;
    }
    copy.append(value.slice(end));
  }
}
const bilingual = $$('[data-en]').map(el => [el, el.textContent]);
const labels = $$('[data-label]').map(el => [el, el.getAttribute('aria-label')]);
function setLanguage(useEnglish) {
  english = useEnglish;
  document.documentElement.lang = english ? 'en' : 'zh-CN';
  document.title = english ? '3DDollFight | A Two-Player Fighting Game Driven by 3D Motion Tracking' : initialTitle;
  bilingual.forEach(([el, zh]) => { el.textContent = english ? el.dataset.en : zh; });
  labels.forEach(([el, zh]) => { el.setAttribute('aria-label', english ? el.dataset.label : zh); });
  language.querySelector('span').textContent = english ? '中文' : 'EN';
  language.setAttribute('aria-label', english ? '切换为中文' : 'Switch to English');
  stopPreview();
  renderCards();
  preparePrints();
  labelArenas();
  emphasizeEvidence();
  if (!english) {
    // Keep units and short technical terms intact when balancing the columns.
    for (const note of document.querySelectorAll('.tracking .description,.field-notes dd')) {
      const parts=note.textContent.split(/(19 个关节|21 个关键点|3 秒内|镜头内|前后走动|起始站姿|当前骨盆|同侧肩膀|运动路程|净位移|举高手臂|被击中)/);
      note.replaceChildren(...parts.map((part,i)=>{
        if (i%2===0) return part;
        const unit=document.createElement('span');
        unit.textContent=part;
        return unit;
      }));
    }
    // Keep the two clauses of each question intact on narrow columns.
    for (const title of document.querySelectorAll('.tech-text h3,.recovery h3')) {
      const parts=title.textContent.split(/(?<=同时|，|手腕)(?=追踪|角色|出拳|游戏|被遮住)/);
      title.replaceChildren(...parts.map(part=>{
        const line=document.createElement('span');
        line.textContent=part;
        return line;
      }));
    }
  }
  document.dispatchEvent(new Event('languagechange'));
  requestUpdate();
}
language.addEventListener('click', () => {
  const current = sections.slice().reverse().find(s => s.getBoundingClientRect().top <= 100 && s.getBoundingClientRect().bottom > 100);

  const top = current?.getBoundingClientRect().top;
  setLanguage(!english);
  if (current) window.scrollBy({ top: current.getBoundingClientRect().top - top, behavior: 'instant' });
});

// One preview decoder. Claim the element before dialog focus takes the pointer
// away, so the first large frame is the frame the visitor was watching.
let previewTarget=null, preview=null, timer;
function release(player) {
  if (!player) return;
  if (player.tagName==='VIDEO') {
    player.pause();
    player.removeAttribute('src');
    player.load();
  }
  player.remove();
}
function takePreview() {
  clearTimeout(timer);
  const current=preview;
  previewTarget?.classList.remove('rolling');
  previewTarget=null;
  preview=null;
  return current;
}
function stopPreview() {
  const film=takePreview();
  if (film?.closest('.rushes') && film.classList.contains('ready') && !quiet.matches) {
    film.pause();
    film.classList.remove('ready');
    setTimeout(()=>release(film),220);
  } else release(film);
}
function filmAt(el) {
  const link=el?.closest?.('a[data-group],button[data-group]');
  return link && groups[link.dataset.group][Number(link.dataset.index)]?.video ? link : null;
}
function newFilm(item,previewSrc) {
  const film=document.createElement('video');
  film.playsInline=true;
  film.muted=item.id!=='trailer';
  if (!film.muted) film.volume=0;
  film.dataset.tier=defaultTier(item);
  film.src=previewSrc || playbackURL(item,film.dataset.tier);
  if (!preloadOrder.includes(item)) return film;

  // Native playback starts immediately on a cache miss. Preserve the playhead
  // and audio state through a quality change, including a bandwidth fallback.
  let timeout, resumeAt=0;
  const failed=new Set();
  const clear=()=>clearTimeout(timeout);
  film.changeTier=(tier,retry=false)=>{
    clear();
    if (!retry) failed.clear();
    const playing=!film.paused || (retry && (current===film || preview===film));
    if (film.currentTime>0 && !film.ended) resumeAt=film.currentTime;
    film.dataset.tier=tier;
    if (current===film) {
      quality.value=tier;
      $('#viewer-caption').textContent=local(item.note);
    }
    film.src=playbackURL(item,tier);
    if (film===feature && !raised) {
      if (exposure || entryTimer) playFeature();
    } else if (playing) film.play().catch(()=>{if (current===film) revealTools();});
  };
  film.addEventListener('loadedmetadata',()=>{
    if (resumeAt>0) film.currentTime=Math.min(resumeAt,film.duration);
    resumeAt=0;
  });
  film.addEventListener('waiting',()=>{
    clear();
    if (localSite || film.paused || film.seeking || film.src.startsWith('blob:') ||
        film.dataset.tier!==defaultTier(item) || film.getAttribute('src')===item.preview) return;
    timeout=setTimeout(()=>{
      if (!film.paused && !film.seeking && film.readyState<3 && !failed.has('360')) film.changeTier('360',true);
    },film.currentTime>0?1400:5500);
  });
  for (const event of ['pause','ended','seeking','canplay','playing','emptied']) film.addEventListener(event,clear);
  film.addEventListener('error',e=>{
    clear();
    if (!film.hasAttribute('src') || film.getAttribute('src')===item.preview) return;
    failed.add(film.dataset.tier);
    const next=['360','540','720','original'].find(t=>!failed.has(t));
    if (next) {
      e.stopImmediatePropagation();
      film.changeTier(next,true);
    }
  });
  return film;
}
function beginPreview(link) {
  if (link.id==='trailer' || previewTarget===link || closing || quiet.matches || navigator.connection?.saveData || $('dialog[open]')) return;
  stopPreview();
  const {group,index}=link.dataset;
  const item=groups[group][Number(index)];
  previewTarget=link;
  timer=setTimeout(()=>{
    if (!link.offsetWidth || document.hidden || $('dialog[open]') || masthead.classList.contains('open')) return stopPreview();
    const large=group==='live' && matchMedia('(min-width:821px) and (aspect-ratio > 9/10)').matches;
    const parent=group==='build' ? link.closest('.arena').querySelector('.frame')
      : large ? $('.rushes') : link.querySelector('.frame');
    const film=preview=newFilm(item,item.preview);
    film.className=large && +index===2 ? 'preview vertical' : 'preview';
    film.setAttribute('aria-hidden','true');
    film.loop=group!=='build';
    parent.append(film);
    film.addEventListener('playing',()=>{
      if (preview!==film) return;
      film.classList.add('ready');
      link.classList.add('rolling');
    },{once:true});
    // A missing original can already have handed off to the web copy when
    // the first play promise rejects. Only retire the source we started.
    const requested=film.src;
    film.play().catch(()=>{
      if (preview===film && film.src===requested && !film.error) stopPreview();
    });
  },90);
}
document.addEventListener('visibilitychange',()=>{
  if (!document.hidden) return;
  stopPreview();
  media.querySelector('video')?.pause();
});
document.addEventListener('keydown',e=>{if (e.key==='Escape') stopPreview();});
quiet.addEventListener('change',stopPreview);
const main=$('main');
// A focused move can scroll across a stationary mouse when tabbing.
$('#gesture').addEventListener('pointermove',e=>{
  const move=e.target.closest('.move');
  if (move && e.pointerType==='mouse' && move!==previewTarget) beginPreview(move);
});
main.addEventListener('pointerover',e=>{
  const link=filmAt(e.target);
  if (link?.matches('.move') && $('#gesture .move:focus-visible')) return;
  if (link && e.pointerType==='mouse' && !link.contains(e.relatedTarget)) beginPreview(link);
});
main.addEventListener('focusin',e=>{
  const link=filmAt(e.target);
  if (link && e.target.matches(':focus-visible')) beginPreview(link);
});
for(const event of ['pointerout','focusout']) main.addEventListener(event,e=>{
  if (previewTarget?.contains(e.target) && !previewTarget.contains(e.relatedTarget)) stopPreview();
});


// One stack of actual prints. The exposed right edges stay in order even
// when one of the two portrait originals is at the front.
const deck=$('#photo-grid');
const album=$('.album');
const photoCount=groups.photo.length;
const printAt=i=>(i+photoCount)%photoCount;
let photoIndex=0,grab=null;
function printPose(card,rank) {
  const portrait=card.classList.contains('vertical');
  const firstTall=deck.children[photoIndex].classList.contains('vertical');
  const edge=(firstTall?[4,18,25,32,39]:[17,23.4,30,36.3,42.6])[rank];
  const x=edge-(portrait?19.5:30.5);
  const y=[1.35,-.9,-1.8,-1.3,.65][rank];
  const angle=[-4.5,.65,5.7,10.8,15.9][rank];
  return 'translate3d('+x+'cqw,'+y+'cqw,0) rotate('+angle+'deg)';
}
function positionPrints(next,side=0,reverse=false) {
  const old=photoIndex;
  photoIndex=printAt(next);
  const cards=Array.from(deck.children);
  const moving=side && !quiet.matches;
  const start=moving?cards.map(el=>getComputedStyle(el).transform):[];
  const transfer=reverse?photoIndex:old;
  const refocus=deck.contains(document.activeElement);
  cards.forEach((card,i)=>{
    card.getAnimations().forEach(a=>a.cancel());
    const rank=printAt(i-photoIndex);
    const to=printPose(card,rank);
    card.classList.toggle('foremost',!rank);
    card.style.zIndex=photoCount-rank;
    card.style.transform=to;
    card.tabIndex=rank?-1:0;
    if (!moving) return;
    if (i===transfer) {
      // Change the stacking order only once the two paper edges have cleared.
      const extent=card.classList.contains('vertical')?68:79;
      const out='translate3d('+side*extent+'cqw,-4.5cqw,0) rotate('+side*13+'deg) scale(.91)';
      const low=String(reverse?1:photoCount-rank),high=String(photoCount+1);
      card.animate([
        {transform:start[i],zIndex:reverse?low:high,easing:'cubic-bezier(.22,.56,.25,1)'},
        {transform:out,zIndex:reverse?low:high,offset:.43},
        {transform:out,zIndex:reverse?high:low,offset:.435,easing:'cubic-bezier(.45,0,.18,1)'},
        {transform:to,zIndex:reverse?high:low}
      ],{duration:620});
    } else {
      card.animate([{transform:start[i]},{transform:to}],{duration:460,easing:'cubic-bezier(.24,.74,.2,1)'});
    }
  });
  const caption=$('.print-title');
  $('.print-count').innerHTML='<b>'+number(photoIndex+1)+'</b> / '+number(photoCount);
  caption.textContent=local(groups.photo[photoIndex].title);
  caption.getAnimations().forEach(a=>a.cancel());
  if (moving) caption.animate([{opacity:0,transform:'translateY(5px)'},{opacity:1,transform:'none'}],
    {duration:285,delay:90,fill:'backwards',easing:'ease-out'});
  if (refocus) cards[photoIndex].focus({preventScroll:true});
}
function preparePrints() {
  grab=null;
  deck.classList.remove('held');
  for (const card of deck.children) {
    card.classList.toggle('vertical',[1,3].includes(+card.dataset.index));
    card.querySelector('.card-title').remove();
    card.setAttribute('aria-describedby','print-tip');
  }
  positionPrints(photoIndex);
}
// Deal once when the album is in view. Any drag or page turn can take
// over immediately from the current matrix, including during this opening.
if (!quiet.matches) deck.classList.add('gathered');
function unfold() {
  deck.classList.remove('gathered');
  deal.disconnect();
}
const deal=new IntersectionObserver(([entry])=>{
  if (entry.intersectionRatio<.42) return;
  unfold();
  if (quiet.matches || grab || deck.contains(document.activeElement) || viewer.open) return;
  for (const [i,card] of Array.from(deck.children).entries()) {
    const rank=printAt(i-photoIndex);
    if (card.getAnimations().length) continue;
    card.animate([
      {transform:'translate3d(-9cqw,2cqw,0) rotate(-3deg)'},
      {transform:printPose(card,rank)}
    ],{duration:510+rank*46,easing:'cubic-bezier(.18,.74,.18,1)'});
  }
},{threshold:.42});
deal.observe(deck);
album.addEventListener('pointerdown',unfold,{once:true});
album.addEventListener('focusin',unfold,{once:true});
function turnPrint(step) {
  if (grab) cancelGrab();
  positionPrints(photoIndex+step,-1,step<0);
}
$('#photo-prev').addEventListener('click',()=>turnPrint(-1));
$('#photo-next').addEventListener('click',()=>turnPrint(1));
album.addEventListener('keydown',e=>{
  if (e.altKey || e.ctrlKey || e.metaKey || !['ArrowLeft','ArrowRight'].includes(e.key)) return;
  e.preventDefault();
  turnPrint(e.key==='ArrowLeft'?-1:1);
});
function cancelGrab() {
  if (!grab) return;
  const {card,id,held}=grab;
  grab=null;
  if (card.hasPointerCapture(id)) card.releasePointerCapture(id);
  deck.classList.remove('held');
  if (!held) return;
  const before=card.style.transform;
  card.style.transform=printPose(card,0);
  animate(card,[{transform:before},{transform:card.style.transform}],250);
}
deck.addEventListener('pointerdown',e=>{
  const card=e.target.closest('.foremost');
  if (!card || !e.isPrimary || e.button!==0) return;
  grab={card,id:e.pointerId,x:e.clientX,y:e.clientY,width:deck.offsetWidth,held:false};
  card.setPointerCapture(e.pointerId);
});
deck.addEventListener('pointermove',e=>{
  if (grab?.id!==e.pointerId) return;
  const {card,width}=grab;
  const x=e.clientX-grab.x,y=e.clientY-grab.y;
  if (!grab.held) {
    if (Math.abs(x)<6 || Math.abs(y)>Math.abs(x)) return;
    grab.held=true;
    grab.start=getComputedStyle(card).transform;
    card.getAnimations().forEach(a=>a.cancel());
    deck.classList.add('held');
  }
  const offset=Math.min(width*.91,Math.max(-width*.91,x));
  const lift=Math.max(-width*.13,Math.min(width*.13,y))*.65;
  const angle=quiet.matches?0:offset/width*13;
  card.style.transform='translate3d('+offset+'px,'+lift+'px,0) rotate('+angle+'deg) '+grab.start;
});
deck.addEventListener('pointerup',e=>{
  if (grab?.id!==e.pointerId) return;
  const x=e.clientX-grab.x;
  if (!grab.held) {grab=null;return;}
  // The click associated with this pointer release is not a request to zoom.
  const consume=event=>{event.preventDefault();event.stopPropagation();};
  deck.addEventListener('click',consume,{once:true,capture:true});
  setTimeout(()=>deck.removeEventListener('click',consume,true),0);
  if (Math.abs(x)<Math.max(24,grab.width*.092)) return cancelGrab();
  grab=null;
  deck.classList.remove('held');
  positionPrints(photoIndex+1,Math.sign(x));
});
for (const type of ['pointercancel','lostpointercapture']) {
  deck.addEventListener(type,e=>{if (grab?.id===e.pointerId) cancelGrab();});
}
deck.addEventListener('click',e=>{
  const card=e.target.closest('.photo');
  if (!card || card.classList.contains('foremost') || e.ctrlKey || e.metaKey || e.shiftKey) return;
  e.preventDefault();
  e.stopPropagation();
  positionPrints(+card.dataset.index,1,true);
});

// The five images share a horizon. Change the aperture, never the image scale.
const gallery=$('#arenas');
const track=$('#stage-grid');
const stacked=matchMedia('(max-width:820px) and (min-height:521px), (max-width:820px) and (orientation:portrait), (max-aspect-ratio:9/10)');
const touchOnly=matchMedia('(hover:none)');
const arenas=groups.stage.length;
let arena=0, drag=null, eatClick=false, keyed=false;
let expanded=stacked.matches || touchOnly.matches;
function chooseArena(index,open=true) {
  arena=(index+arenas)%arenas;
  expanded=open;
  if (previewTarget?.matches('.construct') && (!open || Number(previewTarget.dataset.index)!==arena)) stopPreview();
  for (const [i,panel] of Array.from(track.children).entries()) {
    const selected=open && i===arena;
    panel.classList.toggle('current',selected);
    const stage=panel.querySelector('.stage');
    stage.classList.toggle('current',selected);
    const build=panel.querySelector('.construct');
    build.tabIndex=selected ? 0 : -1;
    build.setAttribute('aria-hidden',String(!selected));
  }
}
function labelArenas() {
  track.replaceChildren(...groups.stage.map((item,i)=>{
    const panel=document.createElement('div');
    panel.className='arena';
    panel.dataset.scene=item.id;
    const link=mediaCard('stage',item,i);
    const caption=link.querySelector('.card-title');
    caption.className='stage-name';
    const alt=document.createElement('small');
    alt.lang=english ? 'zh-CN' : 'en';
    alt.textContent=item.title[english?0:1];
    caption.append(alt);
    link.insertAdjacentHTML('beforeend',icon('zoom'));
    link.setAttribute('aria-label',local(['查看全景','View panorama'])+' · '+local(item.title));
    const build=document.createElement('button');
    build.type='button';
    build.className='construct';
    build.dataset.group='build';
    build.dataset.index=i;
    const label=local(['场景构建','Assembly sequence']);
    build.setAttribute('aria-label',label+' · '+local(item.title));
    build.setAttribute('aria-haspopup','dialog');
    build.append(label);
    build.insertAdjacentHTML('beforeend',icon('out'));
    panel.append(link,build);
    panel.addEventListener('focusin',e=>{
      if (!e.target.matches(':focus-visible') || viewer.open || closing) return;
      keyed=true;
      chooseArena(i);
    });
    return panel;
  }));
  chooseArena(arena,expanded);
}
function resetWall() {
  keyed=false;
  chooseArena(arena,stacked.matches || touchOnly.matches);
}
stacked.addEventListener('change',resetWall);
touchOnly.addEventListener('change',resetWall);
gallery.addEventListener('pointerleave',e=>{
  if (e.pointerType==='mouse' && !drag && !keyed && !viewer.open && !stacked.matches) chooseArena(arena,false);
});
gallery.addEventListener('focusout',e=>{
  if (keyed && !viewer.open && !gallery.contains(e.relatedTarget)) resetWall();
});
$('#arena-prev').addEventListener('click',()=>chooseArena(arena-1));
$('#arena-next').addEventListener('click',()=>chooseArena(arena+1));
gallery.addEventListener('keydown',e=>{
  if (!['ArrowLeft','ArrowRight','Home','End'].includes(e.key) || e.altKey || e.ctrlKey || e.metaKey) return;
  e.preventDefault();
  keyed=true;
  const dest=e.key==='Home'?0:e.key==='End'?arenas-1:arena+(e.key==='ArrowLeft'?-1:1);
  chooseArena(dest);
  if (track.contains(e.target)) {
    const target=e.target.matches('.construct')?'.construct':'.stage';
    track.children[arena].querySelector(target).focus({preventScroll:true});
  }
});

// Preserve native page scrolling. Horizontal swipes choose a neighbour;
// tapping a closed panel opens it first, tapping the open view shows the still.
track.addEventListener('pointerdown',e=>{
  if (e.button || !e.isPrimary || e.target.closest('.construct')) return;
  keyed=false;
  eatClick=false;
  drag={id:e.pointerId,x:e.clientX,y:e.clientY,dx:0,index:arena};
});
track.addEventListener('pointermove',e=>{
  // Sliding boundaries and releasing pointer capture both synthesize enters.
  // Only real mouse travel can override a swipe or keyboard selection.
  if (e.pointerType==='mouse' && !drag && !viewer.open && !stacked.matches) {
    const panel=e.target.closest('.arena');
    if (panel && (keyed || !panel.classList.contains('current'))) {
      keyed=false;
      chooseArena(Number(panel.querySelector('.stage').dataset.index));
    }
  }
  if (!drag || e.pointerId!==drag.id || !e.buttons) return;
  drag.dx=e.clientX-drag.x;
  if (!track.hasPointerCapture(e.pointerId) && Math.abs(drag.dx)>9 && Math.abs(drag.dx)>Math.abs(e.clientY-drag.y)) {
    track.setPointerCapture(e.pointerId);
    track.classList.add('dragging');
  }
  if (track.classList.contains('dragging')) {
    const next=(drag.index+arenas-(Math.abs(drag.dx)>26 ? Math.sign(drag.dx) : 0))%arenas;
    if (next!==arena || !expanded) chooseArena(next);
  }
});
function endDrag(e) {
  if (!drag || e.pointerId!==drag.id) return;
  eatClick=track.classList.contains('dragging');
  if (eatClick) setTimeout(()=>eatClick=false,160);
  track.classList.remove('dragging');
  drag=null;
}
window.addEventListener('pointerup',endDrag);
window.addEventListener('pointercancel',endDrag);
track.addEventListener('click',e=>{
  const link=e.target.closest('.stage');
  if (!eatClick && (!link || link.classList.contains('current') || e.ctrlKey || e.metaKey || e.shiftKey)) return;
  e.preventDefault();
  e.stopPropagation();
  if (!eatClick) chooseArena(Number(link.dataset.index));
});
// The same decoder follows the trailer between the page and the viewer.
// Exposure controls the target level. Actual volume eases to it on a clock,
// so reversing a scroll reverses the fade without starting a second one.
const screen=$('#trailer .frame');
const voice=$('#trailer-sound');
const feature=newFilm(groups.trailer[0]);
feature.preload='none';
feature.className='preview';
feature.setAttribute('aria-hidden','true');
feature.loop=true;
screen.append(feature);
let raised=false,blocked=false,silenced=false,exposure=0,started=false,playId=0;
let volume=0,mixFrame=0,lastMix=0,entryTimer=0;
const peak=.85;
function voiceLabel() {
  const on=!silenced && !blocked;
  voice.setAttribute('aria-pressed',String(on));
  voice.setAttribute('aria-label',on?local(['静音','Mute trailer']):local(['开启声音','Enable sound']));
  voice.classList.toggle('blocked',blocked);
}
function level(value) {
  volume=value;
  feature.volume=value;
}
function finishEntry() {
  clearTimeout(entryTimer);
  entryTimer=0;
}
function flushFeature() {
  finishEntry();
  ++playId;
  started=false;
  // A later visit may follow a click elsewhere on the page.
  blocked=false;
  cancelAnimationFrame(mixFrame);
  mixFrame=0;
  level(0);
  feature.pause();
  feature.muted=silenced;
  voiceLabel();
}
function mixFeature(time) {
  mixFrame=0;
  if (raised) return;
  const target=feature.muted ? 0 : peak*exposure;
  const dt=Math.min(70,Math.max(1,time-lastMix));
  lastMix=time;
  const remaining=Math.exp(-dt/(target>volume ? 155 : 68));
  level(Math.abs(volume-target)<.003 ? target : target+(volume-target)*remaining);
  if (volume!==target) mixFrame=requestAnimationFrame(mixFeature);
  else if (!exposure) flushFeature();
}
function fadeFeature() {
  if (mixFrame || raised || entryTimer || (exposure && feature.readyState<2)) return;
  lastMix=performance.now();
  mixFrame=requestAnimationFrame(mixFeature);
}
function playFeature() {
  const id=++playId;
  started=true;
  const silent=silenced || blocked;
  // A real scroll starts at nonzero volume so a denied request is observable.
  if (!silent && !entryTimer && volume<.003) level(.003);
  feature.muted=silent;
  voiceLabel();
  // A wheel gesture alone does not always authorize audible playback.
  feature.play().then(()=>{
    if (id===playId && !raised) fadeFeature();
  }).catch(err=>{
    if (id!==playId || raised) return;
    if (!silent && err.name==='NotAllowedError') {
      blocked=true;
      playFeature();
    } else if (err.name!=='AbortError') {
      started=false;
    }
  });
}
function followTrailer() {
  if (raised) return;
  if (document.hidden) {
    exposure=0;
    if (started) flushFeature();
    return;
  }
  const frame=screen.getBoundingClientRect();
  const top=masthead.offsetHeight;
  const shown=Math.min(innerHeight,frame.bottom)-Math.max(top,frame.top);
  const ratio=shown/Math.max(1,Math.min(frame.height,innerHeight-top));
  const next=masthead.classList.contains('open') || $('dialog[open]') ? 0 : clamp((ratio-.015)/.86);
  if (next===exposure && (started || !next)) return;
  exposure=next;
  if (exposure && entryTimer) finishEntry();
  if (exposure && !started) playFeature();
  if (started) fadeFeature();
}
function setVoice(on) {
  silenced=!on;
  blocked=false;
  if (exposure) playFeature();
  voiceLabel();
}
function liftFeature() {
  finishEntry();
  raised=true;
  ++playId;
  cancelAnimationFrame(mixFrame);
  mixFrame=0;
  blocked=false;
  level(peak);
}
function returnFeature() {
  feature.removeAttribute('tabindex');
  feature.removeAttribute('aria-label');
  feature.setAttribute('aria-hidden','true');
  feature.className='preview ready';
  if (screen.moveBefore) screen.moveBefore(feature,null);
  else screen.append(feature);
  raised=false;
  exposure=0;
  started=false;
  voiceLabel();
  followTrailer();
  if (!exposure) flushFeature();
}
feature.addEventListener('playing',()=>{
  if (!raised) {
    feature.classList.add('ready');
    fadeFeature();
  }
});
voice.addEventListener('click',()=>setVoice(silenced || blocked));
// Start inside the actual navigation gesture. Waiting for scroll/RAF loses
// the click context on some browsers. Keep gain at zero until the film enters.
document.addEventListener('click',e=>{
  if (raised || !e.isTrusted || e.defaultPrevented || e.ctrlKey || e.altKey || e.shiftKey || e.metaKey) return;
  if (e.target.closest('a[href="#motion"]')) {
    if (silenced || (started && !blocked)) return;
    if (!exposure) {
      finishEntry();
      entryTimer=setTimeout(()=>{
        if (!exposure && !raised) flushFeature();
      },1800);
    }
    blocked=false;
    playFeature();
  } else if (blocked && exposure && !e.target.closest('#trailer,#trailer-sound,.menu')) {
    setVoice(true);
  }
});
// A swipe is only a playback gesture on some touch browsers. If refused,
// the video continues inline with its one-tap sound control.
document.addEventListener('touchend',e=>{
  if (blocked && exposure && !raised && e.isTrusted && !e.target.closest('a,button,dialog')) setVoice(true);
},{passive:true});
document.addEventListener('keydown',e=>{
  if (raised || !exposure || e.ctrlKey || e.altKey || e.metaKey || e.repeat) return;
  if (e.key.toLowerCase()==='m') setVoice(silenced || blocked);
  else if (blocked && e.isTrusted && !e.target.closest('#trailer,#trailer-sound,.menu')) setVoice(true);
});
document.addEventListener('menuvisibility',followTrailer);
document.addEventListener('languagechange',voiceLabel);
document.addEventListener('visibilitychange',followTrailer);
const dialogWatch=new MutationObserver(followTrailer);
for (const dialog of $$('dialog')) dialogWatch.observe(dialog,{attributes:true,attributeFilter:['open']});
window.addEventListener('pagehide',()=>{if(!raised) flushFeature();});
window.addEventListener('pageshow',followTrailer);

// Only the first downward wheel gesture belongs to the cover. Let the same
// gesture settle at the abstract, without snapping any other chapter.
const hero=$('#overview');
const intro=$('#motion');
let turning=false, latestWheel=0, wheelTimer, maxTurn;
function releaseCover() {
  clearTimeout(wheelTimer);
  clearTimeout(maxTurn);
  turning=false;
}
function waitForRest() {
  if (!turning) return;
  if (performance.now()-latestWheel>145 && Math.abs(intro.getBoundingClientRect().top)<2) releaseCover();
  else wheelTimer=setTimeout(waitForRest,50);
}
window.addEventListener('wheel',e=>{
  if (e.ctrlKey || e.metaKey || e.shiftKey || e.deltaY===0 || Math.abs(e.deltaX)>Math.abs(e.deltaY) ||
      e.target.closest('dialog,#nav') || masthead.classList.contains('open') || $('dialog[open]')) return;
  if (e.deltaY<0) {releaseCover();return;}
  if (!turning && (scrollY>1 || hero.offsetHeight>innerHeight+2)) return;
  if (e.cancelable) e.preventDefault();
  latestWheel=performance.now();
  if (turning) return;
  stopPreview();
  turning=true;
  const top=intro.getBoundingClientRect().top+scrollY;
  window.scrollTo({top,behavior:quiet.matches?'instant':'smooth'});
  wheelTimer=setTimeout(waitForRest,160);
  maxTurn=setTimeout(releaseCover,1650);
},{passive:false});
for(const name of ['pointerdown','touchstart','keydown','resize']) window.addEventListener(name,releaseCover,{passive:true});

function follow(el,draw) {
  let nextX=0,nextY=0,x=0,y=0,job;
  function tick() {
    x+=(nextX-x)*.14;
    y+=(nextY-y)*.14;
    draw(x,y);
    job = Math.abs(x-nextX)+Math.abs(y-nextY)>.001 ? requestAnimationFrame(tick) : 0;
  }
  function aim(a,b) {
    nextX=a;nextY=b;
    if (!job) job=requestAnimationFrame(tick);
  }
  el.addEventListener('pointermove',e=>{
    if (quiet.matches || e.pointerType!=='mouse') return;
    const box=el.getBoundingClientRect();
    aim((e.clientX-box.left)*2/box.width-1,(e.clientY-box.top)*2/box.height-1);
  });
  el.addEventListener('pointerleave',()=>aim(0,0));
  quiet.addEventListener('change',()=>aim(0,0));
}

follow(hero,(x,y)=>{
  hero.style.setProperty('--mx',x.toFixed(3));
  hero.style.setProperty('--my',y.toFixed(3));
});
follow($('.cover'),(x,y)=>{
  $('.cover').style.setProperty('--tilt',x*12+'deg');
  $('.cover').style.setProperty('--pitch',y*-7+'deg');
});
document.fonts.ready.then(requestUpdate);
setLanguage(new URLSearchParams(location.search).get('lang')==='en');

if (!localSite && typeof VideoCache!=='undefined' && typeof fetch==='function') {
  downloads=new VideoCache(preloadOrder.map(item=>url(item)),downloadStatus);
  downloadStatus();
}
