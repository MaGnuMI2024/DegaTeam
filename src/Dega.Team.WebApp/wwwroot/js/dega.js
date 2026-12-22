window.degaTheme = {
    init: function () {
        let theme = "light";
        try {
            theme = localStorage.getItem("dega-theme") === "dark" ? "dark" : "light";
        } catch (error) {
            console.warn("Could not restore the saved theme preference.", error);
        }
        this.currentTheme = theme;
        if (document.documentElement.dataset.theme !== theme) {
            document.documentElement.dataset.theme = theme;
        }
        this.updateButton();
    },

    toggle: function () {
        if (this.isTransitioning) return;

        const isDark = this.currentTheme !== "dark";
        const theme = isDark ? "dark" : "light";
        const applyTheme = () => {
            this.currentTheme = theme;
            document.documentElement.dataset.theme = theme;

            try {
                localStorage.setItem("dega-theme", theme);
            } catch (error) {
                console.warn("Could not save the theme preference.", error);
            }

            this.updateButton();
        };

        if (typeof document.startViewTransition !== "function") {
            applyTheme();
            return;
        }

        this.isTransitioning = true;
        document.documentElement.classList.add("theme-transitioning");
        const transition = document.startViewTransition(applyTheme);
        const cleanup = () => {
            this.isTransitioning = false;
            document.documentElement.classList.remove("theme-transitioning");
        };
        transition.finished.then(cleanup, cleanup);
    },

    updateButton: function () {
        const button = document.querySelector(".theme-toggle");
        if (!button) return;

        const isDark = document.documentElement.dataset.theme === "dark";
        const label = isDark ? "Включить светлую тему" : "Включить тёмную тему";
        button.setAttribute("aria-label", label);
        button.setAttribute("title", label);
        button.setAttribute("aria-pressed", String(isDark));
        button.querySelector("span").textContent = isDark ? "☀" : "☾";
    }
};

window.degaTheme.init();
document.addEventListener("enhancedload", function () {
    window.degaTheme.init();
});
new MutationObserver(function () {
    if (document.documentElement.dataset.theme !== window.degaTheme.currentTheme) {
        document.documentElement.dataset.theme = window.degaTheme.currentTheme;
    }
}).observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme"] });

window.degaNotifications = {
    updateUnreadCount: function (count) {
        if (!Number.isInteger(count) || count < 0) {
            console.error("Unread notification count must be a non-negative integer.");
            return;
        }

        const link = document.querySelector(".site-notifications");
        if (!link) return;

        let badge = link.querySelector(".notification-badge");
        if (count === 0) {
            badge?.remove();
        } else {
            if (!badge) {
                badge = document.createElement("span");
                badge.className = "notification-badge";
                badge.setAttribute("aria-hidden", "true");
                link.appendChild(badge);
            }
            badge.textContent = count > 9 ? "9+" : String(count);
        }

        const label = count === 0 ? "Уведомления" : `Уведомления: ${count} непрочитанных`;
        link.setAttribute("aria-label", label);
        link.setAttribute("title", label);
    }
};

window.degaShareEvent = async function (title, url) {
    if (typeof navigator.share === "function") {
        try {
            await navigator.share({ title, url });
            return "shared";
        } catch (error) {
            if (error && error.name === "AbortError") return "cancelled";
            throw error;
        }
    }

    if (navigator.clipboard && window.isSecureContext) {
        await navigator.clipboard.writeText(url);
        return "copied";
    }

    return "unavailable";
};

