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
    { id: 'trailer', image: 'key-art', time: '00:50', title: ['Doll Fight 游戏宣传片', 'Doll Fight — Official Trailer'] }
  ],
  tracking: [
    { id: 'setup', title: ['双摄像头布置', 'Dual-camera setup'],
      note: ['每位玩家面对一台 Astra，相距约 1.8–2.5 米。两路数据独立传输，角色各自跟随对应的玩家。', 'Each player stands 1.8–2.5 m from their own Astra. Separate data streams keep the two fighters aligned with their players.'] },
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
    { id: 'ult-1', time: '00:08', title: ['岚掌', 'Gale Palm'], fighter: ['暗黑·志武', 'Darkness Shibu'] },
    { id: 'ult-2', time: '00:10', title: ['霜连', 'Frost Chain'], fighter: ['千驮谷志乃', 'Sendagaya Shino'] },
    { id: 'ult-3', time: '00:11', title: ['震地投', 'Quake Throw'], fighter: ['嘉然', 'Jia Ran'] },
    { id: 'ult-4', time: '00:09', title: ['落岳', 'Mountain Drop'], fighter: ['小乔', 'Xiao Qiao'] }
  ],
  move: [
    { id: 'guard', time: '00:03', title: ['掌盾格挡', 'Palm Guard'],
      note: ['张掌护在身前，让盾面迎向飞来的冰晶。', 'Raise an open palm and face the shield toward the incoming crystal.'] },
    { id: 'prism', time: '00:03', title: ['冰晶飞梭', 'Ice Prism'],
      note: ['一手举过头顶，另一手自然下垂，持续发射冰晶。', 'Raise one hand overhead and keep the other at your side to fire crystals.'] },
    { id: 'blink', time: '00:01', title: ['瞬移接近', 'Blink'],
      note: ['双手分开举过头顶，保持 0.4 秒，瞬移至对手身前。', 'Hold both hands apart above your head for 0.4 seconds to teleport forward.'] },
    { id: 'combo', time: '00:02', title: ['裂影连击', 'Shadow Combo'],
      note: ['双手放在腰侧，双肘向外撑，近身打出连续攻击。', 'Set your hands on your hips and flare your elbows to start a close-range combo.'] }
  ],
  match: [
    { id: 'match-1', time: '02:59', title: ['暗黑·志武 vs 千驮谷志乃', 'Darkness Shibu vs Sendagaya Shino'] },
    { id: 'match-2', time: '02:20', title: ['嘉然 vs 小乔', 'Jia Ran vs Xiao Qiao'] }
  ],
  stage: [
    { id: 'underground', title: ['雾港夜擂', 'Night Quay'] },
    { id: 'saint-maurice', title: ['余烬钟楼', 'The Belfry'] },
    { id: 'cloud', title: ['风暴星台', 'Storm Dial'] },
    { id: 'dohyo', title: ['临水土俵', 'Harbor Dohyo'] },
    { id: 'orrery', title: ['星盘石厅', 'Stone Orrery'] }
  ],
  live: [
    { id: 'live-1', time: '00:19', title: ['单手举起与远程攻击', 'Ranged attacks with one hand raised'] },
    { id: 'live-2', time: '00:10', title: ['双人对战全景', 'Two players in the arena'] },
    { id: 'live-3', time: '00:11', title: ['从游戏画面到真人动作', 'From the screen to the players'] },
    { id: 'live-4', time: '00:46', title: ['连续出招与角色大招', 'Combos and ultimate moves'] }
  ],
  photo: [
    { id: 'ready', title: ['对战准备', 'Getting ready'] },
    { id: 'sensing', title: ['站姿校准', 'Pose calibration'] },
    { id: 'pose-1', title: ['抬腿与平衡', 'Balancing on one leg'] },
    { id: 'shield', title: ['张掌格挡', 'Blocking with an open hand'] },
    { id: 'pose-2', title: ['双人动作捕捉', 'Two-player motion capture'] }
  ]
};

