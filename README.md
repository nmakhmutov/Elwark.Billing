# Elwark.Billing

Сервис платежей Elwark на .NET 11. Работают запуск API и Worker, миграция PostgreSQL, проверки состояния, политики доступа, каталог, оформление покупки (`CheckoutService` на внутреннем gRPC-порту), приём событий провайдера, заказы, возвраты, чеки (`ReceiptsService` на внутреннем gRPC-порту) и тестовая страница оплаты. События покупки и возврата доставляются продуктам из таблицы `outbox` по gRPC.

## Локальный запуск

Из корня репозитория с инициализированным `contracts/proto` и запущенным Docker Compose v2 выполните одну команду.

```sh
timeout 900 docker compose up --build --wait --wait-timeout 120
```

Compose запускает PostgreSQL 18, применяет миграцию отдельным процессом и ждёт готовности API и Worker; Worker стартует после того, как API стал готов. База доступна только через общий Unix-сокет контейнеров. Identity для запуска не нужна: пока она недоступна, задания Worker завершаются с предупреждением в журнале, а готовность сохраняется. Чтобы Worker запрашивал токены, задайте `BILLING_IDENTITY_TOKEN_ENDPOINT` и `BILLING_WORKER_CLIENT_SECRET`. С локальной Identity на сертификате разработчика запрос токена всё равно не пройдёт, пока контейнер Worker не доверяет этому сертификату: отдельной настройки корня для выдачи токенов нет, а Compose сертификат в контейнер не добавляет. Остановка через `timeout 60 docker compose down` сохраняет том базы.

