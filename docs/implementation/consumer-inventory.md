# Billing. Инвентарь потребителей M00

<a id="snapshot"></a>

## Снимок исходников

На 3 декабря 2026 года, ветка `master`, HEAD `e455a25fa38090246002c534f00bb5c6b0cebac3`.
До и после инвентаризации `git status --porcelain=v1 --untracked-files=all` пуст. В срезе 79 отслеживаемых
путей. SHA-256 по отслеживаемым путям и содержимому рабочих файлов
`895e115bbd370c441eb73bd7cc6da88327b4ce386dbd3bcee7e8207df9d52343` вычислен по записям
`путь в байтах + NUL + двоичный SHA-256 файла` в порядке сортировки путей по байтам. Неотслеживаемых
входных файлов нет. Для `contracts/` нет записей в индексе. Состояние запущенных окружений неизвестно.
[O0](environment-inventory.md) · [Мастер, §3–4][master].

В репозитории есть старый React/Vite кабинет аккаунта. Решение владельца на L1 охватывает удаление его
`src/`, `public/`, `index.html`, `package.json`, `package-lock.json`, `vite.config.ts`, `eslint.config.js`,
`tsconfig*.json`, `nginx.conf` и замену старых `Dockerfile`, `docker-compose.yml`, корневого `README.md`.
Конфигурация и workflow старого кабинета учтены в O0. В дереве пока нет `Elwark.Billing.slnx`, проектов .NET,
платёжных обработчиков, миграций, тестов сервиса или манифеста Railway. [Правила][rules] · [L1][l1].

<a id="legacy"></a>

## Текущие действия старого кабинета

Для десяти прямых Axios-вызовов база задаётся `VITE_API_URL`. Общий клиент использует access token текущего
пользователя, если он выдан, и передаёт `Accept-Language`. Пути ниже относительны этой базе. People.Api
владеет данными аккаунта и словарями и объявляет соответствующие read/write policy. Работающий адрес
конкретного окружения не проверялся. [Клиент][client] · [Маршруты People][people-accounts] ·
[Словари People][people-dictionaries] · [Права People][people-policy].

Во всех строках LEG цель для Billing — удаление исходной поверхности на M09B/L1. Целевое право Billing
не применяется, поскольку операции кабинета и его зависимости удаляются вместе с интерфейсом. Статус
исходника — «в дереве», статус удаления — `TODO`. Отдельные операции self-кабинета и переход Identity
с People отслеживает [реестр Identity][identity]. [Основание L1][l1].