window.degaCampusMap = {
    initialized: false,
    mobileMapOpen: false,
    mobileMapDotNet: null,
    mobileMapHistoryToken: null,
    mobileMapHistoryScrollRestoration: null,
    mobileMapPendingHistoryScrollRestoration: null,
    mobileMapScrollState: null,
    mobileMapReturnFocus: null,
    mapStage: null,
    mapFrame: null,
    mapCampusId: null,
    mapScale: 1,
    mapOffsetX: 0,
    mapOffsetY: 0,
    mapPointers: new Map(),
    mapGesture: null,
    mapSuppressClickUntil: 0,
    mapListeners: null,
    overlayListeners: null,

    positionEventCloud: function () {
        const cloud = document.querySelector(".map-cloud");
        const pin = document.querySelector(".map-pin-wrap.active .map-pin");
        if (!cloud || !pin) return;

        if (this.mobileMapOpen && window.matchMedia("(max-width: 820px)").matches) {
            ["left", "top", "width", "min-width", "max-height"].forEach(property => cloud.style.removeProperty(property));
            cloud.style.removeProperty("--map-cloud-arrow-left");
            cloud.classList.add("map-cloud-fullscreen-sheet", "map-cloud-positioned");
            cloud.classList.remove("map-cloud-mobile", "map-cloud-below");
            return;
        }

        cloud.classList.remove("map-cloud-fullscreen-sheet");
        const margin = 12;
        const header = document.querySelector(".site-header");
        const headerBottom = header ? Math.max(0, header.getBoundingClientRect().bottom) : 0;
        const topLimit = Math.max(margin, headerBottom + 8);
        const bottomLimit = window.innerHeight - margin;
        const pinRect = pin.getBoundingClientRect();

        if (window.matchMedia("(max-width: 820px)").matches) {
            const shouldReveal = !cloud.classList.contains("map-cloud-mobile");
            ["left", "top", "width", "min-width", "max-height"].forEach(property => cloud.style.removeProperty(property));
            cloud.style.removeProperty("--map-cloud-arrow-left");
            cloud.classList.add("map-cloud-mobile", "map-cloud-positioned");
            cloud.classList.remove("map-cloud-below");
            if (shouldReveal) cloud.scrollIntoView({ block: "start", behavior: "smooth" });
            return;
        }

        cloud.classList.remove("map-cloud-mobile");
        if (pinRect.bottom <= topLimit || pinRect.top >= bottomLimit) {
            cloud.classList.remove("map-cloud-positioned");
            return;
        }

        const availableWidth = Math.max(1, window.innerWidth - margin * 2);
        cloud.style.width = `${Math.min(340, availableWidth)}px`;
        cloud.style.minWidth = `${Math.min(230, availableWidth)}px`;
        cloud.style.maxHeight = `${Math.min(320, Math.max(1, bottomLimit - topLimit))}px`;

        const cloudRect = cloud.getBoundingClientRect();
        const gap = 16;
        const aboveSpace = Math.max(0, pinRect.top - gap - topLimit);
        const belowSpace = Math.max(0, bottomLimit - pinRect.bottom - gap);
        const fitsAbove = aboveSpace >= cloudRect.height;
        const fitsBelow = belowSpace >= cloudRect.height;
        const below = fitsAbove ? false : fitsBelow ? true : belowSpace > aboveSpace;
        if (!fitsAbove && !fitsBelow) {
            cloud.style.maxHeight = `${Math.max(1, below ? belowSpace : aboveSpace)}px`;
        }

        const positionedCloudRect = cloud.getBoundingClientRect();
        const left = Math.max(
            margin,
            Math.min(pinRect.left + pinRect.width / 2 - positionedCloudRect.width / 2, window.innerWidth - positionedCloudRect.width - margin)
        );
        const desiredTop = below
            ? pinRect.bottom + gap
            : pinRect.top - positionedCloudRect.height - gap;
        const top = Math.max(
            topLimit,
            Math.min(desiredTop, bottomLimit - positionedCloudRect.height)
        );
        const arrowLeft = Math.max(18, Math.min(positionedCloudRect.width - 40, pinRect.left + pinRect.width / 2 - left));

        cloud.style.left = `${left}px`;
        cloud.style.top = `${top}px`;
        cloud.style.setProperty("--map-cloud-arrow-left", `${arrowLeft}px`);
        cloud.classList.toggle("map-cloud-below", below);
        cloud.classList.add("map-cloud-positioned");
    },

    initializeMobileOverlay: function (dotNetReference) {
        this.mobileMapDotNet = dotNetReference;
        if (!this.overlayListeners) {
            this.overlayListeners = {
                popstate: () => this.handleMobileMapPopState(),
                keydown: event => this.handleMobileMapKeydown(event)
            };
            window.addEventListener("popstate", this.overlayListeners.popstate);
            window.addEventListener("keydown", this.overlayListeners.keydown);
        }
        this.ensureMapCanvas();
    },

    openMobileOverlay: function () {
        if (!window.matchMedia("(max-width: 820px)").matches || this.mobileMapOpen) return;

        this.mobileMapReturnFocus = document.activeElement;
        this.mobileMapOpen = true;
        this.mobileMapHistoryToken = `dega-map-${Date.now()}-${Math.random().toString(36).slice(2)}`;
        this.mobileMapHistoryScrollRestoration = history.scrollRestoration;
        history.scrollRestoration = "manual";
        const currentState = history.state && typeof history.state === "object" ? history.state : {};
        history.pushState({ ...currentState, __degaCampusMapOverlay: this.mobileMapHistoryToken }, "", location.href);

        const body = document.body;
        const root = document.documentElement;
        this.mobileMapScrollState = {
            x: window.scrollX,
            y: window.scrollY,
            rootOverflow: root.style.overflow,
            body: {
                position: body.style.position,
                top: body.style.top,
                left: body.style.left,
                right: body.style.right,
                width: body.style.width,
                overflow: body.style.overflow
            }
        };
        root.style.overflow = "hidden";
        body.style.position = "fixed";
        body.style.top = `-${this.mobileMapScrollState.y}px`;
        body.style.left = `-${this.mobileMapScrollState.x}px`;
        body.style.right = "0";
        body.style.width = "100%";
        body.style.overflow = "hidden";
        body.classList.add("dega-map-overlay-open");

        this.ensureMapCanvas();
        requestAnimationFrame(() => requestAnimationFrame(() => {
            this.ensureMapCanvas();
            this.fitMobileMapToFrame();
            this.positionEventCloud();
            const closeButton = document.querySelector(".mobile-map-close");
            if (closeButton) closeButton.focus({ preventScroll: true });
        }));
    },

    closeMobileOverlay: function () {
        if (!this.mobileMapOpen) {
            this.restoreMobileMapFocus();
            return;
        }

        const historyToken = this.mobileMapHistoryToken;
        const scrollRestoration = this.mobileMapHistoryScrollRestoration;
        this.finishMobileOverlay();
        this.restoreMobileMapFocus();
        this.backFromMobileMap(historyToken, scrollRestoration);
    },

    restoreMobileMapFocus: function () {
        const target = this.mobileMapReturnFocus && this.mobileMapReturnFocus.isConnected
            ? this.mobileMapReturnFocus
            : document.querySelector(".mobile-map-launch");
        this.mobileMapReturnFocus = null;
        if (target && target.getClientRects().length) target.focus({ preventScroll: true });
    },

    backFromMobileMap: function (historyToken, scrollRestoration) {
        if (history.state && history.state.__degaCampusMapOverlay === historyToken) {
            this.mobileMapPendingHistoryScrollRestoration = scrollRestoration;
            history.back();
        } else if (scrollRestoration !== null) {
            history.scrollRestoration = scrollRestoration;
        }
    },

    handleMobileMapPopState: function () {
        if (!this.mobileMapOpen) {
            if (this.mobileMapPendingHistoryScrollRestoration !== null) {
                history.scrollRestoration = this.mobileMapPendingHistoryScrollRestoration;
                this.mobileMapPendingHistoryScrollRestoration = null;
            }
            return;
        }
        if (history.state && history.state.__degaCampusMapOverlay === this.mobileMapHistoryToken) return;

        this.finishMobileOverlay();
        if (this.mobileMapDotNet) {
            this.mobileMapDotNet.invokeMethodAsync("CloseMobileMapFromHistory").catch(error => {
                console.error("Could not close the university map after browser navigation.", error);
            });
        }
    },

    handleMobileMapKeydown: function (event) {
        if (!this.mobileMapOpen || event.key !== "Escape") return;
        event.preventDefault();
        const historyToken = this.mobileMapHistoryToken;
        if (history.state && history.state.__degaCampusMapOverlay === historyToken) {
            history.back();
        } else {
            this.finishMobileOverlay();
            if (this.mobileMapDotNet) {
                this.mobileMapDotNet.invokeMethodAsync("CloseMobileMapFromHistory").catch(error => {
                    console.error("Could not close the university map from the keyboard.", error);
                });
            }
        }
    },

    finishMobileOverlay: function () {
        this.mobileMapOpen = false;
        document.body.classList.remove("dega-map-overlay-open");
        this.mapPointers.clear();
        this.mapGesture = null;
        if (this.mapStage) {
            this.mapStage.style.transform = "";
            this.mapStage.style.touchAction = "";
            this.mapStage.style.removeProperty("--map-pin-scale");
            this.mapStage.style.removeProperty("--map-pin-hover-scale");
        }

        const saved = this.mobileMapScrollState;
        this.mobileMapScrollState = null;
        if (saved) {
            const body = document.body;
            const root = document.documentElement;
            root.style.overflow = saved.rootOverflow;
            body.style.position = saved.body.position;
            body.style.top = saved.body.top;
            body.style.left = saved.body.left;
            body.style.right = saved.body.right;
            body.style.width = saved.body.width;
            body.style.overflow = saved.body.overflow;
        }

        const scrollRestoration = this.mobileMapHistoryScrollRestoration;
        this.mobileMapHistoryScrollRestoration = null;
        requestAnimationFrame(() => {
            if (saved) {
                const root = document.documentElement;
                const scrollBehavior = root.style.scrollBehavior;
                root.style.scrollBehavior = "auto";
                window.scrollTo(saved.x, saved.y);
                root.style.scrollBehavior = scrollBehavior;
            }
            if (scrollRestoration !== null) history.scrollRestoration = scrollRestoration;
        });
    },

    disposeMobileOverlay: function () {
        if (this.mobileMapOpen) this.finishMobileOverlay();
        if (this.mobileMapHistoryToken && history.state && history.state.__degaCampusMapOverlay === this.mobileMapHistoryToken) {
            const state = { ...history.state };
            delete state.__degaCampusMapOverlay;
            history.replaceState(state, "", location.href);
        }
        if (this.overlayListeners) {
            window.removeEventListener("popstate", this.overlayListeners.popstate);
            window.removeEventListener("keydown", this.overlayListeners.keydown);
            this.overlayListeners = null;
        }
        if (this.mapStage && this.mapListeners) {
            Object.entries(this.mapListeners).forEach(([eventName, listener]) => {
                this.mapStage.removeEventListener(eventName, listener);
            });
        }
        this.mapStage = null;
        this.mapFrame = null;
        this.mapListeners = null;
        this.mobileMapDotNet = null;
    },

    ensureMapCanvas: function () {
        const stage = document.querySelector(".campus-map-stage");
        if (!stage) return;

        if (stage !== this.mapStage) {
            if (this.mapStage && this.mapListeners) {
                Object.entries(this.mapListeners).forEach(([eventName, listener]) => {
                    this.mapStage.removeEventListener(eventName, listener);
                });
            }
            this.mapStage = stage;
            this.mapFrame = stage.closest(".campus-map-frame");
            this.mapListeners = {
                pointerdown: event => this.handleMapPointerDown(event),
                pointermove: event => this.handleMapPointerMove(event),
                pointerup: event => this.handleMapPointerEnd(event),
                pointercancel: event => this.handleMapPointerEnd(event),
                click: event => this.handleMapClick(event),
                wheel: event => this.handleMapWheel(event)
            };
            Object.entries(this.mapListeners).forEach(([eventName, listener]) => {
                this.mapStage.addEventListener(eventName, listener, eventName === "click" ? true : eventName === "wheel" ? { passive: false } : false);
            });
            this.mapCampusId = null;
        }

        const campusId = stage.dataset.campus || "";
        if (campusId !== this.mapCampusId) {
            this.mapCampusId = campusId;
            this.mapScale = 1;
            this.mapOffsetX = 0;
            this.mapOffsetY = 0;
        }

        if (this.mobileMapOpen && window.matchMedia("(max-width: 820px)").matches) {
            stage.style.touchAction = "none";
            this.applyMapTransform();
        } else {
            stage.style.transform = "";
            stage.style.touchAction = "";
            stage.style.removeProperty("--map-pin-scale");
            stage.style.removeProperty("--map-pin-hover-scale");
        }
    },

    applyMapTransform: function () {
        if (!this.mapStage || !this.mapFrame) return;
        const maxX = Math.max(0, (this.mapStage.offsetWidth * this.mapScale - this.mapFrame.clientWidth) / 2);
        const maxY = Math.max(0, (this.mapStage.offsetHeight * this.mapScale - this.mapFrame.clientHeight) / 2);
        this.mapOffsetX = Math.max(-maxX, Math.min(maxX, this.mapOffsetX));
        this.mapOffsetY = Math.max(-maxY, Math.min(maxY, this.mapOffsetY));
        this.mapStage.style.setProperty("--map-pin-scale", String(1 / this.mapScale));
        this.mapStage.style.setProperty("--map-pin-hover-scale", String(1.15 / this.mapScale));
        this.mapStage.style.transform = `translate3d(${this.mapOffsetX}px, ${this.mapOffsetY}px, 0) scale(${this.mapScale})`;
    },

    fitMobileMapToFrame: function () {
        if (!this.mapStage || !this.mapFrame) return;
        const widthScale = this.mapFrame.clientWidth / this.mapStage.offsetWidth;
        const heightScale = this.mapFrame.clientHeight / this.mapStage.offsetHeight;
        this.mapScale = Math.min(5, Math.max(1, widthScale, heightScale) * 1.25);
        this.mapOffsetX = 0;
        this.mapOffsetY = 0;
        this.applyMapTransform();
    },

    zoomMobileMap: function (factor) {
        if (!this.mobileMapOpen || !Number.isFinite(factor) || factor <= 0) return;
        const previousScale = this.mapScale;
        this.mapScale = Math.max(1, Math.min(5, this.mapScale * factor));
        const ratio = this.mapScale / previousScale;
        this.mapOffsetX *= ratio;
        this.mapOffsetY *= ratio;
        this.applyMapTransform();
    },

    resetMobileMapView: function () {
        if (!this.mobileMapOpen) return;
        this.fitMobileMapToFrame();
    },

    handleMapPointerDown: function (event) {
        if (!this.mobileMapOpen || !window.matchMedia("(max-width: 820px)").matches) return;
        if (event.target.closest(".map-pin, .map-cloud, .mobile-map-controls")) return;
        if (event.pointerType === "mouse" && event.button !== 0) return;

        event.preventDefault();
        this.mapStage.setPointerCapture(event.pointerId);
        this.mapPointers.set(event.pointerId, { x: event.clientX, y: event.clientY });

        if (this.mapPointers.size === 1) {
            this.mapGesture = {
                type: "pan",
                startX: event.clientX,
                startY: event.clientY,
                originX: this.mapOffsetX,
                originY: this.mapOffsetY,
                moved: false
            };
        } else if (this.mapPointers.size === 2) {
            const points = [...this.mapPointers.values()];
            const midpoint = { x: (points[0].x + points[1].x) / 2, y: (points[0].y + points[1].y) / 2 };
            const frameRect = this.mapFrame.getBoundingClientRect();
            const centerX = frameRect.left + this.mapFrame.clientWidth / 2;
            const centerY = frameRect.top + this.mapFrame.clientHeight / 2;
            this.mapGesture = {
                type: "pinch",
                startDistance: Math.hypot(points[0].x - points[1].x, points[0].y - points[1].y),
                startScale: this.mapScale,
                startX: this.mapOffsetX,
                startY: this.mapOffsetY,
                centerX,
                centerY,
                anchorX: (midpoint.x - centerX - this.mapOffsetX) / this.mapScale,
                anchorY: (midpoint.y - centerY - this.mapOffsetY) / this.mapScale,
                moved: false
            };
        }
    },

    handleMapPointerMove: function (event) {
        if (!this.mobileMapOpen || !this.mapPointers.has(event.pointerId)) return;
        event.preventDefault();
        this.mapPointers.set(event.pointerId, { x: event.clientX, y: event.clientY });

        if (this.mapPointers.size === 1 && this.mapGesture && this.mapGesture.type === "pan") {
            const deltaX = event.clientX - this.mapGesture.startX;
            const deltaY = event.clientY - this.mapGesture.startY;
            if (Math.abs(deltaX) > 4 || Math.abs(deltaY) > 4) this.mapGesture.moved = true;
            this.mapOffsetX = this.mapGesture.originX + deltaX;
            this.mapOffsetY = this.mapGesture.originY + deltaY;
        } else if (this.mapPointers.size === 2 && this.mapGesture && this.mapGesture.type === "pinch") {
            const points = [...this.mapPointers.values()];
            const distance = Math.hypot(points[0].x - points[1].x, points[0].y - points[1].y);
            const midpoint = { x: (points[0].x + points[1].x) / 2, y: (points[0].y + points[1].y) / 2 };
            this.mapScale = Math.max(1, Math.min(5, this.mapGesture.startScale * distance / Math.max(1, this.mapGesture.startDistance)));
            this.mapOffsetX = midpoint.x - this.mapGesture.centerX - this.mapGesture.anchorX * this.mapScale;
            this.mapOffsetY = midpoint.y - this.mapGesture.centerY - this.mapGesture.anchorY * this.mapScale;
            if (Math.abs(distance - this.mapGesture.startDistance) > 4) this.mapGesture.moved = true;
        }

        this.applyMapTransform();
    },

    handleMapPointerEnd: function (event) {
        if (!this.mapPointers.has(event.pointerId)) return;
        this.mapPointers.delete(event.pointerId);
        if (this.mapGesture && this.mapGesture.moved) this.mapSuppressClickUntil = Date.now() + 400;

        if (this.mapPointers.size === 1) {
            const remaining = [...this.mapPointers.values()][0];
            this.mapGesture = {
                type: "pan",
                startX: remaining.x,
                startY: remaining.y,
                originX: this.mapOffsetX,
                originY: this.mapOffsetY,
                moved: true
            };
        } else {
            this.mapGesture = null;
        }
    },

    handleMapClick: function (event) {
        if (event.target.closest(".map-pin")) return;
        if (Date.now() >= this.mapSuppressClickUntil) return;
        event.preventDefault();
        event.stopPropagation();
        event.stopImmediatePropagation();
    },

    handleMapWheel: function (event) {
        if (!this.mobileMapOpen) return;
        event.preventDefault();
        this.zoomMobileMap(event.deltaY < 0 ? 1.12 : 0.9);
    },

    handleMapViewportResize: function () {
        if (this.mobileMapOpen && !window.matchMedia("(max-width: 820px)").matches) {
            const historyToken = this.mobileMapHistoryToken;
            const scrollRestoration = this.mobileMapHistoryScrollRestoration;
            this.finishMobileOverlay();
            this.restoreMobileMapFocus();
            this.backFromMobileMap(historyToken, scrollRestoration);
            if (this.mobileMapDotNet) {
                this.mobileMapDotNet.invokeMethodAsync("CloseMobileMapFromHistory").catch(error => {
                    console.error("Could not close the mobile map after resizing to desktop.", error);
                });
            }
            return;
        }

        this.positionEventCloud();
        if (this.mobileMapOpen) this.ensureMapCanvas();
    },

    init: function () {
        if (this.initialized) return;
        const reposition = () => window.degaCampusMap.handleMapViewportResize();
        window.addEventListener("resize", reposition);
        window.addEventListener("scroll", reposition, true);
        this.initialized = true;
    }
};
window.degaCampusMap.init();

