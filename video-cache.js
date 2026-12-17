'use strict';

// One background queue. A player can take over the current file, or move a
// different clip to the front without discarding already completed ranges.
class VideoCache {
  constructor(sources, onChange) {
    this.queue = sources.map(src => this.createFile(src));
    this.onChange = onChange;
    this.paused = Boolean(navigator.connection?.saveData || /2g/.test(navigator.connection?.effectiveType));
    this.streaming = false;
    this.running = null;
    this.selected = null;
    this.retryTimer = null;
    this.retryRound = 0;
    window.addEventListener('online', () => {
      if (!this.paused && this.queue.some(file => file.failed)) this.retryFailed();
    });
    this.restoring = true;
    this.restore();
  }

  createFile(src) {
    return { src, parts: [], received: 0, total: 0, failed: false, blob: null };
  }

  async read(file) {
    try {
      const response = await this.store?.match(file.src);
      if (!response) return;
      const blob = await response.blob();
      if (blob.size && blob.size === Number(response.headers.get('Content-Length'))) file.blob = blob;
    } catch { /* A private window or an evicted entry can still use fetch. */ }
  }

  async restore() {
    try {
      // Cache only finished, versioned videos. Never intercept other GitHub Pages projects.
      this.store = await caches.open('3ddollfight-playback-v1');
      await Promise.all(this.queue.map(file => this.read(file)));
    } catch { /* Keep this visit's blobs in memory if storage is disabled. */ }
    this.restoring = false;
    this.schedule();
  }

  toggle() {
    const retry = !this.paused && this.queue.every(file => file.blob || file.failed);
    if (!retry) this.paused = !this.paused;
    if (this.paused) this.schedule();
    else this.retryFailed();
  }

  retryFailed() {
    clearTimeout(this.retryTimer);
    this.retryTimer = null;
    this.retryRound = 0;
    for (const file of this.queue) file.failed = false;
    this.schedule();
  }

  select(src, notify) {
    this.streaming = false;
    const file = this.queue.find(entry => entry.src === src) || this.createFile(src);
    file.failed = false;
    this.selected = { file, notify };
    this.schedule();
  }

  release(streaming = false) {
    this.selected = null;
    this.streaming = streaming;
    this.schedule();
  }

  schedule() {
    if (this.restoring) return;
    const focus = this.selected?.file;
    const background = !this.paused && !this.streaming && this.queue.find(file => !file.blob && !file.failed);
    const next = focus && !focus.blob && !focus.failed ? focus : background;
    if (this.running) {
      if (this.running.file !== next) this.running.controller.abort();
    } else if (next) {
      const controller = new AbortController();
      this.running = { file: next, controller };
      this.download(next, controller).catch(() => {
        if (!controller.signal.aborted) next.failed = true;
      }).finally(() => {
        this.running = null;
        this.schedule();
      });
    } else if (!this.paused && !this.streaming && !this.retryTimer && this.retryRound < 2 &&
        this.queue.some(file => file.failed)) {
      // Finish the other clips first. Keep completed parts and only retry
      // missing ranges, with a bounded backoff for interrupted connections.
      this.retryTimer = setTimeout(() => {
        this.retryTimer = null;
        if (this.paused || this.streaming) return;
        this.retryRound++;
        for (const file of this.queue) file.failed = false;
        this.schedule();
      }, this.retryRound === 0 ? 3000 : 12000);
    }
    this.onChange();
    if (focus && (focus.blob || focus.failed)) {
      const { notify } = this.selected;
      this.selected = null;
      notify(focus);
    } else if (focus) {
      this.selected.notify(focus);
    }
  }

  async download(file, controller) {
    const { signal } = controller;
    // User-selected quality variants are read only on demand.
    if (!this.queue.includes(file)) await this.read(file);
    if (signal.aborted || file.blob) return;
    const step = 1024 * 1024;
    const inflight = new Map();
    let lastPercent = -1;
    const report = () => {
      file.received = file.parts.reduce((n, part) => n + part.size, 0);
      for (const bytes of inflight.values()) file.received += bytes;
      const progress = file.total ? Math.floor(file.received * 100 / file.total) : 0;
      if (!signal.aborted && progress !== lastPercent) {
        lastPercent = progress;
        if (this.selected?.file === file) this.selected.notify(file);
        if (this.queue[0] === file) this.onChange();
      }
    };
    const fetchPart = async index => {
      if (file.parts[index]) return;
      const start = index * step;
      const end = Math.min(start + step, file.total || Infinity) - 1;
      const request = new AbortController();
      const abort = () => request.abort();
      signal.addEventListener('abort', abort, { once: true });
      let timer;
      const reset = () => {
        clearTimeout(timer);
        timer = setTimeout(abort, 20000);
      };
      try {
        reset();
        const response = await fetch(file.src, {
          headers: { Range: 'bytes=' + start + '-' + end },
          priority: this.selected?.file === file ? 'high' : 'low',
          signal: request.signal
        });
        const whole = response.status === 200 && !start;
        const range = /^bytes (\d+)-(\d+)\/(\d+)$/.exec(response.headers.get('Content-Range'));
        if (!whole && (response.status !== 206 || !range || +range[1] !== start ||
            +range[2] !== Math.min(end, +range[3] - 1) || (file.total && +range[3] !== file.total))) {
          throw new Error('Invalid video range');
        }
        if (response.headers.get('Content-Type')?.includes('text/')) throw new Error('Missing MP4');
        file.total = whole ? Number(response.headers.get('Content-Length')) : +range[3];
        const reader = response.body.getReader();
        const chunks = [];
        let size = 0;
        while (true) {
          const { done, value } = await reader.read();
          if (done) break;
          reset();
          chunks.push(value);
          size += value.byteLength;
          inflight.set(index, size);
          report();
        }
        if (signal.aborted) return;
        if (whole && !file.total) file.total = size;
        if (!size || size !== (whole ? file.total : +range[2] - start + 1)) throw new Error('Truncated MP4');
        file.parts[index] = new Blob(chunks);
      } finally {
        clearTimeout(timer);
        signal.removeEventListener('abort', abort);
        abort();
        inflight.delete(index);
        report();
      }
    };
    // Limit concurrent requests. A server without byte ranges can return the
    // entire file in its first 200 response instead.
    const part = async index => {
      try { await fetchPart(index); }
      catch {
        if (signal.aborted) return;
        await fetchPart(index);
      }
    };
    await part(0);
    for (let i = 1; !signal.aborted && file.received < file.total && i * step < file.total; i += 3) {
      const batch = [];
      for (let j = i; j < i + 3 && j * step < file.total; j++) batch.push(part(j));
      const results = await Promise.allSettled(batch);
      if (results.some(r => r.status === 'rejected')) throw new Error('Video download failed');
    }
    if (signal.aborted) return;
    const blob = new Blob(file.parts, { type: 'video/mp4' });
    if (!blob.size || blob.size !== file.total) throw new Error('Incomplete video');
    file.blob = blob;
    file.parts = [];
    if (this.store) {
      const headers = { 'Content-Type': blob.type, 'Content-Length': String(blob.size) };
      this.store.put(file.src, new Response(blob, { headers })).catch(() => {});
    }
  }
}