| Действие | Вызывает → принимает, текущий владелец | Исходное право или условие | Источник и назначение |
| --- | --- | --- | --- |
| LEG-01 `GET accounts/me` | Браузер → People.Api, аккаунт People | `people:read`, свой аккаунт | Общие профиль, адреса и способы входа для компоновки и трёх страниц. [useAccount][account] · [AppLayout][layout] · [Sidebar][sidebar] |
| LEG-02 `PUT accounts/me` | Браузер → People.Api, профиль People | `people:write`, свой аккаунт | Сохранение имени, псевдонима, языка, страны и часового пояса. [useUpdateAccount][account] · [Профиль][profile] |
| LEG-03 `POST accounts/me/emails` | Браузер → People.Api, контакты People | `people:write`, свой аккаунт | Добавление email из формы. [useAddEmail][account] · [Форма][email-add] |
| LEG-04 `DELETE accounts/me/emails/{email}` | Браузер → People.Api, контакты People | `people:write`, свой аккаунт, подтверждение в UI | Удаление адреса. [useDeleteEmail][account] · [Страница][emails] |
| LEG-05 `POST accounts/me/emails/status` | Браузер → People.Api, контакты People | `people:write`, свой аккаунт | Назначение основного адреса. [useSetPrimaryEmail][account] · [Страница][emails] |
| LEG-06 `POST accounts/me/emails/verify` | Браузер → People.Api, контакты People | `people:write`, свой аккаунт | Запрос подтверждения адреса, затем форма кода. [useRequestEmailVerification][account] · [Страница][emails] |
| LEG-07 `PUT accounts/me/emails/verify` | Браузер → People.Api, контакты People | `people:write`, свой аккаунт, challenge и код | Подтверждение адреса. [useConfirmEmail][account] · [Форма][email-confirm] |
| LEG-08 `DELETE accounts/me/connections/{service}/identities/{identity}` | Браузер → People.Api, способы входа People | `people:write`, свой аккаунт, подтверждение в UI, неизвестный тип отклонён в UI | Отвязка Google или Microsoft, по этим двум шаблонам People объявлены отдельные маршруты. [useDeleteConnection][account] · [Страница][connections] · [Маршруты People][people-accounts] |
| LEG-09 `GET countries` | Браузер → People.Api, словарь People | `people:read` | Список стран для профиля. [useCountries][world] · [Профиль][profile] |
| LEG-10 `GET timezones` | Браузер → People.Api, словарь People | `people:read` | Список часовых поясов для профиля. [useTimezones][world] · [Профиль][profile] |
| LEG-11 `GET /.well-known/openid-configuration`, `GET /connect/authorize`, `POST /connect/token` | Браузер → issuer из `VITE_OIDC_AUTHORITY`, OIDC Identity | Discovery публичный. Вход через публичный OIDC-клиент, authorization code, заданные redirect и scopes | AuthGuard вызывает `signinRedirect`, обмен кода и обновление ведёт OIDC-библиотека. `automaticSilentRenew` включён, фактическое обновление в окружении не проверено. [AuthGuard][auth-guard] · [AuthProvider][auth] · [Маршруты Identity, H01/H02/H06][identity] |
| LEG-12 `GET /authentication/login-callback` | Identity через браузер → старый SPA, маршрут у старого кабинета | Успешный OIDC flow с зарегистрированным redirect | Callback обрабатывается OIDC-клиентом, затем открывается `/`. [Маршруты][app] · [Callback][callback] |
| LEG-13 `GET /connect/logout` | Браузер → issuer из `VITE_OIDC_AUTHORITY`, OIDC Identity | Текущая сессия, разрешённый возврат после выхода | `signoutRedirect` с настроенным post-logout redirect. Конкретный URL разрешает discovery. [Sidebar][sidebar] · [AuthProvider][auth] · [Маршруты Identity, H04][identity] |
| LEG-14 `GET /append?returnUrl={returnUrl}` | Браузер → Identity из `VITE_OIDC_AUTHORITY`, начало привязки у Identity | Пользователь в старом кабинете, дальнейшую привязку проверяет Identity | Ссылка «Добавить способ входа» с закодированным адресом возврата. [Страница][connections] · [Маршруты Identity, H11][identity] |
| LEG-15 `GET /{alpha2}.svg` | Браузер → FlagCDN (`flagcdn.com`), внешний владелец ресурса | Без bearer, запрос изображения при показе списка | Флаг страны для профиля. Доступность CDN и разрешение политики в браузере не проверены. [Генератор URL][types] · [Профиль][profile] |
| LEG-16 `GET` URL из `Account.picture` | Браузер → origin изображения из ответа профиля, владелец содержимого по URL | Браузер загружает изображение, клиент People не прикладывает к нему bearer | Аватар в меню и боковой панели. Фиксированный origin не указан. [Тип профиля][types] · [Sidebar][sidebar] |
| LEG-17 `GET /`, `GET /emails`, `GET /connections`, `GET` статических ресурсов | Браузер → nginx/SPA, старый кабинет | Статика доступна по HTTP. Защищённые экраны проверяет AuthGuard | Профиль, адреса и способы входа, SPA fallback и статика с origin кабинета. [Маршруты][app] · [nginx][nginx] |

В области старого клиента нет вызова `DELETE accounts/me`. `DeleteConfirmDialog` переиспользуется для
отвязки способа входа и удаления email. В дереве Billing нет ни потребителя финансовых событий Identity,
ни клиента платёжного сервиса. [Account hooks][account] · [Способы входа][connections] · [Адреса][emails].

<a id="target"></a>

## Согласованный граф будущего сервиса

