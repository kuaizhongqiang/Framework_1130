// Media degradation helpers. A missing image/video must swap to its placeholder in place:
// no white hole, no thrown error, no blocking. Call after every render of HTML that may
// contain `[data-media-guard]`.
export function guardMedia(root: ParentNode): void {
  for (const image of root.querySelectorAll<HTMLImageElement>('img[data-media-guard]')) {
    const fallback = image.parentElement?.querySelector('[data-media-fallback]');
    const fail = (): void => {
      image.hidden = true;
      if (fallback instanceof HTMLElement) fallback.hidden = false;
    };
    // A cached 404 is already "complete" before any listener could fire.
    if (image.complete === true && image.naturalWidth === 0) fail();
    else image.addEventListener('error', fail, { once: true });
  }

  for (const video of root.querySelectorAll<HTMLVideoElement>('video[data-media-guard]')) {
    const scope = video.closest('[data-video-guard]') ?? video.parentElement;
    const fallback = scope?.querySelector('[data-media-fallback]');
    const note = scope?.querySelector('[data-media-note]');
    const fail = (): void => {
      video.hidden = true;
      if (fallback instanceof HTMLElement) fallback.hidden = false;
      if (note instanceof HTMLElement) note.hidden = false;
    };
    video.addEventListener('error', fail, { once: true });
    video.querySelector('source')?.addEventListener('error', fail, { once: true });
  }
}

/** Self-drawn video controls (play / seek / mute / fullscreen), delegated per element. */
export function bindVideoControls(root: ParentNode): void {
  const teardown: Array<() => void> = [];
  for (const figure of root.querySelectorAll<HTMLElement>('[data-video-guard]')) {
    const video = figure.querySelector<HTMLVideoElement>('video[data-media-guard]');
    if (video === null) continue;
    const play = figure.querySelector<HTMLButtonElement>('[data-video-play]');
    const seek = figure.querySelector<HTMLInputElement>('[data-video-seek]');
    const time = figure.querySelector<HTMLElement>('[data-video-time]');
    const mute = figure.querySelector<HTMLButtonElement>('[data-video-mute]');
    const full = figure.querySelector<HTMLButtonElement>('[data-video-full]');

    const onPlay = (): void => {
      if (video.paused) void video.play().catch(() => undefined);
      else video.pause();
      if (play !== null) play.textContent = video.paused ? play.dataset.pausedLabel ?? '播放' : play.dataset.playingLabel ?? '暂停';
    };
    const onSeek = (): void => {
      if (seek === null || !Number.isFinite(video.duration) || video.duration <= 0) return;
      video.currentTime = (Number(seek.value) / 1000) * video.duration;
    };
    const onTime = (): void => {
      if (time !== null) {
        const seconds = Math.floor(video.currentTime % 60);
        time.textContent = `${Math.floor(video.currentTime / 60)}:${String(seconds).padStart(2, '0')}`;
      }
      if (seek !== null && Number.isFinite(video.duration) && video.duration > 0) {
        seek.value = String(Math.round((video.currentTime / video.duration) * 1000));
      }
    };
    const onMute = (): void => {
      video.muted = !video.muted;
    };
    const onFull = (): void => {
      const target = video as HTMLVideoElement & { webkitEnterFullscreen?: () => void };
      if (typeof target.requestFullscreen === 'function') void target.requestFullscreen().catch(() => undefined);
      else target.webkitEnterFullscreen?.();
    };

    play?.addEventListener('click', onPlay);
    seek?.addEventListener('input', onSeek);
    video.addEventListener('timeupdate', onTime);
    mute?.addEventListener('click', onMute);
    full?.addEventListener('click', onFull);

    teardown.push(() => {
      play?.removeEventListener('click', onPlay);
      seek?.removeEventListener('input', onSeek);
      video.removeEventListener('timeupdate', onTime);
      mute?.removeEventListener('click', onMute);
      full?.removeEventListener('click', onFull);
    });
  }
  // The elements die with the next innerHTML render, so listeners need no explicit cleanup
  // beyond the array being dropped; kept for symmetry with other bind helpers.
  void teardown;
}