window.degaAnimations = {
    moveNavIndicator: function (index) {
        const indicator = document.getElementById('sidebar-active-indicator');
        if (indicator) {
            const itemHeight = 44 + 6;
            indicator.style.transform = `translateY(${index * itemHeight}px)`;
        }
    },

    triggerPageExit: async function () {
        const container = document.getElementById('page-content-host');
        if (!container) return;

        const items = Array.from(container.children);
        items.reverse().forEach((el, idx) => {
            el.style.transitionDelay = `${idx * 45}ms`;
        });
        container.classList.add('stagger-exit');

        await new Promise(r => setTimeout(r, items.length * 45 + 220));
    },

    triggerPageEnter: function () {
        const container = document.getElementById('page-content-host');
        if (!container) return;

        container.classList.remove('stagger-exit');
        const items = Array.from(container.children);
        items.forEach((el, idx) => {
            el.style.transitionDelay = '0ms';
            el.style.animationDelay = `${idx * 55}ms`;
        });
        container.classList.remove('stagger-enter');
        void container.offsetWidth;
        container.classList.add('stagger-enter');
    }
};

window.degaNotify = async function (title, body) {
    if (!("Notification" in window)) return;
    try {
        if (Notification.permission === "default") {
            await Notification.requestPermission();
        }
        if (Notification.permission === "granted") {
            new Notification(title, {
                body: body,
                icon: "/images/logo/logo-dt.png"
            });
        }
    } catch (error) {
        console.debug("Browser notification was not shown", error);
    }
};

