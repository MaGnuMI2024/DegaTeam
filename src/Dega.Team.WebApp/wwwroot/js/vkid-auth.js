window.degaVkId = {
    initialize: async function (appId, redirectUrl) {
        const status = document.getElementById("vkid-login-status");
        const container = document.getElementById("vkid-one-tap");
        const showError = function (message) {
            if (status) {
                status.textContent = message;
            }
        };

        if (!window.VKIDSDK || !container) {
            showError("Не удалось загрузить виджет VK ID. Обнови страницу и попробуй снова.");
            return;
        }

        if (container.dataset.vkidInitialized === "true") {
            return;
        }
        container.dataset.vkidInitialized = "true";

        let csrfToken;
        try {
            const tokenResponse = await fetch("/auth/vk-login-token", {
                credentials: "same-origin",
                cache: "no-store"
            });
            if (!tokenResponse.ok) {
                throw new Error("Не удалось подготовить безопасный вход.");
            }
            csrfToken = (await tokenResponse.json()).requestToken;
        } catch (error) {
            showError(error.message || "Не удалось подготовить безопасный вход.");
            return;
        }

        const VKID = window.VKIDSDK;
        VKID.Config.init({
            app: appId,
            redirectUrl: redirectUrl,
            responseMode: VKID.ConfigResponseMode.Callback,
            source: VKID.ConfigSource.LOWCODE,
            scope: "email"
        });

        const oneTap = new VKID.OneTap();
        oneTap.render({
            container: container,
            showAlternativeLogin: true,
            styles: {
                borderRadius: 50
            }
        })
            .on(VKID.WidgetEvents.ERROR, function () {
                showError("Не удалось загрузить виджет VK ID. Попробуй обновить страницу.");
            })
            .on(VKID.OneTapInternalEvents.LOGIN_SUCCESS, function (payload) {
                showError("Подтверждаем вход…");
                VKID.Auth.exchangeCode(payload.code, payload.device_id)
                    .then(async function (authData) {
                        if (!authData || !authData.access_token) {
                            throw new Error("VK ID не вернул токен доступа.");
                        }
                        const response = await fetch("/auth/vk-login", {
                            method: "POST",
                            credentials: "same-origin",
                            headers: {
                                "Content-Type": "application/json",
                                "X-CSRF-TOKEN": csrfToken
                            },
                            body: JSON.stringify({ accessToken: authData.access_token })
                        });
                        const result = await response.json();
                        if (!response.ok) {
                            const errors = {
                                no_email: "VK ID не предоставил email. Разреши доступ к email и попробуй снова.",
                                vkid_not_configured: "Вход через VK ID не настроен. Проверь конфигурацию приложения.",
                                csrf_failed: "Сеанс входа устарел. Обнови страницу и попробуй снова."
                            };
                            throw new Error(errors[result.error] || "Не удалось войти через VK ID. Попробуй снова.");
                        }
                        window.location.assign(result.redirectUrl);
                    })
                    .catch(function (error) {
                        showError(error.message || "Не удалось завершить вход через VK ID.");
                    });
            });
    }
};

const initializeVkIdFromMarkup = function () {
    const container = document.getElementById("vkid-one-tap");
    if (!container || container.dataset.vkidInitialized === "true") {
        return;
    }

    const appId = Number(container.dataset.appId);
    const redirectUrl = container.dataset.redirectUrl;
    if (Number.isInteger(appId) && redirectUrl) {
        window.degaVkId.initialize(appId, redirectUrl);
    }
};

if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", initializeVkIdFromMarkup, { once: true });
} else {
    initializeVkIdFromMarkup();
}
