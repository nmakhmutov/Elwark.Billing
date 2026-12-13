# Elwark.Billing

Сервис платежей Elwark на .NET 11. На этапе [L1](docs/PLAN.md#l1-каркас) работают запуск API и Worker, миграция PostgreSQL, проверки состояния и политики доступа. Каталог, оформление покупки и тестовая страница оплаты относятся к L2.

## Локальный запуск

Из корня репозитория с инициализированным `contracts/proto` и запущенным Docker Compose v2 выполните одну команду.

```sh
timeout 900 docker compose up --build --wait --wait-timeout 120
```

Compose запускает PostgreSQL 18, применяет миграцию отдельным процессом и ждёт готовности API и Worker. База доступна только через общий Unix-сокет контейнеров. Остановка через `timeout 60 docker compose down` сохраняет том базы.

| Сервис | Проверка готовности | Что проверяется |
|---|---|---|
| API | [localhost:5080/health/ready](http://127.0.0.1:5080/health/ready) | Доступна БД и нет неприменённых миграций |
| Worker | [localhost:5082/health/ready](http://127.0.0.1:5082/health/ready) | Состояние планировщика Quartz |

На тех же портах `/health/live` проверяет процесс. Порт `127.0.0.1:5081` выделен для локального gRPC по HTTP/2. Бизнес-методы подключаются поэтапно с L2. Внутренние вызовы в Kubernetes используют TLS 1.3.

## Конфигурация

| Переменная | Назначение |
|---|---|
| `ConnectionStrings__Billing` | Строка подключения Npgsql для текущего процесса |
| `Billing__Identity__Authority` | HTTPS-адрес издателя токенов. Для Compose задаётся через `BILLING_IDENTITY_AUTHORITY`, по умолчанию `https://host.docker.internal:5001` |
| `Billing__Providers__Fake__Enabled` | По умолчанию выключено. Значение `true` допускается только в Development и Staging. В локальном Compose включено |

API принимает подписанные ES384 токены доступа с опубликованным `kid`. Политика чтения чеков требует клиента `elwark.identity.api`, аудиторию `billing` и scope `billing.receipts.read`. Для делегированных вызовов Backoffice подготовлены аудитория `billing-admin` и scopes `billing.admin.read`, `billing.admin.write`. Чтение доступно ролям `billing.viewer` и `billing.admin`, запись только `billing.admin`. Выдача этих делегированных токенов в Identity и административные методы Billing остаются частью интеграции L6.

## Сборка и проверки

Нужны SDK 11.0.100 и Docker для Testcontainers. Проекты используют только схемы из текущего подмодуля `contracts/`.

```sh
timeout 300 dotnet restore Elwark.Billing.slnx --locked-mode
timeout 600 dotnet build Elwark.Billing.slnx -c Release --no-restore
timeout 900 dotnet test Elwark.Billing.slnx -c Release --no-build
timeout 600 dotnet format Elwark.Billing.slnx --no-restore --verify-no-changes
timeout 300 dotnet list Elwark.Billing.slnx package --vulnerable --include-transitive --no-restore
```

## База и развёртывание

Перед запуском реплик один процесс API выполняет `dotnet Billing.Api.dll --migrate-database` и завершается. Серверы сами схему не меняют. Единственная миграция `InitialSchema` создаёт восемь таблиц Billing и 16 таблиц Quartz 4.10.0. При регенерации миграции сохраните вызовы `migrationBuilder.Sql(QuartzSchema.Create)` и `migrationBuilder.Sql(QuartzSchema.Drop)` в `Up` и `Down`. Эти таблицы обслуживает планировщик, они не входят в модель EF.

В [Dockerfile](Dockerfile) есть цели `api` и `worker`. [Helm-чарт](deploy/helm/billing/values.yaml) принимает полные имена образов с тегами в `image.api` и `image.worker`, адрес `identityAuthority` и имена заранее созданных Kubernetes Secrets.

- `connectionSecret` и `migrationSecret` содержат ключ `ConnectionStrings__Billing` для процессов сервиса и задания миграции соответственно. Права на изменение схемы нужны заданию миграции.
- `tlsSecret` содержит `tls.crt` и `tls.key` для внутреннего gRPC.
- По умолчанию выбрано окружение Production. Для тестовой конфигурации используйте `environment=Staging` и `fakeEnabled=true`.
