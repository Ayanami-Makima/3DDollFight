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
    { id: 'ult-1', time: '00:08', title: ['岚掌', 'Gale Palm'], fighter: ['暗黑·志武', 'Darkness Shibu'] },
    { id: 'ult-2', time: '00:10', title: ['霜连', 'Frost Chain'], fighter: ['千驮谷志乃', 'Sendagaya Shino'] },
    { id: 'ult-3', time: '00:11', title: ['震地投', 'Quake Throw'], fighter: ['嘉然', 'Jia Ran'] },
    { id: 'ult-4', time: '00:09', title: ['落岳', 'Mountain Drop'], fighter: ['小乔', 'Xiao Qiao'] }
  ],
  move: [
    { id: 'guard', time: '00:03', title: ['掌盾格挡', 'Palm Guard'],
      note: ['张开手掌迎向冰晶，转动手腕改变冰晶弹回的方向。', 'Open your palm toward the ice projectile. Turn your wrist to steer the rebound.'] },
    { id: 'prism', time: '00:03', title: ['冰晶飞梭', 'Ice Prism'],
      note: ['一手过头，另一手放在身侧，保持 0.30 秒。持续保持时每秒最多发射一次。', 'Hold one hand overhead and the other at your side for 0.30 s. Keep the pose to fire up to once per second.'] },
    { id: 'blink', time: '00:01', title: ['瞬移接近', 'Blink'],
      note: ['双腕过头、双肘高于肩膀，保持 0.40 秒。落点空出时可瞬移接近对手。', 'Hold both wrists overhead and elbows above your shoulders for 0.40 s. Move in if the destination is clear.'] },
    { id: 'combo', time: '00:02', title: ['裂影连击', 'Shadow Combo'],
      note: ['双手置于腰侧，双肘朝外保持 0.22 秒。连击的第一击可以破防。', 'Hold both hands at your waist with elbows out for 0.22 s. The first hit can break a guard.'] }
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
const url = (item, tier = '720') => {
  if (!item.time) return poster(item);
  const original = item.id === 'trailer' ? $('#trailer').dataset.original : 'videos/' + item.id + '.mp4';
  return tier === 'original' ? original : original.replace('videos/', 'videos/play/' + tier + '/');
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
const settings = $('.video-settings');
const quality = $('#quality');
const state = $('#play-state');
let stopPlayback;
let slowUntil = 0;

// Estimate the route to this site using images already fetched by the page.
// No speed-test download or video prefetch is needed.
function initialTier() {
  const net = navigator.connection;
  if (net?.saveData || /2g/.test(net?.effectiveType) || performance.now() < slowUntil) return '360';
  let mbps = net?.downlink || (net?.effectiveType === '3g' ? 1.5 : Infinity);
  const samples = performance.getEntriesByType('resource').filter(entry =>
    entry.transferSize > 128000 && entry.responseEnd > entry.responseStart &&
    performance.now() - entry.responseEnd < 90000 && entry.name.includes('/images/'));
  const image = samples.sort((a, b) => b.encodedBodySize - a.encodedBodySize)[0];
  if (image) mbps = Math.min(mbps, image.encodedBodySize * .008 / (image.responseEnd - image.responseStart));
  return mbps < 1.4 ? '360' : mbps < 2.9 ? '540' : '720';
}

function startPlayback(video, item) {
  const controller = new AbortController();
  const options = { signal: controller.signal };
  const auto = new Option('', 'auto');
  const choices = [auto, new Option('360p · ' + local(['流畅', 'Low']), '360'),
    new Option('540p · ' + local(['标清', 'SD']), '540'), new Option('720p · ' + local(['高清', 'HD']), '720')];
  if (item.id === 'trailer') choices.push(new Option('1080p · 60 fps', '1080'));
  choices.push(new Option(local(['原画', 'Original']), 'original'));
  quality.replaceChildren(...choices);
  quality.value = 'auto';
  settings.hidden = false;
  video.preload = 'auto';
  let tier, resumeAt = 0, rate = 1, delay, fallback, lastWait = -Infinity;
  let hasPlayed = false;
  const failed = new Set();
  function labelAuto() {
    auto.text = local(['自动', 'Auto']) + (quality.value === 'auto' ? ' · ' + tier + 'p' : '');
  }
  function clearWait() {
    clearTimeout(delay);
    clearTimeout(fallback);
    state.textContent = '';
  }
  function load(next, play) {
    clearWait();
    if (video.readyState >= 1) {
      resumeAt = video.ended ? 0 : video.currentTime;
      rate = video.playbackRate;
    }
    tier = next;
    hasPlayed = false;
    lastWait = -Infinity;
    labelAuto();
    $('#viewer-caption').textContent = local(item.note);
    video.src = url(item, tier);
    video.load();
    if (play) video.play().catch(() => { /* Leave native controls available. */ });
  }
  function reduceQuality() {
    if (quality.value !== 'auto' || video.paused || video.ended || video.seeking ||
        video.readyState >= 3 || tier === '360' || failed.has('360')) return;
    slowUntil = performance.now() + 90000;
    load('360', true);
  }
  function waiting() {
    if (video.paused || video.seeking) return;
    clearWait();
    delay = setTimeout(() => { state.textContent = local(['缓冲中…', 'Buffering…']); }, 600);
    // Allow time for a cold connection. Once playing, react to prolonged or repeated stalls.
    const early = video.currentTime - resumeAt < 1.5;
    const repeated = performance.now() - lastWait < 10000;
    if (hasPlayed) lastWait = performance.now();
    const grace = early || repeated ? 300 : 1100;
    fallback = setTimeout(reduceQuality, hasPlayed ? grace : 5000);
  }
  quality.addEventListener('change', () => {
    const next = quality.value === 'auto' ? initialTier() : quality.value;
    failed.clear();
    if (next !== tier || video.error) load(next, !video.paused || Boolean(video.error));
    else labelAuto();
  }, options);
  video.addEventListener('loadedmetadata', () => {
    video.playbackRate = rate;
    if (resumeAt > 0) video.currentTime = Math.min(resumeAt, video.duration);
  }, options);
  video.addEventListener('waiting', waiting, options);
  video.addEventListener('playing', () => { hasPlayed = true; clearWait(); }, options);
  for (const event of ['pause', 'ended', 'seeking', 'canplay']) video.addEventListener(event, clearWait, options);
  video.addEventListener('error', () => {
    clearWait();
    failed.add(tier);
    const next = ['360', '540', '720'].find(t => !failed.has(t));
    if (next) {
      quality.value = 'auto';
      load(next, true);
      return;
    }
    const link = document.createElement('a');
    link.href = url(item, 'original');
    link.textContent = local(['打开原视频', 'Open original video']);
    $('#viewer-caption').replaceChildren(link);
  }, options);
  stopPlayback = () => { controller.abort(); clearWait(); };
  load(initialTier(), true);
}

let activeGroup, activeIndex;
function unload() {
  stopPlayback?.();
  stopPlayback = null;
  settings.hidden = true;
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
  } else {
    player.alt = title;
    player.src = url(item);
  }
  media.append(player);
  if (!viewer.open) viewer.showModal();
  if (isVideo) startPlayback(player, item);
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
  if (event.target.matches('video, select') || groups[activeGroup].length < 2 || event.altKey || event.ctrlKey || event.metaKey) return;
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

// Figures from the report remain readable as ordinary sections when JS is off.
const techTabs = $$('.tech-tabs [role="tab"]');
function selectMethod(active) {
  techTabs.forEach(tab => {
    const selected = tab === active;
    tab.tabIndex = selected ? 0 : -1;
    tab.setAttribute('aria-selected', String(selected));
    document.getElementById(tab.getAttribute('aria-controls')).hidden = !selected;
  });
  requestUpdate();
}
techTabs.forEach((tab, i) => {
  tab.addEventListener('click', () => selectMethod(tab));
  tab.addEventListener('keydown', e => {
    const count = techTabs.length;
    const keys = { ArrowRight: (i + 1) % count, ArrowLeft: (i + count - 1) % count, Home: 0, End: count - 1 };
    if (!Object.hasOwn(keys, e.key) || e.metaKey || e.ctrlKey || e.altKey) return;
    e.preventDefault();
    const active = techTabs[keys[e.key]];
    selectMethod(active);
    active.focus();
  });
});

const diagram = $('#diagram');
const diagramImage = $('.diagram-scroll img');
const zoom = $('#diagram-zoom');
function sizeDiagram(large) {
  diagram.classList.toggle('zoomed', large);
  zoom.setAttribute('aria-pressed', String(large));
  zoom.setAttribute('aria-label', large ? local(['适应宽度', 'Fit to width']) : local(['放大图表', 'Zoom in']));
  $('.diagram-scroll').scrollTo(0, 0);
}
zoom.addEventListener('click', () => sizeDiagram(!diagram.classList.contains('zoomed')));
diagramImage.addEventListener('click', () => zoom.click());
if (typeof diagram.showModal === 'function') {
  $$('.technical-figure').forEach((figure, i) => {
    figure.setAttribute('aria-haspopup', 'dialog');
    figure.addEventListener('click', e => {
      if (e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
      e.preventDefault();
      const panel = figure.closest('.tech-panel');
      $('#diagram-title').textContent = techTabs[i].querySelector('span').textContent;
      diagramImage.alt = panel.querySelector('h3').textContent;
      diagramImage.src = figure.href;
      diagram.showModal();
      sizeDiagram(window.matchMedia('(max-width: 700px)').matches);
    });
  });
}

// The two samples are observations from Figure 3-3, not interpolated motion.
const times = $$('.times button');
times.forEach(choice => choice.addEventListener('click', () => {
  for (const button of times) {
    const active = button === choice;
    button.setAttribute('aria-pressed', String(active));
    document.getElementById(button.getAttribute('aria-controls')).hidden = !active;
  }
}));

// Load just the selected page. The same links open the original PDF without JS.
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
  document.title = english ? '3DDollFight | A Two-Player Fighting Game Driven by 3D Motion Tracking' : initialTitle;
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
$('.tech-tabs').hidden = false;
selectMethod(techTabs[0]);
setLanguage(new URLSearchParams(location.search).get('lang') === 'en');
