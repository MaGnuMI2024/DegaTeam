window.degaFeed = (() => {
    const observers = new WeakMap();
    let feedGestureLocked = false;
    let feedGestureUnlockTimer = 0;
    let touchStart = null;
    let cardGestureDotNet = null;
    let cardPointerStart = null;
    let pendingCardTap = null;
    let pendingCardTapTimer = 0;

    function getMobileFeedCards() {
        if (!window.matchMedia("(pointer: coarse) and (hover: none)").matches) return [];
        return Array.from(document.querySelectorAll(".events-page .event-feed-post"));
    }

    function getActiveFeedCard(cards) {
        const snapTop = parseFloat(getComputedStyle(document.documentElement).scrollPaddingTop) || 0;
        const targetTop = window.scrollY + snapTop;
        let closestCard = null;
        let closestDistance = Number.POSITIVE_INFINITY;

        for (const card of cards) {
            const cardTop = card.getBoundingClientRect().top + window.scrollY;
            const distance = Math.abs(cardTop - targetTop);
            if (distance < closestDistance) {
                closestCard = card;
                closestDistance = distance;
            }
        }

        if (!closestCard) return null;
        const bounds = closestCard.getBoundingClientRect();
        const viewportCenter = window.innerHeight / 2;
        return bounds.top <= viewportCenter && bounds.bottom >= viewportCenter ? closestCard : null;
    }

    function scheduleFeedGestureUnlock(delay = 600) {
        window.clearTimeout(feedGestureUnlockTimer);
        feedGestureUnlockTimer = window.setTimeout(() => {
            feedGestureLocked = false;
        }, delay);
    }

    function moveFeedOneCard(direction, cards) {
        const activeCard = getActiveFeedCard(cards);
        if (!activeCard) return false;

        const activeIndex = cards.indexOf(activeCard);
        const nextCard = cards[activeIndex + direction];
        if (!nextCard) return false;

        const snapTop = parseFloat(getComputedStyle(document.documentElement).scrollPaddingTop) || 0;
        const targetTop = nextCard.getBoundingClientRect().top + window.scrollY - snapTop;
        feedGestureLocked = true;
        window.scrollTo({ top: targetTop, behavior: "smooth" });
        scheduleFeedGestureUnlock();
        return true;
    }

    function handleFeedWheel(event) {
        const cards = getMobileFeedCards();
        const activeCard = getActiveFeedCard(cards);
        if (cards.length < 2 || !activeCard) return;

        const direction = Math.sign(event.deltaY);
        const activeIndex = cards.indexOf(activeCard);
        if (!direction || !cards[activeIndex + direction]) return;

        event.preventDefault();
        if (feedGestureLocked) {
            scheduleFeedGestureUnlock();
            return;
        }
        moveFeedOneCard(direction, cards);
    }

    function handleFeedTouchStart(event) {
        const cards = getMobileFeedCards();
        if (cards.length < 2 || !getActiveFeedCard(cards) || event.touches.length !== 1) {
            touchStart = null;
            return;
        }

        touchStart = {
            x: event.touches[0].clientX,
            y: event.touches[0].clientY,
            moved: false
        };
    }

    function handleFeedTouchMove(event) {
        if (!touchStart || event.touches.length !== 1) return;

        const deltaX = event.touches[0].clientX - touchStart.x;
        const deltaY = event.touches[0].clientY - touchStart.y;
        if (Math.abs(deltaY) < 12 || Math.abs(deltaY) <= Math.abs(deltaX)) return;

        touchStart.moved = true;
        event.preventDefault();
    }

    function handleFeedTouchEnd(event) {
        if (!touchStart || !touchStart.moved) {
            touchStart = null;
            return;
        }

        const deltaY = event.changedTouches[0].clientY - touchStart.y;
        const direction = deltaY < 0 ? 1 : -1;
        touchStart = null;

        if (feedGestureLocked) return;
        moveFeedOneCard(direction, getMobileFeedCards());
    }

    function scrollToTop() {
        const root = document.documentElement;
        // Mandatory scroll-snap has no anchor at the page top: restoring it right
        // after the jump magnetises the viewport back to the first card. Card
        // stepping is handled by the gesture code below, so simply keep snap off.
        root.style.scrollSnapType = "none";
        window.scrollTo({ top: 0, behavior: "auto" });
    }

    function isMobileFeedViewport() {
        return window.matchMedia("(pointer: coarse) and (hover: none)").matches;
    }

    function getVideoDiagnostics(video) {
        const mediaError = video.error;
        const card = video.closest(".event-feed-post");
        return {
            eventTitle: video.dataset.eventTitle || card?.querySelector(".event-feed-copy h3")?.textContent?.trim() || "(unknown event)",
            url: video.currentSrc || video.src || "(empty)",
            readyState: video.readyState,
            networkState: video.networkState,
            videoWidth: video.videoWidth,
            videoHeight: video.videoHeight,
            paused: video.paused,
            muted: video.muted,
            mediaErrorCode: mediaError?.code ?? null,
            mediaErrorMessage: mediaError?.message || null
        };
    }

    async function probeVideoHttpResponse(video, reason) {
        const url = video.currentSrc || video.src;
        if (!url || video.dataset.videoHttpProbe === "done") return;
        video.dataset.videoHttpProbe = "done";

        try {
            const response = await fetch(url, {
                method: "GET",
                headers: { Range: "bytes=0-1" },
                cache: "no-store",
                credentials: "same-origin"
            });
            const details = {
                reason,
                url: response.url || url,
                status: response.status,
                statusText: response.statusText,
                contentType: response.headers.get("content-type"),
                acceptRanges: response.headers.get("accept-ranges"),
                contentRange: response.headers.get("content-range"),
                contentLength: response.headers.get("content-length")
            };
            if (response.status === 200 || response.status === 206) {
                console.info("[DegaTeam event video] HTTP response", details);
            } else {
                console.warn("[DegaTeam event video] Unexpected HTTP response", details);
            }
            if (response.body) await response.body.cancel().catch(() => {});
        } catch (error) {
            console.warn("[DegaTeam event video] HTTP probe failed", { reason, url, error: error?.message || String(error) });
        }
    }

    function handleVideoLoaded(video) {
        if (!video || !isMobileFeedViewport()) return;
        if (video.dataset.videoLoadedLogged !== "done") {
            video.dataset.videoLoadedLogged = "done";
            console.info("[DegaTeam event video] Data loaded", getVideoDiagnostics(video));
            void probeVideoHttpResponse(video, "loadeddata");
        }
    }

    function handleVideoError(video) {
        if (!video) return;
        const card = video.closest(".event-feed-post");
        if (card) card.classList.add("video-failed");
        console.warn("[DegaTeam event video] Playback/load error", getVideoDiagnostics(video));
        void probeVideoHttpResponse(video, "error");
    }

    function ensureFeedVideos() {
        const mobileViewport = isMobileFeedViewport();
        for (const video of document.querySelectorAll(".event-feed-post video.event-feed-cover-video")) {
            // Explicitly set properties as well as HTML attributes: iOS Safari and
            // WebKit can ignore a dynamically patched autoplay state otherwise.
            video.muted = true;
            video.defaultMuted = true;
            video.loop = true;
            video.playsInline = true;
            video.controls = false;
            video.setAttribute("muted", "");
            video.setAttribute("autoplay", "");
            video.setAttribute("loop", "");
            video.setAttribute("playsinline", "");
            video.setAttribute("webkit-playsinline", "");
            video.controls = false;

            const card = video.closest(".event-feed-post");
            if (!mobileViewport || card?.classList.contains("video-failed")) {
                video.autoplay = false;
                video.removeAttribute("autoplay");
                video.preload = "none";
                if (!video.paused) video.pause();
                continue;
            }

            // Catch a very early media error that may have fired before this
            // script attached its inline diagnostic handler during Blazor hydration.
            if (video.error) {
                handleVideoError(video);
                continue;
            }

            video.autoplay = true;
            video.setAttribute("autoplay", "");
            video.preload = "auto";
            if (video.readyState >= HTMLMediaElement.HAVE_CURRENT_DATA)
                handleVideoLoaded(video);

            if (video.paused) {
                const attempt = video.play();
                if (attempt && typeof attempt.catch === "function") {
                    attempt.catch(error => {
                        console.warn("[DegaTeam event video] Autoplay was rejected", {
                            ...getVideoDiagnostics(video),
                            errorName: error?.name,
                            errorMessage: error?.message
                        });
                        // A policy rejection is not a broken source: keep the video
                        // visible and retry after orientation/visibility changes. Only
                        // an unsupported source should switch to the still-image fallback.
                        const card = video.closest(".event-feed-post");
                        if (card && error?.name === "NotSupportedError")
                            card.classList.add("video-failed");
                    });
                }
            }
        }
    }

    let videoEnsureScheduled = false;
    function scheduleFeedVideoEnsure() {
        if (videoEnsureScheduled) return;
        videoEnsureScheduled = true;
        window.requestAnimationFrame(() => {
            videoEnsureScheduled = false;
            ensureFeedVideos();
        });
    }

    function getGestureCard(target) {
        if (!(target instanceof Element)) return null;
        if (target.closest("button, a, input, select, textarea, .event-feed-actions, [data-no-card-gesture]"))
            return null;
        return target.closest(".event-feed-post[data-event-key]");
    }

    function invokeCardGesture(eventKey, isDoubleTap) {
        if (!cardGestureDotNet || !eventKey) return;
        cardGestureDotNet.invokeMethodAsync("HandleFeedCardGestureAsync", eventKey, isDoubleTap)
            .catch(error => console.debug("[DegaTeam event card] Gesture callback unavailable", error));
    }

    function flushPendingCardTap() {
        if (!pendingCardTap) return;
        const tap = pendingCardTap;
        pendingCardTap = null;
        window.clearTimeout(pendingCardTapTimer);
        pendingCardTapTimer = 0;
        invokeCardGesture(tap.eventKey, false);
    }

    function handleCardPointerDown(event) {
        const card = getGestureCard(event.target);
        if (!card) {
            cardPointerStart = null;
            return;
        }
        cardPointerStart = {
            pointerId: event.pointerId,
            card,
            eventKey: card.dataset.eventKey,
            x: event.clientX,
            y: event.clientY
        };
    }

    function handleCardPointerUp(event) {
        const start = cardPointerStart;
        cardPointerStart = null;
        if (!start || start.pointerId !== event.pointerId) return;

        const card = getGestureCard(event.target);
        if (card !== start.card) return;
        if (Math.hypot(event.clientX - start.x, event.clientY - start.y) > 12) return;

        const eventKey = start.eventKey;
        if (!eventKey) return;

        // Desktop/tablet with a fine pointer keeps the familiar single-click-to-open UX.
        if (!isMobileFeedViewport()) {
            flushPendingCardTap();
            invokeCardGesture(eventKey, false);
            return;
        }

        const now = performance.now();
        if (pendingCardTap && pendingCardTap.eventKey === eventKey && now - pendingCardTap.at <= 450) {
            window.clearTimeout(pendingCardTapTimer);
            pendingCardTapTimer = 0;
            pendingCardTap = null;
            invokeCardGesture(eventKey, true);
            return;
        }

        // A new tap on a different card commits the previous single-tap action.
        flushPendingCardTap();
        pendingCardTap = { eventKey, at: now };
        pendingCardTapTimer = window.setTimeout(flushPendingCardTap, 470);
    }

    function handleCardPointerCancel() {
        cardPointerStart = null;
    }

    function initializeCardGestures(dotnet) {
        cardGestureDotNet = dotnet;
        document.removeEventListener("pointerdown", handleCardPointerDown, true);
        document.removeEventListener("pointerup", handleCardPointerUp, true);
        document.removeEventListener("pointercancel", handleCardPointerCancel, true);
        document.addEventListener("pointerdown", handleCardPointerDown, true);
        document.addEventListener("pointerup", handleCardPointerUp, true);
        document.addEventListener("pointercancel", handleCardPointerCancel, true);
    }

    function disposeCardGestures() {
        document.removeEventListener("pointerdown", handleCardPointerDown, true);
        document.removeEventListener("pointerup", handleCardPointerUp, true);
        document.removeEventListener("pointercancel", handleCardPointerCancel, true);
        cardPointerStart = null;
        pendingCardTap = null;
        window.clearTimeout(pendingCardTapTimer);
        pendingCardTapTimer = 0;
        cardGestureDotNet = null;
    }

    document.addEventListener("wheel", handleFeedWheel, { passive: false });
    document.addEventListener("touchstart", handleFeedTouchStart, { passive: true });
    document.addEventListener("touchmove", handleFeedTouchMove, { passive: false });
    document.addEventListener("touchend", handleFeedTouchEnd, { passive: true });
    document.addEventListener("touchcancel", () => { touchStart = null; }, { passive: true });
    window.addEventListener("resize", scheduleFeedVideoEnsure, { passive: true });
    window.addEventListener("orientationchange", scheduleFeedVideoEnsure, { passive: true });
    document.addEventListener("visibilitychange", () => {
        if (document.visibilityState === "visible") scheduleFeedVideoEnsure();
    });

    return {
        isMobile: isMobileFeedViewport,
        initializeCardGestures,
        disposeCardGestures,
        scrollToTop,
        ensureFeedVideos,
        handleVideoError,
        handleVideoLoaded,
        observe(element, dotnet) {
            if (!element || observers.has(element)) return;
            const observer = new IntersectionObserver(entries => {
                if (entries.some(entry => entry.isIntersecting)) {
                    dotnet.invokeMethodAsync('LoadMoreFromScrollAsync').catch(() => {});
                }
            }, { root: null, rootMargin: '500px 0px', threshold: 0 });
            observer.observe(element);
            observers.set(element, observer);
        },
        disconnect(element) {
            const observer = element && observers.get(element);
            if (observer) observer.disconnect();
            if (element) observers.delete(element);
        }
    };
})();
