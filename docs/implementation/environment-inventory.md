# Billing. Окружения и настройки O0

Снимок источников описан в [реестре потребителей](consumer-inventory.md#snapshot). Реестр содержит имена,
назначение и ссылки на объявления. Наличие значений и активных окружений по этим файлам не проверялось.
[Порядок O0–O4][order] · [Внешние условия][external].

## Текущие объявления старого кабинета

Образ собирает Vite и раздаёт статику через nginx. Клиентские настройки `VITE_*` попадают в сборку,
их объявление не подтверждает наличие рабочего провайдера OIDC или API. Старый кабинет удаляется на L1.
[Dockerfile][docker] · [L1][l1].

| Окружение и компонент | Имя | Назначение и подтверждённая обязательность | Источник |
| --- | --- | --- | --- |
| Локальная разработка и сборка SPA, OIDC | `VITE_OIDC_AUTHORITY` | Issuer для OIDC discovery и входа, база ссылки привязки способа входа. Используется непосредственно в коде | [Шаблон][env] · [AuthProvider][auth] · [Способы входа][connections] |
| Локальная разработка и сборка SPA, OIDC | `VITE_OIDC_CLIENT_ID` | Публичный идентификатор клиента для OIDC. Требуется для живого входа | [Шаблон][env] · [AuthProvider][auth] |
| Локальная разработка и сборка SPA, OIDC | `VITE_OIDC_SCOPE` | Запрашиваемые права входа и доступа к People. Фактический набор разрешений окружения не проверен | [Шаблон][env] · [AuthProvider][auth] |
| Локальная разработка и сборка SPA, OIDC | `VITE_OIDC_REDIRECT_URI` | Callback после входа. Требуется соответствие регистрации публичного клиента | [Шаблон][env] · [AuthProvider][auth] · [Маршруты][app] |
| Локальная разработка и сборка SPA, OIDC | `VITE_OIDC_POST_LOGOUT_REDIRECT_URI` | Настроенный возврат после выхода. Регистрация и доступность URL не проверены | [Шаблон][env] · [AuthProvider][auth] · [Sidebar][sidebar] |
| Локальная разработка и сборка SPA, HTTP | `VITE_API_URL` | База Axios для операций с People. Нужна для целевого адреса HTTP-запросов старого кабинета | [Шаблон][env] · [HTTP-клиент][client] |
| Локальная разработка, Vite | `server.port`, `dev` | Настройка порта dev-server и скрипт запуска. Объявление локального процесса | [vite.config.ts][vite] · [package.json][pkg] |
| Браузер, пользовательская сессия | OIDC access token, `Authorization`, `Accept-Language` | Динамический bearer из текущей OIDC-сессии для защищённых вызовов. Язык берётся из настроек интерфейса. Статического секрета для сессии в этих объявлениях нет | [AuthProvider][auth] · [ApiClientProvider][api-provider] · [HTTP-клиент][client] |
| Старый контейнер, сборка | Стадии Node и nginx, `COPY`, npm-скрипт `build` | Установка зависимостей, сборка статики, копирование статики в nginx. Объявленных `ARG` и `ENV` в старом Dockerfile нет | [Dockerfile][docker] · [package.json][pkg] |
| Старый контейнер, nginx | `listen`, `server_name`, `root`, `index`, `try_files`, `location`, `add_header` | Статическая выдача, SPA fallback, cache/security headers. `proxy_pass` отсутствует | [nginx.conf][nginx] |
| Старый контейнер, Compose | `TAG`, `image`, `build.context`, `deploy.resources.limits.memory`, `ports`, `networks`, `external` | Тег образа с fallback, контекст сборки, лимит памяти, публикация порта и внешняя сеть. Значения и доступность сети не проверены | [docker-compose.yml][compose] |
| CI старого кабинета | `TAG`, `SERVICE`, `runs-on`, `working-directory` | Старый workflow собирает сервис через Compose и вызывает сценарий на runner. Ссылок `secrets.*` или `vars.*` в отслеживаемом workflow нет. Файлы runner и предоставленные ему credentials неизвестны | [deploy.yml][workflow] · [docker-compose.yml][compose] |

Шесть имён `VITE_*` совпадают в шаблоне и типах клиента. Игнорируемые файлы окружения и данные
внешнего runner вне среза. [Шаблон][env] · [Типы][types] · [gitignore][ignore].

## Планируемый Billing

В зафиксированном дереве отсутствуют настройки и переменные действующего платёжного сервиса. В плане названы
два ключа конфигурации. Остальные строки описывают потребность без утверждённого имени ключа. Railway
staging и production планируются в одном проекте с отдельными окружениями. [План Billing][plan] ·
[Мастер §2.1][platform].

| Планируемое окружение и компонент | Имя или потребность | Назначение и зависимость | Источник |
| --- | --- | --- | --- |
| Development, интеграционные тесты, Railway staging, FakeProvider | `Billing:Providers:Fake:Enabled` | Явное включение тестовой оплаты. Присутствие включённого fake в Production должно приводить к отказу запуска. Ключ указан в плане, файлов реализации нет | [API и L1][plan] |
| Development, Railway staging, доставка Folio | `ProductEndpoints` | Адрес native gRPC-приёмника BillingEventsService Folio задаётся конфигурацией. Вложенные имена и значения не утверждены | [L4][l4] |
| Development и интеграционные тесты, данные | PostgreSQL, параметры подключения, имена ключей не заданы | Локальная БД/Compose и изолированная БД Testcontainers требуются для L1. Тесты используют FakeProvider | [L1][l1] · [Правила][rules] |
| Railway staging и production, данные | Отдельная PostgreSQL, строка подключения, роль/пароль БД, имена ключей не заданы | Требуются для запуска, миграций, checkout, заказов и outbox. Конфигурацию закрепляют L1/O1. Подключение и готовность проверяются на O2 | [L1][l1] · [Мастер §2.1][platform] |
| Development, staging и production, аутентификация gRPC | Identity issuer, audience и scopes, разрешённые machine callers, собственный machine client и credential для исходящих вызовов, имена ключей не заданы | Billing проверяет токены Identity для входящих RPC и получает машинный доступ к получателям. Включение доставки `AccountDeleted` к Billing требует L0 и договора о приёмнике с Identity | [L1][l1] · [Решения Billing][plan] · [Мастер §2.2–2.3 / §2.6][master] |
| Страницы оплаты и чеков, ссылки | Базовый URL Identity.Api, имя ключа не задано | Ссылки на `/legal/terms` и `/legal/privacy`. URL берётся из конфигурации, содержание документов принадлежит Identity | [Решения Billing][plan] · [L5][l5] |
| Railway staging и production, сеть и хостинг | Приватные gRPC адреса, HTTPS webhook/return, домены, TLS, мониторинг, манифест `railway.json`, имена переменных не заданы | Домен, сеть и манифест нужны для O1–O3. Приватный TLS/h2c уточняется на O1. Fake-страница доступна в разрешённых тестовых окружениях | [Мастер §2.1][platform] · [L1][l1] |
| CI, L1 | `.github/workflows/billing.yml`, SDK и тестовая PostgreSQL, имена переменных и секретов CI не заданы | Планируемая сборка и интеграционные тесты. Contracts берётся с опубликованного тега, pin выполняет владелец | [L1][l1] · [Contracts K1.4][k14] |
| Sandbox настоящего провайдера и production, L2b | Provider credential для API и ключ/секрет проверки вебхука, имена ключей не заданы | Учётные данные берутся из окружения. Провайдер, модель и страны/валюты зависят от L0. Sandbox проверяется отдельно на изолированных данных, production credentials для тестов не требуются | [L0][l0] · [L2b][l2b] · [Правила][rules] |

| Внешнее условие | Что блокирует |
| --- | --- |
| Выпуск Contracts и pin с четырьмя Billing proto, Identity machine identity | Приёмку L1 и межсервисные gRPC-проверки L2–L6. Локальный путь Contracts в L1 допускается для прототипа |
| Выбор платёжного провайдера, модели, стран/валют и чеков L0, доступ к sandbox | L2b и production-оплату. Стенд с FakeProvider входит в L1–L6 |
| Решение L0 о хранении финансовых записей и персональных связях | Реализацию обязательного приёмника `AccountDeleted` в Billing и его сквозную проверку |
| Identity issuer/origins, TLS, PostgreSQL и ключи, Railway-проект, домены, мониторинг | Живую авторизацию, развёртывание и сквозные проверки O1–O3/M10–M12 |
| Подтверждённый текст LEGAL-1 | Приёмку на M10 |
| .NET SDK, Docker и тестовая БД | Сборку и тесты будущего сервиса в L1–L6. Сверка O0 выполнена по файлам |

[Мастер §6][external] · [Этапы Billing][plan].

## Сверка имён

Команды из корня Billing выводят только имена файлов и совпавшие имена настроек. Код выхода `1`
у последнего `git grep` ожидаем для этого среза и означает отсутствие совпадений.

```sh
timeout 10s git ls-files -- .env.example .gitignore .github Dockerfile docker-compose.yml nginx.conf vite.config.ts src/vite-env.d.ts
timeout 10s git grep -n -o -E 'VITE_[A-Z0-9_]+' HEAD -- .env.example src/vite-env.d.ts src
timeout 10s git grep -n -o -E '(TAG|SERVICE|runs-on|working-directory)' HEAD -- .github/workflows/deploy.yml docker-compose.yml
timeout 10s git grep -n -o -E '(Billing:Providers:Fake:Enabled|ProductEndpoints)' HEAD -- docs/PLAN.md
timeout 10s git grep -n -o -E '(secrets\.[A-Z0-9_]+|vars\.[A-Z0-9_]+|^[[:space:]]*(ARG|ENV)[[:space:]])' HEAD -- .github/workflows Dockerfile
```

[master]: ../../../ELWARK-MIGRATION.md#22-связи-сервисов
[order]: ../../../ELWARK-MIGRATION.md#4-порядок-m00m12
[platform]: ../../../ELWARK-MIGRATION.md#21-платформа-и-сервисы
[external]: ../../../ELWARK-MIGRATION.md#6-внешние-условия
[env]: ../../.env.example
[ignore]: ../../.gitignore
[types]: ../../src/vite-env.d.ts
[auth]: ../../src/auth/AuthProvider.tsx
[connections]: ../../src/pages/connections/ConnectionsPage.tsx
[app]: ../../src/App.tsx
[sidebar]: ../../src/components/layout/Sidebar.tsx
[client]: ../../src/api/client.ts
[api-provider]: ../../src/api/ApiClientProvider.tsx
[vite]: ../../vite.config.ts
[pkg]: ../../package.json
[docker]: ../../Dockerfile
[nginx]: ../../nginx.conf
[compose]: ../../docker-compose.yml
[workflow]: ../../.github/workflows/deploy.yml
[rules]: ../../AGENTS.md
[plan]: ../PLAN.md
[l0]: ../PLAN.md#l0-решения-владельца
[l1]: ../PLAN.md#l1-каркас
[l2b]: ../PLAN.md#l2b-адаптер-настоящего-провайдера
[l4]: ../PLAN.md#l4-folio-этап-s9
[l5]: ../PLAN.md#l5-identity-чеки
[k14]: ../../../Elwark.Contracts/docs/MIGRATION.md#k14-proto-billing
