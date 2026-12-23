# Деплой DegaTeam на Render через Docker

## Render Web Service

1. Создай **Web Service** из репозитория и выбери **Docker**. Dockerfile находится в корне.
2. Создай Persistent Disk и задай Mount Path: `/var/data`. У Render постоянные диски доступны платным Web Services; диск принадлежит одному экземпляру сервиса, поэтому с ним нельзя масштабировать сервис на несколько экземпляров. Для рабочей базы, медиа, Data Protection и VAPID-ключей требуется постоянное хранилище.
3. Не добавляй вручную `PORT`: Render передаёт его сам (значение по умолчанию у Render — `10000`). Контейнер слушает `http://+:${PORT:-8080}`; `8080` — только запасное значение для локального запуска.
4. Не очищай `/var/data` при обычном деплое. При первом запуске контейнер скопирует `/app/seed/dega_dstu.db` на диск, только если `/var/data/dega_dstu.db` ещё не существует. Seed содержит администраторов, но не содержит прикладных записей. Существующую БД контейнер не перезаписывает.
5. В Render задай переменные окружения (значения секретов не коммить в Git):

| Переменная | Назначение |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` (уже задана в Dockerfile) |
| `ConnectionStrings__DefaultConnection` | `Data Source=/var/data/dega_dstu.db` (уже задана в Dockerfile) |
| `Authentication__VKID__AppId` | VK ID App ID; проект сейчас использует VK ID, а не Google OAuth |
| `Authentication__VKID__RedirectUrl` | Публичный HTTPS URL приложения, например `https://<service>.onrender.com/` |
| `Admin__Email` | Необязательно: email существующего пользователя, которому при старте назначается роль Admin |
| `Email__Sender` | Адрес отправителя писем |
| `Email__AppPassword` | Пароль приложения почтового провайдера |
| `Push__PublicKey` | Необязательно, публичный VAPID-ключ; при отсутствии пара генерируется и сохраняется на диске |
| `Push__PrivateKey` | Необязательно, приватный VAPID-ключ той же пары |
| `Push__Subject` | VAPID subject, например `mailto:admin@example.com` |
| `EventMedia__StoragePath` | `/var/data/event-media` (уже задана в Dockerfile) |
| `DataProtection__KeysDirectory` | `/var/data/data-protection-keys` (уже задана в Dockerfile) |
| `Push__KeyStorePath` | `/var/data/vapid-keys.json` (уже задана в Dockerfile) |

`Google OAuth` в текущем исходном проекте не настроен: в коде нет регистрации `AddGoogle` и используются только VK ID. Не задавай фиктивные `Authentication__Google__ClientId/ClientSecret`: они не будут использоваться до добавления Google authentication. Если Google OAuth будет добавлен отдельно, добавятся эти секреты и Google redirect URI.

## Reverse proxy / HTTPS

`Program.cs` обрабатывает `X-Forwarded-For`, `X-Forwarded-Proto` и `X-Forwarded-Host` до HTTPS redirection и authentication. Установлен `ForwardLimit = 1`, поскольку Render ingress является одним доверенным прокси-хопом и выставляет эти заголовки. Это позволяет генерировать HTTPS URL для редиректов и провайдеров входа. Приложение сбрасывает KnownProxies/KnownIPNetworks, потому что адрес ingress не закреплён в конфигурации приложения; это предполагает, что публичный входящий трафик проходит через Render ingress, который формирует authoritative `X-Forwarded-*` заголовки.

## Проверка после первого деплоя

Перед деплоем можно прогнать автономный тест распознавания повторных двойных нажатий (требуется Node.js): `node tests/browser/event-card-gestures.test.cjs`.

- Войти в систему под сохранённым администратором из seed-БД.
- Проверить `GET /` и что Render health/deploy log не показывает ошибку SQLite или миграции.
- Создать тестовое событие, загрузить фото и MP4, перезапустить сервис и убедиться, что файлы сохранились.
- Проверить в браузере на телефоне повторные двойные нажатия: первое добавляет сердце, второе снимает его; отдельные нажатия на кнопки избранного и «О событии» должны работать независимо.
- Проверить HTTPS-редиректы и VK ID callback на публичном домене.

## Обновление существующего сервиса

Если `/var/data/dega_dstu.db` уже существует, контейнер не заменяет её seed-файлом. Для чистого запуска с только администраторами заранее сделай резервную копию существующего файла и только затем удали/переименуй его на постоянном диске Render; при следующем запуске будет восстановлен чистый seed. Не удаляй диск целиком, если на нём есть нужные пользовательские медиа.

См. официальную документацию Render: [Docker](https://render.com/docs/docker), [Web Services и PORT](https://render.com/docs/web-services), [Persistent Disks](https://render.com/docs/disks), а также Microsoft: [Forwarded Headers в ASP.NET Core 10](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0).