const poster = item => 'images/' + (item.image || item.id) + '.webp';
const url = item => {
  if (item.id === 'trailer') return $('#trailer').getAttribute('href');
  return item.time ? 'videos/' + item.id + '.mp4' : poster(item);
};
const tag = index => (english ? 'Ultimate ' : '大招 ') + number(index + 1);
function mediaCard(group, item, index) {
  const title = local(item.title);
  const label = item.fighter ? [tag(index), title, local(item.fighter)].join(' · ') : title;
  const names = group === 'match' ? title.split(' vs ').join(' <em>VS</em> ') : title;
  const extra = group === 'tracking' && item.id.endsWith('-1');
  const link = document.createElement('a');
  link.className = 'card ' + group;
  link.href = url(item);
  link.dataset.group = group;
  link.dataset.index = index;
  link.setAttribute('aria-haspopup', 'dialog');
  link.setAttribute('aria-label', (item.time ? local(['播放', 'Play ']) : local(['查看', 'View '])) + label + (item.time ? ', ' + item.time : ''));
  link.innerHTML =
    '<span class="frame"><img src="' + poster(item) + '" loading="lazy" decoding="async" alt="">' +
    (item.time ? '<span class="play">' + icon('play') + '</span><span class="duration">' + item.time + '</span>'
      : '<span class="enlarge">' + icon('zoom') + '</span>') +
    (extra ? '<span class="count">' + local(['2 张', '2 views']) + '</span>' : '') +
    '</span>' +
    '<span class="card-title">' + (item.fighter ? '<span class="tag">' + tag(index) + '</span>' : '') +
    '<strong>' + names + '</strong>' + (item.fighter ? '<span class="fighter">' + local(item.fighter) + '</span>' : '') + '</span>' +
    (item.note ? '<span class="description">' + local(item.note) + '</span>' : '');
  return link;
}
function renderCards() {
  for (const [group, items] of Object.entries(groups)) {
    const grid = $('#' + group + '-grid');
    if (!grid) continue;
    const cards = items.flatMap((item, i) =>
      group === 'tracking' && item.id.endsWith('-2') ? [] : [mediaCard(group, item, i)]);
    grid.replaceChildren(...cards);
  }
}
const viewer = $('#viewer');
const media = $('#media');
let activeGroup, activeIndex;
function unload() {
  const video = media.querySelector('video');
  if (video) {
    video.pause();
    video.removeAttribute('src');
    video.load();
  }
  media.replaceChildren();
}
function showMedia(group, index) {
  unload();
  const list = groups[group];
  activeGroup = group;
  activeIndex = (index + list.length) % list.length;
  const item = list[activeIndex];
  const title = local(item.title);
  const isVideo = Boolean(item.time);
  const player = document.createElement(isVideo ? 'video' : 'img');
  $('#position').textContent = list.length > 1 ? number(activeIndex + 1) + ' / ' + number(list.length) : 'DOLL FIGHT';
  $('.pager').hidden = list.length <= 1;
  $('#viewer-title').textContent = item.fighter ? tag(activeIndex) + ' · ' + title + '  /  ' + local(item.fighter) : title;
  $('#viewer-caption').textContent = local(item.note);
  if (isVideo) {
    player.controls = true;
    player.playsInline = true;
    player.loop = group === 'move';
    player.poster = poster(item);
    player.setAttribute('aria-label', title);
    player.addEventListener('error', () => {
      if (!player.hasAttribute('src')) return;
      const fallback = document.createElement('a');
      fallback.href = url(item);
      fallback.textContent = local(['在浏览器中打开原视频', 'Open the video directly']);
      $('#viewer-caption').replaceChildren(fallback);
    });
  } else {
    player.alt = title;
  }
  player.src = url(item);
  media.append(player);
  if (!viewer.open) viewer.showModal();
  if (isVideo) player.play().catch(() => { /* Native controls remain available. */ });
}