| Сервис | Проверка готовности | Что проверяется |
|---|---|---|
| API | [localhost:5080/readyz](http://127.0.0.1:5080/readyz) | Доступна БД и нет неприменённых миграций |
| Worker | [localhost:5082/readyz](http://127.0.0.1:5082/readyz) | Состояние планировщика Quartz |

На тех же портах `/healthz` проверяет процесс. Ответы проверок содержат только `Healthy` или `Unhealthy`. Публичный HTTP-порт Api — 8080, внутренний gRPC-порт — 8081; запрос не на тот порт получает 404. Вне Development внутренний порт принимает только TLS 1.3. Порт `127.0.0.1:5081` выделен для локального gRPC по HTTP/2. Бизнес-методы подключаются поэтапно. Внутренние вызовы в Kubernetes используют TLS 1.3.

## Конфигурация

| Переменная | Назначение |
|---|---|
| `ConnectionStrings__PostgreSQL` | Строка подключения Npgsql для Api и миграции. Worker базы не использует |
| `Persistence__RootCertificatePem` | Корневой сертификат PostgreSQL в PEM. Обязателен вне Development и Ci, включает `SSL Mode=VerifyFull` |
| `Billing__Identity__Authority` | HTTPS-адрес издателя токенов. Для Compose задаётся через `BILLING_IDENTITY_AUTHORITY`, по умолчанию `https://host.docker.internal:5001` |
| `Network__PublicHost` | Имя публичного хоста Api без схемы и порта. Обязательно вне Development |
| `Network__GrpcAllowedHosts` | Имена, по которым вызывают внутренний gRPC-порт, через запятую. Обязательны вне Development |
| `Network__PublicPort`, `Network__GrpcPort` | Порты, по умолчанию 8080 и 8081. Должны совпадать с `Kestrel__Endpoints__*`, иначе Api не запустится |
| `Ingress__Mode`, `Ingress__KnownProxies`, `Ingress__KnownNetworks` | По умолчанию `Direct`. За доверенным прокси задайте `TrustedProxy` и адреса или сети прокси |
| `Timeout__*`, `RateLimit__*`, `RequestLimit__*`, `Health__*` | Бюджеты запросов и проверок. Значения по умолчанию рабочие |
| `RateLimit__Receipts__Burst`, `__RequestsPerMinute` | Отдельный бюджет `ReceiptsService`, по умолчанию 600 и 1200. Identity вызывает его за всех пользователей одним клиентом, поэтому бюджет общий; отказ пишется в журнал уровнем Warning |
| `Billing__Providers__Fake__Enabled` | По умолчанию выключено. Значение `true` допускается только в Development и Staging. В локальном Compose включено |
| `Billing__Providers__Fake__WebhookSecret` | Секрет подписи вебхука тестового провайдера, не короче 32 символов. Пока не задан, `POST /webhooks/fake` отвечает 404. Для Compose задаётся через `BILLING_FAKE_WEBHOOK_SECRET` |
| `RequestLimit__WebhookBodyBytes` | Предел тела вебхука, по умолчанию 131072 |
| `RequestLimit__WebhookUploads`, `__WebhookUploadsPerNetwork`, `__WebhookEvents` | Одновременные загрузки вебхуков всего и с одной сети и одновременная обработка принятых событий: по умолчанию 8, 2 и 4 |
| `Timeout__WebhookBodySeconds` | Срок чтения тела вебхука, по умолчанию 3 секунды; задавайте заметно меньше `Timeout__WebhookSeconds` (10). По истечении ответ 408, место приёма освобождается |
| `Billing__PublicOrigin` | Публичный origin сервиса, из него строится адрес тестовой страницы оплаты. Обязателен при включённом тестовом провайдере, вне Development только HTTPS |
| `Billing__Products__<n>__Id`, `__ClientId`, `__ReturnOrigins__<m>` | Продукты: идентификатор, клиент Identity и разрешённые origin для `return_url`. Вне Development только HTTPS. Служебные клиенты (`elwark.identity.api`, `elwark.backoffice.web`, `elwark.billing.worker`, `elwark.billing.api`) продуктом быть не могут. Без записей `CheckoutService` никого не пускает |
| `Billing__Products__<n>__EventsEndpoint` | Адрес `BillingEventsService` продукта (только схема, хост и порт). Вне Development только HTTPS. Без него события продукта остаются в `outbox`, а Api предупреждает об этом не чаще раза в час |
| `Billing__Products__<n>__EventsScope` | Scope токена, с которым Billing вызывает продукт. Обязателен вместе с `EventsEndpoint` и у каждого такого продукта свой |
| `Billing__Products__<n>__EventsRootCertificatePem` | Корневой сертификат в PEM, если сертификат продукта выпущен частным центром. Необязателен, заменяет системное доверие только для этого продукта |
| `MachineTokens__Endpoint`, `__ClientSecret` | Api: HTTPS-адрес выдачи токенов Identity и секрет клиента `elwark.billing.api`. Обязательны, если хотя бы у одного продукта задан `EventsEndpoint` |
| `Worker__DeliverBillingEventsInterval` | Период доставки событий продуктам, по умолчанию `00:00:30` |
| `Timeout__GrpcCheckoutSeconds` | Бюджет методов `CheckoutService`, по умолчанию 20 секунд |
| `Maintenance__Endpoint` | Worker: адрес внутреннего gRPC-порта Api. Вне Development только HTTPS |
| `Maintenance__RootCertificatePem` | Worker: корневой сертификат в PEM, если сертификат gRPC выпущен частным центром. Необязателен. Заменяет системное доверие только для вызовов Api, проверки имени и цепочки остаются |
| `MachineTokens__Endpoint` | Worker: HTTPS-адрес выдачи токенов Identity |
| `MachineTokens__ClientSecret` | Worker: секрет клиента `elwark.billing.worker`, тот же, что `Oidc__Clients__BillingWorker__ClientSecret` в Identity |
| `MachineTokens__ClientId` | Всегда `elwark.billing.worker`, другое значение не принимается |
| `Worker__ClearExpiredCheckoutUrlsInterval` | Период очистки просроченных ссылок оплаты, по умолчанию `00:05:00` |
| `Worker__ProcessProviderEventsInterval` | Период повторной обработки событий провайдера, по умолчанию `00:01:00` |

`CheckoutService` требует машинный токен продукта: аудитория `billing`, scope `billing.checkout`, `gty=client_credentials`, `sub` равен `client_id`, без `act`. Продукт видит, покупает и читает только своё. В Development миграция добавляет тестовую позицию `folio.pro.v1.seats-1`, не меняя существующие записи.

`ReceiptsService` (`ListReceipts`, `GetReceipt`) вызывает только Identity и показывает пользователю его покупки из всех продуктов. Чек — это заказ, по которому прошла оплата, в том числе позже возвращённый или оспоренный (`reversed`); неоплаченные, отклонённые и возвращённые до выдачи заказы чеками не являются. Идентификатор чека равен идентификатору заказа. Токен не содержит пользователя, поэтому каждый запрос фильтруется по `account_id` из запроса, а чужой чек отвечает `NotFound`, как неизвестный. Список идёт от новых покупок к старым, `page.limit` по умолчанию 25 и не больше 100. `receipt_url` пока не заполняется.

API принимает подписанные ES384 токены доступа с опубликованным `kid`. Политика чтения чеков требует клиента `elwark.identity.api`, аудиторию `billing` и scope `billing.receipts.read`. Для делегированных вызовов Backoffice подготовлены аудитория `billing-admin` и scopes `billing.admin.read`, `billing.admin.write`. Чтение доступно ролям `billing.viewer` и `billing.admin`, запись только `billing.admin`. `OperationsService` на внутреннем порту даёт Backoffice предложения, цены, провайдеров, заказы, их платёжные события, ручной возврат, список отложенных на разбор событий и их повторную постановку в очередь. Выдача этих делегированных токенов в Identity остаётся частью интеграции L6.

## Фоновые задания

Worker вызывает `elwark.billing.maintenance.v1.BillingMaintenanceService` на внутреннем порту Api с токеном Identity (аудитория `billing-maintenance`, scope `billing.maintenance`). Первое задание, `ClearExpiredCheckoutUrls`, удаляет ссылки оплаты просроченных checkout, сохраняя строку, ключ идемпотентности и статус. Api берёт строки порциями через `FOR UPDATE SKIP LOCKED`, поэтому реплик Api может быть несколько. Один вызов удаляет не больше 100 000 ссылок и возвращает их число, остаток забирает следующий запуск. На статус `Unavailable` Worker повторяет вызов ещё дважды, через 2 и 4 секунды, в пределах общего срока вызова. Если Api отклонил токен, Worker забывает его и запрашивает новый на следующем запуске. Сбой задания пишется в журнал именем задания и статусом, следующий запуск идёт по расписанию.

Второе задание, `ProcessProviderEvents`, доводит события провайдера, обработка которых не удалась: берёт наступившие порциями под короткую аренду и повторяет с паузой от 1 до 30 минут.

Третье задание, `DeliverBillingEvents`, доставляет продуктам `PurchaseCompleted` и `PurchaseReversed` через `elwark.billing.events.v1.BillingEventsService`.

**Реальная доставка пока не работает:** Identity ещё не выдаёт клиента `elwark.billing.api`, scope событий продуктов (`EventsScope`) и scope `billing.checkout` для вызовов `CheckoutService`. Доставка начнётся только после того, как всё это появится в Identity.

Api берёт наступившие строки `outbox` под аренду на минуту, вызывает продукт вне транзакции и удаляет строку только после ответа OK с тем же `event_id`. Всё остальное, кроме описанного ниже, — повтор с паузой от 1 до 30 минут без предела числа попыток. Постоянный отказ (`InvalidArgument`, `Unimplemented`, `FailedPrecondition`, `OutOfRange`, `NotFound`, `PermissionDenied`, а также событие, которое нельзя перевести в сообщение контракта) пишется в журнал уровнем Error, событие остаётся. Сбой Api после ответа продукта приводит к повторной отправке с тем же `event_id`, поэтому продукт обязан дедуплицировать по нему и по `order_id`.

- **Нет токена** (Identity недоступна или отказала): продукт не вызывался, поэтому его события освобождаются без учёта попытки и без роста паузы, продукт пропускается до следующего запуска, а в журнал идёт одно предупреждение `was not contacted` за запуск.
- **`Unauthenticated`**: токен забывается, событие освобождается без учёта попытки, и следующий запуск повторяет вызов с новым токеном; в текущем запуске продукт больше не вызывается. После `PermissionDenied` токен тоже забывается, но пауза растёт как обычно.
- **Нечитаемая строка** (повреждённое содержимое, неизвестный тип события, содержимое не соответствует колонкам строки): строка не отправляется и не удаляется, повторяется с обычной паузой и пишется в журнал уровнем Error с текстом `cannot be read`, идентификаторами события и заказа. Следующие события этого заказа ждут, остальные заказы и продукты доставляются. Разбирает такую строку оператор.

События одного заказа уходят строго по порядку: следующее не берётся, пока предыдущее лежит в `outbox`. Продукты обслуживаются независимо друг от друга, медленный не задерживает остальных. За запуск (до 60 секунд) каждому продукту отправляется не больше 100 событий порциями по 10, срок вызова — 5 секунд. Если продукт не подтвердил ни одного события порции, до следующего запуска его не вызывают.

Если у продукта с событиями нет адреса или самое старое недоставленное событие старше 15 минут, Api пишет предупреждение с числом событий и возрастом — не чаще раза в час на продукт и причину, пока причина сохраняется; если причина исчезла и появилась снова, предупреждение пишется сразу. Счётчик живёт в памяти, поэтому каждая реплика предупреждает сама и после перезапуска заново. Итоговое сообщение запуска пишется, только если что-то доставлено или ждёт повтора.

Billing вызывает продукт с машинным токеном Identity: `client_credentials`, клиент `elwark.billing.api`, scope из `EventsScope`. Аудиторию этого scope задаёт Identity, аудиторию и scope проверяет продукт. Соединения с продуктами и Worker с Api проверяются пингами HTTP/2 и пересоздаются раз в 5 минут. Локально адрес продукта и секрет задаются через `BILLING_FOLIO_EVENTS_ENDPOINT`, `BILLING_FOLIO_EVENTS_SCOPE`, `BILLING_FOLIO_EVENTS_ROOT_PEM` и `BILLING_API_CLIENT_SECRET`.

## События провайдера

`POST /webhooks/{provider}` на публичном порту проверяет подпись по исходным байтам, сохраняет нормализованное событие и отвечает 200. Тело, подпись и данные плательщика не сохраняются. Тестовый провайдер ждёт заголовки `Fake-Timestamp` (Unix-секунды, допуск 5 минут) и `Fake-Signature` (hex HMAC-SHA256 от строки `<timestamp>.<тело>`) и JSON с полями `id`, `type` (`paid`, `declined`, `refunded`, `chargeback`), `order_id`, `checkout_id`, `item_id`, `amount_minor`, `currency`. 
Возврат, пришедший раньше оплаты, ждёт её в статусе «отложен» (3). Когда заказ появляется, подходящий возврат применяется, а возврат с другой суммой или со ссылкой на другой checkout уходит на проверку с той же причиной, как если бы пришёл после оплаты.

### События на проверке

Статус «на проверке» (4) означает, что Billing сам это событие больше не обрабатывает: строка остаётся в `provider_events` с причиной в `review_reason`, и разбирает её оператор.

| `review_reason` | Причина |
|---|---|
| 1 | Неизвестный checkout |
| 2 | Оплата замещённой попытки |
| 3 | Повторная оплата |
| 4 | Расхождение суммы, валюты или товара |
| 5 | Номер заказа провайдера или ссылка на checkout принадлежат другому заказу |
| 6 | Возврат ждал оплату 7 дней и не дождался. Если оплата всё же придёт, возврат применится и заказ станет возвращённым |
| 7 | 100 неудачных попыток обработки, это около двух суток повторов. Возврат с этой причиной тоже применится к более поздней оплате |
| 8 | Сохранённую строку не удалось прочитать |

Каждый такой переход пишется в журнал сообщением с текстом `requires review`, идентификатором события (поле `StoredEventId` — `id` строки `provider_events`, а не идентификатор провайдера) и причиной: причины 7 и 8 — уровнем Error, остальные — Warning. Ищите в журнале по `requires review`; в базе — `SELECT id, provider_id, review_reason, received_at FROM provider_events WHERE status = 4`.

## Возвраты

Перед вызовом провайдера Billing записывает в заказ время запроса возврата (`orders.refund_requested_at`), поэтому параллельный или повторный вызов второй запрос не отправляет и получает `refund-pending`. Явный отказ провайдера снимает отметку. Если ответа нет, отметка остаётся; повторить запрос можно не раньше чем через минуту и только у провайдера, который считает номер заказа ключом идемпотентности (тестовый провайдер считает).

## Сборка и проверки

Нужны SDK 11.0.100 и Docker для Testcontainers. Проекты используют только схемы из текущего подмодуля `contracts/`.

```sh
timeout 300 dotnet restore Elwark.Billing.slnx
timeout 600 dotnet build Elwark.Billing.slnx -c Release --no-restore
timeout 900 dotnet test Elwark.Billing.slnx -c Release --no-build
timeout 600 dotnet format Elwark.Billing.slnx --no-restore --verify-no-changes
timeout 300 dotnet list Elwark.Billing.slnx package --vulnerable --include-transitive --no-restore
```

## База и развёртывание

Перед запуском реплик один процесс API выполняет `dotnet Billing.Api.dll --migrate-database` и завершается. Серверы сами схему не меняют. Единственная миграция `InitialSchema` создаёт восемь таблиц Billing. Она генерируется командой `dotnet ef migrations add InitialSchema --project src/Billing.Infrastructure -o Persistence/Migrations` и вручную не правится. Worker хранит расписание Quartz в памяти и работает одной репликой.

В [Dockerfile](Dockerfile) есть цели `api` и `worker`. [Helm-чарт](deploy/helm/billing/values.yaml) принимает полные имена образов с тегами в `image.api` и `image.worker`, адрес `identityAuthority`, имя `publicHost` и имена заранее созданных Kubernetes Secrets.

- `connectionSecret` и `migrationSecret` содержат ключи `ConnectionStrings__PostgreSQL` и `Persistence__RootCertificatePem` для Api и задания миграции соответственно. Права на изменение схемы нужны заданию миграции. Worker эти секреты не получает.
- `tlsSecret` содержит `tls.crt` и `tls.key` для внутреннего gRPC. Сертификат должен включать имя сервиса `<release>-api`.
- `workerSecret` содержит `MachineTokens__ClientSecret` и, если сертификат из `tlsSecret` выпущен частным центром, `Maintenance__RootCertificatePem`.
- `identityTokenEndpoint` задаёт HTTPS-адрес выдачи токенов, например `https://identity.example.com/connect/token`. `Maintenance__Endpoint` чарт строит сам: `https://<release>-api:8081`.
- По умолчанию выбрано окружение Production. Для тестовой конфигурации используйте `environment=Staging` и `fakeEnabled=true`. При `fakeEnabled=true` Api работает одной репликой, потому что ключи защиты форм тестовой страницы у каждого экземпляра свои; `fakeWebhookSecret` — необязательное имя Secret с ключом `Billing__Providers__Fake__WebhookSecret`. Продукты задаются списком `products` с полями `id`, `clientId`, `returnOrigins`. Список обязателен в любом окружении, и у каждого продукта должен быть хотя бы один `returnOrigins`, иначе шаблон не рендерится. Хосты origin записываются в ASCII (для национальных доменов — punycode).
- Для доставки событий продукту добавьте в его запись `products` поля `eventsEndpoint` (только HTTPS) и `eventsScope`, при частном центре сертификации — `eventsRootCertificateSecret` с именем Secret с ключом `ca.crt`. Тогда обязательны `identityTokenEndpoint` и `apiSecret` — имя Secret с ключом `MachineTokens__ClientSecret` клиента `elwark.billing.api`.
