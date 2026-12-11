# Elwark.Billing: централизованные платежи

До явной отмены владельцем действует одна актуальная начальная EF-схема для пустой БД: модель, baseline и snapshot обновляются вместе без цепочек только ради совместимости. Существующие базы автоматически не удаляются.

Статус на 2026-12-03: план. Репозиторий `Elwark.Billing` пока содержит старый React/Vite-frontend, не относящийся к целевому сервису; на L1 он удаляется и заменяется сервисом на .NET 11. Порядок — [ROADMAP](../../Elwark.Folio/docs/tasks/ROADMAP.md) (P07, P39–P46, этапы L0–L7). Правила работы агента и инженерный стандарт — [AGENTS.md](../AGENTS.md). Решение владельца о платежах — [07-owner-decisions](../../Elwark.Folio/docs/product/07-owner-decisions.md). Сторона Folio — этапы S1 и S9 [задачи 07](../../Elwark.Folio/docs/tasks/07-server-refactoring.md). Billing входит в первый релиз и обязателен до запуска.

План исполняется автономным агентом: реализация начинается только по команде владельца («выполни L1»); агент выполняет этапы по порядку и останавливается на границе этапа, на открытом вопросе или на внешнем условии.

Подтверждён HEAD `e455a25` старого кабинета.

## Назначение

Один сервис принимает все платежи Elwark: Folio, Fit и будущие продукты. Он скрывает от продуктов особенности платёжных провайдеров. Продукты подключаются к нему одинаково, по gRPC во внутреннем контуре. Identity показывает пользователю все его чеки из Billing.

## Решения владельца

- **2026-12-03, fake-провайдер.** Billing поставляется с адаптером `FakeProvider`. `CreateCheckout` возвращает HTTPS-URL тестовой страницы оплаты самого Billing (минимальная серверно-рендеримая страница) с кнопками «Оплатить», «Отклонить», «Вернуть деньги». Действие порождает нормализованное событие провайдера и проходит тот же конвейер, что вебхук настоящего провайдера: `provider_events` → `orders` → `outbox` → `HandleBillingEvent` (`PurchaseCompleted`/`PurchaseReversed`) в продукте. Fake включается конфигурацией в Development и staging; если он включён в Production, Billing не стартует. Fake используется в интеграционных тестах и в Folio для сквозной проверки покупки лицензии.
- **Роли.** Права на административные операции — роли `billing.admin` и `billing.viewer` из токена Identity (`accounts.roles`). Таблиц ролей в Billing нет. Собственного audit нет: административные действия журналирует Backoffice.
- **Юридические тексты.** Своих документов Billing не держит. Страницы оплаты и чеки ссылаются на `/legal/terms` и `/legal/privacy` Identity.Api; базовый URL Identity берётся из конфигурации.
- **AccountDeleted (минимум до решения L0).** Billing хранит финансовые записи, обязательные по закону, и удаляет или обезличивает персональные связи по решению L0. Подписка на `AccountDeleted` реализуется после решения L0; до него Billing события удаления не обрабатывает и ничего не стирает.

## Граф связей

| Кто | Кого вызывает | Что |
|---|---|---|
| Folio, Fit | Billing | `ListOffers`, `CreateCheckout`, `GetCheckout` |
| Billing | Folio, Fit | `HandleBillingEvent`: `PurchaseCompleted`, `PurchaseReversed` |
| Identity | Billing | `ListReceipts`, `GetReceipt` для раздела «Покупки» |
| Backoffice.Server | Billing | административные API |

AccountId — положительный `bigint` (AccountId Identity), на wire десятичная строка `elwark.common.v1.AccountId`; Guid не используется. Платёжные провайдеры, вебхуки и тестовая страница fake-провайдера — HTTPS.

## Границы ответственности