$('#trailer').dataset.group = 'trailer';
$('#trailer').setAttribute('aria-haspopup', 'dialog');
$('main').addEventListener('click', event => {
  const link = event.target.closest('a[data-group]');
  if (!link || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
  event.preventDefault();
  showMedia(link.dataset.group, Number(link.dataset.index || 0));
});
$('#prev').addEventListener('click', () => showMedia(activeGroup, activeIndex - 1));
$('#next').addEventListener('click', () => showMedia(activeGroup, activeIndex + 1));
viewer.addEventListener('keydown', event => {
  if (event.target.tagName === 'VIDEO' || groups[activeGroup].length < 2 || event.altKey || event.ctrlKey || event.metaKey) return;
  if (event.key === 'ArrowRight' || event.key === 'ArrowLeft') {
    event.preventDefault();
    showMedia(activeGroup, activeIndex + (event.key === 'ArrowRight' ? 1 : -1));
  }
});
viewer.addEventListener('close', unload);
$('#credits-button').addEventListener('click', () => $('#credits').showModal());
$$('#credits a').forEach(a => { a.target = '_blank'; a.rel = 'noopener noreferrer'; });
$$('dialog').forEach(dialog => {
  dialog.querySelector('.close').addEventListener('click', () => dialog.close());
  dialog.addEventListener('click', event => {
    if (event.target !== dialog) return;
    const rect = dialog.getBoundingClientRect();
    if (event.clientX < rect.left || event.clientX > rect.right ||
        event.clientY < rect.top || event.clientY > rect.bottom) dialog.close();
  });
});

const menu = $('.menu');
const nav = $('#nav');
const navLinks = $$('#nav a');
const sections = navLinks.map(a => $(a.hash));
function setMenu(open) {
  menu.setAttribute('aria-expanded', String(open));
  menu.querySelector('use').setAttribute('href', open ? '#i-close' : '#i-menu');
  nav.classList.toggle('is-open', open);
}
menu.addEventListener('click', () => setMenu(!nav.classList.contains('is-open')));
document.addEventListener('click', e => {
  if (nav.classList.contains('is-open') && !menu.contains(e.target)) setMenu(false);
});
document.addEventListener('keydown', e => {
  if (e.key === 'Escape' && nav.classList.contains('is-open')) {
    setMenu(false);
    menu.focus();
  }
});
document.addEventListener('focusin', e => {
  if (nav.classList.contains('is-open') && !e.target.closest('.masthead')) setMenu(false);
});
let pending = false;
function updateSection() {
  pending = false;
  let index = 0;
  const line = Math.min(innerHeight * .32, 230);
  sections.forEach((section, i) => {
    if (section.getBoundingClientRect().top <= line) index = i;
  });
  if (innerHeight + scrollY >= document.documentElement.scrollHeight - 3) index = sections.length - 1;
  navLinks.forEach((a, i) => {
    if (i === index) a.setAttribute('aria-current', 'location');
    else a.removeAttribute('aria-current');
  });
  $('.to-top').hidden = scrollY < 620;
}
function requestUpdate() {
  if (!pending) {
    pending = true;
    requestAnimationFrame(updateSection);
  }
}
window.addEventListener('scroll', requestUpdate, { passive: true });
window.addEventListener('resize', () => { setMenu(false); requestUpdate(); });
window.addEventListener('load', requestUpdate);
const initialTitle = document.title;
const language = $('#language');
const bilingual = $$('[data-en]').map(el => [el, el.textContent]);
const labels = $$('[data-label]').map(el => [el, el.getAttribute('aria-label')]);
function setLanguage(useEnglish) {
  english = useEnglish;
  document.documentElement.lang = english ? 'en' : 'zh-CN';
  document.title = english ? 'DOLL FIGHT | A Two-Player Motion-Controlled Fighting Game' : initialTitle;
  bilingual.forEach(([el, zh]) => { el.textContent = english ? el.dataset.en : zh; });
  labels.forEach(([el, zh]) => { el.setAttribute('aria-label', english ? el.dataset.label : zh); });
  language.querySelector('span').textContent = english ? '中文' : 'EN';
  language.setAttribute('aria-label', english ? '切换为中文' : 'Switch to English');
  renderCards();
  requestUpdate();
}
language.addEventListener('click', () => {
  const current = sections.find(s => s.getBoundingClientRect().top <= 100 && s.getBoundingClientRect().bottom > 100);
  const top = current?.getBoundingClientRect().top;
  setLanguage(!english);
  if (current) window.scrollBy({ top: current.getBoundingClientRect().top - top, behavior: 'instant' });
});
setLanguage(new URLSearchParams(location.search).get('lang') === 'en');