На HEAD Contracts `099493bba56a23b7ec209eea0bf7880a11dbbd1b` каталог `proto/elwark/billing/` отсутствует.
Четыре proto Checkout, Receipts, Operations и BillingEvents перечислены в K1.4 для выпуска M01 или
следующего выпуска до L1. В Contracts есть черновик Identity `AccountEventsReceiverService` с
`DeliverAccountEvent` и типом `AccountDeleted`. Для Billing нет опубликованного pin и обработчиков.
[Contracts K1.4][k14] · [Черновик Identity][identity-events] · [Мастер §4.1][master].

Исходное право всех целевых строк для Billing неприменимо до реализации операции. Текущие владельцы
переносимых функций обозначены в строках. Во внутренних вызовах используется native gRPC с машинными
токенами Identity. Конкретные audience, имена разрешений и состав RPC, где ещё открыты, закрепляются
владельцами Contracts и вызывающей/принимающей стороны на K1.1/K1.4, M01 и M05. AccountId задаёт Identity.
Он положительный `bigint`, на wire — десятичная строка общего `elwark.common.v1.AccountId`.
[План Billing][plan] · [Мастер §2.2–2.4][master].

| Действие и переход | Вызывает → принимает, владельцы | Целевое право и поведение | Шаг, статус и источник |
| --- | --- | --- | --- |
| BILL-01 `CheckoutService.ListOffers`, перенос каталога | Folio → Billing. Сейчас каталог цен Folio принадлежит Folio, целевые предложения, цены и валюты принадлежат Billing | Машинный доступ Folio к предложениям своего продукта, опциональный параметр страны. Модель цен ждёт L0 | M06/S1, M01/K1.4 → M09B/L2, L4/S9 · `TODO`. [L2][l2] · [S9][folio-s9] · [Срез Folio][folio] |
| BILL-02 `CheckoutService.CreateCheckout`, перенос создания сессии | Folio → Billing. Сейчас checkout Folio принадлежит Folio, Billing будет владеть checkout, ценой и заказом | Машинный caller и AccountId покупателя из продукта. Повтор с idempotency key возвращает ту же сессию в согласованном окне. Billing отдаёт ID и HTTPS-URL оплаты | M06/S1, M01/K1.4 → M09B/L2, L4/S9 · `TODO`. [L2][l2] · [S9][folio-s9] |
| BILL-03 `CheckoutService.GetCheckout`, чтение статуса | Folio → Billing. Folio владеет исходными заказами, Billing будет владельцем checkout | Машинный caller и контроль доступа покупателя к своей сессии на стороне продукта, точный контракт проверки ждёт K1.4. Статус или redirect не выдают лицензию | M01/K1.4 → M09B/L2, L4/S9 · `TODO`. [L2][l2] · [S9][folio-s9] |
| BILL-04 `CheckoutService.ListOffers`, `CreateCheckout`, `GetCheckout`, новый потребитель | Fit → Billing. Сейчас у Fit нет платных тарифов. Billing владеет предложениями и оплатой, Fit — привязкой SKU к своему доступу | Машинный caller Fit. Право на тариф, audience и scopes ждут решения о платных планах | M01/K1.4, L7 вне объёма M09B до решения · `TODO`, отложено. [L7][l7] · [Срез Fit][fit] |
| BILL-05 `ReceiptsService.ListReceipts` | Identity.Api → Billing, сейчас заказы Folio у Folio. Billing будет владельцем чеков, Identity — кабинетом «Покупки» | Машинная авторизация и AccountId текущего пользователя Identity. Пагинация только своих чеков. Кто формирует чек, решит L0 | M01/K1.4, M03/I3 → M09B/L5 · `TODO`. [L5][l5] · [Срез Identity, T03][identity] |
| BILL-06 `ReceiptsService.GetReceipt` | Identity.Api → Billing, владельцы как у BILL-05 | Те же ограничения на AccountId плюс проверка принадлежности чека. Статус возврата виден в карточке, данные чужого чека недоступны | M01/K1.4, M03/I3 → M09B/L5 · `TODO`. [L5][l5] |
| BILL-07 `OperationsService`, предложения и цены, чтение и CRUD | Backoffice.Server → Billing. Цены сейчас принадлежат Folio, предложения и цены переходят Billing | `billing.viewer` и `billing.admin` читают, `billing.admin` пишет. Изменение цены сохраняет цену уже созданной сессии | M01/K1.4, M07 → M09B/L6/B6a · `TODO`. [L6][l6] · [B6a][backoffice-b6a] · [F-GAP-BILLING][billing-parity] |
| BILL-08 `OperationsService`, провайдеры, включение и приоритет | Backoffice.Server → Billing. Текущие данные о провайдерах и маршрутах у Folio, целевой реестр у Billing. Сопоставление прежних правил маршрутизации остаётся открытым в parity | `billing.viewer` и `billing.admin` читают, `billing.admin` меняет разрешённую конфигурацию провайдера. Fake включается только конфигурацией приложения | M01/K1.4, M07 → M09B/L6/B6a · `TODO`. [L6][l6] · [F-GAP-BILLING][billing-parity] |
| BILL-09 `OperationsService`, чтение заказов и событий | Backoffice.Server → Billing. Источник сейчас Folio, владелец целевых заказов и событий — Billing, audit у Backoffice | `billing.viewer` или `billing.admin`, безопасные операционные поля. Точные методы, фильтры и поля ждут K1.4 и сверки parity | M01/K1.4, M07 → M09B/L6/B6a · `TODO`. [L6][l6] · [B6a][backoffice-b6a] · [F-GAP-BILLING][billing-parity] |
| BILL-10 `OperationsService`, ручной возврат, новое действие | Backoffice.Server → Billing, Billing меняет заказ и публикует событие, Backoffice отвечает за audit | `billing.admin`, подтверждение и причина, staff step-up для опасной записи. При таймауте Backoffice пишет `unknown` и оставляет решение о повторе оператору | M01/K1.4, M07 → M09B/L3, L6/B6a · `TODO`. [L3][l3] · [L6][l6] · [B6a][backoffice-b6a] |
| BILL-11 `BillingEventsService.HandleBillingEvent`: `PurchaseCompleted` и `PurchaseReversed`, замена webhook для продукта | Производитель Billing → подписчики Folio и, после L7, Fit по своим заказам. Сейчас webhook и выдача принадлежат Folio. Billing будет владеть оплатой и outbox, получатель — применением к своему доступу | Машинный токен Billing, ACK после коммита, повтор до ACK, дедупликация по `event_id`. Folio дополнительно проверяет `billing_order_id`. `PurchaseCompleted` выдаёт право, `PurchaseReversed` (возврат/чарджбэк) отзывает | M01/K1.4 → M09B/L3, L4/S9 · `TODO`. Fit отложен до L7. [L3][l3] · [S9][folio-s9] · [Срез Fit][fit] |
| BILL-12 `elwark.identity.account.deleted.v1`, обязательная подписка `AccountDeleted` | Identity.Api атомарно пишет событие, Identity.Worker → Billing. Folio и Fit — другие получатели. Identity владеет событием и доставкой, Billing — применением правил к своим записям. Текущего приёмника Billing нет | Native gRPC, машинное разрешение получателя, durable ACK после получения/применения и retry Identity раз в минуту. Черновик RPC уже в Contracts. Точный приёмник и права для Billing закрепляют Identity/Contracts/Billing. Реализация после L0 определит хранение финансовых записей, удаление либо обезличивание персональных связей и видимость после удаления | M01/K1.1, M05/I6 → M09B после L0 · `TODO`. До решения Billing событие не обрабатывает и ничего не стирает. [Мастер §2.6, §2.8][master] · [План Billing][plan] · [Срез Identity, E03/T07/G05][identity] |
| BILL-13 `POST /webhooks/{provider}`, перенос входа | Провайдер → Billing. Платёжный webhook сейчас есть у Folio, целевой вход и обработка принадлежат Billing | Публичный HTTPS, подпись провайдера проверяется до разбора тела. Валидное событие нормализуется, обновляет заказ и попадает в outbox. Тестовый сценарий и адаптер настоящего провайдера разделены по этапам | M06/S1 → M09B/L3, L2b после L0 · `TODO`. [L3][l3] · [L2b][l2b] · [Срез Folio][folio] |
| BILL-14 `GET /fake-checkout/{checkout_id}`, `POST /fake-checkout/{checkout_id}/{action}`, новая тестовая оплата | Браузер покупателя → Billing, сессией, страницей и обработчиком владеет Billing | HTTPS только в Development/staging, POST с anti-forgery и действием `pay`, `decline` или `refund`. Событие идёт в тот же обработчик, что webhook. После действия браузер перенаправляется на `return_url`. URL возврата не подтверждает оплату | M09B/L2–L4 · `TODO`. [План Billing, API][plan] · [L3][l3] |
| BILL-15 `GET /legal/terms`, `GET /legal/privacy`, ссылки из оплаты и чеков | Браузер переходит из страницы Billing или чека → Identity.Api. Публикацией текстов владеет Identity | Публичный HTTPS, согласование текста LEGAL-1 отдельно. Billing указывает ссылки на документы Identity | M03/I3 → M09B/L2, L5 и LEGAL-1 для M10 · `TODO`. [Мастер §2.3/§6][master] · [L5][l5] |
| BILL-16 `CancelSubscription`, `SubscriptionRenewed`, `SubscriptionEnded`, будущие расширения | Fit → Billing для отмены. Billing → Fit для событий. В будущем Billing владеет подпиской, Fit — доступом | Machine identity и запрет отмены чужой подписки, окончательная модель и права по L0/L7 | L7 вне объёма M09B до решения · `TODO`, отложено. [L7][l7] |
| BILL-17 `GET /health/live`, `GET /health/ready`, новые технические проверки | Среда исполнения → Billing.Api, Billing владеет проверками host и PostgreSQL | Политика доступа и публикация технических входов уточняются в L1/O1. Готовность зависит от БД | M09B/L1, O1/O2 · `TODO`. [L1][l1] · [O0](environment-inventory.md) |
| BILL-18 Внешнее создание сессии у настоящего провайдера и переход на его страницу | Billing → платёжный провайдер, затем браузер покупателя → hosted checkout. Сейчас подобный переход обслуживает платёжная часть Folio. Billing будет владеть попыткой checkout, провайдер — обработкой платежа | Серверный HTTPS-вызов с учётными данными из окружения, покупателю выдаётся HTTPS-URL. Провайдер, точные операции, endpoints и права ждут L0/L2b | M06/S1 → M09B/L2b · `TODO`. [L2b][l2b] · [Срез Folio][folio] |
| BILL-19 Страница возврата и переход назад после оплаты | Провайдер через браузер покупателя → HTTPS-страница возврата. Billing отвечает за пограничную страницу, продукт — за пользовательский сценарий покупки | Данные при возврате не подтверждают платёж. Точный маршрут, метод и условия доступа ещё предстоит определить Billing и продуктам. Подтверждение приходит по BILL-11 после обработки BILL-13 | M09B/L2b–L4 · `TODO`. [План Billing, «Технологии»][plan] · [S9][folio-s9] |