| Billing владеет | Billing не знает |
|---|---|
| Каталог предложений: SKU, цены по валютам и странам, активность | Что такое лицензия, место, мажорная версия, тариф Fit |
| Провайдеры: адаптеры (включая fake), учётные данные, выбор провайдера для покупки | Email и контакты: получатель — Identity AccountId |
| Сессии оплаты (checkout), заказы, статусы | Как продукт выдаёт доступ |
| Вебхуки провайдеров: проверка подписи, нормализация, повторы | |
| Возвраты и чарджбэки, подписки (продление, отмена) | |
| Чеки и квитанции для Identity и Backoffice | |
| Надёжная доставка событий продуктам | |

Продукт описывает, что продаётся, через атрибуты SKU, например `folio.pro.v1.seats-1` с `{major: 1, seats: 1}`. Billing передаёт атрибуты в событии об оплате, не толкуя их.

## Технологии

.NET 11 (SDK 11.0.100), ASP.NET Core, gRPC, PostgreSQL (EF Core, Npgsql) — как в Identity. Внутренние вызовы — machine identity по общим правилам Identity и Contracts. Снаружи открыты только вебхуки провайдеров, страница возврата после оплаты и тестовая страница fake-провайдера (не в Production). Развёртывание — DigitalOcean Kubernetes, отдельный Helm-чарт сервиса (как у Identity); фоновая работа — Quartz-кластер с захватом строк, любое число реплик безопасно.

## Целевая раскладка репозитория

| Путь | Что |
|---|---|
| `Elwark.Billing.slnx` | Решение |
| `global.json` | SDK 11.0.100, `rollForward: disable` |
| `Directory.Packages.props`, `Directory.Build.props` | Централизованные версии пакетов, общие свойства |
| `src/Billing.Domain` | Агрегаты `Checkout` и `Order`, value objects, типизированные ID, доменные события; без ASP.NET Core, EF Core, Protobuf и внешних SDK |
| `src/Billing.Application` | Команды и запросы (Mediator), порты `I*Store`/`I*Reader`, порты провайдеров, исходы в виде закрытых union |
| `src/Billing.Infrastructure` | EF Core, адаптеры провайдеров (включая fake), клиенты, outbox, `RawSql.cs` |
| `src/Billing.Api` | Host: gRPC-сервисы, вебхуки, страницы fake-провайдера, health; тонкие эндпоинты |
| `src/Billing.Worker` | Host на Quartz (кластер PostgreSQL, захват строк): доставка outbox, повтор вебхуков, очистка; обязателен |
| `tests/Billing.Domain.Tests` | Unit-тесты домена; обязательны |
| `tests/Billing.Application.Tests`, `tests/Billing.Api.Tests` | Тесты сценариев и интеграционные тесты с PostgreSQL (Testcontainers) |
| `contracts/` | Submodule `Elwark.Contracts` на тег; подключает владелец |
| `Dockerfile`, `deploy/helm` | Образ и Helm-чарт для DigitalOcean Kubernetes (по образцу Identity) |
| `.github/workflows/billing.yml` | CI |
| `docs/PLAN.md` | Этот план |

## Контракты

Все proto Billing лежат только в `Elwark.Contracts` (`proto/elwark/<сервис>/…/v1/`). В Billing и продуктах proto не копируются и не пишутся вручную.

| Файл в `Elwark.Contracts` | Сервис | Реализует | Вызывает |
|---|---|---|---|
| `proto/elwark/billing/v1/checkout_service.proto` | `elwark.billing.v1.CheckoutService`: `ListOffers`, `CreateCheckout`, `GetCheckout`, позже `CancelSubscription` | Billing | Folio, Fit |
| `proto/elwark/billing/v1/receipts_service.proto` | `elwark.billing.v1.ReceiptsService`: `ListReceipts`, `GetReceipt` | Billing | Identity |
| `proto/elwark/billing/events/v1/billing_events_service.proto` | `elwark.billing.events.v1.BillingEventsService`: `HandleBillingEvent` (`PurchaseCompleted`, `PurchaseReversed`) | каждый продукт | Billing |
| `proto/elwark/billing/admin/v1/operations_service.proto` | `elwark.billing.admin.v1.OperationsService`: предложения, цены, провайдеры, заказы, ручной возврат | Billing | Backoffice |

