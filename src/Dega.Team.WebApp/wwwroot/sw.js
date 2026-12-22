self.addEventListener("push", event => {
    let data = { title: "DEGA.TEAM", body: "Новое уведомление", url: "/" };
    try { data = event.data ? { ...data, ...event.data.json() } : data; } catch (_) {}
    event.waitUntil(self.registration.showNotification(data.title, {
        body: data.body,
        icon: "/images/logo/logo-dt.png",
        badge: "/images/logo/logo-dt.png",
        data: { url: data.url || "/" }
    }));
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    const url = event.notification.data?.url || "/";
    event.waitUntil(clients.matchAll({ type: "window", includeUncontrolled: true }).then(list => {
        for (const client of list) {
            if ("focus" in client) {
                client.navigate(url);
                return client.focus();
            }
        }
        return clients.openWindow(url);
    }));
});
