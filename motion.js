// The canvas renders at CSS size and sleeps offscreen, in background tabs
// and behind a media or paper reader. No framework or network dependencies.
(() => {
  'use strict';
  const quiet = matchMedia('(prefers-reduced-motion: reduce)');
  const pick = s => document.querySelector(s);
  const tau = 2 * Math.PI;
  const mix = (a,b,t) => a + (b-a)*t;
  function surface(canvas, draw) {
    const ctx = canvas.getContext('2d');
    let showing = false, job = 0, then = 0, width, height;
    function wake() {
      if (!job && showing && width && height && !document.hidden && !pick('dialog[open], .masthead.open')) job = requestAnimationFrame(frame);
    }
    function frame(now) {
      job = 0;
      if (!showing || document.hidden || pick('dialog[open], .masthead.open')) { then = 0; return; }
      const dt = then ? Math.min(.06,(now-then)/1000) : 0;
      then = now;
      ctx.clearRect(0,0,width,height);
      if (draw(ctx, width, height, dt)) wake();
      else then = 0;
    }
    new ResizeObserver(() => {
      width = canvas.clientWidth;
      height = canvas.clientHeight;
      const ratio = Math.min(2,devicePixelRatio);
      canvas.width = Math.round(width*ratio);
      canvas.height = Math.round(height*ratio);
      ctx.setTransform(ratio,0,0,ratio,0,0);
      wake();
    }).observe(canvas);
    new IntersectionObserver(([entry]) => {
      showing = entry.isIntersecting;
      then = 0;
      wake();
    }).observe(canvas);
    document.addEventListener('visibilitychange', wake);
    document.addEventListener('close', wake, true);
    document.addEventListener('menuvisibility',wake);
    quiet.addEventListener('change', wake);
    return wake;
  }

  // Instructional sketches. Angles are in the frontal plane, measured
  // from the outward horizontal, not estimates from either player's recording.
  const poses = {
    ready: [[66,84],[66,84]],
    ultimate: [[42,-71],[42,-71]],
    redirect: [[73,65],[36,-53]],
    guard: [[62,37],[50,-102]],
    prism: [[70,81],[-62,-117]],
    blink: [[-55,-113],[-55,-113]],
    combo: [[47,132],[47,132]]
  };
  // A local hand frame, seen in a three-quarter projection. The same normal
  // orients the 21 hand landmarks and determines the reflected direction.
  function reflect(c,t,x,y) {
    const smooth=k=>{k=Math.max(0,Math.min(k,1));return k*k*(3-2*k);};
    // Hold the impact orientation until the crystal has cleared the hand.
    const turn=smooth((t-.07)/.36)-smooth((t-.865)/.135);
    const pitch=mix(.075,-.165,turn),yaw=mix(1.08,.50,turn);
    const u=Math.cos(pitch),v=Math.sin(pitch),a=Math.cos(yaw),b=Math.sin(yaw);
    const normal=[u*a,v*a,b];
    const [nx,ny]=normal;
    // For incoming velocity (-1,0,0), r = v - 2(v·n)n.
    const outgoing=Math.atan2(2*nx*ny,2*nx*nx-1);
    const raw=(s,h,z=0)=>[x+s*u*b+h*v+z*nx,y+s*v*b-h*u+z*ny];
    const center=raw(0,22);
    const beam=(angle,len)=>[center[0]+Math.cos(angle)*len,center[1]+Math.sin(angle)*len];
    const line=(p,q,color,weight=1)=>{
      c.beginPath();c.moveTo(...p);c.lineTo(...q);
      c.strokeStyle=color;c.lineWidth=weight;c.stroke();
    };
    const pink='#c62863',blue='#007f94',red='#c84225';
    const hit=smooth((t-.39)/.095)*(1-smooth((t-.5)/.1));
    c.save();
    c.lineCap='round';
    c.lineJoin='round';
    // Only the active path is solid. The dashed paths meet at the palm.
    c.setLineDash([4,5]);
    line(center,beam(0,164),pink+'78',1.25);
    if (t>.29 && t<.86) line(center,beam(outgoing,165),blue+'8c',1.25);
    c.setLineDash([]);
    if (t>.28 && t<.85) {
      const end=beam(pitch,78);
      line(center,end,'#203e53a6',1.5);
      for (const k of [-1,1]) {
        line(end,[end[0]-7*u+k*3*v,end[1]-7*v-k*3*u],'#203e53a6',1.3);
      }
    }
    // Wrist, thumb, then the four knuckle-to-tip chains.
    const digits=[
      [[-12,9,2],[-24,16,5],[-31,26,8],[-35,35,10]],
      [[-17,35],[-21,53,1],[-23,67,3],[-24,77,7]],
      [[-5,39],[-5,60,1],[-5,75,3],[-4,86,6]],
      [[7,36],[11,56,1],[14,69,4],[15,79,7]],
      [[17,31],[23,45,2],[27,55,6],[28,61,10]]
    ].map(f=>f.map(p=>raw(...p)));
    c.beginPath();c.moveTo(x,y);
    for (const finger of digits) c.lineTo(...finger[0]);
    c.closePath();
    c.fillStyle=hit>.1?'#ffb0889b':'#e96c443b';c.fill();
    c.strokeStyle=red;c.lineWidth=1.2;c.stroke();
    const dot=(p,r)=>{
      c.beginPath();c.arc(...p,r,0,tau);c.fillStyle=red;c.fill();
      c.strokeStyle='#f2f0eb';c.lineWidth=.9;c.stroke();
    };
    for (const f of digits) {
      line([x,y],f[0],red+'be',1.45);
      for(let k=1;k<f.length;k++){
        line(f[k-1],f[k],red+'27',7.5-k);
        line(f[k-1],f[k],red,1.65);
      }
      f.forEach((p,i)=>dot(p,i===0?3.3:2.45));
    }
    dot([x,y],4.5);
    const inbound=t<.46, angle=inbound?0:outgoing;
    const distance=inbound?Math.max(0,1-t/.43):Math.max(0,(t-.52)/.34);
    const color=inbound?pink:blue;
    c.globalAlpha=smooth(t/.07)*(1-smooth((t-.825)/.04));
    c.translate(...beam(angle,Math.min(1,distance)*164));
    c.rotate(inbound?Math.PI:angle);
    const tail=c.createLinearGradient(-44,0,0,0);
    tail.addColorStop(0,color+'00');tail.addColorStop(1,color+'aa');
    line([-44,0],[0,0],tail,3);
    if(hit>0){
      for(let k=0;k<8;k++){
        const a=k*tau/8+.18;
        line([Math.cos(a)*11,Math.sin(a)*11],[Math.cos(a)*(11+hit*15),Math.sin(a)*(11+hit*15)],blue+'97',1.5);
      }
    }
    const gem=new Path2D('M-12 0L-2 -6L15 0L-2 6Z');
    c.fillStyle=color;c.fill(gem);
    c.fillStyle='#ffffffa1';c.fill(new Path2D('M-11 0L-2 -5L11 0L-1 -1Z'));
    c.restore();
  }
  function poseStudy(id,initial) {
    const section=pick('#'+id);
    const canvas=section.querySelector('.pose-study');
    const frames=Array.from(section.querySelectorAll('.rebound a'));
    const reflection=id==='reflection';
    let active=initial,angles=poses[initial].flat();
    let phase=.025,pin=-1,lit=-1;
    function markFrame(index){
      if (lit===index) return;
      lit=index;
      frames.forEach((frame,i)=>frame.classList.toggle('chosen',i===index));
    }
    const redraw=surface(canvas,(c,w,h,dt)=>{
      const target=poses[active].flat();
      const step=quiet.matches?1:1-Math.exp(-dt*10.5);
      angles=angles.map((v,i)=>mix(v,target[i],step));
      let moving=angles.some((v,i)=>Math.abs(v-target[i])>.1);
      if(reflection) {
        if (pin>=0 || quiet.matches) {
          const dest=[.235,.47,.715][pin>=0?pin:1];
          phase=mix(phase,dest,step);
          if (Math.abs(phase-dest)>.001) moving=true;
          else phase=dest;
        } else {
          phase=(phase+dt/4.5)%1;
          moving=true;
        }
        markFrame(pin>=0?pin:phase<.37?0:phase<.58?1:2);
      }
      c.save();
      // Reserve the full reach of both hands, including overhead poses.
      const vw=reflection?392:294, vh=reflection?235:active==='ultimate'?222:248;
      const scale=Math.min(w/vw,h/vh);
      c.translate((w-vw*scale)/2,(h-vh*scale)/2);
      c.scale(scale,scale);
      if(reflection){c.translate(112,12);c.scale(.93,.93);}
      else c.translate(vw/2,active==='ultimate'?-22:5);
      const ink='#192e40',paper='#f2f0eb',red='#d03c1a';
      c.lineJoin='round'; c.lineCap='round';
      function path(d,fill,stroke=ink,width=1) {
        const p=new Path2D(d);
        if (fill) {c.fillStyle=fill;c.fill(p);}
        if (stroke) {c.strokeStyle=stroke;c.lineWidth=width;c.stroke(p);}
      }
      function joint(x,y,r,fill,stroke=paper,weight=1.4) {
        c.beginPath();c.arc(x,y,r,0,tau);
        c.fillStyle=fill;c.fill();
        c.strokeStyle=stroke;c.lineWidth=weight;c.stroke();
      }
      // The head, clavicles and pelvis stay fixed as the two joint chains turn.
      const fade=c.createLinearGradient(0,98,0,238);
      fade.addColorStop(0,'#293f5132');fade.addColorStop(1,'#293f5100');
      path('M-13 90 L-16 101 L-48 111 L-36 162 L-29 198 L-39 232 L39 232 L29 198 L36 162 L48 111 L16 101 L13 90Z',fade,null);
      path('M-44 111 Q-22 98 0 109 Q22 98 44 111 L0 163Z','#ffffff55',null);
      path('M-24 68 Q-23 39 0 39 Q23 39 24 68 L20 85 L8 97 L-8 97 L-20 85Z','#d7dad9','#778794');
      path('M0 39 L-9 65 L0 91 L-20 82 L-24 68 Q-23 39 0 39Z','#203d5427',null);
      path('M-23 66 Q0 73 23 66 M0 39 V97 M-18 49 Q0 57 18 49 M-18 83 Q0 88 18 83',null,'#ffffffc0');
      path('M0 98 V202 M-42 114 L0 108 L42 114 M-30 201 L0 206 L30 201',null,ink,1.8);
      for(const side of [-1,1]){
        c.save();c.scale(side,1);
        path('M42 114 L0 160 L29 201 M30 201 L39 230 M14 97 L19 102 L41 108 M37 133 L29 184 L30 201',null,'#47607083');
        const i=side+1;
        const color=active==='ultimate'||active==='combo'||active==='blink'||side===1 ? red:ink;
        c.translate(42,114);
        function bone(angle,len,width) {
          c.rotate(angle*Math.PI/180);
          path('M-4 0 L6 -'+width+' L'+(len*.47)+' -'+(width*.86)+' L'+len+' -5 L'+len+' 5 L8 '+width+'Z',color+'24',color+'7f');
          path('M0 0 L'+len+' 0 L8 '+width+'Z',color+'35',null);
          path('M0 0 H'+len,null,color,2.5);
          joint(0,0,5.3,color);
          c.translate(len,0);c.rotate(-angle*Math.PI/180);
        }
        bone(angles[i],56,10);
        if(active==='ultimate'){
          // The dashed arc is centred on the elbow, with the wrist as radius.
          c.save();c.beginPath();c.setLineDash([2.6,5.6]);
          c.arc(0,0,48,-1.12,.77);
          c.strokeStyle='#b958366c';c.lineWidth=1.1;c.stroke();c.restore();
        }
        bone(angles[i+1],48,8);
        if(reflection && side===1){
          reflect(c,phase,0,0);
          c.restore();
          continue;
        }
        const palm=side===1&&active==='guard';
        const handAngle=palm?-90:angles[i+1];
        c.rotate(handAngle*Math.PI/180);
        const spread=palm?1.65:.85;
        c.scale(spread,spread);
        path('M0 0 L7 -7 L15 -6 L18 2 L13 7 L5 5Z',color+'45',color);
        const digits=[[10,-11],[21,-8],[25,-3],[23,3],[19,9]];
        digits.forEach(([x,y],n)=>{
          const base= n===0 ? 7 : 14;
          path('M0 0 L'+base+' '+(y*.63)+' L'+x+' '+y,null,color,1.35);
          joint(x,y,1.5,color,color,.5);
        });
        joint(0,0,4/spread,color,paper,1.1/spread);
        c.restore();
      }
      joint(0,108,4,ink);joint(0,160,3.6,ink);joint(0,206,4,ink);
      c.restore();
      return moving;
    });
    if(id==='gesture'){
      const caption=pick('#gesture .pose-note');
      function select(card,animate=true) {
        if (!card) return;
        const name=card.dataset.pose;
        const changed=name!==active;
        active=name;
        section.dataset.pose=name;
        for(const item of section.querySelectorAll('.move')){
          const key='instruction-'+item.dataset.pose;
          item.querySelector('.description').id=key;
          item.setAttribute('aria-describedby',key);
          item.classList.toggle('chosen',item===card);
        }
        caption.querySelector('strong').textContent=card.querySelector('strong').textContent;
        caption.querySelector('p').textContent=card.querySelector('.description').textContent;
        if(changed && animate && !quiet.matches){
          caption.getAnimations().forEach(a=>a.cancel());
          caption.animate([{opacity:.32,transform:'translateY(4px)'},{opacity:1,transform:'none'}],
            {duration:240,easing:'ease-out'});
        }
        redraw();
      }
      const refresh=()=>select(section.querySelector('.move[data-pose="'+active+'"]'),false);
      const enter=e=>{
        const card=e.target.closest('.move');
        if(card && card.dataset.pose!==active) select(card);
      };
      // A Tab jump scrolls the grid under a stationary pointer. Only an
      // intentional pointer movement should override the keyboard in that case.
      section.addEventListener('pointerover',e=>{
        if(!section.querySelector('.move:focus-visible')) enter(e);
      });
      section.addEventListener('pointermove',enter);
      section.addEventListener('pointerdown',enter);
      section.addEventListener('focusin',enter);
      document.addEventListener('languagechange',refresh);
      refresh();
    }
    if(reflection) {
      // Selecting a report frame pauses the illustration at the same event.
      // This is a slowed-down explanation, not another recorded tracking sample.
      let hover=-1,focus=-1;
      function update(){
        pin=hover>=0?hover:focus;
        redraw();
      }
      frames.forEach((a,i)=>{
        const point=e=>{
          if(e.pointerType==='mouse' && hover!==i){hover=i;update();}
        };
        a.addEventListener('pointerenter',e=>{if(focus<0) point(e);});
        a.addEventListener('pointermove',point);
        a.addEventListener('pointerleave',()=>{hover=-1;update();});
        a.addEventListener('focus',()=>{if(a.matches(':focus-visible')){hover=-1;focus=i;update();}});
        a.addEventListener('blur',()=>{focus=-1;update();});
      });
    }
    new IntersectionObserver(([entry])=>{
      if (!entry.isIntersecting || entry.intersectionRatio<.32 || quiet.matches) return;
      angles=poses.ready.flat();
      if (reflection && pin<0) phase=.025;
      redraw();
    },{threshold:.32}).observe(canvas);
  }
  poseStudy('signatures','ultimate');
  poseStudy('gesture','guard');
  poseStudy('reflection','redirect');
})();