- `contracts/` — submodule на опубликованный тег Contracts; C# генерируется при сборке (Grpc.Tools), сгенерированные файлы не коммитятся, сборка не делает `git submodule update --remote`. `git submodule add` и публикацию тега выполняет владелец: агент готовит точные команды и содержимое `.gitmodules` и останавливается .
- Пока тега нет, допустим локальный путь `../Elwark.Contracts` только для прототипа; этап принимается только на теге.
- AccountId, ошибки и machine identity берутся из общих типов Contracts.
- Proto Billing выпущены в Contracts v1.0.x (P10); ревью владельца после L0.

## API

**Продукт → Billing**
- `ListOffers(product, country?)` → SKU, цена, валюта, атрибуты.
- `CreateCheckout(account_id, sku, idempotency_key, return_url)` → `checkout_id`, `url`. Повтор с тем же ключом возвращает ту же сессию.
- `GetCheckout(checkout_id)` → статус; оплату не подтверждает.
- Позже: `CancelSubscription(account_id, subscription_id)`.

**Billing → продукт** (outbox в Billing, `HandleBillingEvent` в продукте, ACK после коммита, повтор до ACK, дедупликация по `event_id`)
- `PurchaseCompleted(event_id, order_id, account_id, sku, attributes, amount, currency)`.
- `PurchaseReversed(event_id, order_id, reason: refund | chargeback)`.
- Позже: `SubscriptionRenewed`, `SubscriptionEnded`.

**Identity → Billing:** `ListReceipts(account_id, page)`, `GetReceipt(account_id, receipt_id)`.

**Backoffice → Billing:** предложения и цены, провайдеры и их включение, заказы, события, ручной возврат; права — `billing.admin` (запись), `billing.viewer` (чтение).

**Провайдер → Billing:** `POST /webhooks/{provider}` по HTTPS; подпись проверяется до разбора тела.

**Fake-провайдер (не Production):**
- `GET /fake-checkout/{checkout_id}` — страница с кнопками «Оплатить», «Отклонить», «Вернуть деньги» (последняя активна после оплаты) и ссылками на `/legal/terms` и `/legal/privacy` Identity.
- `POST /fake-checkout/{checkout_id}/{action}` (`pay`, `decline`, `refund`) с anti-forgery-токеном; формирует нормализованное событие провайдера и передаёт его в тот же обработчик, что и `POST /webhooks/{provider}`; после действия перенаправляет на `return_url`.
- Включение: `Billing:Providers:Fake:Enabled`. Проверка при старте: `Enabled = true` в окружении Production — исключение, приложение не запускается.

## Модель данных (около 8 таблиц)

| Таблица | Что |
|---|---|
| `offers` | SKU, продукт, атрибуты (`jsonb`), активность |
| `offer_prices` | цена SKU по валюте или стране |
| `providers` | провайдер (`fake`, позже настоящий), включён, приоритет, валюты, ссылка на секреты (не сами секреты) |
| `provider_items` | соответствие SKU и товара у провайдера |
| `checkouts` | агрегат `Checkout`: `idempotency_key`, `account_id`, SKU, цена на момент создания, провайдер, URL, срок |
| `orders` | агрегат `Order`: итог оплаты: статус, сумма, провайдер и его номер заказа, данные чека |
| `provider_events` | входящие события (вебхуки и действия fake): нормализованное событие без сырого тела, повторы с экспоненциальной задержкой |
| `outbox` | события для продуктов до ACK; пишется в той же транзакции, что и агрегат; исходы команд — закрытые union, не исключения |

## Сценарии платежей (источник приёмки)