Требуются решения владельца на L0 о первом провайдере и модели платежей, странах и валютах, финансовом
хранении при удалении аккаунта, формировании чеков, ценах по странам или валютам и подписках Fit.
Они определяют L2b, production-оплату, обработку `AccountDeleted` и отложенный объём L7. L0 выполняется
отдельно. Конкретные RPC и parity платёжных операций остаются у Contracts/Billing/Backoffice на K1.4 и
L6/B6a. [Решения L0][l0] · [Внешние условия][external] · [F-GAP-BILLING][billing-parity].

## Сверка покрытия

Из корня Billing перечисление охватывает десять Axios-путей и косвенные обращения браузера (LEG-01–LEG-17).
По дереву проверяется отсутствие артефактов целевого сервиса, по соседнему Contracts — отсутствие Billing proto
и наличие черновика получателя событий Identity. Сборка и тесты Billing в этом срезе неприменимы.
[Граница L1][l1] · [Правила][rules].

```sh
timeout 10s git rev-parse HEAD
timeout 10s env GIT_OPTIONAL_LOCKS=0 git status --porcelain=v1 --untracked-files=all
timeout 10s git ls-files
timeout 10s git ls-files --stage -- contracts
timeout 10s git ls-files -- '*.slnx' '*.csproj' '*.cs' '*.proto' global.json railway.json railway.toml
timeout 10s git grep -n -A 2 -E 'client\.(get|put|post|patch|delete)(<|\()' HEAD -- src
timeout 10s git grep -n -E 'signinRedirect|signoutRedirect|automaticSilentRenew|path:|addConnectionHref|flagcdn\.com|account\?\.picture' HEAD -- src
timeout 10s git -C ../Elwark.Contracts rev-parse HEAD
timeout 10s git -C ../Elwark.Contracts ls-tree -r --name-only HEAD -- proto/elwark/billing
timeout 10s git -C ../Elwark.Contracts grep -n -E 'service|rpc|message AccountDeleted' HEAD -- proto/elwark/identity/events/v1/account_events_receiver_service.proto
```

