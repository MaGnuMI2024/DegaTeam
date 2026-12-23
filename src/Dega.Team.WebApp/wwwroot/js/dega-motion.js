(function () {
  'use strict';
  const reduced = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  if (reduced) return;

  document.documentElement.classList.add('motion-enabled');

  const revealSelector = [
    '.news-card',
    '.team-feature-card',
    '.notification-item',
    '.event-card',
    '.home-feature-strip > a',
    '.home-event-card',
    '.home-news-feature',
    '.home-news-item',
    '.home-community-section > div',
    '.community-links > a',
    '.section-heading-row',
    '.afisha-card',
    '.team-card',
    '.profile-editor',
    '.public-profile-card',
    '.editorial-panel'
  ].join(',');
  const tiltSelector = '.home-event-card,.home-news-feature,.team-card,.afisha-card,.event-feed-post';
  const hotspotSelector = '.news-card,.dega-card,.team-feature-card,.side-widget';

  let pointerFrame = 0;
  document.addEventListener('pointermove', function (event) {
    if (event.pointerType !== 'mouse') return;
    if (pointerFrame) cancelAnimationFrame(pointerFrame);
    pointerFrame = requestAnimationFrame(function () {
      pointerFrame = 0;
      const target = document.elementFromPoint(event.clientX, event.clientY);
      const card = target && target.closest(hotspotSelector);
      if (!card) return;
      const rect = card.getBoundingClientRect();
      if (!rect.width || !rect.height) return;
      card.style.setProperty('--pointer-x', ((event.clientX - rect.left) / rect.width * 100) + '%');
      card.style.setProperty('--pointer-y', ((event.clientY - rect.top) / rect.height * 100) + '%');
    });
  }, { passive: true });

  const revealObserver = 'IntersectionObserver' in window
    ? new IntersectionObserver(function (entries, observer) {
      entries.forEach(function (entry) {
        if (!entry.isIntersecting) return;
        entry.target.classList.add('motion-visible');
        observer.unobserve(entry.target);
      });
    }, { threshold: 0.12, rootMargin: '0px 0px -28px 0px' })
    : null;

  const mobileVideoQuery = window.matchMedia ? window.matchMedia('(max-width: 820px)') : null;
  const prepareFallbackVideos = function (root) {
    if (!root || reduced || !mobileVideoQuery || !mobileVideoQuery.matches) return;
    const videos = [];
    if (root.matches && root.matches('.event-feed-fallback-video')) videos.push(root);
    if (root.querySelectorAll) root.querySelectorAll('.event-feed-fallback-video').forEach(video => videos.push(video));
    videos.forEach(video => {
      if (video.dataset.fallbackLoaded === 'true') return;
      const source = video.dataset.fallbackSrc;
      if (!source) return;
      video.dataset.fallbackLoaded = 'true';
      video.src = source;
      video.addEventListener('error', function () {
        video.pause();
        video.removeAttribute('src');
        video.load();
        video.dataset.fallbackLoaded = 'false';
      }, { once: true });
      video.load();
      const playback = video.play();
      if (playback && typeof playback.catch === 'function') playback.catch(() => {});
    });
  };

  const prepare = function (root, restartReveals) {
    if (!root || root.nodeType !== 1) return;
    prepareFallbackVideos(root);

    const revealNodes = [];
    if (root.matches(revealSelector)) revealNodes.push(root);
    root.querySelectorAll(revealSelector).forEach(function (node) { revealNodes.push(node); });
    revealNodes.forEach(function (node) {
      node.classList.add('motion-reveal');

      if (node.dataset.motionReveal !== 'true') {
        node.dataset.motionReveal = 'true';
        const parent = node.parentElement;
        if (parent) {
          const index = Array.prototype.indexOf.call(parent.children, node);
          node.style.setProperty('--reveal-delay', Math.min(index, 4) * 65 + 'ms');
        }
      }

      if (restartReveals) node.classList.remove('motion-visible');
      if (!node.classList.contains('motion-visible')) {
        if (revealObserver) revealObserver.observe(node);
        else node.classList.add('motion-visible');
      }
    });

    const tiltNodes = [];
    if (root.matches(tiltSelector)) tiltNodes.push(root);
    root.querySelectorAll(tiltSelector).forEach(function (node) { tiltNodes.push(node); });
    tiltNodes.forEach(function (node) {
      node.classList.add('motion-tilt');
      if (restartReveals) {
        node.classList.remove('motion-tilting');
        node.style.removeProperty('--tilt-x');
        node.style.removeProperty('--tilt-y');
      }
      if (node.dataset.motionTilt === 'true') return;
      node.dataset.motionTilt = 'true';

      let frame = 0;
      node.addEventListener('pointermove', function (event) {
        if (event.pointerType !== 'mouse' || frame) return;
        frame = requestAnimationFrame(function () {
          frame = 0;
          const rect = node.getBoundingClientRect();
          if (!rect.width || !rect.height) return;
          const x = (event.clientX - rect.left) / rect.width;
          const y = (event.clientY - rect.top) / rect.height;
          node.style.setProperty('--tilt-x', ((0.5 - y) * 4).toFixed(2) + 'deg');
          node.style.setProperty('--tilt-y', ((x - 0.5) * 5).toFixed(2) + 'deg');
          node.classList.add('motion-tilting');
        });
      }, { passive: true });

      node.addEventListener('pointerleave', function () {
        if (frame) cancelAnimationFrame(frame);
        frame = 0;
        node.classList.remove('motion-tilting');
        node.style.removeProperty('--tilt-x');
        node.style.removeProperty('--tilt-y');
      });
    });
  };

  prepare(document.body);
  if (mobileVideoQuery) {
    const onViewportChange = function () {
      if (mobileVideoQuery.matches) prepareFallbackVideos(document.body);
      else document.querySelectorAll('.event-feed-fallback-video').forEach(video => {
        video.pause();
        video.removeAttribute('src');
        video.load();
        video.dataset.fallbackLoaded = 'false';
      });
    };
    if (typeof mobileVideoQuery.addEventListener === 'function') mobileVideoQuery.addEventListener('change', onViewportChange);
    else if (typeof mobileVideoQuery.addListener === 'function') mobileVideoQuery.addListener(onViewportChange);
  }
  const onEnhancedLoad = function () {
    document.documentElement.classList.add('motion-enabled');
    prepare(document.body, true);
  };
  const enhancedLoadTarget = window.Blazor && typeof window.Blazor.addEventListener === 'function'
    ? window.Blazor
    : document;
  enhancedLoadTarget.addEventListener('enhancedload', onEnhancedLoad);

  if ('MutationObserver' in window) {
    const mutations = new MutationObserver(function (entries) {
      entries.forEach(function (entry) {
        entry.addedNodes.forEach(function (node) {
          if (node.nodeType === 1) prepare(node);
        });
      });
    });
    mutations.observe(document.documentElement, { childList: true, subtree: true });
  }
})();