Образец поведения — платёжная часть в истории Git Folio. Сценарии переписываются как тесты .NET.
[Домен](https://github.com/nmakhmutov/Elwark.Folio/blob/37ee8f57894373050fa3d0b17c048b8a70c6e028/server-rust/crates/domain/src/payments.rs) ·
[Приложение](https://github.com/nmakhmutov/Elwark.Folio/blob/37ee8f57894373050fa3d0b17c048b8a70c6e028/server-rust/crates/application/src/payments.rs) ·
[Инфраструктура](https://github.com/nmakhmutov/Elwark.Folio/blob/37ee8f57894373050fa3d0b17c048b8a70c6e028/server-rust/crates/infrastructure/src/payments.rs) ·
[Обработка событий](https://github.com/nmakhmutov/Elwark.Folio/blob/37ee8f57894373050fa3d0b17c048b8a70c6e028/server-rust/crates/infrastructure/src/payments/events.rs) ·
[Платёжные тесты](https://github.com/nmakhmutov/Elwark.Folio/blob/37ee8f57894373050fa3d0b17c048b8a70c6e028/server-rust/tests/tests/payments.rs).

1. Идемпотентный checkout по ключу запроса, окно 15 минут; повтор возвращает ту же сессию.
2. Цена и товар фиксируются при создании сессии; новая сессия требует актуальной цены и настроенного маршрута; ожидающая сессия перепроверяет цену после изменения.
3. Сессия не отдаёт URL после истечения срока; URL не сохраняется, если срок истёк или провайдер отключён во время ожидания; заказ откатывается, если срок истёк в ожидании маршрута.
4. Выполнить платёж может только текущая попытка checkout; платёж привязан к аккаунту checkout.
5. Вебхук проверяется до разбора; лимит размера тела; ограниченный приём (admission) до и после проверки; отменённые слоты освобождаются.
6. Событие нормализуется; повторная доставка принимается без дубля; дубль не ждёт события, которое обрабатывается.
7. Некорректное или неполное подтверждённое событие не выдаёт результат и не занимает `event_id`.
8. Занятый заказ откладывает событие без потери; следующий приём не блокируется; воркер повторно применяет событие после временного сбоя.
9. Повторы с задержкой от 1 до 30 минут; подряд идущие сбои увеличивают паузу до тридцати минут.
10. Несовпадение (например, нарушение уникальности номера заказа провайдера) откладывается на разбор, а не теряется; нарушение уникальности других ограничений не маскируется под несовпадение.
11. Возврат и чарджбэк: событие `PurchaseReversed` отзывает выданное, даже если ссылка checkout отсутствует; ожидающий возврат блокирует выдачу и продление; записанный возврат предотвращает выдачу, ждущую коммита.
12. Выдача идемпотентна по `order_id` (продукт дедуплицирует по нему и `event_id`).
13. Очистка удаляет только просроченные URL и сохраняет конфликты повторов.
14. Платёж сохраняет атрибуты (например, число мест), зафиксированные при checkout.

## Этапы

Общие правила для каждого этапа: тесты именуются `Method_Scenario_ExpectedBehavior`; логгер `ILogger<T>` — последний параметр конструктора; комментариев в коде нет; перед замыкающим `return` пустая строка; все команды с `timeout` ([AGENTS.md](../AGENTS.md)). Этап закрывается отметкой в [ROADMAP](../../Elwark.Folio/docs/tasks/ROADMAP.md) и отчётом на русском.

### L0. Решения владельца

**Статус на 2026-12-04:** ожидаются решения владельца по шести вопросам ниже. Финансовая политика — часть L0.

Не блокирует L1–L6 (работают на fake). Блокирует L2b и production-оплату. Агент не принимает решения сам, а готовит варианты и задаёт владельцу по одному вопросу.

Решить:
1. Первый провайдер и модель: посредник продаж (берёт налоги и чеки) или прямой эквайринг.
2. Список стран и валют.
3. Финансовые записи при удалении аккаунта: что хранится по закону, что обезличивается, что видно после удаления (минимум — в разделе «Решения владельца»).
4. Чеки: формирует провайдер или Billing.
5. Цены по странам или только по валютам.
6. Нужны ли подписки к первому выпуску Fit.

Файлы: этот план (раздел «Решения L0» добавляется по итогам), отметка в ROADMAP (P07).
Тесты: нет. Команды: нет.
Приёмка: каждое решение записано здесь; открытые вопросы раздела ниже закрыты или перенесены.
Зависимости: нет.

### L1. Каркас

Зависит: P13 (Contracts с proto Billing подключён) и P21 (machine identity Identity); без них допустим каркас на локальном `../Elwark.Contracts` с пометкой «прототип».

Файлы (создаются):
- Удалить старый frontend: `src/`, `public/`, `index.html`, `package.json`, `package-lock.json`, `vite.config.ts`, `eslint.config.js`, `tsconfig*.json`, `nginx.conf`, старые `Dockerfile` и `docker-compose.yml`, `README.md` (заменить новым). `.git`, `docs/`, `AGENTS.md`, `CLAUDE.md` не трогать.
- `Elwark.Billing.slnx`, `global.json` (SDK 11.0.100, `rollForward: disable`), `Directory.Packages.props`, `Directory.Build.props`, `.editorconfig`, `.gitignore`.
- Слои `src/Billing.{Domain,Application,Infrastructure,Api,Worker}` по разделу «Целевая раскладка»; `Billing.Api` — host (`Program.cs` только композиция, конфигурация, health `/health/live` и `/health/ready`), `Billing.Worker` — Quartz-кластер.
- EF Core + Npgsql: `BillingDbContext`, первая миграция со схемой «Модель данных».
- Machine identity: проверка токена Identity для gRPC и политики `billing.admin`/`billing.viewer` по claim ролей.
- `tests/Billing.Domain.Tests`, `tests/Billing.Application.Tests` и `tests/Billing.Api.Tests` (Testcontainers PostgreSQL, фабрика приложения).
- `Dockerfile` (runtime 11), `deploy/helm` (по образцу `Elwark.Identity/deploy/helm`), `docker-compose.yml` (PostgreSQL для локального запуска), `.github/workflows/billing.yml`.
- `contracts/`: подготовить `.gitmodules` и команды для владельца; `git submodule add` выполняет владелец.
- Новый `README.md`: запуск одной командой.

Тесты:
- `Health_DatabaseAvailable_ReturnsHealthy`
- `Health_DatabaseUnavailable_ReturnsUnhealthy`
- `Startup_FakeProviderEnabledInProduction_Throws`
- `Startup_FakeProviderEnabledInDevelopment_Starts`
- `Authorize_TokenWithoutBillingRole_ReturnsPermissionDenied`
- `Authorize_BillingViewerWriting_ReturnsPermissionDenied`
- `Migrations_EmptyDatabase_CreatesAllTables`

Команды:
```sh
timeout 600 dotnet build Elwark.Billing.slnx
timeout 900 dotnet test Elwark.Billing.slnx
timeout 600 docker build -t elwark-billing .
```
Приёмка: старого frontend нет; сборка и тесты зелёные; `/health/ready` отвечает 200 с БД; Production с `Fake.Enabled=true` не стартует; submodule подготовлен и ждёт владельца; CI собирает и тестирует.

### L2. Каталог и оплата на FakeProvider

Зависит: L1, P13 (теги proto), для вызовов от продуктов — P21. Агрегаты `Checkout` и `Order` создаются здесь; исходы команд — закрытые union.

Файлы: `Offers`/`OfferPrices` (домен и EF), `CheckoutService` (`ListOffers`, `CreateCheckout`, `GetCheckout`), интерфейс `IPaymentProvider` (create checkout, нормализация события), `FakeProvider` (адаптер), страницы `/fake-checkout/{id}` (Razor Pages или minimal API с серверным HTML) со ссылками на правовые документы Identity, сидер тестовых SKU для Development (`folio.pro.v1.seats-1`), проверка идемпотентности и окна 15 минут.

Тесты (сценарии 1–3, 14):
- `CreateCheckout_SameIdempotencyKey_ReturnsSameSession`
- `CreateCheckout_AfterFifteenMinuteWindow_CreatesNewSession`
- `CreateCheckout_UnknownSku_ReturnsNotFound`
- `CreateCheckout_InactiveOffer_ReturnsFailedPrecondition`
- `CreateCheckout_PriceChangedAfterCreation_KeepsQuotedPrice`
- `CreateCheckout_ProviderDisabled_ReturnsUnavailable`
- `GetCheckout_ExpiredSession_ReturnsExpiredWithoutUrl`
- `ListOffers_CountryWithOwnPrice_ReturnsCountryPrice`
- `ListOffers_ProductFilter_ReturnsOnlyThatProduct`
- `Render_FakeCheckoutPage_ContainsPayDeclineRefundButtonsAndLegalLinks`
- `Render_UnknownCheckout_ReturnsNotFound`
- `Render_FakeCheckoutPage_ProductionEnvironment_ReturnsNotFound`

Команды: `timeout 900 dotnet test tests/Billing.Api.Tests --filter FullyQualifiedName~Checkout`.
Приёмка: через gRPC-клиент теста создаётся сессия, URL открывает страницу с тремя кнопками; повтор с тем же ключом даёт ту же сессию; цена зафиксирована.

### L2b. Адаптер настоящего провайдера

Зависит: L0 (провайдер, страны/валюты, чеки), L3 (конвейер событий готов), внешнее условие «платёжный провайдер». Выполняется отдельной командой владельца.

Файлы: адаптер `<Provider>Provider` за `IPaymentProvider`, проверка подписи вебхука, нормализация событий, `provider_items`, конфигурация секретов через переменные окружения (значений в репозитории нет), документация подключения.
Тесты (названия уточняются по провайдеру, форма та же): `Verify_ValidSignature_AcceptsEvent`, `Verify_TamperedBody_Rejects`, `Normalize_PaidEvent_ReturnsPurchaseCompleted`, `Normalize_RefundEvent_ReturnsReversal`, `CreateCheckout_SandboxCredentials_ReturnsHostedUrl` (только с реальными sandbox-ключами, помечено как внешний).
Команды: `timeout 900 dotnet test tests/Billing.Api.Tests --filter FullyQualifiedName~<Provider>`.
Приёмка: sandbox-оплата проходит через ту же цепочку, что fake; в Production fake выключен, настоящий включён конфигурацией.

### L3. Вебхуки, заказы, доставка событий, возвраты

Зависит: L2; для приёма событий продуктом — P13. События пишутся в outbox в одной транзакции с агрегатом. Реальные продукты на этом этапе подменяются тестовым сервером `BillingEventsService`.

Файлы: `POST /webhooks/{provider}` (подпись до разбора, лимит тела, admission), общий `ProviderEventProcessor` (используется и вебхуком, и действиями fake), `provider_events` с повторами 1–30 минут, `orders` и их статусы (`pending`, `paid`, `declined`, `reversed`), `outbox`, задача Quartz доставки (`HandleBillingEvent`, ACK после коммита, повтор до ACK, дедупликация по `event_id`), возвраты и чарджбэки, ручной возврат (ядро для L6), очистка. Доставка, повторы и очистка — задачи Quartz в `Billing.Worker` с захватом строк.

Тесты (сценарии 4–14):
- `Webhook_InvalidSignature_RejectsBeforeParsingBody`
- `Webhook_OversizedBody_ReturnsPayloadTooLarge`
- `Webhook_CancelledUpload_ReleasesAdmissionSlot`
- `Webhook_RedeliveredEvent_DoesNotDuplicateOrder`
- `Webhook_LockedOrder_DefersEventWithoutLoss`
- `Webhook_MalformedVerifiedEvent_KeepsEventIdAvailable`
- `Webhook_PaymentFromStaleCheckoutAttempt_IsNotFulfilled`
- `Webhook_PaymentForCheckout_UsesCheckoutAccount`
- `Process_ProviderOrderUniqueViolation_DefersAsMismatch`
- `Process_OtherUniqueViolation_IsNotMaskedAsMismatch`
- `Process_PaidEvent_WritesOrderAndOutboxInOneTransaction`
- `Process_ReversalEvent_WritesPurchaseReversedToOutbox`
- `Process_ReversalWithoutCheckoutLink_StillWritesPurchaseReversed`
- `Process_PendingReversalMatchingPayment_BlocksCompletion`
- `Process_ConsecutiveFailures_IncreasesBackoffUpToThirtyMinutes`
- `Process_TransientFailure_WorkerRecoversRecordedEvent`
- `Deliver_ProductAcks_RemovesOutboxEntry`
- `Deliver_ProductDoesNotAck_RetriesUntilAck`
- `Deliver_SameEventTwice_ProductReceivesSameEventId`
- `Cleanup_ExpiredUrls_KeepsReplayConflicts`
- `FakeAction_Pay_ProducesPurchaseCompletedThroughSamePipeline`
- `FakeAction_Decline_ProducesNoPurchaseCompleted`
- `FakeAction_RefundAfterPay_ProducesPurchaseReversed`
- `FakeAction_RefundBeforePay_IsRejected`

Команды: `timeout 900 dotnet test Elwark.Billing.slnx`.
Приёмка: сквозной тест «CreateCheckout → страница fake → Оплатить → заказ → outbox → тестовый продукт получил `PurchaseCompleted` → Вернуть деньги → `PurchaseReversed`» зелёный; дубль события не создаёт второй заказ; недоступный продукт получает повторы.

### L4. Folio (этап S9)

Зависит: L0–L3 (на fake), P24 (Folio S1–S4 готовы), выпуск Contracts с proto Billing. Реализуется в Folio по [S9 задачи 07](../../Elwark.Folio/docs/tasks/07-server-refactoring.md); Billing-сторона этапа — проверка совместимости.

Файлы Billing: сид SKU Folio для локального и staging окружений, сценарий сквозной проверки в README; `ProductEndpoints` в конфигурации (адрес `BillingEventsService` Folio).
Тесты: `Deliver_FolioEndpointConfigured_UsesConfiguredAddress`; сквозная проверка со стороны Folio — в тестах S9 (выдача по `PurchaseCompleted`, отзыв по `PurchaseReversed`, идемпотентность по `billing_order_id`).
Команды: `timeout 900 dotnet test Elwark.Billing.slnx`; сквозной запуск — по инструкции README (Billing с fake + Folio локально).
Приёмка: локально покупка лицензии Folio проходит на fake-странице Billing, лицензия выдаётся, «Вернуть деньги» её отзывает.

### L5. Identity: чеки

**Статус на 2026-12-04:** Identity реализовал раздел «Покупки» и gRPC-клиент. Семь проверок
с тестовым Billing покрыли машинную авторизацию, свои и чужие чеки, пагинацию и безопасные ссылки.
Реализация `ReceiptsService` в Billing и сквозные проверки на его заказах остаются в L5.

Зависит: L3, P17 (Identity-каркас). Раздел «Покупки» в Identity реализуется в плане Identity.

Файлы: `ReceiptsService` (`ListReceipts`, `GetReceipt`), модель чека из `orders` (сумма, валюта, SKU, провайдер, дата, ссылка на чек у провайдера, ссылки на `/legal/terms` и `/legal/privacy` Identity), проверка, что `account_id` в запросе совпадает с принципалом Identity.
Тесты:
- `ListReceipts_AccountWithOrders_ReturnsOnlyOwnReceipts`
- `ListReceipts_NextPage_ReturnsFollowingItems`
- `GetReceipt_ForeignReceiptId_ReturnsNotFound`
- `GetReceipt_ReversedOrder_ReturnsReversedStatus`
- `ListReceipts_CallerWithoutMachineIdentity_ReturnsUnauthenticated`

Команды: `timeout 900 dotnet test tests/Billing.Api.Tests --filter FullyQualifiedName~Receipts`.
Приёмка: Identity получает список и карточку чека; чужие чеки недоступны.

### L6. Backoffice

Зависит: L3, P33 (раздел Identity в Backoffice). Страницы раздела — в плане Backoffice; здесь серверная часть.

Файлы: `OperationsService`: предложения и цены (CRUD), провайдеры (включение, приоритет), заказы и события (чтение), ручной возврат. Роли — `billing.admin` (все операции) и `billing.viewer` (чтение) из токена; собственного audit нет. Включение fake через админку невозможно: только конфигурацией.
Тесты:
- `UpdatePrice_BillingAdmin_ChangesOfferPrice`
- `UpdatePrice_BillingViewer_ReturnsPermissionDenied`
- `ListOrders_BillingViewer_ReturnsOrders`
- `RefundOrder_BillingAdmin_ProducesPurchaseReversed`
- `RefundOrder_BillingViewer_ReturnsPermissionDenied`
- `RefundOrder_AlreadyReversedOrder_ReturnsFailedPrecondition`
- `EnableProvider_FakeInProduction_ReturnsFailedPrecondition`

Команды: `timeout 900 dotnet test tests/Billing.Api.Tests --filter FullyQualifiedName~Operations`.
Приёмка: Backoffice.Server выполняет все операции по ролям; запись цены не меняет уже созданные checkout.

### L7. Fit (позже)

Зависит: решение L0 о подписках и появление платных тарифов Fit ([спецификация Fit](../../Elwark.Fit/docs/01-product-spec.md): сейчас платные тарифы исключены). Не входит в очередь до этого решения.
Файлы: подписки (`subscriptions`, события `SubscriptionRenewed`/`SubscriptionEnded`, `CancelSubscription`), сиды SKU Fit.
Тесты (набросок): `Renew_ActiveSubscription_ProducesSubscriptionRenewed`, `Cancel_ActiveSubscription_ProducesSubscriptionEnded`, `Cancel_ForeignAccount_ReturnsNotFound`.
Приёмка: уточняется после решения.

## Криптографический профиль

Решение владельца 2026-12-03: до выпуска поднять защиту стабильными средствами. Общие правила — [криптографический профиль Elwark](../../Elwark.Contracts/docs/CRYPTO-PROFILE.md). Задачи выполняются вместе с указанными этапами и входят в их приёмку.

- [ ] **SEC-L1 (с L1).** Пакеты — последние стабильные версии для net11.0 (V1); образ — Linux с OpenSSL 3.5 и новее (T2), тег и `openssl version` — в отчёт.
- [ ] **SEC-L2 (с L1).** Machine-токены и токены сотрудников Identity принимаются только с `ES384`; токен с другим алгоритмом отклоняется (тест).
- [ ] **SEC-L3 (с L1).** gRPC-клиенты не отключают проверку сертификата (T3).
- [ ] **SEC-L4 (с L2b и L3).** Подпись вебхуков проверяется алгоритмом провайдера; секреты провайдеров — только в окружении (K1); если Billing хранит секреты, шифрование — AES-256-GCM (A2).
- [ ] **SEC-L5 (со staging).** Внешний домен (страница возврата, вебхуки) договаривается по TLS 1.3 (T1); результат — в отчёт.

## Открытые вопросы

Решаются на L0 (см. этап). До решения: провайдер и модель, страны и валюты, судьба финансовых записей при `AccountDeleted` (минимум зафиксирован выше), формирование чеков, цены по странам или валютам, подписки к первому выпуску Fit.

## Бренд

- Billing — сервис платформы, несёт бренд Elwark.
- Старый фронтенд и его оставшиеся ссылки на снятые с использования ресурсы удаляются на L1.
- Когда у сервиса появится страница возврата (см. внешний домен), её favicon-набор (`favicon.ico`, `favicon.svg`, `apple-touch-icon.png`) и знак Elwark берутся из `Elwark.Branding/brands/elwark` (`exports/` для растров, `source/` для SVG) и копируются вручную.
- Elwark-знак тихий: только favicon и подпись, без крупного логотипа.
