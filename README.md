# Elwark.Billing

Сервис платежей Elwark на .NET 11. Работают запуск API и Worker, миграция PostgreSQL, проверки состояния, политики доступа, каталог, оформление покупки (`CheckoutService` на внутреннем gRPC-порту) и тестовая страница оплаты. События провайдера и заказы ещё не реализованы: кнопки страницы пока ничего не меняют.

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
| `Billing__Providers__Fake__Enabled` | По умолчанию выключено. Значение `true` допускается только в Development и Staging. В локальном Compose включено |
| `Billing__PublicOrigin` | Публичный origin сервиса, из него строится адрес тестовой страницы оплаты. Обязателен при включённом тестовом провайдере, вне Development только HTTPS |
| `Billing__Products__<n>__Id`, `__ClientId`, `__ReturnOrigins__<m>` | Продукты: идентификатор, клиент Identity и разрешённые origin для `return_url`. Вне Development только HTTPS. Без записей `CheckoutService` никого не пускает |
| `Timeout__GrpcCheckoutSeconds` | Бюджет методов `CheckoutService`, по умолчанию 20 секунд |
| `Maintenance__Endpoint` | Worker: адрес внутреннего gRPC-порта Api. Вне Development только HTTPS |
| `Maintenance__RootCertificatePem` | Worker: корневой сертификат в PEM, если сертификат gRPC выпущен частным центром. Необязателен. Заменяет системное доверие только для вызовов Api, проверки имени и цепочки остаются |
| `MachineTokens__Endpoint` | Worker: HTTPS-адрес выдачи токенов Identity |
| `MachineTokens__ClientSecret` | Worker: секрет клиента `elwark.billing.worker`, тот же, что `Oidc__Clients__BillingWorker__ClientSecret` в Identity |
| `MachineTokens__ClientId` | Всегда `elwark.billing.worker`, другое значение не принимается |
| `Worker__ClearExpiredCheckoutUrlsInterval` | Период очистки просроченных ссылок оплаты, по умолчанию `00:05:00` |

`CheckoutService` требует машинный токен продукта: аудитория `billing`, scope `billing.checkout`, `gty=client_credentials`, `sub` равен `client_id`, без `act`. Продукт видит, покупает и читает только своё. В Development миграция добавляет тестовую позицию `folio.pro.v1.seats-1`, не меняя существующие записи.

API принимает подписанные ES384 токены доступа с опубликованным `kid`. Политика чтения чеков требует клиента `elwark.identity.api`, аудиторию `billing` и scope `billing.receipts.read`. Для делегированных вызовов Backoffice подготовлены аудитория `billing-admin` и scopes `billing.admin.read`, `billing.admin.write`. Чтение доступно ролям `billing.viewer` и `billing.admin`, запись только `billing.admin`. Выдача этих делегированных токенов в Identity и административные методы Billing остаются частью интеграции L6.

## Фоновые задания

Worker вызывает `elwark.billing.maintenance.v1.BillingMaintenanceService` на внутреннем порту Api с токеном Identity (аудитория `billing-maintenance`, scope `billing.maintenance`). Сейчас есть одно задание: `ClearExpiredCheckoutUrls` удаляет ссылки оплаты просроченных checkout, сохраняя строку, ключ идемпотентности и статус. Api берёт строки порциями через `FOR UPDATE SKIP LOCKED`, поэтому реплик Api может быть несколько. Методы `DeliverBillingEvents` и `ProcessProviderEvents` появятся вместе с конвейером событий (Billing-004), пока Api отвечает на них `Unimplemented`. Один вызов удаляет не больше 100 000 ссылок и возвращает их число, остаток забирает следующий запуск. На статус `Unavailable` Worker повторяет вызов ещё дважды, через 2 и 4 секунды, в пределах общего срока вызова. Если Api отклонил токен, Worker забывает его и запрашивает новый на следующем запуске. Сбой задания пишется в журнал именем задания и статусом, следующий запуск идёт по расписанию.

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
- По умолчанию выбрано окружение Production. Для тестовой конфигурации используйте `environment=Staging` и `fakeEnabled=true`. Продукты задаются списком `products` с полями `id`, `clientId`, `returnOrigins`. Список обязателен в любом окружении, и у каждого продукта должен быть хотя бы один `returnOrigins`, иначе шаблон не рендерится. Хосты origin записываются в ASCII (для национальных доменов — punycode).
