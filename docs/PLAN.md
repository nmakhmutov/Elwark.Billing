# Elwark.Billing: централизованные платежи

До явной отмены владельцем действует одна актуальная начальная EF-схема для пустой БД: модель, baseline и snapshot обновляются вместе без цепочек только ради совместимости. Существующие базы автоматически не удаляются.

На 2026-12-16 приняты L0 и [L1](#l1-каркас). Следующий этап — L2 (Billing-003). Порядок — [ROADMAP](../../Elwark.Folio/docs/tasks/ROADMAP.md) (Billing-001–Billing-007, Billing-003.1 и Billing-008, этапы L0–L7). Правила работы агента и инженерный стандарт — [AGENTS.md](../AGENTS.md). Решение владельца о платежах — [07-owner-decisions](../../Elwark.Folio/docs/product/07-owner-decisions.md). Сторона Folio — этапы S1 и S9 [плана сервера Folio](../../Elwark.Folio/docs/tasks/07-server-refactoring.md). Billing входит в первый релиз и обязателен до запуска.

План исполняется автономным агентом: реализация начинается только по команде владельца («выполни L1»); агент выполняет этапы по порядку и останавливается на границе этапа, на открытом вопросе или на внешнем условии.

## Назначение

Один сервис принимает все платежи Elwark: Folio, Fit и будущие продукты. Он скрывает от продуктов особенности платёжных провайдеров. Продукты подключаются к нему одинаково, по gRPC во внутреннем контуре. Identity показывает пользователю все его чеки из Billing.

## Решения владельца

- **2026-12-03, fake-провайдер.** Billing поставляется с адаптером `FakeProvider`. `CreateCheckout` возвращает HTTPS-URL тестовой страницы оплаты самого Billing (минимальная серверно-рендеримая страница) с кнопками «Оплатить», «Отклонить», «Вернуть деньги». Действие порождает нормализованное событие провайдера и проходит тот же конвейер, что вебхук настоящего провайдера: `provider_events` → `orders` → `outbox` → `HandleBillingEvent` (`PurchaseCompleted`/`PurchaseReversed`) в продукте. Fake включается конфигурацией в Development и staging; если он включён в Production, Billing не стартует. Fake используется в интеграционных тестах и в Folio для сквозной проверки покупки лицензии.
- **Роли.** Права на административные операции — роли `billing.admin` и `billing.viewer` из токена Identity (`accounts.roles`). Таблиц ролей в Billing нет. Собственного audit нет: административные действия журналирует Backoffice.
- **Юридические тексты.** Своих документов Billing не держит. Страницы оплаты и чеки ссылаются на `/legal/terms` и `/legal/privacy` Identity.Api; базовый URL Identity берётся из конфигурации.
- **2026-12-24, Worker без базы.** Worker работает без своей базы: Quartz в памяти, одна реплика (`Recreate`), каждое задание вызывает внутренний gRPC Billing.Api, данные меняет только Api. Таблиц Quartz в схеме нет. [Решение](../../Elwark.Folio/docs/product/07-owner-decisions.md#2026-12-24--worker-в-billing-и-backoffice), [Elwark-007](#elwark-007).
- **2026-12-24, страна покупки.** `CreateCheckoutRequest` получает необязательное поле `country`, чтобы цена при оплате совпадала с ценой из `ListOffers`.
- **AccountDeleted.** Правила хранения финансовых записей и обезличивания персональных связей определяются перед реальными продажами в L2b. До утверждения правил Billing не подписывается на `AccountDeleted` и ничего по этому событию не стирает.

## Граф связей

| Кто | Кого вызывает | Что |
|---|---|---|
| Folio, Fit | Billing | `ListOffers`, `CreateCheckout`, `GetCheckout` |
| Billing | Folio, Fit | `HandleBillingEvent`: `PurchaseCompleted`, `PurchaseReversed` |
| Identity | Billing | `ListReceipts`, `GetReceipt` для раздела «Покупки» |
| Backoffice.Server | Billing | административные API |

AccountId — положительный `bigint` (AccountId Identity), на wire `elwark.common.v1.AccountId` с полем `int64`; Guid не используется. Платёжные провайдеры, вебхуки и тестовая страница fake-провайдера — HTTPS.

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

.NET 11 (SDK 11.0.100), ASP.NET Core, gRPC, PostgreSQL (EF Core, Npgsql) — как в Identity. Внутренние вызовы — machine identity по общим правилам Identity и Contracts. Снаружи открыты только вебхуки провайдеров, страница возврата после оплаты и тестовая страница fake-провайдера (не в Production). Развёртывание — отдельный Helm-чарт без привязки к провайдеру; фоновая работа — `Billing.Worker` с Quartz в памяти, одна реплика (`Recreate`), задания вызывают внутренний gRPC `BillingMaintenanceService` в Billing.Api. Команды Api идемпотентны и захватывают строки (`FOR UPDATE SKIP LOCKED`), поэтому число реплик Api любое.

## Целевая раскладка репозитория

| Путь | Что |
|---|---|
| `Elwark.Billing.slnx` | Решение |
| `global.json` | SDK 11.0.100, `rollForward: disable` |
| `Directory.Packages.props`, `Directory.Build.props` | Централизованные версии пакетов, общие свойства |
| `src/Billing.Domain` | Агрегаты `Checkout` и `Order`, value objects, типизированные ID, доменные события; без ASP.NET Core, EF Core, Protobuf и внешних SDK |
| `src/Billing.Application` | Команды и запросы (Mediator), порты `I*Repository`/`I*Reader`, один `IUnitOfWork`, порты провайдеров, единый `Result<T>` |
| `src/Billing.Infrastructure` | EF Core, адаптеры провайдеров (включая fake), клиенты, outbox, `RawSql.cs` |
| `src/Billing.Api` | Host: gRPC-сервисы, вебхуки, страницы fake-провайдера, health; тонкие эндпоинты |
| `src/Billing.Worker` | Host без базы и без ссылки на Infrastructure: Quartz в памяти, задания доставки outbox, повтора событий провайдера и очистки вызывают Billing.Api по gRPC; обязателен |
| `tests/Billing.Domain.Tests` | Unit-тесты домена; обязательны |
| `tests/Billing.Application.Tests`, `tests/Billing.Api.Tests` | Тесты сценариев и интеграционные тесты с PostgreSQL (Testcontainers) |
| `contracts/` | Submodule `Elwark.Contracts` на тег; подключает владелец |
| `Dockerfile`, `deploy/helm` | Образы API и Worker, Helm-чарт сервиса |
| `.github/workflows/billing.yml` | CI |
| `docs/PLAN.md` | Этот план |

## Контракты

Все proto Billing лежат только в `Elwark.Contracts` (`proto/elwark/<сервис>/…/v1/`). В Billing и продуктах proto не копируются и не пишутся вручную.

| Файл в `Elwark.Contracts` | Сервис | Реализует | Вызывает |
|---|---|---|---|
| `proto/elwark/billing/v1/checkout_service.proto` | `elwark.billing.v1.CheckoutService`: `ListOffers`, `CreateCheckout`, `GetCheckout`, позже `CancelSubscription` | Billing | Folio, Fit |
| `proto/elwark/billing/v1/receipts_service.proto` | `elwark.billing.v1.ReceiptsService`: `ListReceipts`, `GetReceipt` | Billing | Identity |
| `proto/elwark/billing/events/v1/billing_events_service.proto` | `elwark.billing.events.v1.BillingEventsService`: `HandleBillingEvent` (`PurchaseCompleted`, `PurchaseReversed`) | каждый продукт | Billing |
| `proto/elwark/billing/maintenance/v1/billing_maintenance_service.proto` | `elwark.billing.maintenance.v1.BillingMaintenanceService`: `DeliverBillingEvents`, `ProcessProviderEvents`, `ClearExpiredCheckoutUrls` | Billing.Api | Billing.Worker |
| `proto/elwark/billing/admin/v1/operations_service.proto` | `elwark.billing.admin.v1.OperationsService`: предложения, цены, провайдеры, заказы, ручной возврат | Billing | Backoffice |

- `contracts/` — submodule на опубликованный тег Contracts; C# генерируется при сборке (Grpc.Tools), сгенерированные файлы не коммитятся, сборка не делает `git submodule update --remote`. `git submodule add` и публикацию тега выполняет владелец: агент готовит точные команды и содержимое `.gitmodules` и останавливается .
- Источник схем для сборки — только `contracts/proto`.
- AccountId, ошибки и machine identity берутся из общих типов Contracts.
- Proto Billing выпущены в Contracts v1.0.x (Contracts-004). Ревью владельца не зависит от выбора провайдера.

## API

**Продукт → Billing**
- `ListOffers(product, country?)` → SKU, цена, валюта, атрибуты.
- `CreateCheckout(account_id, sku, idempotency_key, return_url, country?)` → `checkout_id`, `url`, `expires_at`. Цена выбирается так же, как в `ListOffers`: сначала цена страны, если её нет — базовая. Повтор с тем же ключом возвращает ту же сессию.
- `GetCheckout(checkout_id)` → статус; оплату не подтверждает.
- Позже: `CancelSubscription(account_id, subscription_id)`.

**Billing → продукт** (outbox в Billing, `HandleBillingEvent` в продукте, ACK после коммита, повтор до ACK, дедупликация по `event_id`)
- `PurchaseCompleted(event_id, order_id, account_id, sku, attributes, amount_minor, currency, occurred_at)`.
- `PurchaseReversed(event_id, order_id, reason, occurred_at)`. Причина возврата — `refund` или `chargeback`.
- Позже: `SubscriptionRenewed`, `SubscriptionEnded`.

`HandleBillingEventRequest` содержит только `oneof event`. Вариант определяет тип события. В каждом варианте первым идёт `event_id`, а последним — `occurred_at` в UTC.

Для входящих платёжных событий и исходящих событий покупки Billing использует `Billing.Domain.EventId`.
В gRPC поле `event_id` имеет общий с Identity тип `elwark.common.v1.EventId`. UUID передаётся в сетевом
порядке байтов. Внешний идентификатор `provider_event_id` сохраняет строковый формат провайдера.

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

<a id="l0-решения-владельца"></a>
<a id="billing-001"></a>

### Billing-001. Решения владельца (L0)

**Принято 2026-12-12.** Владелец выбрал `FakeProvider` для разработки, тестов и staging. Для приёмки M09B нужны L1, L2, L3 и интеграции L4–L6. L2b и L7 отложены.

Продукт открывает URL из `CreateCheckout` и меняет права по событиям Billing. Выбор провайдера, его SDK, ключи, проверка вебхуков и преобразование ответов остаются внутри Billing. Смена адаптера за `IPaymentProvider` сохраняет контракты приложений, включая значения статусов и смысл событий.

<a id="условия-реальных-продаж-отложены-до-l2b--p45"></a>

### Условия реальных продаж (отложены до L2b / Billing-003.1)

По отдельной команде владельца перед подключением провайдера определить следующие условия.

1. Первый провайдер и модель: посредник продаж (берёт налоги и чеки) или прямой эквайринг.
2. Список стран и валют.
3. Финансовые записи при удалении аккаунта: что хранится по закону, что обезличивается, что видно после удаления (минимум — в разделе «Решения владельца»).
4. Чеки: формирует провайдер или Billing.
5. Цены по странам или только по валютам.

<a id="l1-каркас"></a>
<a id="billing-002"></a>

### Billing-002. Каркас (L1)

Зависит: Contracts-007 (схемы Billing из `contracts/proto`) и Identity-009 (machine identity Identity).

**[x] L1 принят 2026-12-16**

На `f28a43a` с Contracts `v1.0.7` [Billing CI](https://github.com/nmakhmutov/Elwark.Billing/actions/runs/49574590416) прошёл без пропусков. Успешны 46 тестов (Domain 5, Application 4, API 34, Worker 3), сборка Release, форматирование, аудит NuGet, проверка Helm, запуск Compose и проверка OpenSSL обоих образов.

- [x] Удалён прежний кабинет. Девять проектов в [решении](../Elwark.Billing.slnx), включая четыре тестовых. [Запуск и настройки](../README.md).
- [x] Подготовлена `InitialSchema` для восьми таблиц Billing (таблицы Quartz из первой версии убраны в [Elwark-007](#elwark-007)). Модель совпадает со snapshot, получены SQL для создания и отката схемы. Независимое ревью схемы и авторизации проведено.
- [x] API и Worker запрещают тестовый провайдер вне Development и Staging. Проверены ES384, ключи подписи и политики gRPC. Тестовые реализации RPC существуют только в тестах. В Identity есть выдача машинного токена для чеков. Выдачу `billing-admin` предстоит подключить к L6.
- [x] Подготовлены [CI](../.github/workflows/billing.yml), [образы](../Dockerfile), [Compose](../docker-compose.yml) и [Helm](../deploy/helm/billing/values.yaml). Подмодуль `contracts` закреплён на `v1.0.7` в [Contracts-007.1](../../Elwark.Folio/docs/tasks/plans/2026-12-11-folio-server-ddd-solid-refactor.md#task-5b).
- [x] Проверить применение миграции к пустой PostgreSQL, ответ 200 проверки готовности (с [Elwark-007](#elwark-007) — `/readyz`).
- [x] Подтвердить в CI сборку и запуск образов, версию OpenSSL, Helm, полный формат, онлайн-аудит NuGet и тесты.

**Первичная проверка 2026-12-12.** На SDK 11.0.100 восстановлены девять проектов по lock-файлам из локального кэша. Сборка Release без предупреждений. VSTest не смог открыть сокет. Прямой запуск xUnit дал 43 успешных теста из 46 (Domain 5/5, Application 4/4, API 32/34, Worker 2/3). Три проверки остановились при создании Testcontainers из-за отказа в доступе к сокету Docker. Проверки `docker compose config --quiet` и `dotnet format whitespace . --folder` прошли. Сверка 122 версий с локальным снимком NuGet от 12 декабря после закрепления `Microsoft.Bcl.Cryptography` 11.0.1 не выявила совпадений. Полные команды для повторного прогона приведены в [README](../README.md#сборка-и-проверки).

Первоначальный состав работ:
- Удалить старый frontend: `src/`, `public/`, `index.html`, `package.json`, `package-lock.json`, `vite.config.ts`, `eslint.config.js`, `tsconfig*.json`, `nginx.conf`, старые `Dockerfile` и `docker-compose.yml`, `README.md` (заменить новым). `.git`, `docs/`, `AGENTS.md`, `CLAUDE.md` не трогать.
- `Elwark.Billing.slnx`, `global.json` (SDK 11.0.100, `rollForward: disable`), `Directory.Packages.props`, `Directory.Build.props`, `.editorconfig`, `.gitignore`.
- Слои `src/Billing.{Domain,Application,Infrastructure,Api,Worker}` по разделу «Целевая раскладка»; `Billing.Api` — host (`Program.cs` только композиция, конфигурация, health `/healthz` и `/readyz`), `Billing.Worker` — Quartz в памяти, без базы.
- EF Core + Npgsql: `BillingDbContext`, первая миграция со схемой «Модель данных».
- Machine identity: проверка токена Identity для gRPC и политики `billing.admin`/`billing.viewer` по claim ролей.
- `tests/Billing.Domain.Tests`, `tests/Billing.Application.Tests` и `tests/Billing.Api.Tests` (Testcontainers PostgreSQL, фабрика приложения).
- `Dockerfile` (runtime 11), `deploy/helm` (по образцу `Elwark.Identity/deploy/helm`), `docker-compose.yml` (PostgreSQL для локального запуска), `.github/workflows/billing.yml`.
- `contracts/` уже подключён по Contracts-007. Сборка использует `contracts/proto`.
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
Приёмка: старого frontend нет; сборка и тесты зелёные; `/readyz` отвечает 200 с БД; Production с `Fake.Enabled=true` не стартует; схемы собираются из подмодуля; CI собирает и тестирует.

<a id="elwark-007"></a>

### Elwark-007. Worker без базы и основа по стандарту (часть Billing)

**[x] Часть Billing готова 2026-12-24.** Прежние Quartz-кластер и 16 его таблиц, принятые в L1, заменены.

- [x] Раздел стандарта в [AGENTS.md](../AGENTS.md) совпадает с Identity и Fit.
- [x] Подготовлен `elwark.billing.maintenance.v1`, проверки Buf 1.75.0 пройдены.
- [x] Владелец выпустил Contracts `v1.0.15` и обновил подмодуль.
- [x] Основа Domain, Application, хранения и Api по стандарту.
- [x] Таблицы Quartz убраны из `InitialSchema`.
- [x] `Billing.Worker` без базы вызывает `BillingMaintenanceService`. Клиент Identity — `elwark.billing.worker`, аудитория `billing-maintenance`, право `billing.maintenance`.
- [x] Задание `ClearExpiredCheckoutUrls` работает целиком. `DeliverBillingEvents` и `ProcessProviderEvents` вместе с их заданиями добавляет [Billing-004](#billing-004), до неё Api отвечает на них `Unimplemented`.

Проверено: Release без предупреждений, 391 тест. Три теста TLS 1.3 на macOS пропускаются и прошли в контейнере Linux. Compose запущен целиком. Критические ревью закрыты. Вызов с настоящим Identity не проверялся.

<a id="l2-каталог-и-оплата-на-fakeprovider"></a>
<a id="billing-003"></a>

### Billing-003. Каталог и оплата на FakeProvider (L2)

**[x] Готово 2026-12-24.** Release без предупреждений, 708 тестов, Compose и Helm проверены, замечания критического ревью закрыты.

- **Кто вызывает.** `CheckoutService` доступен клиентам из `Billing:Products` (аудитория `billing`, право `billing.checkout`). Продукт видит только свои предложения и сессии, `return_url` должен быть из его списка. Identity ещё не выдаёт `billing.checkout`.
- **Цена.** У SKU не больше одной активной цены на страну и одной базовой.
- **Ключ повтора.** Тот же ключ с другим SKU, страной или адресом возврата — конфликт. Ключ оплаченной сессии закрыт навсегда.
- **Провайдер.** Вызывается вне транзакции, получает срок сессии. Повторный вызов допускается, только если провайдер возвращает ту же сессию по `checkout_id`.
- **Порядок блокировок.** Advisory lock ключа, `checkouts`, `offers`, `providers`.
- **Перенесено в Billing-004.** Агрегат `Order` и действия кнопок страницы fake.
- **Каталог для staging.** Сид работает только в Development, данные для staging добавляет Billing-005.

Зависит: L1, Contracts-007 (теги proto), для вызовов от продуктов — Identity-009. Исходы команд — закрытые union.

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

<a id="l2b-адаптер-настоящего-провайдера"></a>
<a id="billing-003.1"></a>

### Billing-003.1. Адаптер настоящего провайдера (L2b)

Отложено до отдельной команды владельца после L3. Сначала согласовать условия реальных продаж и получить доступ к sandbox выбранного провайдера.

Файлы: адаптер `<Provider>Provider` за `IPaymentProvider`, проверка подписи вебхука, нормализация событий, `provider_items`, конфигурация секретов через переменные окружения (значений в репозитории нет), документация подключения.
Тесты (названия уточняются по провайдеру, форма та же): `Verify_ValidSignature_AcceptsEvent`, `Verify_TamperedBody_Rejects`, `Normalize_PaidEvent_ReturnsPurchaseCompleted`, `Normalize_RefundEvent_ReturnsReversal`, `CreateCheckout_SandboxCredentials_ReturnsHostedUrl` (только с реальными sandbox-ключами, помечено как внешний).
Команды: `timeout 900 dotnet test tests/Billing.Api.Tests --filter FullyQualifiedName~<Provider>`.
Приёмка: покупка и возврат в sandbox проходят через ту же цепочку, что у `FakeProvider`, без изменений кода и контрактов продуктов. В Production тестовый адаптер запрещён, настоящий включён конфигурацией.

<a id="l3-вебхуки-заказы-доставка-событий-возвраты"></a>
<a id="billing-004"></a>

### Billing-004. Вебхуки, заказы, доставка событий, возвраты (L3)

**[x] Готово 2026-12-24.** Release без предупреждений, 1018 тестов, Compose и Helm проверены, замечания критических ревью закрыты. С настоящими Identity и продуктом не проверялось.

- **Оплата.** Сначала завершается `Checkout`, затем в другой транзакции пишутся `Order`, `outbox` и отметка события. Сбой между ними исправляет повтор.
- **На разбор.** Устаревшая попытка, вторая оплата, другая сумма или товар, 100 неудачных попыток, нечитаемая запись. Событие остаётся в `provider_events`, в журнале строка `requires review` с `StoredEventId`. Просмотр и повторный запуск — Billing-007.
- **Только полный возврат** (решение владельца от 2026-12-24). Billing возвращает всю сумму заказа. Если провайдер сообщит о возврате другой суммы, это ошибка: заказ не меняется, событие уходит на разбор.
- **Возврат.** Возврат раньше оплаты ждёт её, продукт тогда не получает ни `PurchaseCompleted`, ни `PurchaseReversed`. Через 7 дней без оплаты он уходит на разбор. Ручной возврат — команда `RefundOrder`, по gRPC — `OperationsService.RefundOrder` (Billing-007).
- **Отклонение.** Ключ отвечает `checkout-declined` до конца окна, ту же сессию ещё можно оплатить.
- **Доставка.** Порядок внутри заказа строгий, подтверждение — ответ с тем же `event_id`, повторы 1–30 минут без отказа от доставки.
- **Нужно от Identity.** Клиент `elwark.billing.api`, права `folio.billing-events.receive` и `fit.billing-events.receive` (аудитории `folio-events`, `fit-events`), `billing.checkout` для клиентов продуктов. Сейчас их нет.
- **Порядок блокировок.** Advisory lock (ключ checkout либо заказ провайдера), `checkouts`, `orders`, `provider_events`, `offers`, `providers`.
- **Fake.** При включённом fake Helm запускает одну реплику Api: ключи antiforgery хранятся в процессе.

Зависит: L2; для приёма событий продуктом — Contracts-007. События пишутся в outbox в одной транзакции с агрегатом. Реальные продукты на этом этапе подменяются тестовым сервером `BillingEventsService`.

Файлы: `POST /webhooks/{provider}` (подпись до разбора, лимит тела, admission), общий `ProviderEventProcessor` (используется и вебхуком, и действиями fake), `provider_events` с повторами 1–30 минут, `orders` и их статусы (`pending`, `paid`, `declined`, `reversed`), `outbox`, задача Quartz доставки (`HandleBillingEvent`, ACK после коммита, повтор до ACK, дедупликация по `event_id`), возвраты и чарджбэки, ручной возврат (ядро для L6), очистка. Доставка, повторы и очистка — команды Billing.Api с захватом строк, их по расписанию вызывают задания `Billing.Worker` через `BillingMaintenanceService`.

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

<a id="l4-folio-этап-s9"></a>
<a id="billing-005"></a>

### Billing-005. Folio (этап S9) (L4)

Зависит: L3 с `FakeProvider`, Folio-008.3 (сайт Folio), выпуск Contracts с proto Billing. Реализуется в Folio по [этапу S9](../../Elwark.Folio/docs/tasks/07-server-refactoring.md). Billing проверяет совместимость.

Файлы Billing: сид SKU Folio для локального и staging окружений, сценарий сквозной проверки в README; `ProductEndpoints` в конфигурации (адрес `BillingEventsService` Folio).
Тесты: `Deliver_FolioEndpointConfigured_UsesConfiguredAddress`; сквозная проверка со стороны Folio — в тестах S9 (выдача по `PurchaseCompleted`, отзыв по `PurchaseReversed`, идемпотентность по `billing_order_id`).
Команды: `timeout 900 dotnet test Elwark.Billing.slnx`; сквозной запуск — по инструкции README (Billing с fake + Folio локально).
Приёмка: локально покупка лицензии Folio проходит на fake-странице Billing, лицензия выдаётся, «Вернуть деньги» её отзывает.

<a id="l5-identity-чеки"></a>
<a id="billing-006"></a>

### Billing-006. Identity: чеки (L5)

**[x] Серверная часть готова 2026-12-24.** Release без предупреждений, 1061 тест. С настоящим Identity не проверялось.

- **Чек** — заказ, по которому прошла оплата, в том числе возвращённый позже (`reversed`). Идентификатор чека равен идентификатору заказа.
- **Доступ.** Токен Identity не содержит пользователя, поэтому `account_id` не с чем сравнить. Защита — политика `ReceiptsService` и фильтр по `account_id` в каждом запросе. Чужой чек отвечает `NotFound`.
- **Чего нет в ответе.** `receipt_url` появится с настоящим провайдером (Billing-003.1). Провайдера и ссылок `/legal/*` в контракте нет, ссылки показывает сам Identity.
- **Лимит.** Отдельный от остального gRPC, 1200 запросов в минуту на реплику.

**Статус на 2026-12-04:** Identity реализовал раздел «Покупки» и gRPC-клиент. Семь проверок
с тестовым Billing покрыли машинную авторизацию, свои и чужие чеки, пагинацию и безопасные ссылки.
Осталась сквозная проверка Identity с настоящим Billing.

Зависит: L3, Identity-005 (Identity-каркас). Раздел «Покупки» в Identity реализуется в плане Identity.

Файлы: `ReceiptsService` (`ListReceipts`, `GetReceipt`), модель чека из `orders` (сумма, валюта, SKU, дата, признак возврата).
Тесты:
- `ListReceipts_AccountWithOrders_ReturnsOnlyOwnReceipts`
- `ListReceipts_NextPage_ReturnsFollowingItems`
- `GetReceipt_ForeignReceiptId_ReturnsNotFound`
- `GetReceipt_ReversedOrder_ReturnsReversedStatus`
- `ListReceipts_CallerWithoutMachineIdentity_ReturnsUnauthenticated`

Команды: `timeout 900 dotnet test tests/Billing.Integration.Tests --filter FullyQualifiedName~Receipt`.
Приёмка: Identity получает список и карточку чека; чужие чеки недоступны.

<a id="l6-backoffice"></a>
<a id="billing-007"></a>

### Billing-007. Backoffice (L6)

Зависит: L3, Backoffice-004 (раздел Identity в Backoffice). Страницы раздела — в плане Backoffice; здесь серверная часть.

Файлы: `OperationsService`: предложения и цены (CRUD), провайдеры (включение, приоритет), заказы и события (чтение), ручной возврат. Роли — `billing.admin` (все операции) и `billing.viewer` (чтение) из токена; собственного audit нет. В Production включить fake через админку невозможно: адаптер там не регистрируется, а включение в конфигурации не даёт сервису стартовать. В Development и Staging провайдера fake с зарегистрированным адаптером админка включает и выключает. Команды изменения предложений, цен и провайдеров, а также ручной возврат при успехе возвращают `google.protobuf.Empty`.
Тесты:
- `UpdatePrice_BillingAdmin_ChangesOfferPrice`
- `UpdatePrice_BillingViewer_ReturnsPermissionDenied`
- `ListOrders_BillingViewer_ReturnsOrders`
- `RefundOrder_BillingAdmin_ProducesPurchaseReversed`
- `RefundOrder_BillingViewer_ReturnsPermissionDenied`
- `RefundOrder_AlreadyReversedOrder_ReturnsFailedPrecondition`
- `EnableProvider_FakeInProduction_ReturnsFailedPrecondition`

Команды: `timeout 900 dotnet test Elwark.Billing.slnx --filter FullyQualifiedName~Operations`.
Приёмка: Backoffice.Server выполняет все операции по ролям; запись цены не меняет уже созданные checkout.

#### Серверная часть (2026-12-24)

Реализованы все 12 методов `OperationsService` на внутреннем порту с ограничением частоты. Чтение — политика `billing.admin.read`, изменения и возврат — `billing.admin.write`. Миграций и изменений схемы нет. В плане тесты `UpdatePrice_…` и `EnableProvider_…` называются по методам proto: `SetPrice_…` и `SetProvider_…`.

Решения:

- **Конкуренция.** В `SetOffer` и `SetPrice` предусловие — `updated_at`: без него запись создаётся (есть — `AlreadyExists`), с ним изменяется (нет — `NotFound`, другое значение — `Aborted`). Сравнение с точностью хранения. `updated_at` предложения меняется и при изменении его цен.
- **Цены.** `price_id` задаёт вызывающий. `bindings` — полный набор: Billing добавляет, меняет и удаляет привязки. `sku` цены и `product_id` предложения неизменны. Вторая активная цена той же страны или базовая — `FailedPrecondition`.
- **Удаление.** `DeletePrice` физически удаляет цену с привязками, checkout и заказы хранят свой снимок. `DeleteOffer` отклоняется, пока у предложения есть цены.
- **Провайдеры.** Создать или включить провайдера без зарегистрированного адаптера нельзя (`FailedPrecondition`), выключить можно. Так fake не включается в Production. `secret_reference` не возвращается и не меняется. Для провайдера действует последняя запись.
- **Списки.** Предложения по `sku`, цены по (`sku`, `price_id`), провайдеры по идентификатору, заказы от новых к старым, события заказа по (`received_at`, `id`). Фильтры цен действуют вместе, `provider_id` и `provider_item` — в одной привязке.

- **Порядок блокировок.** `offers`, затем `providers`; advisory lock — только при создании предложения и в `SetProvider`. Команды берут часть общей цепочки Billing-003, по командам — в [LockOrder.md](../src/Billing.Infrastructure/Persistence/LockOrder.md).

Ограничение возврата: если провайдер без идемпотентного возврата не дал определённого ответа, `RefundOrder` дальше отвечает `refund-pending`, и метода, снимающего это состояние, нет. Решить в Billing-003.1.

#### Разбор отложенных событий (2026-12-24)

Реализованы `ListReviewEvents` (`billing.admin.read`) и `RetryReviewEvent` (`billing.admin.write`), всего 14 методов `OperationsService`. Contracts — новая схема под тег 1.0.16. Миграций, изменений схемы и правил обработки нет.

Решения:

- **Список.** Только события в статусе разбора, от новых к старым по идентификатору, с keyset-токеном как у заказов. Фильтр по причине необязателен; `UNSPECIFIED` или неизвестное значение — `InvalidArgument`. `updated_at` — `processed_at` (когда событие отложено), `received_at` — время приёма. `order_id` — заказ с теми же `provider_id` и `provider_order_id`, если он есть.
- **Индекс.** У списка нет индекса по статусу разбора, он просматривает `provider_events`. Индекс добавить миграцией до настоящих продаж (Billing-003.1).
- **Нечитаемые строки.** Строка с причиной `Unreadable` или со значениями, не проходящими проверку value objects, не ломает список: поля, которые прочитать нельзя, отсутствуют (включая время вне диапазона .NET), неизвестные вид и причина — `UNSPECIFIED`. Поэтому список читает столбцы без конвертеров (запрос в `RawSql`).
- **Повтор.** Только возвращает событие в очередь: `Pending`, причина и `processed_at` пусты, `attempts` 0, `next_attempt_at` сейчас, lease нет. Обрабатывает Worker (`ProcessProviderEvents`) по обычным правилам, событие может снова уйти на разбор.
- **Отказы.** Нет или неверны `event_id` или `updated_at` — `InvalidArgument`; события нет — `NotFound`; не в разборе, причина `Unreadable` или нечитаемый `processed_at` — `FailedPrecondition`; другой `updated_at` (с точностью хранения) — `Aborted`. Изменение — один условный `UPDATE` (id, статус разбора, прежний `processed_at`), из двух одновременных повторов успешен один. В журнале — `Information` только с идентификатором события.
- **Возврат без оплаты.** Возврат с причиной `PaymentNotReceived`, повторённый без своей оплаты, ждёт её и, будучи старше предела, на следующем запуске снова уходит на разбор. Это принято.

Остаётся (требует изменения Contracts или других репозиториев):

- страницы раздела в Backoffice;
- проверка с настоящим делегированным токеном Identity (аудитория `billing-admin`): Identity его ещё не выдаёт.

<a id="l7-fit-позже"></a>
<a id="billing-008"></a>

### Billing-008. Fit (позже) (L7)

Зависит: Billing-004, Fit-005, решение владельца о подписках и появление платных тарифов Fit ([спецификация Fit](../../Elwark.Fit/docs/01-product-spec.md): сейчас платные тарифы исключены). Не входит в очередь до этого решения.
Файлы: подписки (`subscriptions`, события `SubscriptionRenewed`/`SubscriptionEnded`, `CancelSubscription`), сиды SKU Fit.
Тесты (набросок): `Renew_ActiveSubscription_ProducesSubscriptionRenewed`, `Cancel_ActiveSubscription_ProducesSubscriptionEnded`, `Cancel_ForeignAccount_ReturnsNotFound`.
Приёмка: уточняется после решения.

<a id="billing-009"></a>

### Billing-009. Billing.Cli и доставка по стандарту

**[ ]** Выделено из Elwark-007 решением владельца от 2026-12-24.

- `Billing.Cli` с командами `migrate` и `verify-database`. Api больше не применяет миграции и не сверяет схему в проверках готовности.
- CI, публикация образов, выкладка и откат по образцу Fit: `verify.sh`, `release.json`, `deploy.yml`.
- Helm по стандарту: образы по digest, задание миграции, init-контейнер проверки схемы, сетевые политики, Ingress, общие пробы.
- Smoke в Compose с проверкой вызова Worker → Api.

## Криптографический профиль

Решение владельца 2026-12-03: до выпуска поднять защиту стабильными средствами. Общие правила — [криптографический профиль Elwark](../../Elwark.Contracts/docs/CRYPTO-PROFILE.md). Задачи выполняются вместе с указанными этапами и входят в их приёмку.

- [ ] **SEC-L1 (L1, Billing-002).** Пакеты — последние стабильные версии для net11.0 (V1); образ — Linux с OpenSSL 3.5 и новее (T2), тег и `openssl version` — в отчёт.
- [x] **SEC-L2 (L1, Billing-002).** Machine-токены и токены сотрудников Identity принимаются только с `ES384`; токен с другим алгоритмом отклоняется (тест).
- [x] **SEC-L3 (L1, Billing-002).** В коде нет отключения проверки сертификатов. Исходящий клиент доставки событий появится в L3, где проверку T3 нужно повторить.
- [ ] **SEC-L4 (L2b и L3, Billing-003.1 и Billing-004).** Подпись вебхуков проверяется алгоритмом провайдера; секреты провайдеров — только в окружении (K1); если Billing хранит секреты, шифрование — AES-256-GCM (A2).
- [ ] **SEC-L5 (staging, Elwark-002).** Внешний домен (страница возврата, вебхуки) договаривается по TLS 1.3 (T1); результат — в отчёт.

## Открытые вопросы

Условия реальных продаж отложены до L2b, вопрос о подписках Fit — до L7. Оба этапа выполняются отдельно от интеграции с `FakeProvider`.

## Бренд

- Billing — сервис платформы, несёт бренд Elwark.
- Старый фронтенд и его оставшиеся ссылки на снятые с использования ресурсы удаляются на L1.
- Когда у сервиса появится страница возврата (см. внешний домен), её favicon-набор (`favicon.ico`, `favicon.svg`, `apple-touch-icon.png`) и знак Elwark берутся из `Elwark.Branding/brands/elwark` (`exports/` для растров, `source/` для SVG) и копируются вручную.
- Elwark-знак тихий: только favicon и подпись, без крупного логотипа.
