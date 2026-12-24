# Порядок блокировок

Описывает порядок для `AdvisoryLockKey` и построчных блокировок репозиториев. Транзакция берёт только нужную ей часть
цепочки и всегда в этом порядке:

1. advisory lock по естественному ключу (`ForCheckout`, `ForOrder`, `ForOffer`, `ForProvider`);
2. `checkouts`;
3. `orders`;
4. `provider_events`;
5. `offers`;
6. `providers`.

Команды `OperationsService`:

| Команда | Блокировки по порядку |
|---|---|
| `SetOffer` без `updated_at` | advisory `ForOffer`, `offers` `FOR SHARE` |
| `SetOffer` с `updated_at` | `offers` `FOR UPDATE` |
| `DeleteOffer` | `offers` `FOR UPDATE` |
| `SetPrice` | `offers` `FOR UPDATE`, `providers` `FOR SHARE` |
| `DeletePrice` | `offers` `FOR UPDATE` (владелец `price_id` читается до этого без блокировки) |
| `SetProvider` | advisory `ForProvider`, `providers` `FOR UPDATE` |

`RefundOrder` сначала блокирует `orders`. Если провайдер сразу подтвердил возврат, событие обрабатывается отдельными
транзакциями по общей цепочке.