window.degaPush = {
    init: async function () {
        try {
            if (!("serviceWorker" in navigator)) return;
            const registration = await navigator.serviceWorker.ready;
            const subscription = await registration.pushManager.getSubscription();
            const button = document.querySelector(".push-action");
            if (button && subscription) {
                button.textContent = "Отключить push";
                button.setAttribute("aria-pressed", "true");
                button.title = "Отключить push-уведомления";
            }
        } catch (error) { console.debug("Could not restore push state", error); }
    },
    toggle: async function (button) {
        if (!button || button.dataset.busy === "1") return false;
        button.dataset.busy = "1";
        button.disabled = true;
        const original = button.textContent;
        try {
            if (!window.isSecureContext && location.hostname !== "localhost")
                throw new Error("Для push-уведомлений нужен HTTPS.");
            if (!("serviceWorker" in navigator) || !("PushManager" in window) || !("Notification" in window))
                throw new Error("Этот браузер не поддерживает push-уведомления.");

            // This function is called by the button's native onclick, so the
            // permission prompt runs inside the original user activation.
            if (Notification.permission === "default") {
                const permission = await Notification.requestPermission();
                if (permission !== "granted") throw new Error("Разрешение на уведомления не выдано.");
            } else if (Notification.permission === "denied") {
                throw new Error("Уведомления запрещены в настройках браузера. Разрешите их для этой страницы.");
            }

            const registration = await navigator.serviceWorker.register("/sw.js");
            await navigator.serviceWorker.ready;
            let subscription = await registration.pushManager.getSubscription();

            if (subscription) {
                const response = await fetch("/api/push/unsubscribe", {
                    method: "POST", credentials: "same-origin",
                    headers: { "Content-Type": "application/json" },
                    body: JSON.stringify({ endpoint: subscription.endpoint })
                });
                if (!response.ok) throw new Error(`Не удалось отключить push (HTTP ${response.status}).`);
                await subscription.unsubscribe();
                button.textContent = "Включить push";
                button.setAttribute("aria-pressed", "false");
                button.title = "Включить push-уведомления";
                return false;
            }

            const keyResponse = await fetch("/api/push/public-key", { credentials: "same-origin", cache: "no-store" });
            if (!keyResponse.ok) throw new Error(`Сервер не отдал ключ push (HTTP ${keyResponse.status}).`);
            const keyData = await keyResponse.json();
            if (!keyData.configured || !keyData.publicKey)
                throw new Error(keyData.message || "Push не настроен на сервере: добавьте корректную пару Push:PublicKey и Push:PrivateKey.");

            subscription = await registration.pushManager.subscribe({
                userVisibleOnly: true,
                applicationServerKey: window.degaPush.toUint8Array(keyData.publicKey)
            });
            const json = subscription.toJSON();
            const response = await fetch("/api/push/subscriptions", {
                method: "POST", credentials: "same-origin",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ endpoint: json.endpoint, p256dh: json.keys?.p256dh, auth: json.keys?.auth })
            });
            if (!response.ok) {
                await subscription.unsubscribe();
                if (response.status === 401) throw new Error("Сначала войдите в учётную запись.");
                throw new Error(`Не удалось сохранить подписку (HTTP ${response.status}).`);
            }
            button.textContent = "Отключить push";
            button.setAttribute("aria-pressed", "true");
            button.title = "Отключить push-уведомления";
            return false;
        } catch (error) {
            console.error("Push subscription failed", error);
            alert(error?.message || String(error));
            return false;
        } finally {
            button.dataset.busy = "0";
            button.disabled = false;
            if (button.textContent === "Подключаем…") button.textContent = original;
        }
    },
    toUint8Array: function (base64String) {
        // VAPID public keys are Base64URL, usually without padding. Configuration
        // values are often copied with whitespace, quotes or a Base64 prefix.
        let value = String(base64String ?? "").trim();
        value = value.replace(/^['\"]|['\"]$/g, "").replace(/^base64:/i, "");
        value = value.replace(/[\r\n\t ]/g, "").replace(/-/g, "+").replace(/_/g, "/").replace(/=+$/g, "");
        if (!value || !/^[A-Za-z0-9+/]+$/.test(value) || value.length % 4 === 1) {
            throw new Error("Некорректный Push:PublicKey. Укажите публичный VAPID-ключ в формате Base64URL (без кавычек и переносов строк).");
        }
        const raw = atob(value + "=".repeat((4 - (value.length % 4)) % 4));
        const bytes = Uint8Array.from(raw, char => char.charCodeAt(0));
        if (bytes.length !== 65 || bytes[0] !== 4) {
            throw new Error("Некорректный VAPID public key: ожидается 65-байтовый uncompressed P-256 ключ.");
        }
        return bytes;
    }
};

if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", () => window.degaPush.init());
else window.degaPush.init();

window.degaAvatarCrop = (() => {
    const states = new WeakMap();
    const canvasSize = 512;

    function dimensions(state) {
        return {
            width: state.image.naturalWidth * state.baseScale * state.zoom,
            height: state.image.naturalHeight * state.baseScale * state.zoom
        };
    }

    function constrain(canvas, state) {
        const size = dimensions(state);
        state.x = Math.min(0, Math.max(canvas.width - size.width, state.x));
        state.y = Math.min(0, Math.max(canvas.height - size.height, state.y));
    }

    function draw(canvas, state) {
        const context = canvas.getContext("2d");
        if (!context) return false;

        const size = dimensions(state);
        context.clearRect(0, 0, canvas.width, canvas.height);
        context.fillStyle = "#fff";
        context.fillRect(0, 0, canvas.width, canvas.height);
        context.drawImage(state.image, state.x, state.y, size.width, size.height);
        return true;
    }

    function bindDragging(canvas, state) {
        canvas.onpointerdown = event => {
            state.drag = {
                pointerId: event.pointerId,
                clientX: event.clientX,
                clientY: event.clientY,
                x: state.x,
                y: state.y
            };
            canvas.setPointerCapture(event.pointerId);
        };
        canvas.onpointermove = event => {
            if (!state.drag || state.drag.pointerId !== event.pointerId) return;
            const rect = canvas.getBoundingClientRect();
            const scale = canvas.width / rect.width;
            state.x = state.drag.x + (event.clientX - state.drag.clientX) * scale;
            state.y = state.drag.y + (event.clientY - state.drag.clientY) * scale;
            constrain(canvas, state);
            draw(canvas, state);
        };
        canvas.onpointerup = event => {
            if (state.drag?.pointerId !== event.pointerId) return;
            state.drag = null;
            if (canvas.hasPointerCapture(event.pointerId)) canvas.releasePointerCapture(event.pointerId);
        };
        canvas.onpointercancel = () => {
            state.drag = null;
        };
    }

    return {
        initializeFromStream: async function (canvas, streamReference, contentType) {
            const imageData = await streamReference.arrayBuffer();
            const objectUrl = URL.createObjectURL(new Blob([imageData], { type: contentType }));
            states.delete(canvas);
            return new Promise(resolve => {
                const image = new Image();
                image.onload = () => {
                    URL.revokeObjectURL(objectUrl);
                    if (!image.naturalWidth || !image.naturalHeight ||
                        image.naturalWidth * image.naturalHeight > 40000000) {
                        resolve(false);
                        return;
                    }

                    canvas.width = canvasSize;
                    canvas.height = canvasSize;
                    const baseScale = Math.max(canvasSize / image.naturalWidth, canvasSize / image.naturalHeight);
                    const state = { image, baseScale, zoom: 1, x: 0, y: 0, drag: null };
                    const size = dimensions(state);
                    state.x = (canvasSize - size.width) / 2;
                    state.y = (canvasSize - size.height) / 2;
                    states.set(canvas, state);
                    bindDragging(canvas, state);
                    resolve(draw(canvas, state));
                };
                image.onerror = () => {
                    URL.revokeObjectURL(objectUrl);
                    resolve(false);
                };
                image.src = objectUrl;
            });
        },

        setZoom: function (canvas, zoom) {
            const state = states.get(canvas);
            if (!state || !Number.isFinite(zoom)) throw new Error("Avatar cropper is not initialized.");

            const previousSize = dimensions(state);
            const focusX = (canvas.width / 2 - state.x) / previousSize.width;
            const focusY = (canvas.height / 2 - state.y) / previousSize.height;
            state.zoom = Math.max(1, Math.min(3, zoom));
            const nextSize = dimensions(state);
            state.x = canvas.width / 2 - focusX * nextSize.width;
            state.y = canvas.height / 2 - focusY * nextSize.height;
            constrain(canvas, state);
            draw(canvas, state);
        },

        dispatchCroppedFile: function (canvas, inputId) {
            const state = states.get(canvas);
            if (!state || !draw(canvas, state)) throw new Error("Avatar cropper is not initialized.");
            const input = document.getElementById(inputId);
            if (!(input instanceof HTMLInputElement) || input.type !== "file")
                throw new Error("Cropped avatar input is not available.");

            return new Promise((resolve, reject) => {
                canvas.toBlob(blob => {
                    if (!blob) {
                        reject(new Error("Could not encode cropped avatar."));
                        return;
                    }

                    try {
                        const transfer = new DataTransfer();
                        transfer.items.add(new File([blob], "avatar-crop.jpg", { type: "image/jpeg" }));
                        input.files = transfer.files;
                        input.dispatchEvent(new Event("change", { bubbles: true }));
                        resolve();
                    } catch (error) {
                        reject(error);
                    }
                }, "image/jpeg", 0.92);
            });
        }
    };
})();
