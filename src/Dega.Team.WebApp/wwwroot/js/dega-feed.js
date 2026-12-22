window.degaFeed = (() => {
    const observers = new WeakMap();
    let feedGestureLocked = false;
    let feedGestureUnlockTimer = 0;
    let touchStart = null;

    function getMobileFeedCards() {
        if (!window.matchMedia("(max-width: 560px)").matches) return [];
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
        const previousSnapType = root.style.scrollSnapType;
        let lastScrollY = window.scrollY;
        let stableChecks = 0;

        root.style.scrollSnapType = "none";
        window.scrollTo({ top: 0, behavior: "smooth" });

        const restoreSnapWhenScrollingStops = () => {
            const currentScrollY = window.scrollY;
            if (currentScrollY <= 1) {
                if (previousSnapType) root.style.scrollSnapType = previousSnapType;
                else root.style.removeProperty("scroll-snap-type");
                return;
            }

            stableChecks = currentScrollY === lastScrollY ? stableChecks + 1 : 0;
            lastScrollY = currentScrollY;
            if (stableChecks >= 3) {
                if (previousSnapType) root.style.scrollSnapType = previousSnapType;
                else root.style.removeProperty("scroll-snap-type");
                return;
            }

            window.setTimeout(restoreSnapWhenScrollingStops, 100);
        };
        window.setTimeout(restoreSnapWhenScrollingStops, 100);
    }

    document.addEventListener("wheel", handleFeedWheel, { passive: false });
    document.addEventListener("touchstart", handleFeedTouchStart, { passive: true });
    document.addEventListener("touchmove", handleFeedTouchMove, { passive: false });
    document.addEventListener("touchend", handleFeedTouchEnd, { passive: true });
    document.addEventListener("touchcancel", () => { touchStart = null; }, { passive: true });

    return {
        scrollToTop,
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