[master]: ../../../ELWARK-MIGRATION.md#22-связи-сервисов
[external]: ../../../ELWARK-MIGRATION.md#6-внешние-условия
[rules]: ../../AGENTS.md
[plan]: ../PLAN.md
[l0]: ../PLAN.md#l0-решения-владельца
[l1]: ../PLAN.md#l1-каркас
[l2]: ../PLAN.md#l2-каталог-и-оплата-на-fakeprovider
[l2b]: ../PLAN.md#l2b-адаптер-настоящего-провайдера
[l3]: ../PLAN.md#l3-вебхуки-заказы-доставка-событий-возвраты
[l5]: ../PLAN.md#l5-identity-чеки
[l6]: ../PLAN.md#l6-backoffice
[l7]: ../PLAN.md#l7-fit-позже
[k14]: ../../../Elwark.Contracts/docs/MIGRATION.md#k14-proto-billing
[identity-events]: ../../../Elwark.Contracts/proto/elwark/identity/events/v1/account_events_receiver_service.proto
[identity]: ../../../Elwark.Identity/docs/implementation/consumer-inventory.md
[folio]: ../../../Elwark.Folio/docs/implementation/consumer-inventory.md
[folio-s9]: ../../../Elwark.Folio/docs/tasks/07-server-refactoring.md#s9-подключение-к-elwarkbilling
[fit]: ../../../Elwark.Fit/docs/implementation/consumer-inventory.md#отложенный-billing
[backoffice-b6a]: ../../../Elwark.Backoffice/docs/superpowers/plans/2026-11-29-unified-backoffice-migration.md#задача-b6a-раздел-billing
[billing-parity]: ../../../Elwark.Backoffice/docs/implementation/folio-parity.md#f-gap-billing
[people-accounts]: ../../../Elwark.People/src/People.Api/Endpoints/AccountEndpoints.cs
[people-dictionaries]: ../../../Elwark.People/src/People.Api/Endpoints/DictionariesEndpoints.cs
[people-policy]: ../../../Elwark.People/src/People.Api/Infrastructure/Policy.cs
[client]: ../../src/api/client.ts
[account]: ../../src/api/hooks/useAccount.ts
[world]: ../../src/api/hooks/useWorld.ts
[types]: ../../src/api/types.ts
[layout]: ../../src/components/layout/AppLayout.tsx
[sidebar]: ../../src/components/layout/Sidebar.tsx
[profile]: ../../src/pages/profile/ProfilePage.tsx
[email-add]: ../../src/pages/profile/components/EmailAddDialog.tsx
[email-confirm]: ../../src/pages/profile/components/EmailConfirmDialog.tsx
[emails]: ../../src/pages/emails/EmailsPage.tsx
[connections]: ../../src/pages/connections/ConnectionsPage.tsx
[auth]: ../../src/auth/AuthProvider.tsx
[auth-guard]: ../../src/auth/AuthGuard.tsx
[callback]: ../../src/auth/CallbackPage.tsx
[app]: ../../src/App.tsx
[nginx]: ../../nginx.conf
